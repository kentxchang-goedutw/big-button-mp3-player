using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace MP3Player
{
    // MARK: - 主畫面
    public partial class MainWindow : Window
    {
        [STAThread]
        static void Main() => new Application().Run(new MainWindow());

        readonly Player m = new Player();
        Track pressed;          // 按住（可能開始拖曳）的列
        Point pressedAt;

        public MainWindow()
        {
            InitializeComponent();
            List.ItemsSource = m.Tracks;
            VolumeSlider.Value = m.Volume;
            VolumeSlider.Dragged += () => m.Volume = VolumeSlider.Value;
            Progress.Began += () => m.Scrubbing = true;
            Progress.Dragged += () => { m.CurrentTime = Progress.Value * m.Duration; Render(); };
            Progress.Ended += () => { m.Seek(m.CurrentTime); m.Scrubbing = false; };
            m.Changed += Render;
            m.LoadList(Player.AutoPath);
            Render();
        }

        static string Fmt(double t) => $"{(int)t / 60}:{(int)t % 60:00}";

        void Render()
        {
            NowPlaying.Text = m.Current?.Name ?? "請把音檔拉進來";
            Progress.Value = m.Duration > 0 ? m.CurrentTime / m.Duration : 0;
            TimeText.Text = Fmt(m.CurrentTime);
            DurationText.Text = Fmt(m.Duration);
            EmptyHint.Visibility = m.Tracks.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        void Play_Click(object s, RoutedEventArgs e) => m.Play();
        void Pause_Click(object s, RoutedEventArgs e) => m.Pause();
        void Stop_Click(object s, RoutedEventArgs e) => m.Stop();
        void Previous_Click(object s, RoutedEventArgs e) => m.Previous();
        void Next_Click(object s, RoutedEventArgs e) => m.Next();

        // MARK: 清單列：雙擊播放、拖曳排序
        static Track TrackOf(object s) => (Track)((FrameworkElement)s).DataContext;

        void Remove_Click(object s, RoutedEventArgs e) => m.Remove(TrackOf(s));

        void Row_MouseDown(object s, MouseButtonEventArgs e)
        {
            pressed = null;
            if (e.ClickCount == 2) m.Load(TrackOf(s), true);
            else { pressed = TrackOf(s); pressedAt = e.GetPosition(this); }
            e.Handled = true;
        }

        void Row_MouseMove(object s, MouseEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed || pressed == null) return;
            var d = e.GetPosition(this) - pressedAt;
            if (Math.Abs(d.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(d.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            DragDrop.DoDragDrop(List, new DataObject(typeof(Track), pressed), DragDropEffects.Move);
            pressed = null;
        }

        void Row_DragEnter(object s, DragEventArgs e)
        {
            var target = TrackOf(s);
            if (pressed != null && target != pressed && e.Data.GetDataPresent(typeof(Track))) m.Move(pressed, target);
        }

        // MARK: 從檔案總管拖入
        void Files_DragOver(object s, DragEventArgs e)
        {
            e.Handled = true;
            if (pressed != null && e.Data.GetDataPresent(typeof(Track)))
            {
                e.Effects = DragDropEffects.Move;
                // 拖到清單上下緣時自動捲動
                var scroll = (ScrollViewer)((Decorator)VisualTreeHelper.GetChild(List, 0)).Child;
                var y = e.GetPosition(List).Y;
                if (y < 30) scroll.ScrollToVerticalOffset(scroll.VerticalOffset - 8);
                else if (y > List.ActualHeight - 30) scroll.ScrollToVerticalOffset(scroll.VerticalOffset + 8);
                return;
            }
            bool files = e.Data.GetDataPresent(DataFormats.FileDrop);
            e.Effects = files ? DragDropEffects.Copy : DragDropEffects.None;
            if (files) ListBorder.BorderBrush = (Brush)FindResource("Pink");
        }
        void Files_DragLeave(object s, DragEventArgs e) => ListBorder.BorderBrush = Brushes.Transparent;
        void Files_Drop(object s, DragEventArgs e)
        {
            ListBorder.BorderBrush = Brushes.Transparent;
            if (e.Data.GetData(DataFormats.FileDrop) is string[] paths) m.Add(paths);
        }

        // MARK: 對話框
        void AddFiles_Click(object s, RoutedEventArgs e)
        {
            var d = new OpenFileDialog { Multiselect = true, Filter = "音檔|*.mp3;*.m4a;*.wav;*.aiff;*.aif;*.aac;*.flac" };
            if (d.ShowDialog(this) == true) m.Add(d.FileNames);
        }
        void AddFolder_Click(object s, RoutedEventArgs e)
        {
            using (var d = new System.Windows.Forms.FolderBrowserDialog { Description = "選擇音樂資料夾", ShowNewFolderButton = false })
                if (d.ShowDialog() == System.Windows.Forms.DialogResult.OK) m.Add(new[] { d.SelectedPath });
        }
        void Save_Click(object s, RoutedEventArgs e)
        {
            var d = new SaveFileDialog { Filter = "播放清單|*.json", FileName = "我的播放清單.json" };
            if (d.ShowDialog(this) != true) return;
            try { m.SaveList(d.FileName); }
            catch (Exception x) when (x is IOException || x is UnauthorizedAccessException) { MessageBox.Show(this, "儲存失敗：" + x.Message, Title); }
        }
        void Open_Click(object s, RoutedEventArgs e)
        {
            var d = new OpenFileDialog { Filter = "播放清單|*.json" };
            if (d.ShowDialog(this) == true && !m.LoadList(d.FileName)) MessageBox.Show(this, "無法讀取這個播放清單。", Title);
        }
    }
}

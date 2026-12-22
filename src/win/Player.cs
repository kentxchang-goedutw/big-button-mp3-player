using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;
using System.Windows.Media;
using System.Windows.Threading;

namespace MP3Player
{
    public sealed class Track : INotifyPropertyChanged
    {
        public string FilePath { get; }
        public string Prefix { get; }
        public Track(string path, string prefix = null) { FilePath = path; Prefix = prefix; }

        public string Name
        {
            get
            {
                var n = Path.GetFileNameWithoutExtension(FilePath);
                return string.IsNullOrEmpty(Prefix) ? n : Prefix + " / " + n;
            }
        }

        // 以下供清單列顯示，由 Player.Notify 更新
        public int Number { get; private set; }
        public int ColorIndex => (Number - 1) % 6;
        public bool Active { get; private set; }
        public bool Playing { get; private set; }

        public void SetRow(int number, bool active, bool playing)
        {
            if (Number == number && Active == active && Playing == playing) return;
            Number = number; Active = active; Playing = playing;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
        }
        public event PropertyChangedEventHandler PropertyChanged;
    }

    // MARK: - 播放器
    public sealed class Player
    {
        public ObservableCollection<Track> Tracks { get; } = new ObservableCollection<Track>();
        public Track Current { get; private set; }
        public bool IsPlaying { get; private set; }
        public double CurrentTime { get; set; }
        public double Duration { get; private set; }
        public bool Scrubbing { get; set; }
        public event Action Changed;

        MediaPlayer player;
        double volume = 0.8;
        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(0.1) };
        static readonly HashSet<string> Exts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { ".mp3", ".m4a", ".wav", ".aiff", ".aif", ".aac", ".flac" };

        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
        static extern int StrCmpLogicalW(string a, string b);

        public Player()
        {
            timer.Tick += (s, e) =>
            {
                if (player == null || Scrubbing) return;
                CurrentTime = player.Position.TotalSeconds;
                Changed?.Invoke();
            };
            timer.Start();
        }

        public double Volume
        {
            get => volume;
            set { volume = value; if (player != null) player.Volume = value; }
        }

        void Notify()
        {
            for (int i = 0; i < Tracks.Count; i++)
                Tracks[i].SetRow(i + 1, Tracks[i] == Current, Tracks[i] == Current && IsPlaying);
            Changed?.Invoke();
        }

        void ListChanged()
        {
            try { SaveList(AutoPath); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
            Notify();
        }

        public void Add(IEnumerable<string> paths)
        {
            foreach (var u in paths)
            {
                if (Directory.Exists(u))
                {
                    var parentLength = (Path.GetDirectoryName(u.TrimEnd('\\')) ?? "").Length;
                    var found = new List<string>();
                    Scan(new DirectoryInfo(u), found);
                    found.Sort(StrCmpLogicalW);
                    foreach (var f in found)
                    {
                        var rel = Path.GetDirectoryName(f).Substring(parentLength).Trim('\\');
                        Tracks.Add(new Track(f, rel.Replace("\\", " / ")));
                    }
                }
                else if (File.Exists(u) && Exts.Contains(Path.GetExtension(u)))
                    Tracks.Add(new Track(u));
            }
            ListChanged();
        }

        static void Scan(DirectoryInfo dir, List<string> found)
        {
            FileSystemInfo[] items;
            try { items = dir.GetFileSystemInfos(); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return; }
            foreach (var x in items)
            {
                if (x.Attributes.HasFlag(FileAttributes.Hidden)) continue;
                // 不進入連結資料夾，避免無限迴圈
                if (x is DirectoryInfo d) { if (!d.Attributes.HasFlag(FileAttributes.ReparsePoint)) Scan(d, found); }
                else if (Exts.Contains(x.Extension)) found.Add(x.FullName);
            }
        }

        // MARK: 播放清單存取（JSON 格式與 Mac 版相同）
        public sealed class Entry { public string path { get; set; } public string prefix { get; set; } }

        public static string AutoPath
        {
            get
            {
                var d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "按鈕超大MP3播放器");
                Directory.CreateDirectory(d);
                return Path.Combine(d, "last.json");
            }
        }

        static JavaScriptSerializer Json => new JavaScriptSerializer { MaxJsonLength = int.MaxValue };

        public void SaveList(string file) =>
            File.WriteAllText(file, Json.Serialize(Tracks.Select(t => new Entry { path = t.FilePath, prefix = t.Prefix })));

        /// 讀不到或格式不符時傳回 false，現有清單維持不變
        public bool LoadList(string file)
        {
            List<Entry> entries;
            try { entries = Json.Deserialize<List<Entry>>(File.ReadAllText(file)); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is InvalidOperationException) { return false; }
            if (entries == null) return false;
            Unload();
            Tracks.Clear();
            foreach (var e in entries)
                if (e != null && File.Exists(e.path)) Tracks.Add(new Track(e.path, e.prefix));
            ListChanged();
            return true;
        }

        void Unload()
        {
            player?.Close();
            player = null; Current = null; IsPlaying = false; CurrentTime = 0; Duration = 0;
        }

        public void Load(Track t, bool autoplay)
        {
            Unload();
            var p = new MediaPlayer { Volume = volume };
            p.MediaOpened += (s, e) =>
            {
                if (p != player) return;
                Duration = p.NaturalDuration.HasTimeSpan ? p.NaturalDuration.TimeSpan.TotalSeconds : 0;
                Changed?.Invoke();
            };
            p.MediaEnded += (s, e) =>
            {
                if (p != player) return;
                int i = Tracks.IndexOf(Current);
                if (i + 1 < Tracks.Count) Load(Tracks[i + 1], true); else Stop();
            };
            p.MediaFailed += (s, e) =>
            {
                if (p != player) return;
                // 無法播放就跳下一首
                int i = Tracks.IndexOf(Current);
                bool wasPlaying = IsPlaying;
                Unload();
                if (i + 1 < Tracks.Count) Load(Tracks[i + 1], wasPlaying); else Notify();
            };
            player = p; Current = t; IsPlaying = autoplay;
            p.Open(new Uri(t.FilePath));
            if (autoplay) p.Play(); else p.Pause();
            Notify();
        }

        public void Play()
        {
            if (player != null) { player.Play(); IsPlaying = true; Notify(); }
            else if (Tracks.Count > 0) Load(Tracks[0], true);
        }
        public void Pause() { player?.Pause(); IsPlaying = false; Notify(); }
        // 用暫停加歸零，而非 MediaPlayer.Stop，停止後才仍可拖曳進度
        public void Stop() { player?.Pause(); IsPlaying = false; Seek(0); Notify(); }
        public void Next()
        {
            int i = Tracks.IndexOf(Current);
            if (i >= 0 && i + 1 < Tracks.Count) Load(Tracks[i + 1], IsPlaying);
        }
        public void Previous()
        {
            int i = Tracks.IndexOf(Current);
            if (i < 0) return;
            if (CurrentTime > 3) Seek(0); else if (i > 0) Load(Tracks[i - 1], IsPlaying);
        }
        public void Seek(double t)
        {
            if (player != null) player.Position = TimeSpan.FromSeconds(t);
            CurrentTime = t;
            Changed?.Invoke();
        }

        public void Remove(Track t)
        {
            if (t == Current) Unload();
            Tracks.Remove(t);
            ListChanged();
        }
        public void Move(Track from, Track to)
        {
            Tracks.Move(Tracks.IndexOf(from), Tracks.IndexOf(to));
            ListChanged();
        }
    }
}

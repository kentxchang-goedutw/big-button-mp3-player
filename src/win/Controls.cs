using System;
using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace MP3Player
{
    // MARK: - 大滑桿
    public sealed class BigSlider : FrameworkElement
    {
        public Brush Fill { get; set; }
        public double BarHeight { get; set; } = 30;
        public event Action Began, Dragged, Ended;

        static readonly Brush BarBrush = new SolidColorBrush(Color.FromArgb(191, 255, 255, 255));
        double value;                       // 0...1
        public double Value
        {
            get => value;
            set { this.value = Math.Min(Math.Max(value, 0), 1); InvalidateVisual(); }
        }
        double Knob => BarHeight + 12;

        protected override Size MeasureOverride(Size s) => new Size(0, Knob);

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, k = Knob, r = BarHeight / 2, x = Math.Max(0, w - k) * value;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, k));   // 讓整塊都能點
            dc.DrawRoundedRectangle(BarBrush, null, new Rect(0, 6, w, BarHeight), r, r);
            dc.DrawRoundedRectangle(Fill, null, new Rect(0, 6, Math.Max(BarHeight, x + k / 2), BarHeight), r, r);
            dc.DrawEllipse(Brushes.White, new Pen(Fill, 5), new Point(x + k / 2, k / 2), k / 2 - 2.5, k / 2 - 2.5);
        }

        void Update(MouseEventArgs e)
        {
            Value = (e.GetPosition(this).X - Knob / 2) / Math.Max(1, ActualWidth - Knob);
            Dragged?.Invoke();
        }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { CaptureMouse(); Began?.Invoke(); Update(e); }
        protected override void OnMouseMove(MouseEventArgs e) { if (IsMouseCaptured) Update(e); }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => ReleaseMouseCapture();
        protected override void OnLostMouseCapture(MouseEventArgs e) => Ended?.Invoke();
    }

    // MARK: - 過長時從中間省略的單行文字（WPF 內建只能省略尾端，會看不到歌名）
    public sealed class MiddleText : FrameworkElement
    {
        static DependencyProperty Register(string name, object value) =>
            DependencyProperty.Register(name, value.GetType(), typeof(MiddleText), new FrameworkPropertyMetadata(value,
                FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty TextProperty = Register("Text", "");
        public static readonly DependencyProperty SizeProperty = Register("Size", 16.0);
        public static readonly DependencyProperty WeightProperty = Register("Weight", FontWeights.Normal);
        public string Text { get => (string)GetValue(TextProperty); set => SetValue(TextProperty, value); }
        public double Size { get => (double)GetValue(SizeProperty); set => SetValue(SizeProperty, value); }
        public FontWeight Weight { get => (FontWeight)GetValue(WeightProperty); set => SetValue(WeightProperty, value); }

        FormattedText Format(string s) => new FormattedText(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(TextElement.GetFontFamily(this), FontStyles.Normal, Weight, FontStretches.Normal),
            Size, TextElement.GetForeground(this), VisualTreeHelper.GetDpi(this).PixelsPerDip);

        FormattedText Fit(double width)
        {
            var full = Format(Text);
            if (full.WidthIncludingTrailingWhitespace <= width) return full;
            var si = new StringInfo(Text);      // 以完整字元切割，避免切斷 emoji
            int n = si.LengthInTextElements, lo = 1, hi = n - 1;
            var best = Format("…");
            while (lo <= hi)
            {
                int keep = (lo + hi) / 2, head = keep / 2, tail = keep - head;
                var f = Format((head > 0 ? si.SubstringByTextElements(0, head) : "") + "…" + si.SubstringByTextElements(n - tail));
                if (f.WidthIncludingTrailingWhitespace <= width) { best = f; lo = keep + 1; } else hi = keep - 1;
            }
            return best;
        }

        protected override Size MeasureOverride(Size s)
        {
            var f = Fit(s.Width);
            return new Size(Math.Min(f.WidthIncludingTrailingWhitespace, s.Width), f.Height);
        }
        // 加 1 避免版面取整後寬度略縮而誤判放不下
        protected override void OnRender(DrawingContext dc) => dc.DrawText(Fit(ActualWidth + 1), new Point(0, 0));
    }
}

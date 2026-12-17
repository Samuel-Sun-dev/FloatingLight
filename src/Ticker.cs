using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace TickerGlass
{
    internal sealed class Ticker : Glass
    {
        readonly Preferences prefs;
        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        readonly Dictionary<string, Quote> quotes = new Dictionary<string, Quote>();
        readonly Dictionary<string, Trend> trends = new Dictionary<string, Trend>();
        readonly HashSet<string> missed = new HashSet<string>();
        readonly HashSet<string> loading = new HashSet<string>();
        readonly Popup options;
        bool index, closed, fetching, wasActive, held;
        int generation;
        Point down;
        DateTime next, nextChart;
        string Current { get { return index ? Market.Index : prefs.Stock; } }
        static readonly SolidColorBrush Red = Ink("#FF8792"), Green = Ink("#59EDB7"), Flat = Ink("#CBDEF4");
        static readonly SolidColorBrush Selected = Ink("#9AFFF0"), Dim = Ink("#62E2EFFF");

        const int DesignWidth = 268, DesignHeight = 112;
        public static double DefaultWidth { get { return Math.Round(DesignWidth * Preferences.DefaultSize / 100.0); } }

        public Ticker(Preferences settings, Dictionary<string, Quote> initial)
            : base("Ticker", DesignWidth, DesignHeight, settings.Size, settings.Transparency)
        {
            prefs = settings;
            Topmost = prefs.Pinned;
            Rect area = SystemParameters.WorkArea;
            Left = prefs.Left ?? (area.Right - Width - 24);
            Top = prefs.Top ?? (area.Top + 50);
            options = Find<Popup>("Options");
            options.PlacementTarget = this;
            Find<Button>("Smaller").Click += delegate { Adjust(-5, 0); };
            Find<Button>("Larger").Click += delegate { Adjust(5, 0); };
            Find<Button>("Darker").Click += delegate { Adjust(0, -5); };
            Find<Button>("Clearer").Click += delegate { Adjust(0, 5); };
            DisplayValues();
            Find<Button>("More").Click += delegate
            {
                Find<TextBlock>("Check").Visibility = Topmost ? Visibility.Visible : Visibility.Hidden;
                options.IsOpen = !options.IsOpen;
            };
            Find<Button>("Quit").Click += delegate { options.IsOpen = false; Close(); };
            Find<Button>("Edit").Click += delegate { options.IsOpen = false; Choose(); };
            Find<Button>("Pin").Click += delegate { options.IsOpen = false; prefs.Pinned = Topmost = !Topmost; Save(); };
            MouseLeftButtonDown += StartPress;
            MouseMove += MovePress;
            MouseLeftButtonUp += EndPress;
            LostMouseCapture += delegate { held = false; };
            MouseRightButtonUp += delegate(object sender, MouseButtonEventArgs e) { e.Handled = true; Choose(); };
            KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.IsRepeat) return;
                if (e.Key == Key.Space) Toggle();
                if (e.Key == Key.Enter || e.Key == Key.F2) Choose();
                if (e.Key == Key.F5) { next = nextChart = DateTime.MinValue; Tick(); }
                if (e.Key == Key.Escape) options.IsOpen = false;
            };
            timer.Tick += delegate { Tick(); };
            Loaded += delegate { Reset(initial); timer.Start(); };
            Closed += delegate { closed = true; timer.Stop(); Save(); };
        }

        void Adjust(int sizeDelta, int transparencyDelta)
        {
            if (sizeDelta != 0)
            {
                double right = Left + Width;
                prefs.Size = Math.Max(55, Math.Min(100, prefs.Size + sizeDelta));
                SetSize(prefs.Size, DesignHeight);
                Left = right - Width;
                KeepVisible();
            }
            if (transparencyDelta != 0)
            {
                prefs.Transparency = Math.Max(15, Math.Min(90, prefs.Transparency + transparencyDelta));
                SetTransparency(prefs.Transparency);
            }
            DisplayValues();
            Save();
        }

        void DisplayValues()
        {
            options.HorizontalOffset = Width - 160;
            Find<TextBlock>("SizeValue").Text = prefs.Size + "%";
            Find<TextBlock>("ClearValue").Text = prefs.Transparency + "%";
            Find<Button>("Smaller").IsEnabled = prefs.Size > 55;
            Find<Button>("Larger").IsEnabled = prefs.Size < 100;
            Find<Button>("Darker").IsEnabled = prefs.Transparency > 15;
            Find<Button>("Clearer").IsEnabled = prefs.Transparency < 90;
        }

        void Save()
        {
            if (!prefs.Save(Left, Top))
                MessageBox.Show(this, "本次更改已生效，但无法保存到本机。", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        void StartPress(object sender, MouseButtonEventArgs e)
        {
            if (OnControl(e.OriginalSource as DependencyObject)) return;
            down = e.GetPosition(this);
            held = CaptureMouse();
        }

        void MovePress(object sender, MouseEventArgs e)
        {
            if (!held || e.LeftButton != MouseButtonState.Pressed) return;
            Point p = e.GetPosition(this);
            if (Math.Abs(p.X - down.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(p.Y - down.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            held = false;
            ReleaseMouseCapture();
            if (Mouse.LeftButton == MouseButtonState.Pressed) DragMove();
            KeepVisible();
            Save();
        }

        void EndPress(object sender, MouseButtonEventArgs e)
        {
            if (!held) return;
            held = false;
            ReleaseMouseCapture();
            Toggle();
        }

        void Toggle()
        {
            index = !index;
            Paint();
            Reveal(Find<Grid>("Face"), index ? 9 : -9);
            if (!quotes.ContainsKey(Current) || missed.Contains(Current)) { next = DateTime.MinValue; Tick(); }
        }

        void Choose()
        {
            if (!IsEnabled || closed) return;
            var p = new Picker(this, prefs.Stock);
            if (p.ShowDialog() != true) return;
            prefs.Stock = p.Choice;
            Reset(p.Initial);
            Save();
            Reveal(Find<Grid>("Face"), -8);
        }

        void Reset(Dictionary<string, Quote> initial)
        {
            generation++;
            index = fetching = false;
            quotes.Clear();
            trends.Clear();
            loading.Clear();
            missed.Clear();
            wasActive = Market.Active(Market.Now);
            next = nextChart = DateTime.MinValue;
            if (initial != null)
            {
                Apply(initial);
                if (missed.Count == 0) next = Market.Now.AddSeconds(wasActive ? 3 : 120);
            }
            Paint();
            Tick();
        }

        void Apply(Dictionary<string, Quote> latest)
        {
            foreach (var symbol in new[] { prefs.Stock, Market.Index })
            {
                Quote q, old;
                if (latest.TryGetValue(symbol, out q) && (!quotes.TryGetValue(symbol, out old) || old.Stamp <= q.Stamp))
                {
                    if (old != null && old.Stamp.Date != q.Stamp.Date) nextChart = DateTime.MinValue;
                    missed.Remove(symbol);
                    quotes[symbol] = q;
                }
                else missed.Add(symbol);
            }
        }

        void Tick()
        {
            DateTime now = Market.Now;
            bool active = Market.Active(now);
            if (active && !wasActive) next = nextChart = DateTime.MinValue;
            wasActive = active;
            if (!fetching && now >= next)
            {
                next = now.AddSeconds(active ? 3 : 120);
                Refresh();
            }
            if (now >= nextChart)
            {
                nextChart = now.AddSeconds(active ? 60 : 600);
                RefreshTrend(prefs.Stock);
                RefreshTrend(Market.Index);
            }
            UpdateTime();
        }

        async void Refresh()
        {
            fetching = true;
            int id = generation;
            Dictionary<string, Quote> data;
            try { data = await Market.Quotes(prefs.Stock); }
            catch (Exception) { data = new Dictionary<string, Quote>(); }
            if (closed || id != generation) return;
            fetching = false;
            Apply(data);
            if (missed.Count > 0) next = Market.Now.AddSeconds(wasActive ? 5 : 15);
            Paint();
        }

        async void RefreshTrend(string symbol)
        {
            if (!loading.Add(symbol)) return;
            int id = generation;
            Trend trend = null;
            try { trend = await Market.Minutes(symbol); }
            catch (Exception) { /* A missing sparkline must not block either quote. */ }
            if (closed || id != generation) return;
            loading.Remove(symbol);
            if (trend != null)
            {
                trends[symbol] = trend;
                if (Current == symbol) Paint();
            }
        }

        void UpdateTime()
        {
            Quote q;
            bool failed = missed.Contains(Current);
            DateTime now = Market.Now;
            string status = quotes.TryGetValue(Current, out q) ? q.Status(now, failed) : (failed ? "连接失败" : "连接中");
            TextBlock time = Find<TextBlock>("Time");
            bool fresh = q != null && q.Price > 0 && !failed && Market.Active(now) && (now - q.Stamp).Duration().TotalSeconds <= 60;
            bool warn = failed || status.StartsWith("未更新") || (q != null && q.Stamp.Date != now.Date && Market.Active(now));
            string state = fresh ? "live" : (warn ? "warn" : "rest");
            if (time.Text == status && (string)time.Tag == state) return;
            time.Text = status;
            time.Tag = state;
            time.Foreground = warn ? Ink("#FFD599") : Ink("#D1E2F3");
            Find<Ellipse>("Light").Fill = fresh ? Selected : (warn ? Ink("#FFBB71") : Dim);
        }

        void Paint()
        {
            var stock = Find<Border>("StockDot");
            var idx = Find<Border>("IndexDot");
            stock.Width = idx.Width = 5;
            stock.Background = idx.Background = Dim;
            (index ? idx : stock).Width = 14;
            (index ? idx : stock).Background = Selected;
            Quote q;
            quotes.TryGetValue(Current, out q);
            Find<TextBlock>("NameText").Text = q != null ? q.Name : (index ? "上证指数" : "自选股");
            Find<TextBlock>("Code").Text = Current.ToUpperInvariant().Insert(2, " ");
            Find<TextBlock>("Price").Text = q != null && q.Price > 0 ? q.Price.ToString("F2", Market.Fmt) : "—";
            bool valid = q != null && q.HasChange;
            int sign = valid ? Math.Sign(q.Change) : 0;
            SolidColorBrush accent = sign > 0 ? Red : (sign < 0 ? Green : Flat);
            var delta = Find<TextBlock>("Change");
            var percent = Find<TextBlock>("Percent");
            var arrow = Find<Path>("Arrow");
            delta.Foreground = percent.Foreground = arrow.Fill = accent;
            var c = accent.Color;
            Find<Border>("Badge").Background = new SolidColorBrush(Color.FromArgb(41, c.R, c.G, c.B));
            arrow.Visibility = sign == 0 ? Visibility.Collapsed : Visibility.Visible;
            arrow.Data = Geometry.Parse(sign > 0 ? "M0,6 L4,0 8,6Z" : "M0,0 L4,6 8,0Z");
            delta.Text = valid ? q.Change.ToString("+0.00;-0.00;0.00", Market.Fmt) : "";
            percent.Text = valid ? q.Percent.ToString("+0.00;-0.00;0.00", Market.Fmt) + "%" : "—";
            var chart = Find<Canvas>("Chart");
            Trend trend;
            trends.TryGetValue(Current, out trend);
            if (q != null) Spark.Draw(chart, q, trend, accent);
            else chart.Children.Clear();
            UpdateTime();
        }
    }
}

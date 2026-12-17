using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Threading;
using System.Windows.Interop;
using System.Drawing.Imaging;
using Drawing = System.Drawing;

namespace TickerGlass
{
    internal static class Checks
    {
        static void Ok(bool test, string name)
        {
            if (!test) throw new Exception(name);
            Console.WriteLine("PASS " + name);
        }

        static void Core()
        {
            Ok(Market.Normalize("000001") == "sz000001" && Market.Normalize("sh000001") == null, "000001 vs SSE");
            Ok(Market.Normalize(" ６００５１９ ") == "sh600519" && Market.Normalize("688256.SH") == "sh688256", "Shanghai");
            Ok(Market.Normalize("SZ300750") == "sz300750" && Market.Normalize("920001") == "bj920001", "Shenzhen & Beijing");
            Ok(Market.Normalize("00001") == null && Market.Normalize("900001") == null && Market.Normalize("sh300750") == null, "bad input");
            string[] f = new string[63];
            f[1]="平安银行"; f[2]="000001"; f[3]="11.35"; f[4]="11.40"; f[30]="20261216102031";
            f[31]="-0.05"; f[32]="-0.44"; f[61]="GP-A";
            var raw = "v_sz000001=\"" + string.Join("~",f) + "\";";
            var parsed = Market.ParseQuotes(raw);
            var q = parsed["sz000001"];
            Ok(q.Name == "平安银行" && q.Price == 11.35m && q.Percent == -.44m, "price and change");
            Ok(Market.ParseQuotes(raw.Replace("20261216", "20261340")).Count == 0 &&
               Market.ParseQuotes(raw.Replace("v_sz000001", "v_sz000002")).Count == 0, "reject bad stamp and symbol");
            Ok(q.Status(q.Stamp.AddSeconds(5),false) == "10:20:31" && q.Status(q.Stamp.AddSeconds(70),false).Contains("未更新")
                && q.Status(q.Stamp,true).Contains("断连") && q.Status(q.Stamp.AddDays(1),false).Contains("12/16"), "live, stale, offline, previous day");
            Ok(!Market.Active(q.Stamp.Date.AddHours(12)) && !Market.Active(q.Stamp.Date.AddDays(3).AddHours(10)) &&
               Market.Active(q.Stamp) && Market.Active(q.Stamp.Date.AddHours(14)), "poll windows");
            var date = q.Stamp.Date;
            q.Stamp = date.AddHours(11.5);
            Ok(q.Status(date.AddHours(12),false).StartsWith("午休"), "midday");
            q.Stamp = date.AddHours(15);
            Ok(q.Status(date.AddHours(17),false).StartsWith("收盘"), "close");
            Ok(Trend.Minute(date.AddHours(13)) - Trend.Minute(date.AddHours(11.5)) == 1, "skip noon gap");
            var json = "{\"data\":{\"sh000001\":{\"data\":{\"date\":\"20261216\",\"data\":[\"0930 3500.01 22\", \"0931 3500.12 45\"]}}}}";
            var trend = Market.ParseTrend(json,Market.Index);
            Ok(trend.Day == date && trend.Values[1] == 3500.12m, "minute parsing");
            string file = Path.GetFullPath("tests/checks.ini");
            File.WriteAllLines(file, new[] { "sz000001", "0", "112", "72" });
            var p = new Preferences(file);
            Ok(p.Stock == "sz000001" && p.Size == 70 && p.Transparency == 55, "upgrade original settings");
            p.Size = 60;
            p.Transparency = 75;
            Ok(p.Save(112,72) && p.Save(118,72), "atomic preferences");
            var saved = new Preferences(file);
            Ok(saved.Stock == "sz000001" && saved.Left == 118 && saved.Top == 72 && !saved.Pinned, "restore preferences");
            Ok(saved.Size == 60 && saved.Transparency == 75, "restore size and transparency");
        }

        static void Live()
        {
            foreach (string key in new[] { "sz000001", "sh600519", "sz300750", "sh688256", "bj920001" })
            {
                var data = Market.Quotes(key).GetAwaiter().GetResult();
                foreach (var quote in data.Values) Console.WriteLine(quote.Symbol + " " + quote.Name + " " + quote.Stamp);
                Ok(data.ContainsKey(key) && data.ContainsKey(Market.Index), key + " and index");
            }
            Ok(!Market.Quotes("sh689998").Result.ContainsKey("sh689998"), "unlisted");
            Ok(Market.Search("茅台").Result.Exists(hit => hit.Symbol == "sh600519" && hit.Name.Contains("茅台")), "name lookup");
            Ok(Market.Search("ningde").Result.Exists(hit => hit.Symbol == "sz300750"), "pinyin lookup");
            foreach (string symbol in new[] { Market.Index, "sz000001" })
            {
                var trend = Market.Minutes(symbol).Result;
                Ok(trend.Values.Count > 0, symbol + " minutes, " + trend.Values.Count + " points");
            }
        }

        [STAThread]
        public static int Main(string[] args)
        {
            try
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
                if (args.Contains("glass")) return TestGlass();
                if (args.Contains("ui")) return Gui();
                Core();
                if (args.Contains("live")) Live();
                return 0;
            }
            catch (Exception ex) { Console.WriteLine(ex); return 1; }
        }

        static int TestGlass()
        {
            RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.Startup += async delegate
            {
                var panel = new Window { WindowStyle = WindowStyle.None, Topmost = true, ShowInTaskbar = false, ResizeMode = ResizeMode.NoResize,
                    Width = 318, Height = 204, WindowStartupLocation = WindowStartupLocation.Manual, Left = 50, Top = 45,
                    Background = new LinearGradientBrush(Color.FromRgb(230,235,242), Color.FromRgb(255,255,255), 30) };
                panel.Show();
                var text = new TextBlock{ Text = string.Join("\n", Enumerable.Repeat("    Reading    0 1 2 3 4 5    浏览器  ·  测试文档   0123456 ", 10)), FontSize=13, LineHeight=22 };
                panel.Content = text;
                var p = new Picker(null,null) { Left = panel.Left + 13, Top = panel.Top + 30 };
                p.Show();
                await Task.Delay(450);
                Shot(panel,"bright");
                panel.Background = new LinearGradientBrush(Color.FromRgb(23,25,31), Color.FromRgb(33,36,39), 30);
                text.Foreground = Brushes.White;
                await Task.Delay(300);
                Shot(panel,"dark");
                panel.Background = new LinearGradientBrush(Color.FromRgb(55,141,239), Color.FromRgb(253,151,125), 30);
                panel.Content = null;
                await Task.Delay(300);
                Shot(panel,"color");
                p.Close(); panel.Close();
                app.Shutdown(0);
            };
            return app.Run();
        }

        static int Gui()
        {
            RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.DispatcherUnhandledException += (s, e) => { Console.WriteLine(e.Exception); e.Handled = true; app.Shutdown(1); };
            app.Startup += async delegate
            {
                var panel = new Window { WindowStyle = WindowStyle.None, Topmost = true, ShowInTaskbar = false, ResizeMode = ResizeMode.NoResize,
                    Width = 344, Height = 466, WindowStartupLocation = WindowStartupLocation.Manual, Left = 50, Top = 45,
                    Background = new LinearGradientBrush(Color.FromRgb(80,132,208), Color.FromRgb(95,200,186), 30) };
                panel.Show();
                var first = new Picker(null, null) { Left = panel.Left + 26, Top = panel.Top + 60 };
                first.Loaded += async delegate
                {
                    await Task.Delay(380);
                    Shot(first, "empty");
                    var input = Part<TextBox>(first, "Input");
                    Ok(String.IsNullOrEmpty(input.Text), "initially empty");
                    input.Text = "000001";
                    Press(first, Key.Return);
                };
                Ok(first.ShowDialog() == true && first.Choice == "sz000001", "select stock with Return");
                var prefs = new Preferences(null) { Stock = first.Choice, Left = panel.Left + 75, Top = panel.Top + 20 };
                var ticker = new Ticker(prefs, first.Initial);
                ticker.Show();
                await WaitFor(() => Part<Canvas>(ticker, "Chart").Children.Count >= 3, "stock sparkline");
                await Task.Delay(380);
                Shot(ticker, "stock");
                Ok(ticker.Width == 188 && ticker.Height == 78, "compact default dimensions");
                string original = Part<TextBlock>(ticker, "NameText").Text;
                Ok(original == "平安银行", "original name");
                Click(ticker);
                await WaitFor(() => Part<Canvas>(ticker, "Chart").Children.Count >= 3, "index sparkline");
                await Task.Delay(340);
                Shot(ticker, "index");
                var color = panel.Background;
                var sample = new TextBlock { Text = string.Join("\n", Enumerable.Repeat("  12345    ABCDE    文档阅读       测试   01234  ", 10)), FontSize = 13, LineHeight = 23 };
                panel.Content = sample;
                panel.Background = Brushes.White;
                await Task.Delay(400);
                Shot(ticker, "light-price");
                panel.Background = Brushes.Black;
                sample.Foreground = Brushes.White;
                await Task.Delay(450);
                Shot(ticker, "dark-price");
                panel.Content = null;
                panel.Background = color;
                Ok(Part<TextBlock>(ticker, "NameText").Text == "上证指数", "first click to index");
                Click(ticker);
                Ok(Part<TextBlock>(ticker, "NameText").Text == original, "second click restores stock");
                Click(ticker);
                Schedule(ticker,new Action(async delegate
                {
                    await Task.Delay(220);
                    var picker = app.Windows.OfType<Picker>().Single(p => p.IsVisible);
                    var input = Part<TextBox>(picker, "Input");
                    Ok(input.SelectedText == "000001", "right-click selects previous code");
                    Shot(picker, "change");
                    input.Text = "689998";
                    Press(picker,Key.Return);
                    await WaitFor(() => !input.IsReadOnly, "retry after rejected code");
                    Ok(prefs.Stock == first.Choice && picker.IsVisible && Part<TextBlock>(picker,"Message").Text.Contains("未找到"), "invalid preserves previous");
                    input.Text = "平安";
                    await WaitFor(() => Part<StackPanel>(picker, "Rows").Children.Count > 0, "search by name");
                    await Task.Delay(140);
                    Shot(picker, "search");
                    input.Text = "600519";
                    Press(picker,Key.Return);
                }));
                Right(ticker);
                Ok(prefs.Stock == "sh600519" && Part<TextBlock>(ticker,"NameText").Text == "贵州茅台", "Return while on index shows new stock");
                await WaitFor(() => Part<Canvas>(ticker, "Chart").Children.Count >= 3, "new stock sparkline");
                await Task.Delay(280);
                Shot(ticker, "changed");
                ticker.Left += 8;
                ticker.Top += 12;
                await Task.Delay(220);
                Shot(panel, "moved");
                Ok(Part<TextBlock>(ticker,"NameText").Text == "贵州茅台", "repositioning keeps stock");
                Schedule(ticker,new Action(async delegate
                {
                    await Task.Delay(150);
                    var picker = app.Windows.OfType<Picker>().Single(p => p.IsVisible);
                    Part<TextBox>(picker, "Input").Text = "000001";
                    Press(picker,Key.Escape);
                }));
                Right(ticker);
                Ok(prefs.Stock == "sh600519", "Escape kept choice");
                for(int i=0;i<6;i++) Click(ticker);
                Ok(Part<TextBlock>(ticker,"NameText").Text == "贵州茅台", "fast switching");
                var time = Part<TextBlock>(ticker,"Time").Text;
                await Task.Delay(5000);
                Console.WriteLine("Time: " + time + " -> " + Part<TextBlock>(ticker,"Time").Text);
                Part<Button>(ticker, "More").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Task.Delay(270);
                Ok(Part<Popup>(ticker,"Options").IsOpen, "options open");
                Shot(panel,"menu");
                var popup = Part<Popup>(ticker, "Options");
                Part<Button>(ticker, "Smaller").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Part<Button>(ticker, "Clearer").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Task.Delay(300);
                Ok(popup.IsOpen && prefs.Size == 65 && ticker.Width == 174 && prefs.Transparency == 60, "adjust while menu stays open");
                Part<Button>(ticker, "Larger").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Part<Button>(ticker, "Darker").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Task.Delay(200);
                Ok(prefs.Size == 70 && prefs.Transparency == 55 && ticker.Width == 188, "restore display");
                Part<Button>(ticker, "Pin").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Ok(!prefs.Pinned && !ticker.Topmost, "unpin");
                Console.WriteLine("Working set including checks: " + System.Diagnostics.Process.GetCurrentProcess().WorkingSet64/1024/1024 + " MiB");
                Console.WriteLine("Private bytes including checks: " + System.Diagnostics.Process.GetCurrentProcess().PrivateMemorySize64/1024/1024 + " MiB");
                ticker.Close();
                panel.Close();
                app.Shutdown(0);
            };
            var timeout = new DispatcherTimer { Interval = TimeSpan.FromSeconds(32) };
            timeout.Tick += delegate { Console.WriteLine("timeout"); app.Shutdown(2); };
            timeout.Start();
            return app.Run();
        }

        static void Schedule(Window w, Action task) { w.Dispatcher.BeginInvoke(task); }

        static async Task WaitFor(Func<bool> condition, string message)
        {
            for (int i = 0; i < 80 && !condition(); i++) await Task.Delay(100);
            Ok(condition(), message);
        }
        static T Part<T>(Window w, string name) where T : class
        {
            Grid glass = (Grid)w.Content;
            var face = (Grid)((Grid)glass.FindName("Surface")).Children[0];
            return (T)face.FindName(name);
        }
        static void Click(Window w)
        {
            w.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent });
            w.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
        }
        static void Right(Window w)
        {
            w.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Right) { RoutedEvent = UIElement.MouseRightButtonUpEvent });
        }
        static void Press(Window w, Key k)
        {
            w.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(w), Environment.TickCount, k)
                { RoutedEvent = UIElement.PreviewKeyDownEvent });
        }
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Drawing.Point pt);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out int pid);
        static void Shot(Window w, string name)
        {
            var a = w.PointToScreen(new Point(0,0));
            var b = w.PointToScreen(new Point(w.ActualWidth,w.ActualHeight));
            int me = System.Diagnostics.Process.GetCurrentProcess().Id;
            for (int i = 0; i <= 6; i++)
                for (int j = 0; j <= 6; j++)
                {
                    int pid;
                    GetWindowThreadProcessId(WindowFromPoint(new Drawing.Point((int)(a.X+3+i*(b.X-a.X-6)/6),(int)(a.Y+3+j*(b.Y-a.Y-6)/6))),out pid);
                    if (pid != me) { Console.WriteLine("Not visible: " + name); return; }
                }
            using (var bmp = new Drawing.Bitmap((int)Math.Round(b.X-a.X), (int)Math.Round(b.Y-a.Y)))
            using (var g = Drawing.Graphics.FromImage(bmp))
            {
                g.CopyFromScreen((int)a.X, (int)a.Y, 0, 0, bmp.Size);
                bmp.Save("tests/" + name + ".png", ImageFormat.Png);
            }
        }
    }
}

using System;
using System.IO;
using System.Net;
using System.Threading;
using System.Windows;
using System.Reflection;

[assembly: AssemblyTitle("浮光行情")]
[assembly: AssemblyProduct("浮光行情")]
[assembly: AssemblyDescription("个股与上证指数桌面悬浮窗")]
[assembly: AssemblyVersion("1.1.0.0")]

namespace TickerGlass
{
    internal static class App
    {
        [STAThread]
        public static void Main()
        {
            bool first;
            using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\TickerGlass.Show.9E321", out first))
            {
                if (!first) { signal.Set(); return; }
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
                System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
                var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                var callback = ThreadPool.RegisterWaitForSingleObject(signal, delegate
                {
                    app.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        foreach (Window w in app.Windows)
                        {
                            if (!w.IsVisible || !w.IsEnabled) continue;
                            if (w.WindowState == WindowState.Minimized) w.WindowState = WindowState.Normal;
                            bool pinned = w.Topmost;
                            w.Topmost = true;
                            w.Activate();
                            w.Topmost = pinned;
                            break;
                        }
                    }));
                }, null, Timeout.Infinite, false);
                try
                {
                    var prefs = new Preferences(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        "TickerGlass", "user.ini"));
                    Picker p = null;
                    if (prefs.Stock == null)
                    {
                        p = new Picker(null, null);
                        if (p.ShowDialog() != true) return;
                        prefs.Stock = p.Choice;
                        prefs.Left = p.Left + (p.Width - Ticker.DefaultWidth) / 2;
                        prefs.Top = p.Top;
                        if (!prefs.Save(prefs.Left.Value, prefs.Top.Value))
                            MessageBox.Show("无法保存设置，下次启动需要重新选股。", "浮光行情");
                    }
                    var ticker = new Ticker(prefs, p == null ? null : p.Initial);
                    app.MainWindow = ticker;
                    app.ShutdownMode = ShutdownMode.OnMainWindowClose;
                    app.Run(ticker);
                }
                finally { callback.Unregister(null); }
            }
        }
    }
}

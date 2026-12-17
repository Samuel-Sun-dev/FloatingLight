using System;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Input;
using Forms = System.Windows.Forms;

namespace TickerGlass
{
    internal class Glass : Window
    {
        private Backdrop backdrop;
        readonly double designWidth;
        double zoom, transparency;

        protected Grid View;
        private Grid glass;
        protected IntPtr Handle;
        protected double Scale = 1;
        protected Glass(string view, int w, int h, int size, int clear)
        {
            designWidth = w;
            Title = "浮光行情";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.Manual;
            ShowInTaskbar = false;
            Topmost = true;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            glass = Load("Glass");
            View = Load(view);
            ((Grid)glass.FindName("Surface")).Children.Add(View);
            Content = glass;
            SetSize(size, h);
            SetTransparency(clear);
            if (SystemParameters.ClientAreaAnimation) AddGlint();
            SourceInitialized += InitGlass;
            SizeChanged += delegate { Round(); };
            Closed += delegate { if (backdrop != null) backdrop.Dispose(); };
            Loaded += delegate { KeepVisible(); };
        }

        protected void SetSize(int size, double designHeight)
        {
            zoom = size / 100.0;
            Width = Math.Round(designWidth * zoom);
            Height = Math.Round(designHeight * zoom);
            glass.LayoutTransform = new ScaleTransform(zoom, zoom);
            Round();
        }

        protected void SetTransparency(int percent)
        {
            transparency = percent / 100.0;
            ((Border)glass.FindName("Tint")).Opacity = 1 - transparency;
            // Fade the backing blur independently of the sharp price and controls.
            UpdateBlur();
        }

        void UpdateBlur()
        {
            if (backdrop != null) backdrop.SetBlurOpacity(1 - 1.08 * transparency * transparency * transparency);
        }

        // Only repaint the reflection in response to the pointer. There is no idle animation.
        void AddGlint()
        {
            var glint = (Border)glass.FindName("Glint");
            var fill = ((RadialGradientBrush)glint.Background).Clone();
            var edge = ((RadialGradientBrush)glint.BorderBrush).Clone();
            glint.Background = fill;
            glint.BorderBrush = edge;
            MouseEnter += delegate { glint.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(145))); };
            MouseLeave += delegate { glint.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(240))); };
            MouseMove += delegate(object sender, MouseEventArgs e)
            {
                Point p = e.GetPosition(glass);
                fill.Center = fill.GradientOrigin = edge.Center = edge.GradientOrigin = new Point(p.X / glass.ActualWidth, p.Y / glass.ActualHeight);
            };
        }

        static Grid Load(string name)
        {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name + ".xaml"))
                return (Grid)XamlReader.Load(s);
        }

        protected T Find<T>(string name) where T : class { return View.FindName(name) as T; }
        protected static SolidColorBrush Ink(string hex)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            return brush;
        }

        private void InitGlass(object sender, EventArgs args)
        {
            Handle = new WindowInteropHelper(this).Handle;
            var source = HwndSource.FromHwnd(Handle);
            Scale = source.CompositionTarget.TransformToDevice.M11;
            try
            {
                backdrop = new Backdrop(Handle);
                UpdateBlur();
                Round();
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex);
                ((Border)glass.FindName("Tint")).Background = Ink("#101B2A");
            }
        }

        void Round()
        {
            if (backdrop != null) backdrop.Resize(Width, Height, Scale, zoom);
        }

        protected void KeepVisible()
        {
            if (Handle == IntPtr.Zero) return;
            var a = Forms.Screen.FromHandle(Handle).WorkingArea;
            Left = Math.Max(a.Left / Scale, Math.Min(Left, a.Right / Scale - Width));
            Top = Math.Max(a.Top / Scale, Math.Min(Top, a.Bottom / Scale - Height));
        }

        protected static void Reveal(UIElement element, double offset)
        {
            if (!SystemParameters.ClientAreaAnimation) return;
            var transform = new TranslateTransform();
            element.RenderTransform = transform;
            var slide = new DoubleAnimation(offset, 0, TimeSpan.FromMilliseconds(165))
                { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } };
            transform.BeginAnimation(TranslateTransform.XProperty, slide);
            element.BeginAnimation(OpacityProperty, new DoubleAnimation(.45, 1, TimeSpan.FromMilliseconds(150)));
        }

        protected static bool OnControl(DependencyObject node)
        {
            while (node != null)
            {
                if (node is Button || node is TextBox) return true;
                node = node is Visual ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node);
            }
            return false;
        }
    }
}

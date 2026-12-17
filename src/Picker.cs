using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace TickerGlass
{
    internal sealed class Picker : Glass
    {
        const int BaseHeight = 142;
        const int PickerSize = 81;
        readonly TextBox input;
        readonly StackPanel rows;
        readonly Button go;
        readonly TextBlock message;
        readonly string instructions;
        readonly List<MatchItem> items = new List<MatchItem>();
        int selected, version;
        bool busy;
        double defaultTop;
        public string Choice;
        public Dictionary<string, Quote> Initial;

        public Picker(Window parent, string current) : base("Picker", 292, BaseHeight, PickerSize, 49)
        {
            input = Find<TextBox>("Input");
            rows = Find<StackPanel>("Rows");
            go = Find<Button>("Go");
            message = Find<TextBlock>("Message");
            if (parent == null)
            {
                var work = SystemParameters.WorkArea;
                Left = work.Left + (work.Width - Width) / 2;
                Top = work.Top + (work.Height - Height) / 2;
                instructions = "回车确认  ·  单击小窗切换上证指数";
            }
            else
            {
                Owner = parent;
                Topmost = parent.Topmost;
                Left = parent.Left + (parent.Width - Width) / 2;
                Top = parent.Top + parent.Height + 8;
                var area = System.Windows.Forms.Screen.FromHandle(new System.Windows.Interop.WindowInteropHelper(parent).Handle).WorkingArea;
                double scale = PresentationSource.FromVisual(parent).CompositionTarget.TransformToDevice.M11;
                if (Top + Height > area.Bottom / scale) Top = parent.Top - Height - 8;
                instructions = "回车更换个股  ·  Esc 取消";
                input.Text = current.Substring(2);
                Find<TextBlock>("Heading").Text = "更换个股";
                Find<Button>("Dismiss").ToolTip = "取消  Esc";
            }
            defaultTop = Top;
            Tell(instructions);
            ShowPlaceholder();
            Loaded += delegate { input.Focus(); Keyboard.Focus(input); input.SelectAll(); };
            Closed += delegate { version++; };
            Find<Button>("Dismiss").Click += delegate { Close(); };
            go.Click += delegate { Confirm(); };
            input.TextChanged += delegate { Changed(); };
            PreviewKeyDown += Key;
            MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) {
                if (!OnControl(e.OriginalSource as DependencyObject) && e.LeftButton == MouseButtonState.Pressed)
                {
                    DragMove();
                    defaultTop = Top;
                }
            };
        }

        void Tell(string text, bool error = false)
        {
            message.Text = text;
            message.Foreground = Ink(error ? "#FFCC96" : "#D2E2F1");
        }

        void Key(object sender, KeyEventArgs e)
        {
            if (e.Key == System.Windows.Input.Key.Escape) Close();
            else if (e.Key == System.Windows.Input.Key.Return) Confirm();
            else if (items.Count > 0 && !busy && (e.Key == System.Windows.Input.Key.Down || e.Key == System.Windows.Input.Key.Up))
            {
                selected = (selected + (e.Key == System.Windows.Input.Key.Down ? 1 : -1) + items.Count) % items.Count;
                Highlight();
            }
            else return;
            e.Handled = true;
        }

        void ShowPlaceholder()
        {
            Find<TextBlock>("Hint").Visibility = input.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        void SetItems(List<MatchItem> matches)
        {
            rows.Children.Clear();
            items.Clear();
            if (matches != null) items.AddRange(matches);
            selected = 0;
            foreach (var item in items)
            {
                var line = new Grid { Margin = new Thickness(10, 0, 10, 0) };
                line.Children.Add(new TextBlock { Text = item.Name, FontSize = 13, Width = 130, TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = HorizontalAlignment.Left });
                line.Children.Add(new TextBlock { Text = item.Symbol.ToUpperInvariant().Insert(2, " "), FontSize = 12, Foreground = Ink("#B5DEEB"), HorizontalAlignment = HorizontalAlignment.Right });
                var btn = new Button { Height = 32, Content = line };
                btn.Click += delegate { SelectStock(item.Symbol); };
                rows.Children.Add(btn);
            }
            Highlight();
            SetSize(PickerSize, BaseHeight + 32 * items.Count);
            Top = defaultTop;
            KeepVisible();
        }

        void Highlight()
        {
            for (int i = 0; i < items.Count; i++)
                ((Button)rows.Children[i]).Background = i == selected ? Ink("#335EEBD8") : Brushes.Transparent;
        }

        string Query { get { return input.Text.Trim().Normalize(System.Text.NormalizationForm.FormKC); } }
        static bool IsName(string term)
        {
            return Regex.IsMatch(term, @"^[a-zA-Z\u3400-\u9fff][a-zA-Z\u3400-\u9fff0-9]{0,17}$") && !Regex.IsMatch(term, @"^(sh|sz|bj)[0-9]*$", RegexOptions.IgnoreCase);
        }

        async void Changed()
        {
            int ticket = ++version;
            ShowPlaceholder();
            SetItems(null);
            Tell(instructions);
            string term = Query;
            if (!IsName(term)) return;
            await Task.Delay(320);
            if (version == ticket) await Lookup(term, false);
        }

        async Task Lookup(string term, bool commit)
        {
            int ticket = ++version;
            Tell("正在搜索…");
            try
            {
                var matches = await Market.Search(term);
                if (ticket != version) return;
                if (matches.Count == 0) { Tell("没有匹配的个股，请输入六位代码", true); return; }
                SetItems(matches);
                if (commit && matches.Count == 1) SelectStock(matches[0].Symbol);
                else Tell("↑ ↓ 选择  ·  回车确认");
            }
            catch (Exception) { if (ticket == version) Tell("搜索暂不可用，可直接输入代码", true); }
        }

        async void Confirm()
        {
            if (busy) return;
            if (items.Count > 0) { SelectStock(items[selected].Symbol); return; }
            string term = Query;
            string symbol = Market.Normalize(term);
            if (symbol != null) SelectStock(symbol);
            else if (IsName(term)) await Lookup(term, true);
            else { Tell("请输入有效的沪深北 A 股六位代码", true); input.Focus(); input.SelectAll(); }
        }

        async void SelectStock(string symbol)
        {
            if (busy) return;
            busy = true;
            int ticket = ++version;
            input.IsReadOnly = true;
            go.IsEnabled = false;
            Tell("正在获取行情…");
            try
            {
                var data = await Market.Quotes(symbol);
                if (ticket != version) return;
                if (data.ContainsKey(symbol))
                {
                    Choice = symbol;
                    Initial = data;
                    DialogResult = true;
                    return;
                }
                Tell(data.ContainsKey(Market.Index) ? "未找到该股票，请核对代码" : "暂时没有行情，请稍后重试", true);
            }
            catch (Exception) { if (ticket == version) Tell("行情连接失败，请检查网络后重试", true); }
            if (ticket != version) return;
            busy = false;
            input.IsReadOnly = false;
            go.IsEnabled = true;
            input.Focus();
            input.SelectAll();
        }
    }
}

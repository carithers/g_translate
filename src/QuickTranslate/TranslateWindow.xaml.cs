using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Forms = System.Windows.Forms;

namespace QuickTranslate
{
    public partial class TranslateWindow : Window
    {
        private const int LoadTimeoutMs = 20000;
        private const int FillTimeoutMs = 5000;
        private const int LayoutTimeoutMs = 2000;
        private readonly DispatcherTimer _activationWatch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(32) };
        private IntPtr _previousForeground;
        private TranslationPage _page;
        private Task _loading;
        private int _version;
        private string _text = string.Empty;
        private bool _fromHotkey;
        private bool _dirty;
        private bool _closed;
        private bool _preferCompact = true;
        private bool? _compactShown;
        private string _inputWarning;

        public TranslateWindow()
        {
            InitializeComponent();
            _activationWatch.Tick += WatchOutsideClick;
            StateChanged += (_, __) =>
            {
                if (WindowState == WindowState.Minimized)
                    Dismiss();
            };
        }

        internal void WarmUp()
        {
            if (_page == null)
            {
                _page = new TranslationPage(WebHost);
                _page.Failed += OnPageFailed;
            }
            _loading = LoadPageAsync(_page);
        }

        private async Task LoadPageAsync(TranslationPage page)
        {
            try
            {
                Task load = page.LoadAsync();
                if (await Task.WhenAny(load, Task.Delay(LoadTimeoutMs)) != load)
                    throw new TimeoutException();
                await load;
            }
            catch (Exception ex)
            {
                if (page != _page || _closed)
                    return;
                DiscardPage();
                if (IsVisible)
                    ShowError(ex);
            }
        }

        internal void Present(string text, bool fromHotkey)
        {
            if (_closed)
                return;
            _text = text;
            _fromHotkey = fromHotkey;
            if (!IsVisible)
            {
                WindowState = WindowState.Normal;
                if (ShowActivated)
                    PlaceNearCursor();
                Show();
            }
            if (ShowActivated)
            {
                Activate();
                _previousForeground = GetForegroundWindow();
                if (_previousForeground != new WindowInteropHelper(this).Handle)
                    _activationWatch.Start();
            }
            DisplayTranslation();
        }

        // Windows 未允许后台应用取得前台时不会触发 Deactivated。
        // 仅在这种情况下临时检查外部点击，窗口激活或隐藏即停止。
        private void WatchOutsideClick(object sender, EventArgs args)
        {
            IntPtr active = GetForegroundWindow();
            if (!IsVisible || active == new WindowInteropHelper(this).Handle)
            {
                _activationWatch.Stop();
                return;
            }
            if (active != IntPtr.Zero && active != _previousForeground)
            {
                Dismiss();
                return;
            }

            const int left = 1, right = 2, middle = 4;
            if (GetAsyncKeyState(left) >= 0 && GetAsyncKeyState(right) >= 0 && GetAsyncKeyState(middle) >= 0)
                return;
            var cursor = Forms.Cursor.Position;
            var local = PointFromScreen(new Point(cursor.X, cursor.Y));
            if (local.X < 0 || local.Y < 0 || local.X >= ActualWidth || local.Y >= ActualHeight)
                Dismiss();
        }

        private async void DisplayTranslation()
        {
            int version = ++_version;
            _page?.Hide();
            Notice.Visibility = Visibility.Visible;
            NoticeTitle.Text = "正在打开 Google 翻译…";
            NoticeDetail.Text = "自动检测语言 → 简体中文";
            Retry.Visibility = Visibility.Collapsed;
            _inputWarning = null;
            StatusBar.Visibility = Visibility.Collapsed;
            LayoutButton.Visibility = Visibility.Hidden;
            try
            {
                if (_page == null || _dirty)
                {
                    _dirty = false;
                    WarmUp();
                }
                await _loading;
                if (version != _version || _page == null)
                    return;
                _dirty = true;
                Task<bool> fill = _page.FillAsync(_text);
                if (await Task.WhenAny(fill, Task.Delay(FillTimeoutMs)) != fill)
                    throw new TimeoutException();
                bool filled = await fill;
                if (version != _version || _page == null)
                    return;
                if (_fromHotkey && _text.Length == 0)
                    _inputWarning = "未获取到本次复制的文字或有效选区，可手动粘贴最多 5,000 个字符";
                else if (!filled && _text.Length > 0)
                    _inputWarning = $"已获取 {_text.Length} 个字符，网页未能自动填入，请手动粘贴";
                await ApplyLayoutAsync(version);
                if (version != _version || _page == null)
                    return;
                Notice.Visibility = Visibility.Collapsed;
                _page.Show();
            }
            catch (Exception ex)
            {
                if (version == _version)
                {
                    DiscardPage();
                    ShowError(ex);
                }
            }
        }

        private async Task ApplyLayoutAsync(int version)
        {
            LayoutButton.IsEnabled = false;
            var layout = _page.SetCompactAsync(_preferCompact);
            bool? compact = await Task.WhenAny(layout, Task.Delay(LayoutTimeoutMs)) == layout ? await layout : null;
            if (version != _version || _page == null)
                return;
            _compactShown = compact;
            LayoutButton.Content = compact switch { true => "原版", false => "精简", null => "重试" };
            LayoutButton.ToolTip = compact switch
            {
                true => "显示完整 Google 翻译网页",
                false => "切换到精简布局",
                null => "重新应用页面布局"
            };
            LayoutButton.Visibility = Visibility.Visible;
            LayoutButton.IsEnabled = true;
            string warning = _inputWarning;
            if (warning == null && compact == null)
                warning = "页面布局切换失败，可点击标题栏的“重试”";
            else if (warning == null && _preferCompact && compact == false)
                warning = "当前网页不支持精简布局，已显示原版网页";
            Status.Text = warning;
            StatusBar.Visibility = warning == null ? Visibility.Collapsed : Visibility.Visible;
        }

        private async void LayoutClick(object sender, RoutedEventArgs args)
        {
            if (_page == null || !LayoutButton.IsEnabled)
                return;
            if (_compactShown.HasValue)
                _preferCompact = !_compactShown.Value;
            await ApplyLayoutAsync(_version);
        }

        private void OnPageFailed()
        {
            var failed = _page;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_closed || _page != failed)
                    return;
                _version++;
                DiscardPage();
                if (IsVisible)
                    ShowError(new InvalidOperationException());
            }));
        }

        private void ShowError(Exception error)
        {
            LayoutButton.Visibility = Visibility.Hidden;
            NoticeTitle.Text = "无法打开 Google 翻译";
            NoticeDetail.Text = error is WebView2RuntimeNotFoundException
                ? "请安装 Microsoft Edge WebView2 运行时后重试。"
                : $"请检查网络能否访问 translate.google.com，以及 WebView2 运行时是否正常。\n{error.GetType().Name} · 0x{error.HResult:X8}";
            StatusBar.Visibility = Visibility.Collapsed;
            Notice.Visibility = Retry.Visibility = Visibility.Visible;
        }

        private void DiscardPage()
        {
            var page = _page;
            _page = null;
            _dirty = false;
            if (page != null)
            {
                page.Failed -= OnPageFailed;
                page.Dispose();
            }
        }

        internal void Dismiss()
        {
            if (!IsVisible || _closed)
                return;
            _activationWatch.Stop();
            _version++;
            _text = string.Empty;
            _page?.Hide();
            Hide();
            // 复用浏览器，预加载空白翻译页，下一次打开时不展示旧选区。
            if (_dirty)
            {
                _dirty = false;
                WarmUp();
            }
        }

        private void OnDeactivated(object sender, EventArgs args) => Dismiss();
        private void HideClick(object sender, RoutedEventArgs args) => Dismiss();
        private void ClearClick(object sender, RoutedEventArgs args) => Present(string.Empty, false);
        private void RetryClick(object sender, RoutedEventArgs args) => DisplayTranslation();

        private void OnPreviewKeyDown(object sender, KeyEventArgs args)
        {
            if (args.Key == Key.Escape)
            {
                args.Handled = true;
                Dismiss();
            }
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            e.Cancel = true;
            Dismiss();
            base.OnClosing(e);
        }

        protected override void OnClosed(EventArgs e)
        {
            _activationWatch.Stop();
            _closed = true;
            _version++;
            DiscardPage();
            base.OnClosed(e);
        }

        private void PlaceNearCursor()
        {
            var cursor = Forms.Cursor.Position;
            var work = Forms.Screen.FromPoint(cursor).WorkingArea;
            var hwnd = new WindowInteropHelper(this).Handle;
            // 先移到目标屏幕，让 WPF 更新 DPI，再以物理像素将窗口限制在工作区内。
            const uint noResize = 0x0001, noZOrder = 0x0004, noActivate = 0x0010;
            const uint flags = noZOrder | noActivate;
            if (!SetWindowPos(hwnd, IntPtr.Zero, work.Left, work.Top, 0, 0, flags | noResize))
                return;
            double scale = System.Windows.Media.VisualTreeHelper.GetDpi(this).DpiScaleX;
            int width = Math.Min(work.Width, (int)Math.Round(Width * scale));
            int height = Math.Min(work.Height, (int)Math.Round(Height * scale));
            int gap = (int)Math.Round(16 * scale);
            int x = Math.Max(work.Left, Math.Min(cursor.X - width / 3, work.Right - width));
            int y = cursor.Y + gap + height <= work.Bottom ? cursor.Y + gap : Math.Max(work.Top, cursor.Y - gap - height);
            if (!SetWindowPos(hwnd, IntPtr.Zero, x, y, width, height, flags))
                WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int key);
    }
}

using System;
using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;
using QuickTranslate.Input;
using QuickTranslate.Selection;
using Forms = System.Windows.Forms;

namespace QuickTranslate
{
    public partial class App : Application
    {
        internal const string OpenEventName = @"Local\QuickTranslate.Open.2D3DF703";
        internal bool TrayReady => _tray?.Visible == true && _keyboard != null;
        private readonly SelectionReader _selection = new SelectionReader();
        private EventWaitHandle _openSignal;
        private RegisteredWaitHandle _signalListener;
        private RawKeyboard _keyboard;
        private TranslateWindow _popup;
        private Forms.NotifyIcon _tray;
        private Forms.ContextMenuStrip _menu;
        private Icon _icon;
        private int _request;
        private uint _beforeCopy;
        private bool _enabled = true;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            _openSignal = new EventWaitHandle(false, EventResetMode.AutoReset, OpenEventName, out bool first);
            if (!first)
            {
                _openSignal.Set();
                Shutdown();
                return;
            }

            _popup = new TranslateWindow();
            MainWindow = _popup;
            var handle = new WindowInteropHelper(_popup).EnsureHandle();
            _signalListener = ThreadPool.RegisterWaitForSingleObject(_openSignal,
                (_, __) => Dispatcher.BeginInvoke(new Action(OpenManual)), null, Timeout.Infinite, false);
            CreateTray();
            try
            {
                _keyboard = new RawKeyboard(handle);
                _keyboard.CopyKey += OnCopyKey;
                _keyboard.EscapePressed += () =>
                {
                    if (_popup.IsVisible)
                        Dispatcher.BeginInvoke(new Action(_popup.Dismiss));
                    _request++;
                };
                SystemEvents.SessionSwitch += OnSessionSwitch;
                if (Array.IndexOf(e.Args, "--tray") >= 0)
                    _tray.ShowBalloonTip(3000, "轻译已就绪", "选中文字，连按两次 Ctrl+C 发送到 Google 翻译。点击托盘图标可手动输入。",
                        Forms.ToolTipIcon.Info);
            }
            catch (Win32Exception ex)
            {
                _menu.Items[1].Enabled = false;
                _tray.Text = "轻译 · 快捷键不可用";
                MessageBox.Show($"无法注册全局键盘输入（{ex.NativeErrorCode}）。仍可点击托盘图标打开翻译。",
                    "轻译", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            _popup.WarmUp();
            if (Array.IndexOf(e.Args, "--tray") == -1)
                OpenManual();
        }

        private void CreateTray()
        {
            _icon = Icon.ExtractAssociatedIcon(Forms.Application.ExecutablePath);
            _menu = new Forms.ContextMenuStrip();
            _menu.Items.Add("打开翻译窗口", null, (_, __) => OpenManual());
            const string tooltip = "轻译 · 连按两次 Ctrl+C 翻译选中文字";
            var toggle = new Forms.ToolStripMenuItem("连按两次 Ctrl+C 翻译选中文字")
                { Checked = true, CheckOnClick = true };
            toggle.CheckedChanged += (_, __) =>
            {
                _request++;
                _keyboard?.Reset();
                _enabled = toggle.Checked;
                _tray.Text = _enabled ? tooltip : "轻译 · 快捷键已暂停";
            };
            _menu.Items.Add(toggle);
            _menu.Items.Add(new Forms.ToolStripSeparator());
            _menu.Items.Add("退出轻译", null, (_, __) => Shutdown());
            _tray = new Forms.NotifyIcon
            {
                Text = tooltip, Icon = _icon, ContextMenuStrip = _menu, Visible = true
            };
            _tray.MouseClick += (_, e) =>
            {
                if (e.Button == Forms.MouseButtons.Left)
                    OpenManual();
            };
        }

        private void OnCopyKey(CopyGesture gesture, IntPtr source)
        {
            if (!_enabled || source == IntPtr.Zero || source == new WindowInteropHelper(_popup).Handle)
                return;

            // 第一次只记录剪贴板版本号。正常单次复制不读取内容、不弹窗。
            if (gesture == CopyGesture.FirstCopy)
            {
                _request++;
                _beforeCopy = CopiedText.GetClipboardSequenceNumber();
                return;
            }
            uint beforeCopy = _beforeCopy;
            _beforeCopy = 0;
            int request = ++_request;
            Dispatcher.BeginInvoke(new Action(async () =>
            {
                if (request != _request)
                    return;
                string text;
                try
                {
                    text = await _selection.ReadAsync(source, beforeCopy);
                }
                catch (Exception ex)
                {
                    // 取词失败时只允许手动输入，不记录原文或异常详情。
                    System.Diagnostics.Trace.TraceWarning("Selection: {0}", ex.GetType().Name);
                    text = string.Empty;
                }
                if (request == _request && GetForegroundWindow() == source)
                    _popup.Present(text, fromHotkey: true);
            }));
        }

        private void OpenManual()
        {
            _request++;
            _popup.Present(string.Empty, fromHotkey: false);
        }

        private void OnSessionSwitch(object sender, SessionSwitchEventArgs args)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                _request++;
                _keyboard.Reset();
                _popup.Dismiss();
            }));
        }

        protected override void OnExit(ExitEventArgs e)
        {
            _request++;
            if (_keyboard != null)
                SystemEvents.SessionSwitch -= OnSessionSwitch;
            _keyboard?.Dispose();
            _signalListener?.Unregister(null);
            _openSignal?.Dispose();
            _tray?.Dispose();
            _menu?.Dispose();
            _icon?.Dispose();
            base.OnExit(e);
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();
    }
}

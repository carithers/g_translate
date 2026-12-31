using System;
using System.IO;
using System.Threading.Tasks;
using System.Web;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace QuickTranslate
{
    internal sealed class TranslationPage : IDisposable
    {
        private const string Home = "https://translate.google.com/?hl=zh-CN&sl=auto&tl=zh-CN&op=translate";
        private static readonly Lazy<string> LayoutScript = new Lazy<string>(() =>
        {
            using var stream = typeof(TranslationPage).Assembly.GetManifestResourceStream("QuickTranslate.CompactLayout.js");
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        });
        private readonly Panel _host;
        private readonly WebView2 _view;
        private TaskCompletionSource<bool> _navigation;
        private int _document;
        private bool _disposed;
        internal event Action Failed;

        internal TranslationPage(Panel host)
        {
            _host = host;
            _view = new WebView2
            {
                CreationProperties = new CoreWebView2CreationProperties
                {
                    UserDataFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        "QuickTranslate", "WebView2"),
                    Language = "zh-CN",
                    IsInPrivateModeEnabled = true
                },
                Visibility = Visibility.Hidden,
                AllowExternalDrop = false
            };
            host.Children.Add(_view);
        }

        internal async Task LoadAsync()
        {
            _document++;
            if (_view.CoreWebView2 == null)
            {
                await _view.EnsureCoreWebView2Async();
                if (_disposed)
                    return;
                var core = _view.CoreWebView2;
                core.Settings.AreHostObjectsAllowed = false;
                core.Settings.IsWebMessageEnabled = false;
                core.Settings.IsGeneralAutofillEnabled = false;
                core.Settings.IsPasswordAutosaveEnabled = false;
                core.Settings.IsStatusBarEnabled = false;
                core.Settings.AreBrowserAcceleratorKeysEnabled = false;
                core.Settings.IsSwipeNavigationEnabled = false;
                core.Settings.AreDevToolsEnabled = false;
                core.Settings.AreDefaultContextMenusEnabled = false;
                core.NewWindowRequested += (_, e) => e.Handled = true;
                core.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
                core.DownloadStarting += (_, e) => e.Cancel = true;
                core.NavigationStarting += (_, e) => e.Cancel = !IsTranslationSite(e.Uri);
                core.ProcessFailed += (_, e) =>
                {
                    if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited ||
                        e.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited)
                        Failed?.Invoke();
                };
                _view.ZoomFactor = 0.90;
            }

            var loaded = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            _navigation = loaded;
            ulong? requestedId = null;
            void Starting(object sender, CoreWebView2NavigationStartingEventArgs e)
            {
                if (e.Uri == Home)
                    requestedId = e.NavigationId;
            }
            void Completed(object sender, CoreWebView2NavigationCompletedEventArgs e)
            {
                if (e.NavigationId != requestedId)
                    return;
                if (e.IsSuccess && e.HttpStatusCode >= 200 && e.HttpStatusCode < 400)
                    loaded.TrySetResult(true);
                else
                    loaded.TrySetException(new InvalidOperationException("Google Translate navigation failed."));
            }

            _view.NavigationStarting += Starting;
            _view.NavigationCompleted += Completed;
            try
            {
                _view.CoreWebView2.Navigate(Home);
                await loaded.Task;
            }
            finally
            {
                _navigation = null;
                if (!_disposed)
                {
                    _view.NavigationStarting -= Starting;
                    _view.NavigationCompleted -= Completed;
                }
            }
        }

        internal static bool IsTranslationSite(string value) =>
            Uri.TryCreate(value, UriKind.Absolute, out Uri url) && url.Scheme == Uri.UriSchemeHttps &&
            url.IsDefaultPort && url.UserInfo.Length == 0 &&
            string.Equals(url.IdnHost, "translate.google.com", StringComparison.OrdinalIgnoreCase);

        internal async Task<bool> FillAsync(string text)
        {
            int document = _document;
            var core = _view.CoreWebView2;
            if (!IsTranslationSite(core.Source))
                throw new InvalidOperationException("Unexpected page.");

            // 仅把原文作为字符串数据交给当前翻译页，避免直接拼接代码或构造带原文的请求 URL。
            string value = HttpUtility.JavaScriptStringEncode(text, addDoubleQuotes: true);
            string script = @"(() => {
                if (location.origin !== 'https://translate.google.com' || location.pathname !== '/') return false;
                const fields = document.querySelectorAll('textarea:not(:disabled):not([readonly])');
                const box = document.querySelector('textarea[role=combobox]:not(:disabled):not([readonly])')
                         || (fields.length === 1 ? fields[0] : null);
                if (!box) return null;
                const text = " + value + @";
                box.focus();
                if (text) {
                    box.value = text;
                    box.dispatchEvent(new Event('input', { bubbles: true }));
                }
                return box.value === text.replace(/\r\n?/g, '\n');
            })()";
            // 网页脚本可能在导航完成后才创建输入框。
            for (int attempt = 0; attempt < 15 && !_disposed && document == _document; attempt++)
            {
                string result = await core.ExecuteScriptAsync(script);
                if (result != "null")
                    return result == "true";
                await Task.Delay(100);
            }
            return false;
        }

        // 样式是可选增强。切换只增删本应用的样式表，保留当前输入、译文及语言。
        // true 和 false 分别表示已确认的精简与原版布局，null 表示执行失败。
        internal async Task<bool?> SetCompactAsync(bool enabled)
        {
            try
            {
                var core = _view.CoreWebView2;
                if (_disposed || core == null || !IsTranslationSite(core.Source))
                    return null;
                string script = LayoutScript.Value + (enabled ? "(true)" : "(false)");
                string result = await core.ExecuteScriptAsync(script);
                return result switch { "true" => true, "false" => false, _ => null };
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceWarning("Layout: {0}", ex.GetType().Name);
                return null;
            }
        }

        internal void Show()
        {
            _view.Visibility = Visibility.Visible;
            if (Window.GetWindow(_view)?.IsActive == true)
                _view.Focus();
        }

        internal void Hide() => _view.Visibility = Visibility.Hidden;

        public void Dispose()
        {
            _disposed = true;
            _navigation?.TrySetCanceled();
            _host.Children.Remove(_view);
            _view.Dispose();
        }
    }
}

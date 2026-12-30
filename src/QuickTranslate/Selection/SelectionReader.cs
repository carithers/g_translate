using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Automation;

namespace QuickTranslate.Selection
{
    internal sealed class SelectionReader
    {
        internal const int MaxTextLength = 5000;
        private const int TimeoutMs = 600;
        private const int MaxTextParents = 3;
        private const int MaxWindowParents = 32;
        private const uint GaRoot = 2;
        private int _reading;

        internal async Task<string> ReadAsync(IntPtr foregroundWindow, uint beforeCopy = 0)
        {
            if (foregroundWindow == IntPtr.Zero || GetForegroundWindow() != foregroundWindow ||
                Interlocked.CompareExchange(ref _reading, 1, 0) != 0)
                return string.Empty;

            // UIA 跨进程调用可能阻塞。仅在 MTA 线程池读取，超时后不再排队追加读取。
            Task timeout = Task.Delay(TimeoutMs);
            Task<string> read = Task.Run(() =>
            {
                try
                {
                    return ReadSelection(foregroundWindow, beforeCopy, timeout);
                }
                catch (Exception ex) when (ex is ElementNotAvailableException ||
                                           ex is ElementNotEnabledException ||
                                           ex is COMException ||
                                           ex is Win32Exception ||
                                           ex is InvalidOperationException ||
                                           ex is ArgumentException ||
                                           ex is SecurityException ||
                                           ex is UnauthorizedAccessException ||
                                           ex is NotSupportedException ||
                                           ex is TimeoutException)
                {
                    // 焦点控件可能已销毁、拒绝访问或不支持读取选区。
                    return string.Empty;
                }
                finally
                {
                    Interlocked.Exchange(ref _reading, 0);
                }
            });

            if (await Task.WhenAny(read, timeout) != read || GetForegroundWindow() != foregroundWindow)
                return string.Empty;

            return await read;
        }

        private static string ReadSelection(IntPtr window, uint beforeCopy, Task timeout)
        {
            if (timeout.IsCompleted || GetForegroundWindow() != window)
                return string.Empty;

            AutomationElement focus = AutomationElement.FocusedElement;
            if (focus == null || focus.Current.IsPassword)
                return string.Empty;

            // Keil 等自绘编辑器可能没有 TextPattern，优先使用本次复制的文本。
            string text = CopiedText.Read(window, beforeCopy, timeout);
            if (text.Length == 0)
                text = ExtractText(focus, window, timeout);
            if (text.Length == 0 || timeout.IsCompleted || GetForegroundWindow() != window)
                return string.Empty;
            AutomationElement current = AutomationElement.FocusedElement;
            return current != null && Automation.Compare(focus, current) &&
                   !current.Current.IsPassword && GetForegroundWindow() == window && !timeout.IsCompleted
                ? text
                : string.Empty;
        }

        internal static string ExtractText(AutomationElement focus, IntPtr window, Task timeout)
        {
            AutomationElement element = focus;
            TextPattern provider = null;
            bool verifiedWindow = false;

            // 部分浏览器由上级 Document 提供选区。只查最近的文本提供者，
            // 不回退到其他编辑框、兄弟控件或整篇文档的内容。
            for (int depth = 0; element != null && depth <= MaxWindowParents; depth++)
            {
                if (timeout.IsCompleted || element.Current.IsPassword)
                    return string.Empty;

                int handle = element.Current.NativeWindowHandle;
                if (handle != 0)
                {
                    if (GetAncestor(new IntPtr(handle), GaRoot) != window)
                        return string.Empty;
                    verifiedWindow = true;
                }

                if (provider == null)
                {
                    if (element.TryGetCurrentPattern(TextPattern.Pattern, out object pattern))
                        provider = (TextPattern)pattern;
                    else if (depth >= MaxTextParents || element.Current.ControlType == ControlType.Edit)
                        return string.Empty;
                }

                if (provider != null && verifiedWindow)
                    break;

                element = TreeWalker.RawViewWalker.GetParent(element);
            }

            if (!verifiedWindow || provider == null || timeout.IsCompleted)
                return string.Empty;

            var ranges = provider.GetSelection();
            if (ranges == null || ranges.Length != 1 || ranges[0] == null ||
                ranges[0].GetEnclosingElement()?.Current.IsPassword != false || timeout.IsCompleted)
                return string.Empty;

            // 多读一个 UTF-16 代码单元以识别超长选区，避免静默发送截断的原文。
            string text = ranges[0].GetText(MaxTextLength + 1);
            if (string.IsNullOrWhiteSpace(text) || text.Length > MaxTextLength ||
                text.IndexOf('\0') >= 0 || timeout.IsCompleted)
                return string.Empty;

            return text;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
    }
}

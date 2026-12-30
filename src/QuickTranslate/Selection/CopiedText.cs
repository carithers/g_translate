using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace QuickTranslate.Selection
{
    internal static class CopiedText
    {
        private const uint UnicodeText = 13; // CF_UNICODETEXT
        private const int RetryMs = 20;
        private const int Attempts = 6;

        // 只在第二次 C 松开后调用。原应用可能还没处理完复制，短暂等待，不阻塞 UI。
        internal static string Read(IntPtr source, uint beforeCopy, Task timeout)
        {
            if (beforeCopy == 0 || GetWindowThreadProcessId(source, out uint sourcePid) == 0)
                return string.Empty;

            for (int attempt = 0; attempt < Attempts; attempt++)
            {
                if (attempt != 0)
                    Thread.Sleep(RetryMs);
                if (timeout.IsCompleted || GetForegroundWindow() != source)
                    break;
                uint sequence = GetClipboardSequenceNumber();
                if (sequence == 0 || sequence == beforeCopy || !OpenClipboard(IntPtr.Zero))
                    continue;

                try
                {
                    // MFC / OLE 可能用同一进程的辅助窗口拥有剪贴板。
                    IntPtr owner = GetClipboardOwner();
                    if (owner == IntPtr.Zero || GetWindowThreadProcessId(owner, out uint ownerPid) == 0 ||
                        !MatchesCopy(beforeCopy, sequence, GetClipboardSequenceNumber(), sourcePid, ownerPid))
                        continue;

                    IntPtr data = GetClipboardData(UnicodeText);
                    if (data == IntPtr.Zero)
                        continue;
                    ulong size = GlobalSize(data).ToUInt64();
                    IntPtr address = GlobalLock(data);
                    if (address == IntPtr.Zero)
                        continue;
                    try
                    {
                        return ReadUnicode(address, size);
                    }
                    finally
                    {
                        GlobalUnlock(data);
                    }
                }
                finally
                {
                    if (!CloseClipboard())
                        throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
                }
            }
            return string.Empty;
        }

        internal static bool MatchesCopy(uint beforeCopy, uint sequence, uint lockedSequence, uint sourcePid, uint ownerPid)
            => beforeCopy != 0 && sequence != 0 && sequence != beforeCopy && sequence == lockedSequence &&
               sourcePid != 0 && ownerPid == sourcePid;

        internal static string ReadUnicode(IntPtr address, ulong bytes)
        {
            // 剪贴板由其他进程提供。仅在实际分配范围内寻找结束符，不截断超限文字。
            if (address == IntPtr.Zero)
                return string.Empty;
            int limit = (int)Math.Min(bytes / sizeof(char), (ulong)SelectionReader.MaxTextLength + 1);
            for (int i = 0; i < limit; i++)
            {
                if (Marshal.ReadInt16(address, i * sizeof(char)) != 0)
                    continue;
                string text = Marshal.PtrToStringUni(address, i);
                return string.IsNullOrWhiteSpace(text) ? string.Empty : text;
            }
            return string.Empty;
        }

        [DllImport("user32.dll")]
        internal static extern uint GetClipboardSequenceNumber();
        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
        [DllImport("user32.dll")]
        private static extern IntPtr GetClipboardOwner();
        [DllImport("user32.dll")]
        private static extern bool OpenClipboard(IntPtr window);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool CloseClipboard();
        [DllImport("user32.dll")]
        private static extern IntPtr GetClipboardData(uint format);
        [DllImport("kernel32.dll")]
        private static extern UIntPtr GlobalSize(IntPtr handle);
        [DllImport("kernel32.dll")]
        private static extern IntPtr GlobalLock(IntPtr handle);
        [DllImport("kernel32.dll")]
        private static extern bool GlobalUnlock(IntPtr handle);
    }
}

using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace QuickTranslate.Input
{
    internal sealed class RawKeyboard : IDisposable
    {
        private const int WmInput = 0x00FF, WmInputDeviceChange = 0x00FE;
        private const uint InputSink = 0x100, DeviceNotify = 0x2000, Remove = 1;
        private const uint RidInput = 0x10000003, KeyboardType = 1;
        private const int Ctrl = 0x11, LeftCtrl = 0xA2, RightCtrl = 0xA3, Escape = 0x1B;
        private const ushort Break = 1, Extended = 2;
        private const uint TapIntervalMs = 350;
        private static readonly uint HeaderSize = (uint)Marshal.SizeOf<Header>();
        private static readonly uint PacketSize = (uint)Marshal.SizeOf<KeyboardPacket>();
        private readonly CopyGestureDetector _detector = new CopyGestureDetector(TapIntervalMs);
        private readonly HwndSource _source;
        internal event Action<CopyGesture, IntPtr> CopyKey;
        internal event Action EscapePressed;

        internal RawKeyboard(IntPtr handle)
        {
            _source = HwndSource.FromHwnd(handle);
            Register(InputSink | DeviceNotify, handle);
            _source.AddHook(WindowProc);
        }

        private static void Register(uint flags, IntPtr target)
        {
            var device = new Device { UsagePage = 1, Usage = 6, Flags = flags, Target = target };
            if (!RegisterRawInputDevices(ref device, 1, (uint)Marshal.SizeOf<Device>()))
                throw new Win32Exception(Marshal.GetLastWin32Error());
        }

        internal void Reset() => _detector.Reset();

        private IntPtr WindowProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            // 不拦截原始按键，交给系统继续分发。
            if (msg == WmInputDeviceChange)
                Reset();
            if (msg != WmInput)
                return IntPtr.Zero;

            uint size = PacketSize;
            if (GetRawInputData(lParam, RidInput, out KeyboardPacket packet, ref size, HeaderSize) != PacketSize ||
                packet.Header.Type != KeyboardType || packet.MakeCode == 0xFF)
            {
                Reset();
                return IntPtr.Zero;
            }

            int key = packet.VirtualKey;
            if (key == Ctrl)
                key = (packet.Flags & Extended) == 0 ? LeftCtrl : RightCtrl;
            bool down = (packet.Flags & Break) == 0;
            IntPtr source = GetForegroundWindow();
            CopyGesture gesture = _detector.Process(key, down, unchecked((uint)GetMessageTime()), source);
            if (gesture != CopyGesture.None)
                CopyKey?.Invoke(gesture, source);
            else if (key == Escape && down)
                EscapePressed?.Invoke();
            return IntPtr.Zero;
        }

        public void Dispose()
        {
            if (!_source.IsDisposed)
                _source.RemoveHook(WindowProc);
            try { Register(Remove, IntPtr.Zero); }
            catch (Win32Exception ex)
            {
                // 退出时窗口销毁也会终止注册。
                System.Diagnostics.Trace.TraceWarning("Raw Input unregister: {0}", ex.NativeErrorCode);
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Device
        {
            internal ushort UsagePage, Usage;
            internal uint Flags;
            internal IntPtr Target;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Header
        {
            internal uint Type, Size;
            internal IntPtr Device, WParam;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct KeyboardPacket
        {
            internal Header Header;
            internal ushort MakeCode, Flags, Reserved, VirtualKey;
            internal uint Message, ExtraInformation;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterRawInputDevices(ref Device device, uint count, uint size);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint GetRawInputData(IntPtr input, uint command, out KeyboardPacket data,
            ref uint size, uint headerSize);

        [DllImport("user32.dll")]
        private static extern int GetMessageTime();

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();
    }
}

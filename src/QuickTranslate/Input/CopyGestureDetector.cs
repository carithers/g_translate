using System;

namespace QuickTranslate.Input
{
    internal enum CopyGesture { None, FirstCopy, DoubleCopy }

    internal sealed class CopyGestureDetector
    {
        private const int Control = 0x11;
        private const int LeftControl = 0xA2;
        private const int RightControl = 0xA3;
        private const int C = 0x43;
        private readonly uint _intervalMs;
        private readonly bool[] _held = new bool[256];
        private int _heldCount;
        private bool _ctrlUsed;
        private IntPtr _firstWindow;
        private uint _pressedAt;
        private bool _secondPress;

        internal CopyGestureDetector(uint intervalMs)
        {
            if (intervalMs == 0)
                throw new ArgumentOutOfRangeException(nameof(intervalMs));

            _intervalMs = intervalMs;
        }

        internal void Reset()
        {
            Array.Clear(_held, 0, _held.Length);
            _heldCount = 0;
            _ctrlUsed = false;
            CancelGesture();
        }

        internal CopyGesture Process(int virtualKey, bool isDown, uint timestampMs, IntPtr foregroundWindow)
        {
            // 无效键、重复按下及缺失按下事件均取消本次手势。
            if (virtualKey <= 0 || virtualKey >= 0xFF || _held[virtualKey] == isDown)
                return CancelGesture();

            _held[virtualKey] = isDown;
            _heldCount += isDown ? 1 : -1;
            if (_firstWindow != foregroundWindow)
                CancelGesture();

            if (virtualKey is Control or LeftControl or RightControl)
            {
                // 允许按住 Ctrl 连按 C，也允许每次复制都先后松开 Ctrl 和 C。
                if (isDown)
                {
                    _ctrlUsed = false;
                    return _heldCount == 1 ? CopyGesture.None : CancelGesture();
                }
                return _ctrlUsed ? CopyGesture.None : CancelGesture();
            }

            if (virtualKey != C || foregroundWindow == IntPtr.Zero)
                return CancelGesture();

            // 以两次 C 按下的时间差计算间隔，允许毫秒时间戳跨越 32 位回绕点。
            uint elapsed = unchecked(timestampMs - _pressedAt);
            if (isDown)
            {
                if (_heldCount != 2 || !(_held[Control] || _held[LeftControl] || _held[RightControl]))
                    return CancelGesture();

                _ctrlUsed = true;
                _secondPress = _firstWindow != IntPtr.Zero && elapsed < _intervalMs;
                _firstWindow = foregroundWindow;
                _pressedAt = timestampMs;
                return _secondPress ? CopyGesture.None : CopyGesture.FirstCopy;
            }

            // 第二次 C 松开后才触发，排除长按和键盘自动重复。
            if (elapsed >= _intervalMs)
                return CancelGesture();
            if (!_secondPress)
                return CopyGesture.None;

            CancelGesture();
            return CopyGesture.DoubleCopy;
        }

        private CopyGesture CancelGesture()
        {
            _firstWindow = IntPtr.Zero;
            _secondPress = false;
            return CopyGesture.None;
        }
    }
}

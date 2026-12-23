using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DS2LootOverlay
{
    public sealed class GamepadWatcher : IDisposable
    {
        private const ushort BTN_BACK = 0x0020;
        private const ushort BTN_LEFT_THUMB = 0x0040;  // L3
        private const ushort BTN_RIGHT_THUMB = 0x0080; // R3

        [StructLayout(LayoutKind.Sequential)]
        private struct XInputGamepad
        {
            public ushort wButtons;
            public byte bLeftTrigger;
            public byte bRightTrigger;
            public short sThumbLX;
            public short sThumbLY;
            public short sThumbRX;
            public short sThumbRY;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct XInputState
        {
            public uint dwPacketNumber;
            public XInputGamepad Gamepad;
        }

        [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")]
        private static extern uint XInputGetState14(uint dwUserIndex, out XInputState pState);

        [DllImport("xinput9_1_0.dll", EntryPoint = "XInputGetState")]
        private static extern uint XInputGetState910(uint dwUserIndex, out XInputState pState);

        private readonly System.Windows.Forms.Timer _timer;
        private bool _useFallbackDll = false;
        private bool _dllUnavailable = false;
        private bool _comboFired = false;

        public GamepadToggleMode Mode { get; set; } = GamepadToggleMode.Off;

        public event Action? ToggleRequested;

        public GamepadWatcher()
        {
            _timer = new System.Windows.Forms.Timer { Interval = 45 };
            _timer.Tick += (_, _) => Poll();
        }

        public void Start() => _timer.Start();

        private void Poll()
        {
            if (Mode == GamepadToggleMode.Off || _dllUnavailable)
            {
                _comboFired = false;
                return;
            }

            ushort requiredMask = Mode == GamepadToggleMode.L3R3
                ? (ushort)(BTN_LEFT_THUMB | BTN_RIGHT_THUMB)
                : (ushort)(BTN_BACK | BTN_RIGHT_THUMB);

            bool comboPressed = false;
            for (uint i = 0; i < 4; i++)
            {
                if (TryGetButtons(i, out ushort buttons) && (buttons & requiredMask) == requiredMask)
                {
                    comboPressed = true;
                    break;
                }
            }

            if (!comboPressed)
            {
                _comboFired = false;
                return;
            }

            if (_comboFired) return;

            _comboFired = true;
            ToggleRequested?.Invoke();
        }

        private bool TryGetButtons(uint index, out ushort buttons)
        {
            buttons = 0;
            try
            {
                uint res = _useFallbackDll
                    ? XInputGetState910(index, out var state)
                    : XInputGetState14(index, out state);

                if (res == 0)
                {
                    buttons = state.Gamepad.wButtons;
                    return true;
                }
                return false;
            }
            catch (DllNotFoundException)
            {
                if (!_useFallbackDll)
                {
                    _useFallbackDll = true;
                    return TryGetButtons(index, out buttons);
                }
                _dllUnavailable = true;
                return false;
            }
            catch
            {
                return false;
            }
        }

        public void Dispose()
        {
            _timer.Stop();
            _timer.Dispose();
        }
    }
}
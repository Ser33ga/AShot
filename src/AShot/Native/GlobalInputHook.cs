using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Input;

namespace AShot.Native;

public sealed class GlobalInputHook : IDisposable
{
    private const int WH_KEYBOARD_LL = 13;
    private const int WH_MOUSE_LL = 14;

    private const int WM_KEYDOWN = 0x0100;
    private const int WM_KEYUP = 0x0101;
    private const int WM_SYSKEYDOWN = 0x0104;
    private const int WM_SYSKEYUP = 0x0105;

    private const int WM_LBUTTONDOWN = 0x0201;
    private const int WM_LBUTTONUP = 0x0202;
    private const int WM_RBUTTONDOWN = 0x0204;
    private const int WM_RBUTTONUP = 0x0205;
    private const int WM_MBUTTONDOWN = 0x0207;
    private const int WM_MBUTTONUP = 0x0208;

    private delegate IntPtr LowLevelProc(int nCode, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct KBDLLHOOKSTRUCT
    {
        public uint vkCode;
        public uint scanCode;
        public uint flags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MSLLHOOKSTRUCT
    {
        public Win32.POINT pt;
        public uint mouseData;
        public uint flags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr GetModuleHandle(string? lpModuleName);

    private IntPtr _kbHookId = IntPtr.Zero;
    private IntPtr _mouseHookId = IntPtr.Zero;
    private LowLevelProc? _kbProc;
    private LowLevelProc? _mouseProc;
    private readonly HashSet<uint> _pressedVks = new();

    public bool IsRunning => _kbHookId != IntPtr.Zero;

    public event Action<uint, string, bool, bool, bool, bool>? KeyChanged; // vk, label, isDown, ctrl, alt, shift
    public event Action<string, bool, int, int>? MouseButtonChanged;       // label (LMB/RMB/MMB), isDown, x, y
    public Func<uint, bool, bool, bool, bool, bool, bool>? KeyInterceptor; // (vk, isDown, isFirstPress, ctrl, alt, shift) => swallow

    public void Start()
    {
        if (IsRunning) return;
        _pressedVks.Clear();

        _kbProc = KeyboardHookCallback;
        _mouseProc = MouseHookCallback;

        using var curProc = Process.GetCurrentProcess();
        using var curMod = curProc.MainModule;
        IntPtr hMod = GetModuleHandle(curMod?.ModuleName);

        _kbHookId = SetWindowsHookEx(WH_KEYBOARD_LL, _kbProc, hMod, 0);
        _mouseHookId = SetWindowsHookEx(WH_MOUSE_LL, _mouseProc, hMod, 0);
    }

    public void Stop()
    {
        if (_kbHookId != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_kbHookId);
            _kbHookId = IntPtr.Zero;
        }
        if (_mouseHookId != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_mouseHookId);
            _mouseHookId = IntPtr.Zero;
        }
        _pressedVks.Clear();
    }

    private IntPtr KeyboardHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            int msg = wParam.ToInt32();
            bool isDown = msg is WM_KEYDOWN or WM_SYSKEYDOWN;
            bool isUp = msg is WM_KEYUP or WM_SYSKEYUP;

            if (isDown || isUp)
            {
                var kb = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);
                uint vk = kb.vkCode;

                bool ctrl = Win32.IsKeyDown(Win32.VK_CONTROL);
                bool alt = Win32.IsKeyDown(Win32.VK_MENU);
                bool shift = Win32.IsKeyDown(Win32.VK_SHIFT);

                bool emit = isDown ? _pressedVks.Add(vk) : _pressedVks.Remove(vk);
                if (emit)
                {
                    string label = FormatVkLabel(vk);
                    KeyChanged?.Invoke(vk, label, isDown, ctrl, alt, shift);
                }

                if (KeyInterceptor != null && KeyInterceptor(vk, isDown, emit, ctrl, alt, shift))
                {
                    return (IntPtr)1;
                }
            }
        }
        return CallNextHookEx(_kbHookId, nCode, wParam, lParam);
    }

    private IntPtr MouseHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            int msg = wParam.ToInt32();
            string? btn = msg switch
            {
                WM_LBUTTONDOWN or WM_LBUTTONUP => "LMB",
                WM_RBUTTONDOWN or WM_RBUTTONUP => "RMB",
                WM_MBUTTONDOWN or WM_MBUTTONUP => "MMB",
                _ => null
            };

            if (btn != null)
            {
                bool isDown = msg is WM_LBUTTONDOWN or WM_RBUTTONDOWN or WM_MBUTTONDOWN;
                var ms = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(lParam);
                MouseButtonChanged?.Invoke(btn, isDown, ms.pt.X, ms.pt.Y);
            }
        }
        return CallNextHookEx(_mouseHookId, nCode, wParam, lParam);
    }

    public static string FormatVkLabel(uint vk) => vk switch
    {
        0x08 => "Backspace",
        0x09 => "Tab",
        0x0D => "Enter",
        0x10 or 0xA0 or 0xA1 => "Shift",
        0x11 or 0xA2 or 0xA3 => "Ctrl",
        0x12 or 0xA4 or 0xA5 => "Alt",
        0x14 => "Caps",
        0x1B => "Esc",
        0x20 => "Space",
        0x21 => "PgUp",
        0x22 => "PgDn",
        0x23 => "End",
        0x24 => "Home",
        0x25 => "←",
        0x26 => "↑",
        0x27 => "→",
        0x28 => "↓",
        0x2C => "PrtSc",
        0x2D => "Ins",
        0x2E => "Del",
        0x5B or 0x5C => "Win",
        >= 0x30 and <= 0x39 => ((char)vk).ToString(),
        >= 0x41 and <= 0x5A => ((char)vk).ToString(),
        >= 0x70 and <= 0x7B => $"F{vk - 0x6F}",
        0xBA => ";",
        0xBB => "=",
        0xBC => ",",
        0xBD => "-",
        0xBE => ".",
        0xBF => "/",
        0xC0 => "~",
        0xDB => "[",
        0xDC => "\\",
        0xDD => "]",
        0xDE => "'",
        _ => KeyInterop.KeyFromVirtualKey((int)vk).ToString()
    };

    public void Dispose() => Stop();
}

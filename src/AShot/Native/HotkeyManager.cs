using System.Windows.Interop;
using AShot.Models;

namespace AShot.Native;

public sealed class HotkeyManager : IDisposable
{
    private HwndSource? _source;
    private readonly Dictionary<int, HotkeyAction> _idToAction = new();
    private readonly Dictionary<HotkeyAction, int> _actionToId = new();
    private int _nextId = 1000;

    public event Action<HotkeyAction>? HotkeyPressed;
    public Dictionary<HotkeyAction, bool> RegistrationStatus { get; } = new();

    public void Initialize()
    {
        var parameters = new HwndSourceParameters("AShot_HotkeySink")
        {
            Width = 0,
            Height = 0,
            PositionX = 0,
            PositionY = 0,
            WindowStyle = 0,
            ParentWindow = new IntPtr(-3) // HWND_MESSAGE: message-only window
        };
        _source = new HwndSource(parameters);
        _source.AddHook(WndProc);
    }

    public List<HotkeyAction> ApplyBindings(Dictionary<HotkeyAction, HotkeyBinding> bindings)
    {
        UnregisterAll();
        RegistrationStatus.Clear();
        var failed = new List<HotkeyAction>();

        if (_source == null) return failed;

        foreach (var (action, binding) in bindings)
        {
            if (!binding.Enabled || binding.VirtualKey == 0)
            {
                RegistrationStatus[action] = true;
                continue;
            }

            int id = ++_nextId;
            uint mods = binding.Modifiers | HotkeyBinding.MOD_NOREPEAT;
            bool ok = Win32.RegisterHotKey(_source.Handle, id, mods, binding.VirtualKey);
            RegistrationStatus[action] = ok;
            if (ok)
            {
                _idToAction[id] = action;
                _actionToId[action] = id;
            }
            else
            {
                failed.Add(action);
            }
        }

        return failed;
    }

    public void UnregisterAll()
    {
        if (_source == null) return;
        foreach (int id in _idToAction.Keys)
        {
            Win32.UnregisterHotKey(_source.Handle, id);
        }
        _idToAction.Clear();
        _actionToId.Clear();
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Win32.WM_HOTKEY)
        {
            int id = wParam.ToInt32();
            if (_idToAction.TryGetValue(id, out var action))
            {
                handled = true;
                HotkeyPressed?.Invoke(action);
            }
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        UnregisterAll();
        if (_source != null)
        {
            _source.RemoveHook(WndProc);
            _source.Dispose();
            _source = null;
        }
    }
}

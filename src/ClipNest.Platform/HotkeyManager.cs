using ClipNest.Core;
using ClipNest.Platform.Native;

namespace ClipNest.Platform;

/// <summary>System-wide hotkeys via <c>RegisterHotKey</c>. <see cref="Pressed"/> fires on the UI thread.</summary>
public sealed class HotkeyManager : IDisposable
{
    private const uint MOD_ALT = 0x0001;
    private const uint MOD_WIN = 0x0008;
    private const ushort VK_NONE = 0xFF; // unassigned key

    private readonly MessageWindow _window;
    private readonly HashSet<int> _registered = [];

    public event Action<int>? Pressed;

    public HotkeyManager(MessageWindow window)
    {
        _window = window;
        _window.AddHandler(OnMessage);
    }

    /// <summary>Registers (or re-registers) <paramref name="id"/>. False when another app owns the combination.</summary>
    public bool Register(int id, HotkeyGesture gesture)
    {
        Unregister(id);
        if (!gesture.IsValid) return false;
        var ok = User32.RegisterHotKey(_window.Handle, id, (uint)gesture.Modifiers | User32.MOD_NOREPEAT, (uint)gesture.Key);
        if (ok) _registered.Add(id);
        else Log.Warn($"RegisterHotKey failed for {gesture}");
        return ok;
    }

    /// <summary>Registers a single key with no modifiers (Esc / Enter while a scrolling capture runs).</summary>
    public bool RegisterKey(int id, int vk)
    {
        Unregister(id);
        var ok = User32.RegisterHotKey(_window.Handle, id, User32.MOD_NOREPEAT, (uint)vk);
        if (ok) _registered.Add(id);
        return ok;
    }

    public void Unregister(int id)
    {
        if (_registered.Remove(id)) User32.UnregisterHotKey(_window.Handle, id);
    }

    private bool OnMessage(uint msg, nint wParam, nint lParam, out nint result)
    {
        result = 0;
        if (msg != User32.WM_HOTKEY) return false;
        // RegisterHotKey swallows the main key, so the foreground app sees Alt (or Win) pressed and released on its
        // own: Alt then opens its menu / key tips and Win opens Start. Tapping an unassigned key while the modifier
        // is still held cancels that, the same trick WinVHook uses for Win+V.
        if (((uint)lParam & (MOD_ALT | MOD_WIN)) != 0) PasteInjector.TapKey(VK_NONE);
        Pressed?.Invoke((int)wParam);
        return true;
    }

    public void Dispose()
    {
        foreach (var id in _registered.ToArray()) Unregister(id);
        _window.RemoveHandler(OnMessage);
    }
}

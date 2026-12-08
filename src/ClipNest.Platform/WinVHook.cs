using ClipNest.Platform.Native;
using static ClipNest.Platform.Native.User32;

namespace ClipNest.Platform;

/// <summary>
/// Takes Win+V over from Windows' clipboard history. The shell owns that hotkey, so RegisterHotKey fails;
/// a low-level keyboard hook sees the key first and swallows it. Installed only while the setting is on
/// (removing the hook gives Win+V back to Windows). Thread and reinstall logic: <see cref="LowLevelKeyboardHook"/>.
/// </summary>
public sealed unsafe class WinVHook : LowLevelKeyboardHook
{
    private const ushort VK_NONE = 0xFF; // unassigned: tapping it stops the Win key from opening Start
    private static readonly TimeSpan DefaultRefresh = TimeSpan.FromSeconds(10);

    private bool _swallowingV; // hook thread only

    /// <summary>Raised on the hook's own thread after Win+V was pressed; keep handlers short (post work).</summary>
    public event Action? Pressed;

    public WinVHook() : this(DefaultRefresh) { }

    internal WinVHook(TimeSpan refreshEvery) : base("Win+V hook", refreshEvery) { }

    private protected override bool Handle(uint message, KBDLLHOOKSTRUCT* data)
    {
        if (data->vkCode != VK_V || data->dwExtraInfo == PasteInjector.InjectedTag) return false;
        var down = message is WM_KEYDOWN or WM_SYSKEYDOWN;

        if (!down)
        {
            // The V release that belongs to a swallowed press is swallowed too.
            if (!_swallowingV) return false;
            _swallowingV = false;
            return true;
        }

        var win = (GetAsyncKeyState(VK_LWIN) & 0x8000) != 0 || (GetAsyncKeyState(VK_RWIN) & 0x8000) != 0;
        if (!win) return false;
        if ((GetAsyncKeyState(VK_CONTROL) & 0x8000) != 0 || (GetAsyncKeyState(VK_MENU) & 0x8000) != 0
            || (GetAsyncKeyState(VK_SHIFT) & 0x8000) != 0) return false; // Win+Ctrl+V etc. stay with Windows

        if (_swallowingV) return true; // auto-repeat while held
        _swallowingV = true;
        PasteInjector.TapKey(VK_NONE);
        Pressed?.Invoke();
        return true;
    }
}

using ClipNest.Core.Launcher;
using ClipNest.Platform.Native;
using static ClipNest.Platform.Native.User32;

namespace ClipNest.Platform;

/// <summary>Watches for a double tap of Ctrl. Never swallows keys; ignores synthetic input (ours and other tools').</summary>
public sealed unsafe class DoubleCtrlHook : LowLevelKeyboardHook
{
    private readonly DoubleTapDetector _detector = new();

    public DoubleCtrlHook(int intervalMs) : base("Double Ctrl hook", TimeSpan.FromSeconds(10)) => IntervalMs = intervalMs;

    public int IntervalMs
    {
        get => _detector.IntervalMs;
        set => _detector.IntervalMs = value;
    }

    /// <summary>Raised on the hook thread; post the real work to the UI thread.</summary>
    public event Action? Triggered;

    private protected override bool Handle(uint message, KBDLLHOOKSTRUCT* data)
    {
        if ((data->flags & ShellNative.LLKHF_INJECTED) != 0) return false;
        var down = message is WM_KEYDOWN or WM_SYSKEYDOWN;
        if (_detector.Feed((int)data->vkCode, down, data->time)) Triggered?.Invoke();
        return false;
    }
}

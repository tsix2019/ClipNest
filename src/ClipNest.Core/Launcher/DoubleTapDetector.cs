namespace ClipNest.Core.Launcher;

/// <summary>
/// Recognizes a double tap of Ctrl from raw key events (low-level hook): press, release, press, release, each
/// press shorter than <see cref="MaxHoldMs"/>, the gap shorter than <see cref="IntervalMs"/>, no other key between.
/// </summary>
public sealed class DoubleTapDetector
{
    private enum State { Idle, FirstDown, FirstUp, SecondDown }

    private State _state;
    private uint _since;

    public int IntervalMs { get; set; } = 300;
    public int MaxHoldMs { get; set; } = 300;

    public static bool IsCtrl(int vk) => vk is 0x11 or 0xA2 or 0xA3;

    /// <returns>True when this event completes a double tap.</returns>
    public bool Feed(int vk, bool down, uint timeMs)
    {
        if (!IsCtrl(vk))
        {
            _state = State.Idle;
            return false;
        }

        var elapsed = unchecked(timeMs - _since);
        switch (_state)
        {
            case State.Idle:
                if (down) Begin(State.FirstDown, timeMs);
                return false;
            case State.FirstDown:
                if (down) return false; // auto-repeat
                if (elapsed > MaxHoldMs) _state = State.Idle;
                else Begin(State.FirstUp, timeMs);
                return false;
            case State.FirstUp:
                if (!down) _state = State.Idle;
                else if (elapsed > IntervalMs) Begin(State.FirstDown, timeMs); // too slow: this press is a new first tap
                else Begin(State.SecondDown, timeMs);
                return false;
            default: // SecondDown
                if (down) return false;
                _state = State.Idle;
                return elapsed <= MaxHoldMs;
        }
    }

    public void Reset() => _state = State.Idle;

    private void Begin(State state, uint timeMs)
    {
        _state = state;
        _since = timeMs;
    }
}

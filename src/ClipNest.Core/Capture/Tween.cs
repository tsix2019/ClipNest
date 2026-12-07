namespace ClipNest.Core.Capture;

/// <summary>A value moving from one number to another over a short time, easing out (fast start, soft stop).</summary>
public sealed class Tween
{
    private double _from;
    private double _to;
    private long _start;
    private double _duration;

    public Tween(double value) => _from = _to = value;

    public double Target => _to;

    /// <summary>Starts moving from the current value towards <paramref name="to"/>.</summary>
    public void Animate(double to, double durationMs, long nowMs)
    {
        _from = Value(nowMs);
        _to = to;
        _start = nowMs;
        _duration = Math.Max(1, durationMs);
    }

    /// <summary>Jumps to a value with no animation.</summary>
    public void Set(double value)
    {
        _from = _to = value;
        _duration = 0;
    }

    public bool IsRunning(long nowMs) => _duration > 0 && nowMs - _start < _duration;

    public double Value(long nowMs)
    {
        if (_duration <= 0) return _to;
        var t = Math.Clamp((nowMs - _start) / _duration, 0, 1);
        var eased = 1 - Math.Pow(1 - t, 3); // ease-out cubic
        return _from + (_to - _from) * eased;
    }
}

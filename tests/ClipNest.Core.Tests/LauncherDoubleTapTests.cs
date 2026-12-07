using ClipNest.Core.Launcher;

namespace ClipNest.Core.Tests;

public class LauncherDoubleTapTests
{
    private const int LCtrl = 0xA2, RCtrl = 0xA3, C = 0x43;

    private static bool Run(DoubleTapDetector d, params (int Vk, bool Down, uint T)[] events)
    {
        var fired = false;
        foreach (var (vk, down, t) in events) fired |= d.Feed(vk, down, t);
        return fired;
    }

    [Fact]
    public void Two_quick_taps_fire_on_second_release()
    {
        var d = new DoubleTapDetector();
        Assert.False(d.Feed(LCtrl, true, 0));
        Assert.False(d.Feed(LCtrl, false, 60));
        Assert.False(d.Feed(LCtrl, true, 200));
        Assert.True(d.Feed(LCtrl, false, 250));
    }

    [Fact]
    public void Left_and_right_ctrl_both_count() =>
        Assert.True(Run(new DoubleTapDetector(), (LCtrl, true, 0), (LCtrl, false, 50), (RCtrl, true, 150), (RCtrl, false, 200)));

    [Fact]
    public void Slow_second_tap_starts_over()
    {
        var d = new DoubleTapDetector();
        Assert.False(Run(d, (LCtrl, true, 0), (LCtrl, false, 50), (LCtrl, true, 500), (LCtrl, false, 550)));
        Assert.True(Run(d, (LCtrl, true, 700), (LCtrl, false, 750)));
    }

    [Fact]
    public void Another_key_in_between_cancels() =>
        Assert.False(Run(new DoubleTapDetector(), (LCtrl, true, 0), (C, true, 20), (C, false, 40), (LCtrl, false, 60), (LCtrl, true, 150), (LCtrl, false, 200)));

    [Fact]
    public void Holding_ctrl_is_not_a_tap() =>
        Assert.False(Run(new DoubleTapDetector(), (LCtrl, true, 0), (LCtrl, false, 800), (LCtrl, true, 900), (LCtrl, false, 950)));

    [Fact]
    public void Auto_repeat_is_ignored() =>
        Assert.True(Run(new DoubleTapDetector(), (LCtrl, true, 0), (LCtrl, true, 30), (LCtrl, false, 60), (LCtrl, true, 150), (LCtrl, true, 180), (LCtrl, false, 200)));

    [Fact]
    public void Third_tap_does_not_fire_again()
    {
        var d = new DoubleTapDetector();
        Assert.True(Run(d, (LCtrl, true, 0), (LCtrl, false, 50), (LCtrl, true, 100), (LCtrl, false, 150)));
        Assert.False(Run(d, (LCtrl, true, 200), (LCtrl, false, 250)));
    }

    [Fact]
    public void Tick_count_wrap_around_works() =>
        Assert.True(Run(new DoubleTapDetector(), (LCtrl, true, uint.MaxValue - 100), (LCtrl, false, uint.MaxValue - 50), (LCtrl, true, 20), (LCtrl, false, 60)));
}

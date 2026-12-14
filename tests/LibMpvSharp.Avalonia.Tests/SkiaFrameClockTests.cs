namespace LibMpvSharp.Avalonia.Tests;

public class SkiaFrameClockTests
{
    [Fact]
    public void EmptyWaylandTickArmsOneCheckRelativeToLastTake()
    {
        var clock = Start(wayland: true);
        Assert.True(clock.Tick(hasFrame: false));

        Assert.Equal(3, clock.Publish(117, out var wake));
        Assert.False(wake);
        Assert.Equal(1, clock.Publish(119, out wake));
        Assert.False(wake);
        Assert.Equal(0, clock.Publish(130, out wake));
        Assert.False(wake);
        Assert.True(clock.TryScheduleWake());
        Assert.False(clock.TryScheduleWake());
        Assert.Equal(Timeout.Infinite, clock.Publish(131, out wake));
        Assert.False(wake);
        Assert.True(clock.OnWake(hasFrame: true));
    }

    [Fact]
    public void AFrameTakenBeforeTheWakeMessageDoesNotRestartTheClock()
    {
        var clock = Start(wayland: true);
        clock.Tick(hasFrame: false);
        Assert.Equal(0, clock.Publish(125, out _));
        Assert.True(clock.TryScheduleWake());
        clock.Taken(126);
        Assert.False(clock.OnWake(hasFrame: false));
        Assert.Equal(Timeout.Infinite, clock.Publish(127, out var wake));
        Assert.False(wake);
    }

    [Fact]
    public void OtherPlatformsRelyOnTheRunningClock()
    {
        var clock = Start(wayland: false);
        clock.Tick(hasFrame: false);
        Assert.Equal(Timeout.Infinite, clock.Publish(200, out var wake));
        Assert.False(wake);
    }

    [Fact]
    public void AnIdleClockRestartsWithOneImmediateWake()
    {
        var clock = Start(wayland: true);
        for (var i = 0; i < 29; i++)
            Assert.True(clock.Tick(hasFrame: false));
        Assert.False(clock.Tick(hasFrame: false));
        Assert.Equal(Timeout.Infinite, clock.Publish(500, out var first));
        Assert.True(first);
        Assert.Equal(Timeout.Infinite, clock.Publish(501, out var second));
        Assert.False(second);
    }

    private static SkiaFrameClock Start(bool wayland)
    {
        var clock = new SkiaFrameClock(wayland);
        Assert.Equal(Timeout.Infinite, clock.Publish(95, out var wake));
        Assert.True(wake);
        Assert.True(clock.OnWake(hasFrame: true));
        Assert.True(clock.Tick(hasFrame: true));
        clock.Taken(100);
        return clock;
    }
}

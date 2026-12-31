using SnugWin.Windows.Display;
using Xunit;
using static SnugWin.Core.Tests.DisplayOwnershipFixture;

namespace SnugWin.Core.Tests;

public sealed class BannerDpiTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SelectBannerPrefersSingleVisibleWindow(bool reversed)
    {
        var hidden = new BannerDpi.Sample(1, new(1500, 1040, 400, 0), 120, false);
        var visible = new BannerDpi.Sample(2, new(1500, 840, 400, 200), 120, true);
        var order = new Queue<nint>(reversed ? [3, 2, 1, 0] : [1, 2, 3, 0]);
        Assert.Equal(visible, BannerDpi.SelectBanner(_ => order.Dequeue(),
            h => h == 1 ? hidden : h == 2 ? visible : null));
    }

    [Fact]
    public void SelectBannerRejectsTwoVisibleWindows()
    {
        Assert.Null(BannerDpi.SelectBanner(h => h + 1, h => new(h, new(0, 0, 50, 50), 120, true)));
    }

    [Fact]
    public void SelectBannerBoundsScanDuringWindowChurn()
    {
        int calls = 0;
        Assert.Null(BannerDpi.SelectBanner(h => h == 1 ? 2 : 1, h =>
        {
            calls++;
            return new(h, default, 120, false);
        }));
        Assert.InRange(calls, 1, 128);
    }

    private sealed class Clock : TimeProvider
    {
        internal double Seconds;
        public override long GetTimestamp() => (long)(Seconds * TimestampFrequency);
    }

    [Fact]
    public void SamplingWindow_StartsAtRetirement_NotAtNextPollOrReshape()
    {
        var clock = new Clock();
        var check = new BannerDpi(clock);
        var main = Monitor("main", primary: true) with
        {
            Bounds = new(0, 0, 1920, 1080), WorkArea = new(0, 0, 1920, 1040)
        };
        int reads = 0;
        void Tick(double t, bool active = false)
        {
            clock.Seconds = t;
            check.Observe([main], active, () => { reads++; return new(1, new(1500, 840, 400, 180), 144, true); });
        }
        Tick(0, true);
        Tick(1);
        Tick(4);
        Assert.Equal(0, reads);
        check.Retired();
        Tick(124);
        Tick(127);
        Assert.Equal(0, reads);
        check.Retired();
        Tick(240);
        Tick(242);
        Tick(243);
        Assert.True(check.Warning);
        Tick(247);
        Assert.Equal(2, reads);
        Assert.False(check.Warning);
        check.Retired();
        Tick(248);
        Tick(250);
        Tick(251);
        Assert.True(check.Warning);
        Tick(252, true);
        Assert.False(check.Warning);
        Tick(255);
        Tick(260);
        Assert.Equal(4, reads);
    }

    [Theory]
    [InlineData("wrong")]
    [InlineData("correct")]
    [InlineData("hidden")]
    [InlineData("clone")]
    [InlineData("moving")]
    [InlineData("missing")]
    [InlineData("zero")]
    [InlineData("layout")]
    [InlineData("gap")]
    [InlineData("ambiguous")]
    [InlineData("primaryChanged")]
    [InlineData("tiny")]
    public void RequiresStableVisibleMismatchOnActualMonitor(string scenario)
    {
        var clock = new Clock();
        var check = new BannerDpi(clock);
        var main = Monitor("main", primary: true) with { Bounds = new(0, 0, 1920, 1080), Mode = new(1920, 1080, 60, 175) };
        var other = Monitor("second") with
        {
            Bounds = new(1920, 0, 1920, 1080), WorkArea = new(1920, 0, 1920, 1040),
            Mode = new(1920, 1080, 60, 125), StableId = 12, HasDedicatedTarget = scenario != "clone"
        };
        var sample = new BannerDpi.Sample(1, new(3400, 840, 420, 180), 168, true);
        MonitorSnapshot[] screens = scenario == "ambiguous" ? [main, other, other] : [main, other];
        int reads = 0;
        void Tick(double t, bool desk = false)
        {
            clock.Seconds = t;
            check.Observe(screens, desk, () => { reads++; return scenario == "missing" ? null : sample; });
        }
        Tick(0);
        Tick(1, true);
        clock.Seconds = 2;
        check.Retired();
        Tick(2);
        Tick(3);
        Assert.Equal(0, reads);
        Assert.False(check.Warning);
        if (scenario == "hidden") sample = sample with { Visible = false };
        if (scenario == "correct") sample = sample with { Dpi = 120 };
        if (scenario == "zero") sample = sample with { Bounds = default };
        if (scenario == "tiny") sample = sample with { Bounds = new(3820, 1020, 10, 10) };
        Tick(4);
        Tick(4.5);
        if (scenario == "moving") sample = sample with { Bounds = sample.Bounds.OffsetBy(10, 0) };
        if (scenario == "layout") screens[1] = other with { WorkArea = other.WorkArea.OffsetBy(10, 0) };
        if (scenario == "primaryChanged")
        {
            screens[0] = main with { IsPrimary = false };
            screens[1] = other with { IsPrimary = true };
        }
        Tick(scenario == "gap" ? 8 : 5);
        Assert.Equal(scenario == "wrong", check.Warning);
        sample = sample with { Dpi = 120 };
        Tick(9);
        Assert.False(check.Warning);
        int previous = reads;
        Tick(123);
        Assert.Equal(previous, reads);
    }
}

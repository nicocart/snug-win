using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SnugWin.Core.Config;
using SnugWin.Core.Persistence;
using SnugWin.Core.PhoneScreen;
using SnugWin.Core.Remotes.AskLink;
using SnugWin.Core.Remotes.CrossDesk;
using SnugWin.Core.Remotes.RustDesk;
using SnugWin.Core.Session;
using Xunit;

namespace SnugWin.Core.Tests;

public sealed class MultiScreenSyncTests : IDisposable
{
    private static readonly FitRemotes AllFitRemotes = new(
        [UURemote.Identity, CrossDeskRemote.Identity, AskLinkRemote.Identity, RustDeskRemote.Identity],
        UURemote.Identity);
    private readonly string _tempDir;
    private readonly SnugPaths _paths;

    public MultiScreenSyncTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "snugwin-multiscreen-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        _paths = new SnugPaths(_tempDir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, recursive: true); } catch { }
    }

    [Fact]
    public void ForController_KeepsOnlyMatchingScreensWhileExemptingPersistentMain()
    {
        var touch = new ScreenWish("t", "Phone", PhoneChoice.Standard, ScreenOrientation.Portrait,
            ScreenFit.Standard, ScreenBehavior.Touch);
        var computerChoice = new PhoneChoice("Laptop", new PhoneScreenSpecData(1920, 1080), DeviceKind.Computer);
        var computer = new ScreenWish("c", "Laptop", computerChoice, ScreenOrientation.Landscape,
            ScreenFit.Standard, ScreenBehavior.Desktop);
        var mainTouch = touch with { Id = "m", IsMain = true };

        var forPhone = ScreenPlan.ForController([touch, computer], wantsTouch: true);
        Assert.Equal(["t"], forPhone.Select(w => w.Id));

        var forDesktop = ScreenPlan.ForController([touch, computer], wantsTouch: false);
        Assert.Equal(["c"], forDesktop.Select(w => w.Id));

        // Do not leak a phone screen to a desktop controller when only phone screens are configured.
        Assert.Empty(ScreenPlan.ForController([touch], wantsTouch: false));
        Assert.Single(ScreenPlan.ForController([touch], wantsTouch: true));
        Assert.Single(ScreenPlan.ForController([computer], wantsTouch: false));
        Assert.Empty(ScreenPlan.ForController([computer], wantsTouch: true));

        // Persistent main screen and non-remote standby must never be dropped.
        Assert.Equal(["m", "c"], ScreenPlan.ForController([mainTouch, touch, computer], wantsTouch: false).Select(w => w.Id));
        Assert.Equal(["m"], ScreenPlan.ForController([mainTouch], wantsTouch: false, remote: false).Select(w => w.Id));
    }

    [Fact]
    public void PhoneCatalog_LoadsUpstreamDeviceModelsJson_HasPhoneTabletComputer()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Assets", "device-models.json");
        Assert.True(File.Exists(path), $"Expected device-models.json at {path}");

        string json = File.ReadAllText(path);
        var catalog = PhoneCatalog.FromJson(json);

        var phones = catalog.BrandsIn(DeviceKind.Phone).SelectMany(b => b.Models).ToList();
        var tablets = catalog.BrandsIn(DeviceKind.Tablet).SelectMany(b => b.Models).ToList();
        var computers = catalog.BrandsIn(DeviceKind.Computer).SelectMany(b => b.Models).ToList();

        Assert.True(phones.Count > 500, $"Expected >500 phones, got {phones.Count}");
        Assert.True(tablets.Count > 20, $"Expected >20 tablets, got {tablets.Count}");
        Assert.True(computers.Count > 5, $"Expected >5 computers, got {computers.Count}");

        Assert.All(phones, m => Assert.Equal(DeviceKind.Phone, m.Kind));
        Assert.All(tablets, m => Assert.Equal(DeviceKind.Tablet, m.Kind));
        Assert.All(computers, m => Assert.Equal(DeviceKind.Computer, m.Kind));

        var tabletHits = catalog.Search("iPad", new HashSet<DeviceKind> { DeviceKind.Tablet });
        Assert.NotEmpty(tabletHits);
        Assert.All(tabletHits.SelectMany(b => b.Models), m => Assert.Equal(DeviceKind.Tablet, m.Kind));

        var computerHits = catalog.Search("1080", new HashSet<DeviceKind> { DeviceKind.Computer });
        Assert.NotEmpty(computerHits);
    }

    [Fact]
    public void ScreenFit_FromDevice_ComputesLandscapePhoneTabletAndComputerModes()
    {
        var phoneFitPortrait = ScreenFit.FromDevice(
            new PhoneScreenSpecData(1206, 2622, 402),
            DeviceKind.Phone,
            ScreenOrientation.Portrait,
            UURemote.Viewport);
        var phoneFitLandscape = ScreenFit.FromDevice(
            new PhoneScreenSpecData(1206, 2622, 402),
            DeviceKind.Phone,
            ScreenOrientation.Landscape,
            UURemote.Viewport);

        Assert.Equal(ScreenOrientation.Portrait, phoneFitPortrait.Orientation);
        Assert.Equal(ScreenOrientation.Landscape, phoneFitLandscape.Orientation);
        Assert.True(phoneFitLandscape.Ratio < 1.0);
        Assert.Equal(phoneFitLandscape.Widths.Reverse().ToList(), phoneFitLandscape.RegistrationOrder);
        Assert.True(phoneFitLandscape.RegistrationOrder[0] >= phoneFitLandscape.RegistrationOrder[^1]);

        var tabletFit = ScreenFit.FromDevice(
            new PhoneScreenSpecData(1668, 2388, 834),
            DeviceKind.Tablet,
            ScreenOrientation.Landscape,
            UURemote.Viewport);
        Assert.Equal(DeviceKind.Tablet, tabletFit.Kind);
        Assert.True(tabletFit.BaseWidth >= ScreenFit.MinLongSide);
        Assert.Equal(200, tabletFit.TargetDpiPercent(tabletFit.BaseWidth));

        var comp1080 = ScreenFit.FromDevice(
            new PhoneScreenSpecData(1920, 1080),
            DeviceKind.Computer,
            ScreenOrientation.Landscape,
            UURemote.Viewport);
        Assert.Single(comp1080.Widths);
        Assert.Equal(200, comp1080.TargetDpiPercent(comp1080.BaseWidth));

        var comp4k = ScreenFit.FromDevice(
            new PhoneScreenSpecData(3840, 2160),
            DeviceKind.Computer,
            ScreenOrientation.Landscape,
            UURemote.Viewport);
        Assert.Single(comp4k.Widths);
        Assert.Equal(100, comp4k.TargetDpiPercent(comp4k.BaseWidth));
    }

    [Fact]
    public void AppConfig_MigratesLegacyAndManagesUpToFourScreens()
    {
        var legacyJson = """
        {
          "phoneScreen": false,
          "phone": { "model": "Apple iPhone 16", "screen": { "width": 1179, "height": 2556, "points": 393 } }
        }
        """;
        var migrated = AppConfig.FromJsonOrDefault(legacyJson);
        var screens = migrated.EffectiveScreens();
        Assert.Single(screens);
        Assert.Equal(ScreenConfig.LegacyPhoneId, screens[0].Id);
        Assert.False(screens[0].Enabled);
        Assert.Equal("Apple iPhone 16", screens[0].Device.Model);

        var tablet = new PhoneChoice("iPad Pro 11\"", new PhoneScreenSpecData(1668, 2388, 834), DeviceKind.Tablet);
        var desktop = new PhoneChoice("FHD 1080p", new PhoneScreenSpecData(1920, 1080), DeviceKind.Computer);
        var phone2 = new PhoneChoice("Phone 2", new PhoneScreenSpecData(1080, 2400, 360), DeviceKind.Phone);
        var extra = new PhoneChoice("Phone 5", new PhoneScreenSpecData(1080, 2400, 360), DeviceKind.Phone);

        var cur = migrated
            .WithScreenAdded(ScreenOrientation.Landscape, tablet, "我的平板")
            .WithScreenAdded(ScreenOrientation.Portrait, desktop, "电脑副屏") // computer forces landscape
            .WithScreenAdded(ScreenOrientation.Landscape, phone2);

        Assert.Equal(4, cur.EffectiveScreens().Count);
        Assert.Equal(ScreenOrientation.Landscape, cur.EffectiveScreens()[2].Orientation);

        // 5th screen exceeds ScreenConfig.Limit (4) and is rejected
        var rejected = cur.WithScreenAdded(ScreenOrientation.Portrait, extra);
        Assert.Equal(4, rejected.EffectiveScreens().Count);

        string removedId = cur.EffectiveScreens()[1].Id;
        var afterRemove = cur.WithScreenRemoved(removedId);
        Assert.Equal(3, afterRemove.EffectiveScreens().Count);
    }

    [Fact]
    public void ScreenPlan_Wishes_HonorsEnabledLimitAndBehavior()
    {
        var tablet = new PhoneChoice("iPad Air", new PhoneScreenSpecData(1640, 2360, 820), DeviceKind.Tablet);
        var computer = new PhoneChoice("1080P", new PhoneScreenSpecData(1920, 1080), DeviceKind.Computer);

        var cfg = new AppConfig()
            .WithScreenAdded(ScreenOrientation.Landscape, tablet, "平板")
            .WithScreenAdded(ScreenOrientation.Landscape, computer, "桌面副屏");

        // Disable the first legacy screen
        cfg = cfg.WithScreenUpdated(ScreenConfig.LegacyPhoneId, s => s with { Enabled = false });

        Assert.Empty(ScreenPlan.Wishes(cfg, AllFitRemotes, remote: false, preview: false));

        var wishes = ScreenPlan.Wishes(cfg, AllFitRemotes, remote: true);
        Assert.Equal(2, wishes.Count);
        Assert.Equal(ScreenBehavior.Touch, wishes[0].Behavior);
        Assert.Equal(ScreenBehavior.Desktop, wishes[1].Behavior);
        Assert.True(wishes[0].IsTouch);
        Assert.False(wishes[1].IsTouch);
    }

    private sealed class FakeTimeline : ITimeline
    {
        public double Now { get; set; }
        public Task SleepAsync(double seconds, CancellationToken ct = default)
        {
            Now += Math.Max(0, seconds);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeMultiDisplays : IPhoneDisplays
    {
        private uint _nextId = 2000;
        public Dictionary<uint, ScreenFit> ActiveFits { get; } = new();
        public Dictionary<uint, int> Widths { get; } = new();
        public Dictionary<uint, string?> Names { get; } = new();

        public Task<uint> CreateAsync(ScreenFit fit, CancellationToken ct = default) =>
            CreateAsync(fit, null, ct);

        public Task<uint> CreateAsync(ScreenFit fit, string? displayName, CancellationToken ct = default)
        {
            uint id = _nextId++;
            ActiveFits[id] = fit;
            Widths[id] = fit.BaseWidth;
            Names[id] = displayName;
            return Task.FromResult(id);
        }

        public Task<bool> ReshapeAsync(uint displayId, ScreenFit fit, CancellationToken ct = default)
        {
            if (!ActiveFits.ContainsKey(displayId)) return Task.FromResult(false);
            ActiveFits[displayId] = fit;
            Widths[displayId] = fit.BaseWidth;
            return Task.FromResult(true);
        }

        public ScreenFit? FitOf(uint displayId) =>
            ActiveFits.TryGetValue(displayId, out var fit) ? fit : null;

        public Task<bool> RetireAsync(uint displayId, CancellationToken ct = default)
        {
            ActiveFits.Remove(displayId);
            Widths.Remove(displayId);
            return Task.FromResult(true);
        }

        public bool IsOnline(uint displayId) => ActiveFits.ContainsKey(displayId);
        public int? WidthOf(uint displayId) => Widths.TryGetValue(displayId, out int w) ? w : null;

        public Task SetWidthAsync(uint displayId, int width, CancellationToken ct = default)
        {
            if (ActiveFits.ContainsKey(displayId)) Widths[displayId] = width;
            return Task.CompletedTask;
        }

        public RectD? BoundsOf(uint displayId)
        {
            if (!ActiveFits.TryGetValue(displayId, out var fit)) return null;
            int w = Widths.TryGetValue(displayId, out int cur) ? cur : fit.BaseWidth;
            var sz = fit.Size(w);
            double xOffset = 3000 + (displayId - 2000) * 1500;
            return new RectD(xOffset, 0, sz.Width * 2, sz.Height * 2);
        }

        public RectD? WindowAreaOf(uint displayId)
        {
            if (BoundsOf(displayId) is not { } b || !ActiveFits.TryGetValue(displayId, out var fit))
                return null;
            if (fit.Kind == DeviceKind.Computer) return b;
            int w = Widths[displayId];
            double bar = ScreenFit.HomeBarHeight(fit.Size(w)) * 2;
            return new RectD(b.X, b.Y, b.Width, b.Height - bar);
        }

        public RectD? MainArea() => new(0, 0, 1920, 1040);
        public IReadOnlyList<OtherDisplay> OtherDisplays() => Array.Empty<OtherDisplay>();
        public Task SetModeAsync(uint displayId, DisplayModeInfo mode, bool permanently, CancellationToken ct = default) => Task.CompletedTask;
    }

    private sealed class FakeWindows : IWindowControl
    {
        public Dictionary<WindowKey, RectD> Frames { get; } = new();
        public List<WindowKey> Moves { get; } = [];
        public Action? OnShown { get; set; }
        public int ZoomDeltaTotal { get; private set; }

        public Task<bool> ExistsAsync(WindowKey window) => Task.FromResult(Frames.ContainsKey(window));
        public Task<bool> IsShownAsync(WindowKey window) => Task.FromResult(Frames.ContainsKey(window));
        public Task<WindowLook?> LookAsync(WindowKey window) =>
            Task.FromResult(Frames.TryGetValue(window, out var r) ? new WindowLook(r) : null);

        public Task<RectD?> MoveAsync(WindowKey window, RectD frame)
        {
            if (!Frames.ContainsKey(window)) return Task.FromResult<RectD?>(null);
            Moves.Add(window);
            Frames[window] = frame;
            return Task.FromResult<RectD?>(frame);
        }

        public Task SetFullScreenAsync(WindowKey window, bool on) => Task.CompletedTask;
        public Task SetMinimizedAsync(WindowKey window, bool on) => Task.CompletedTask;
        public Task FocusAsync(WindowKey window) => Task.CompletedTask;
        public Task<bool> ZoomAsync(WindowKey window, int steps)
        {
            ZoomDeltaTotal += steps;
            return Task.FromResult(true);
        }

        public Task<IReadOnlyList<WindowInfo>> ShownWindowsAsync(int pid)
        {
            OnShown?.Invoke();
            return Task.FromResult<IReadOnlyList<WindowInfo>>(Frames.Keys.Where(k => k.Pid == pid)
                .Select(k => Editor(k.Handle)).ToList());
        }

        public Task<WindowInfo?> AskingWindowAsync(int pid) => Task.FromResult<WindowInfo?>(null);
        public Task<bool> CloseAsync(WindowKey window) => Task.FromResult(Frames.Remove(window));
        public Task<RectD?> CloseButtonAsync(WindowKey window) => Task.FromResult<RectD?>(null);
        public Task<Dictionary<WindowKey, RectD>> FramesAsync(int pid) => Task.FromResult(new Dictionary<WindowKey, RectD>(Frames));
        public Task<Dictionary<WindowKey, RectD>> SnapshotAsync() => Task.FromResult(new Dictionary<WindowKey, RectD>(Frames));
        public Task RestoreAsync(IReadOnlyDictionary<WindowKey, RectD> snapshot, WindowKey? except) => Task.CompletedTask;
    }

    private sealed class FakeApps : IAppControl
    {
        public Task<int?> PidOfAsync(AppInfo app) => Task.FromResult<int?>(null);
        public Task<IReadOnlyList<int>> PidsAsync(string appId) =>
            Task.FromResult<IReadOnlyList<int>>(appId == "editor.exe" ? [42] : []);
        public Task<int?> OpenAsync(AppInfo app) => Task.FromResult<int?>(null);
        public Task<bool> NewWindowAsync(int pid) => Task.FromResult(false);
        public Task<bool> QuitAsync(int pid) => Task.FromResult(false);
        public Task<bool> ForceQuitAsync(int pid) => Task.FromResult(true);
        public Task<bool> IsRunningAsync(int pid) => Task.FromResult(true);
    }

    private static WindowInfo Editor(ulong handle) => new(new(42, handle), "Editor", "editor.exe", handle.ToString());
    private static readonly RectD Home = new(50, 40, 800, 600);
    private static ScreenWish Wish(string id) => new(id, id, new PhoneChoice("Phone", new(1080, 1920)),
        ScreenOrientation.Portrait, ScreenFit.Standard, ScreenBehavior.Touch);

    private async Task<(DeskSet Desks, FakeWindows Windows)> ReadyAsync(params ScreenWish[] wishes)
    {
        var windows = new FakeWindows();
        var desks = new DeskSet(new FakeMultiDisplays(), windows, new FakeApps(), _paths, new FakeTimeline(), defaultZoom: 0);
        desks.SetRemote(true);
        desks.SetWishes(wishes);
        await desks.IdleAsync();
        return (desks, windows);
    }

    private static async Task<RectD> LoseEditorAsync(DeskSet desks, FakeWindows windows, bool endFirst = false)
    {
        windows.Frames[Editor(1).Key] = Home;
        desks.Pull("a", Editor(1));
        await desks.IdleAsync();
        if (endFirst) desks.SetRemote(false);
        await desks.IdleAsync();
        Assert.True(windows.Frames.Remove(Editor(1).Key, out var filled));
        desks.VerifyPlacement();
        await desks.IdleAsync();
        Assert.Null(desks.StateOf("a")!.Placed);
        windows.Moves.Clear();
        return filled;
    }

    [Fact]
    public async Task TwoTouchScreens_ClaimOneReplacementOnce()
    {
        var (desks, windows) = await ReadyAsync(Wish("a"), Wish("b"));
        windows.Frames[Editor(2).Key] = Home;
        desks.Pull("b", Editor(2));
        await desks.IdleAsync();
        await LoseEditorAsync(desks, windows);
        windows.Frames.Remove(Editor(2).Key);
        desks.VerifyPlacement();
        await desks.IdleAsync();
        windows.Frames[Editor(3).Key] = Home;
        desks.CheckReturns();
        await desks.IdleAsync();
        Assert.Equal(Editor(3), desks.StateOf("a")!.Placed?.Window);
        Assert.Null(desks.StateOf("b")!.Placed);
        Assert.Equal([Editor(3).Key], windows.Moves);
        Assert.False(File.Exists(_paths.RecordFileForScreen("b")));
        desks.DeskForScreen("a")!.PutBack();
        await desks.IdleAsync();
        desks.CheckReturns();
        await desks.IdleAsync();
        Assert.Null(desks.StateOf("b")!.Placed);
        Assert.Equal(Home, windows.Frames[Editor(3).Key]);
    }

    [Theory]
    [InlineData("touch")]
    [InlineData("desktop")]
    [InlineData("placedFile")]
    [InlineData("broughtFile")]
    public async Task Replacement_SkipsOtherDesksAndPendingRecords(string owner)
    {
        var other = Wish("b") with { Behavior = owner == "desktop" ? ScreenBehavior.Desktop : ScreenBehavior.Touch };
        var (desks, windows) = await ReadyAsync(Wish("a"), other);
        var filled = await LoseEditorAsync(desks, windows);
        var claimed = Editor(2);
        windows.Frames[claimed.Key] = Home;
        var record = new PhoneRecord { Window = claimed.Key, Original = Home };
        if (owner == "placedFile")
            new RestoreRecordStore<PhoneRecord>(_paths.RecordFileForScreen("retired")).Record(record);
        else if (owner == "broughtFile")
            new JsonFileStore<List<PhoneRecord>>(_paths.BroughtFileForScreen("retired")).Save([record]);
        else
            desks.Pull("b", claimed);
        await desks.IdleAsync();
        windows.Frames[claimed.Key] = filled;
        windows.Frames[Editor(3).Key] = Home;
        windows.Moves.Clear();
        desks.DeskForScreen("a")!.CheckReturns();
        await desks.IdleAsync();
        Assert.Equal(Editor(3), desks.StateOf("a")!.Placed?.Window);
        Assert.DoesNotContain(claimed.Key, windows.Moves);
    }

    [Theory]
    [InlineData("mainBefore")]
    [InlineData("mainAfter")]
    [InlineData("reconnect")]
    [InlineData("returned")]
    [InlineData("prepared")]
    [InlineData("preview")]
    public async Task IdleResident_DoesNotAdoptNewOrReturningWindows(string scenario)
    {
        bool preview = scenario == "preview";
        var (desks, windows) = await ReadyAsync(Wish("a") with
        {
            IsMain = !preview && scenario != "prepared", Prepared = scenario == "prepared"
        });
        if (preview) desks.SetRemote(false);
        var filled = await LoseEditorAsync(desks, windows, endFirst: scenario == "mainAfter");
        desks.SetRemote(false);
        await desks.IdleAsync();
        if (scenario == "reconnect") desks.SetRemote(true);
        var key = scenario == "returned" ? Editor(1).Key : Editor(3).Key;
        windows.Frames[key] = scenario == "returned" ? filled : Home;
        desks.CheckReturns();
        await desks.IdleAsync();
        if (preview) Assert.Equal(key, desks.StateOf("a")!.Placed?.Window.Key);
        else
        {
            Assert.Null(desks.StateOf("a")!.Placed);
            Assert.Equal(Home, windows.Frames[key]);
        }
    }

    [Fact]
    public async Task ReturnedWindow_UsesScreenContainingItsCenter()
    {
        var (desks, windows) = await ReadyAsync(Wish("a"), Wish("b"));
        var filled = await LoseEditorAsync(desks, windows);
        windows.Frames[Editor(1).Key] = filled.OffsetBy(1500, 0);
        desks.CheckReturns();
        await desks.IdleAsync();
        Assert.Equal(Editor(1), desks.StateOf("b")!.Placed?.Window);
        Assert.Null(desks.StateOf("a")!.Placed);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public async Task CloseOrQuitDuringEnumeration_PreventsAutomaticMove(bool quit, bool returned)
    {
        var (desks, windows) = await ReadyAsync(Wish("a"), Wish("b"));
        var filled = await LoseEditorAsync(desks, windows);
        var candidate = Editor(returned ? 1u : 3u);
        windows.Frames[candidate.Key] = returned ? filled : Home;
        windows.OnShown = () =>
        {
            windows.OnShown = null;
            if (quit) desks.DeskForScreen("b")!.Quit(new(new("editor.exe", "Editor", null), 42, [candidate]));
            else desks.Close("b", candidate);
        };
        desks.CheckReturns();
        await desks.IdleAsync();
        Assert.Null(windows.OnShown);
        Assert.Empty(windows.Moves);
        Assert.Null(desks.StateOf("a")!.Placed);
    }

    [Fact]
    public async Task DeskSet_MultiScreen_CreateTransferAndRetireWorkCleanly()
    {
        var displays = new FakeMultiDisplays();
        var windows = new FakeWindows();
        var timeline = new FakeTimeline();
        var desks = new DeskSet(displays, windows, new FakeApps(), _paths, timeline, defaultZoom: 2);

        var tabletChoice = new PhoneChoice("iPad Pro 11\"", new PhoneScreenSpecData(1668, 2388, 834), DeviceKind.Tablet);
        var cfg = new AppConfig()
            .WithScreenAdded(ScreenOrientation.Landscape, tabletChoice, "平板屏");

        var wishes = ScreenPlan.Wishes(cfg, AllFitRemotes, remote: true);
        Assert.Equal(2, wishes.Count);

        desks.SetRemote(true);
        desks.SetWishes(wishes);
        await desks.IdleAsync();

        string idA = wishes[0].Id;
        string idB = wishes[1].Id;
        Assert.Equal(PhoneScreenPhase.Ready, desks.StateOf(idA)?.ScreenPhase);
        Assert.Equal(PhoneScreenPhase.Ready, desks.StateOf(idB)?.ScreenPhase);
        Assert.Equal(2, displays.ActiveFits.Count);

        var key = new WindowKey(101, 8888);
        windows.Frames[key] = new RectD(40, 40, 600, 500);
        var winInfo = new WindowInfo(key, "Windows Terminal", "WindowsTerminal.exe", "snug-win", false);

        desks.Pull(idA, winInfo);
        await desks.IdleAsync();
        Assert.Equal(key, desks.StateOf(idA)?.Placed?.Window.Key);
        Assert.Null(desks.StateOf(idB)?.Placed);
        Assert.Equal(2, windows.ZoomDeltaTotal);

        // Transfer exact same window from phone A (+2) to tablet B (default 0): shrinks back to 0 without losing original frame.
        desks.Pull(idB, winInfo);
        await desks.IdleAsync();
        Assert.Null(desks.StateOf(idA)?.Placed);
        Assert.Equal(key, desks.StateOf(idB)?.Placed?.Window.Key);
        Assert.Equal(0, windows.ZoomDeltaTotal);
        Assert.Equal(0, desks.StateOf(idB)?.Placed?.Zoom);

        // Transfer back to phone A: reapplies phone's +2 zoom cleanly once.
        desks.Pull(idA, winInfo);
        await desks.IdleAsync();
        Assert.Null(desks.StateOf(idB)?.Placed);
        Assert.Equal(key, desks.StateOf(idA)?.Placed?.Window.Key);
        Assert.Equal(2, windows.ZoomDeltaTotal);
        Assert.Equal(2, desks.StateOf(idA)?.Placed?.Zoom);

        await desks.ShutdownAsync();
        Assert.Empty(displays.ActiveFits);
    }
}

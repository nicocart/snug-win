using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SnugWin.Core.Persistence;
using SnugWin.Core.PhoneScreen;
using SnugWin.Core.Session;
using Xunit;

namespace SnugWin.Core.Tests;

/// <summary>
/// Port of upstream <c>DeskSheetTests.swift</c> (#89) verifying automatic touch-mode width stepping
/// for attached modal/file dialogs (Open/Save panels) across placement, verify, reveal, refit, and HiDPI.
/// </summary>
public sealed class DeskSheetTests
{
    private static readonly SizeD OpenPanel = new(882, 448);
    private static readonly WindowInfo Explorer = new(new WindowKey(100, 8), "Explorer", "explorer.exe", "Documents");

    private sealed class FakeTimeline : ITimeline
    {
        public double Now { get; set; }
        public Task SleepAsync(double seconds, CancellationToken ct = default)
        {
            Now += Math.Max(0, seconds);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeDisplays : IPhoneDisplays
    {
        private readonly List<string> _journal;
        private readonly double _scale;
        public Dictionary<uint, ScreenFit> Fits { get; } = new();
        public Dictionary<uint, int> Widths { get; } = new();
        public bool Transposed { get; set; }
        private uint _nextId = 100;

        public FakeDisplays(List<string> journal, double scale = 1.0)
        {
            _journal = journal;
            _scale = scale;
        }

        public static RectD Area(int width, ScreenFit? fit = null, double scale = 1.0, bool transposed = false)
        {
            var effectiveFit = fit ?? ScreenFit.Standard;
            var screen = effectiveFit.Size(width, transposed);
            double topMargin = 25.0 * scale;
            double bar = Math.Round(ScreenFit.HomeBarHeight(screen) * scale);
            return new RectD(2560, topMargin, screen.Width * scale, screen.Height * scale - topMargin - bar);
        }

        public Task<uint> CreateAsync(ScreenFit fit, CancellationToken ct = default)
        {
            uint id = ++_nextId;
            Fits[id] = fit;
            Widths[id] = fit.BaseWidth;
            return Task.FromResult(id);
        }

        public Task<bool> ReshapeAsync(uint displayId, ScreenFit fit, CancellationToken ct = default)
        {
            if (!Fits.ContainsKey(displayId)) return Task.FromResult(false);
            Fits[displayId] = fit;
            Widths[displayId] = fit.BaseWidth;
            return Task.FromResult(true);
        }

        public ScreenFit? FitOf(uint displayId) => Fits.TryGetValue(displayId, out var f) ? f : null;

        public Task<bool> RetireAsync(uint displayId, CancellationToken ct = default)
        {
            Fits.Remove(displayId);
            Widths.Remove(displayId);
            return Task.FromResult(true);
        }

        public bool IsOnline(uint displayId) => Fits.ContainsKey(displayId);
        public int? WidthOf(uint displayId) => Widths.TryGetValue(displayId, out int w) ? w : null;
        public bool IsTransposed(uint displayId) => Transposed;

        public Task SetWidthAsync(uint displayId, int width, CancellationToken ct = default)
        {
            if (Fits.ContainsKey(displayId))
            {
                Widths[displayId] = width;
                _journal.Add($"width {displayId} {width}");
            }
            return Task.CompletedTask;
        }

        public RectD? BoundsOf(uint displayId)
        {
            if (!Fits.TryGetValue(displayId, out var fit) || !Widths.TryGetValue(displayId, out int w))
                return null;
            var s = fit.Size(w, Transposed);
            return new RectD(2560, 0, s.Width * _scale, s.Height * _scale);
        }

        public RectD? WindowAreaOf(uint displayId) =>
            WindowAreaOf(displayId, withHomeBar: true);

        public RectD? WindowAreaOf(uint displayId, bool withHomeBar)
        {
            if (!Fits.TryGetValue(displayId, out var fit) || !Widths.TryGetValue(displayId, out int w))
                return null;
            if (!withHomeBar) return BoundsOf(displayId);
            return Area(w, fit, _scale, Transposed);
        }

        public RectD? MainArea() => new(0, 0, 1920, 1080);
        public IReadOnlyList<OtherDisplay> OtherDisplays() => Array.Empty<OtherDisplay>();
        public Task SetModeAsync(uint displayId, DisplayModeInfo mode, bool permanently, CancellationToken ct = default) => Task.CompletedTask;
    }

    private sealed class FakeWindows : IWindowControl
    {
        private readonly List<string> _journal;
        private readonly double _scale;
        public Dictionary<WindowKey, RectD> Frames { get; } = new();
        private readonly Dictionary<WindowKey, SizeD> _sheets = new();
        private readonly Dictionary<WindowKey, double> _minWidths = new();
        private bool _blocked;

        public FakeWindows(List<string> journal, double scale = 1.0)
        {
            _journal = journal;
            _scale = scale;
        }

        public void SetMinSize(WindowKey key, double width) => _minWidths[key] = width;
        public void AttachSheet(WindowKey key, SizeD size) => _sheets[key] = size;
        public void DetachSheet(WindowKey key) => _sheets.Remove(key);
        public void Block(bool blocked = true) => _blocked = blocked;

        public Task<bool> ExistsAsync(WindowKey window) => Task.FromResult(Frames.ContainsKey(window));
        public Task<bool> IsShownAsync(WindowKey window) => Task.FromResult(Frames.ContainsKey(window));

        public Task<WindowLook?> LookAsync(WindowKey window)
        {
            if (_blocked || !Frames.TryGetValue(window, out var r))
                return Task.FromResult<WindowLook?>(null);
            SizeD? sheet = _sheets.TryGetValue(window, out var s) ? s : null;
            return Task.FromResult<WindowLook?>(new WindowLook(r, Sheet: sheet));
        }

        public Task<RectD?> MoveAsync(WindowKey window, RectD frame)
        {
            if (_blocked || !Frames.ContainsKey(window))
                return Task.FromResult<RectD?>(null);
            double minW = _minWidths.TryGetValue(window, out double mw) ? mw * _scale : 0;
            var got = new RectD(frame.X, frame.Y, Math.Max(frame.Width, minW), frame.Height);
            Frames[window] = got;
            _journal.Add($"move {window.Handle} {got.Short}");
            return Task.FromResult<RectD?>(got);
        }

        public Task SetFullScreenAsync(WindowKey window, bool on) => Task.CompletedTask;
        public Task SetMinimizedAsync(WindowKey window, bool on) => Task.CompletedTask;

        public Task FocusAsync(WindowKey window)
        {
            _journal.Add($"focus {window.Handle}");
            return Task.CompletedTask;
        }

        public Task<bool> ZoomAsync(WindowKey window, int steps) => Task.FromResult(true);
        public Task<IReadOnlyList<WindowInfo>> ShownWindowsAsync(int pid) =>
            Task.FromResult<IReadOnlyList<WindowInfo>>(Frames.Keys.Where(k => k.Pid == pid)
                .Select(k => Explorer with { Key = k }).ToList());
        public Func<WindowInfo?>? Asking { get; set; }
        public Task<WindowInfo?> AskingWindowAsync(int pid) => Task.FromResult(Asking?.Invoke());
        public Task<bool> CloseAsync(WindowKey window) => Task.FromResult(Asking is not null || Frames.Remove(window));
        public Task<RectD?> CloseButtonAsync(WindowKey window) =>
            Task.FromResult<RectD?>(new(Frames[window].MaxX - 40, Frames[window].Y, 40, 30));
        public Task<Dictionary<WindowKey, RectD>> FramesAsync(int pid) => Task.FromResult(new Dictionary<WindowKey, RectD>(Frames));
        public Task<Dictionary<WindowKey, RectD>> SnapshotAsync() => Task.FromResult(new Dictionary<WindowKey, RectD>(Frames));
        public Task RestoreAsync(IReadOnlyDictionary<WindowKey, RectD> snapshot, WindowKey? except) => Task.CompletedTask;
    }

    private sealed class FakeApps : IAppControl
    {
        public Task<int?> PidOfAsync(AppInfo app) => Task.FromResult<int?>(null);
        public Task<IReadOnlyList<int>> PidsAsync(string appId) => Task.FromResult<IReadOnlyList<int>>([Explorer.Key.Pid]);
        public Task<int?> OpenAsync(AppInfo app) => Task.FromResult<int?>(null);
        public Task<bool> NewWindowAsync(int pid) => Task.FromResult(false);
        public Task<bool> QuitAsync(int pid) => Task.FromResult(true);
        public Task<bool> ForceQuitAsync(int pid) => Task.FromResult(true);
        public Task<bool> IsRunningAsync(int pid) => Task.FromResult(true);
    }

    private sealed class Rig : IDisposable
    {
        private readonly string _tempDir;
        public List<string> Journal { get; } = new();
        public FakeDisplays Displays { get; }
        public FakeWindows Windows { get; }
        public PhoneDesk Desk { get; }
        public RectD PhoneArea { get; }

        public Rig(double scale = 1.0)
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "snugwin-sheet-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
            Displays = new FakeDisplays(Journal, scale);
            Windows = new FakeWindows(Journal, scale);
            Windows.Frames[Explorer.Key] = new RectD(40, 40, 700 * scale, 500 * scale);
            Desk = new PhoneDesk(Displays, Windows, new FakeApps(), new SnugPaths(_tempDir), new FakeTimeline(), defaultZoom: 0);
            PhoneArea = FakeDisplays.Area(540, scale: scale);
        }

        public async Task ReadyAsync()
        {
            Desk.SetWanted(true);
            await Desk.IdleAsync();
            Journal.Clear();
        }

        public async Task PullAsync(WindowInfo window)
        {
            Desk.Pull(window);
            await Desk.IdleAsync();
        }

        public async Task VerifyAsync()
        {
            Desk.VerifyPlacement();
            await Desk.IdleAsync();
        }

        public void Dispose()
        {
            try { Directory.Delete(_tempDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public async Task DisappearingSeparateSaveDialog_DoesNotClaimTheNextDocument()
    {
        using var rig = new Rig();
        rig.Desk.SetRemote(true);
        await rig.ReadyAsync();
        var dialog = Explorer with { Key = new(Explorer.Key.Pid, 9), Title = "Save" };
        rig.Windows.Frames[dialog.Key] = new(50, 50, 400, 220);
        rig.Windows.Asking = () =>
        {
            if (rig.Desk.State.Placed is null) return dialog;
            rig.Windows.Frames.Remove(dialog.Key);
            return null;
        };
        rig.Desk.Close(Explorer);
        await rig.Desk.IdleAsync();
        await rig.VerifyAsync();
        var next = new WindowKey(Explorer.Key.Pid, 10);
        var home = rig.PhoneArea.OffsetBy(-2500, 60);
        rig.Windows.Frames[next] = home;
        rig.Desk.CheckReturns();
        await rig.Desk.IdleAsync();
        Assert.Null(rig.Desk.State.Placed);
        Assert.Equal(home, rig.Windows.Frames[next]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CancelSavePrompt_RestoresCloseButtonAndKeepsItThroughRefill(bool quit)
    {
        using var rig = new Rig();
        await rig.ReadyAsync();
        int reads = 0;
        rig.Windows.Asking = () => ++reads == 1 ? Explorer : null;
        bool sawPrompt = false, intercepted = false;
        rig.Desk.StateChanged += state =>
        {
            if (state.Placed is null || (state.Closing.Count == 0 && state.Quitting.Count == 0)) return;
            sawPrompt = true;
            intercepted |= state.CloseButton is not null;
        };
        if (quit) rig.Desk.Quit(new(new("explorer.exe", "Explorer", null), Explorer.Key.Pid, [Explorer]));
        else rig.Desk.Close(Explorer);
        await rig.Desk.IdleAsync();
        Assert.True(sawPrompt);
        Assert.False(intercepted);
        Assert.Empty(rig.Desk.State.Closing);
        Assert.Empty(rig.Desk.State.Quitting);
        Assert.Equal(Explorer.Key.Handle, rig.Desk.State.CloseButton?.WindowHandle);
        rig.Windows.AttachSheet(Explorer.Key, OpenPanel);
        await rig.VerifyAsync();
        Assert.True(rig.Displays.Widths[101] > 540);
        Assert.Equal(rig.Windows.Frames[Explorer.Key], rig.Desk.State.CloseButton?.WindowFrame);
        rig.Windows.DetachSheet(Explorer.Key);
        await rig.VerifyAsync();
        Assert.Equal(rig.PhoneArea, rig.Desk.State.CloseButton?.WindowFrame);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task EndSessionDuringSavePrompt_RechecksAfterDialogAndUnreadableStateClear(bool refill)
    {
        using var rig = new Rig();
        rig.Desk.SetRemote(true);
        await rig.ReadyAsync();
        int reads = 0;
        rig.Windows.Asking = () => ++reads <= 4 ? Explorer : null;
        bool ended = false;
        rig.Desk.StateChanged += state =>
        {
            if (ended || state.Placed is null || !state.Closing.Contains(Explorer.Key)) return;
            ended = true;
            rig.Desk.SetRemote(false);
        };
        rig.Desk.Close(Explorer);
        await rig.Desk.IdleAsync();
        Assert.True(ended);
        Assert.Empty(rig.Desk.State.Closing);
        Assert.Equal(1, reads);
        Assert.Null(rig.Desk.State.CloseButton);
        rig.Desk.SetRemote(true);
        await rig.VerifyAsync();
        Assert.Null(rig.Desk.State.CloseButton);
        rig.Windows.Asking = null;
        rig.Windows.AttachSheet(Explorer.Key, new SizeD(320, 140));
        await rig.VerifyAsync();
        Assert.Null(rig.Desk.State.CloseButton);
        rig.Windows.DetachSheet(Explorer.Key);
        rig.Windows.Block();
        await rig.VerifyAsync();
        Assert.Null(rig.Desk.State.CloseButton);
        rig.Windows.Block(false);
        if (refill) rig.Desk.DisplaysChanged();
        else rig.Desk.VerifyPlacement();
        await rig.Desk.IdleAsync();
        Assert.Equal(Explorer.Key.Handle, rig.Desk.State.CloseButton?.WindowHandle);
        Assert.Equal(rig.PhoneArea, rig.Desk.State.CloseButton?.WindowFrame);
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(2.0)]
    public async Task RotationRefillsUnchangedWindowAndKeepsSheetInTheActualOrientation(double scale)
    {
        using var rig = new Rig(scale);
        await rig.ReadyAsync();
        await rig.PullAsync(Explorer);
        rig.Displays.Transposed = true;
        rig.Journal.Clear();

        // Windows can leave the app frame unchanged when the display rotates.
        rig.Desk.DisplaysChanged();
        await rig.Desk.IdleAsync();
        Assert.Equal(FakeDisplays.Area(540, scale: scale, transposed: true), rig.Windows.Frames[Explorer.Key]);

        rig.Windows.AttachSheet(Explorer.Key, new SizeD(882 * scale, 160 * scale));
        await rig.VerifyAsync();
        Assert.Equal(540, rig.Displays.Widths[101]);

        rig.Windows.AttachSheet(Explorer.Key, new SizeD(420 * scale, 700 * scale));
        await rig.VerifyAsync();
        int wide = rig.Displays.Widths[101];
        Assert.True(wide > 540);
        Assert.Equal(FakeDisplays.Area(wide, scale: scale, transposed: true), rig.Windows.Frames[Explorer.Key]);

        rig.Windows.DetachSheet(Explorer.Key);
        await rig.VerifyAsync();
        Assert.Equal(540, rig.Displays.Widths[101]);

        rig.Displays.Transposed = false;
        rig.Desk.DisplaysChanged();
        await rig.Desk.IdleAsync();
        Assert.Equal(rig.PhoneArea, rig.Windows.Frames[Explorer.Key]);
        Assert.Equal(540, rig.Displays.Widths[101]);
    }

    [Fact]
    public async Task WidensForSheet()
    {
        using var rig = new Rig();
        await rig.ReadyAsync();
        await rig.PullAsync(Explorer);
        rig.Windows.AttachSheet(Explorer.Key, OpenPanel);
        rig.Journal.Clear();
        await rig.VerifyAsync();

        var wide = FakeDisplays.Area(890);
        Assert.Equal(["width 101 890", $"move 8 {wide.Short}"], rig.Journal);
        Assert.Equal(wide, rig.Windows.Frames[Explorer.Key]);

        // While the dialog remains attached, subsequent verify and recheck calls are no-ops
        rig.Journal.Clear();
        await rig.VerifyAsync();
        rig.Desk.DisplaysChanged();
        await rig.Desk.IdleAsync();
        Assert.Empty(rig.Journal);

        rig.Windows.DetachSheet(Explorer.Key);
        await rig.VerifyAsync();
        Assert.Equal(["width 101 540", $"move 8 {rig.PhoneArea.Short}"], rig.Journal);
        Assert.Equal(rig.PhoneArea, rig.Windows.Frames[Explorer.Key]);
    }

    [Fact]
    public async Task PlaceWithSheet()
    {
        using var rig = new Rig();
        await rig.ReadyAsync();
        rig.Windows.AttachSheet(Explorer.Key, OpenPanel);
        await rig.PullAsync(Explorer);

        var wide = FakeDisplays.Area(890);
        Assert.Equal(890, rig.Displays.Widths[101]);
        Assert.Equal(wide, rig.Windows.Frames[Explorer.Key]);
        Assert.DoesNotContain($"move 8 {rig.PhoneArea.Short}", rig.Journal);

        rig.Journal.Clear();
        await rig.VerifyAsync();
        Assert.Empty(rig.Journal);
    }

    [Fact]
    public async Task ShrinkingSheet()
    {
        using var rig = new Rig();
        await rig.ReadyAsync();
        await rig.PullAsync(Explorer);
        rig.Windows.AttachSheet(Explorer.Key, OpenPanel);
        await rig.VerifyAsync();
        rig.Windows.AttachSheet(Explorer.Key, new SizeD(420, 160));
        rig.Journal.Clear();
        await rig.VerifyAsync();

        Assert.Equal(["width 101 540", $"move 8 {rig.PhoneArea.Short}"], rig.Journal);
    }

    [Fact]
    public async Task UnresponsiveApp()
    {
        using var rig = new Rig();
        await rig.ReadyAsync();
        await rig.PullAsync(Explorer);
        rig.Windows.AttachSheet(Explorer.Key, OpenPanel);
        await rig.VerifyAsync();

        rig.Windows.Block(true);
        rig.Windows.DetachSheet(Explorer.Key);
        rig.Journal.Clear();
        await rig.VerifyAsync();
        Assert.Empty(rig.Journal);
        Assert.Equal(890, rig.Displays.Widths[101]);

        rig.Windows.Block(false);
        await rig.VerifyAsync();
        Assert.Equal(540, rig.Displays.Widths[101]);
    }

    [Fact]
    public async Task WindowWiderThanSheet()
    {
        using var rig = new Rig();
        rig.Windows.SetMinSize(Explorer.Key, width: 900);
        await rig.ReadyAsync();
        await rig.PullAsync(Explorer);
        Assert.Equal(900, rig.Displays.Widths[101]);

        rig.Windows.AttachSheet(Explorer.Key, OpenPanel);
        rig.Journal.Clear();
        await rig.VerifyAsync();
        rig.Windows.DetachSheet(Explorer.Key);
        await rig.VerifyAsync();
        Assert.Empty(rig.Journal);
    }

    [Fact]
    public async Task FittingSheet()
    {
        using var rig = new Rig();
        await rig.ReadyAsync();
        await rig.PullAsync(Explorer);
        rig.Windows.AttachSheet(Explorer.Key, new SizeD(420, 160));
        rig.Journal.Clear();
        await rig.VerifyAsync();
        Assert.Empty(rig.Journal);
    }

    [Fact]
    public async Task SheetOverMinimumWidth()
    {
        using var rig = new Rig();
        rig.Windows.SetMinSize(Explorer.Key, width: 740);
        await rig.ReadyAsync();
        await rig.PullAsync(Explorer);
        rig.Windows.AttachSheet(Explorer.Key, OpenPanel);
        await rig.VerifyAsync();
        Assert.Equal(890, rig.Displays.Widths[101]);

        rig.Windows.DetachSheet(Explorer.Key);
        await rig.VerifyAsync();
        Assert.Equal(740, rig.Displays.Widths[101]);
        Assert.Equal(FakeDisplays.Area(740), rig.Windows.Frames[Explorer.Key]);
    }

    [Fact]
    public async Task SheetWiderThanLadder()
    {
        using var rig = new Rig();
        await rig.ReadyAsync();
        await rig.PullAsync(Explorer);
        rig.Windows.AttachSheet(Explorer.Key, new SizeD(1300, 600));
        await rig.VerifyAsync();
        Assert.Equal(1080, rig.Displays.Widths[101]);
        Assert.Equal(FakeDisplays.Area(1080), rig.Windows.Frames[Explorer.Key]);

        rig.Journal.Clear();
        await rig.VerifyAsync();
        Assert.Empty(rig.Journal);
    }

    [Fact]
    public async Task RevealWithSheet()
    {
        using var rig = new Rig();
        await rig.ReadyAsync();
        await rig.PullAsync(Explorer);
        rig.Desk.ShowList();
        await rig.Desk.IdleAsync();
        rig.Windows.AttachSheet(Explorer.Key, OpenPanel);
        rig.Journal.Clear();
        await rig.VerifyAsync();
        Assert.Empty(rig.Journal);

        rig.Desk.ReturnToPlaced();
        await rig.Desk.IdleAsync();
        var wide = FakeDisplays.Area(890);
        Assert.Equal(["width 101 890", $"move 8 {wide.Short}", "focus 8"], rig.Journal);
    }

    [Fact]
    public async Task RevealAfterSheetClosed()
    {
        using var rig = new Rig();
        await rig.ReadyAsync();
        await rig.PullAsync(Explorer);
        rig.Windows.AttachSheet(Explorer.Key, OpenPanel);
        await rig.VerifyAsync();
        rig.Desk.ShowList();
        await rig.Desk.IdleAsync();

        rig.Windows.DetachSheet(Explorer.Key);
        rig.Journal.Clear();
        rig.Desk.ReturnToPlaced();
        await rig.Desk.IdleAsync();
        Assert.DoesNotContain("width 101 890", rig.Journal);
        Assert.Equal(540, rig.Displays.Widths[101]);
        Assert.Equal(rig.PhoneArea, rig.Windows.Frames[Explorer.Key]);
    }

    [Fact]
    public async Task RefitWithSheet()
    {
        using var rig = new Rig();
        await rig.ReadyAsync();
        await rig.PullAsync(Explorer);
        rig.Windows.AttachSheet(Explorer.Key, OpenPanel);
        await rig.VerifyAsync();

        var iPhone8 = ScreenFit.FromDevice(
            new PhoneScreenSpecData(750, 1334, 375),
            DeviceKind.Phone,
            ScreenOrientation.Portrait,
            UURemote.Viewport);
        rig.Journal.Clear();
        rig.Desk.SetFit(iPhone8);
        await rig.Desk.IdleAsync();

        Assert.DoesNotContain($"move 8 {FakeDisplays.Area(iPhone8.BaseWidth, iPhone8).Short}", rig.Journal);
        int wanted = iPhone8.Widths.First(w => w >= 882);
        Assert.Equal(wanted, rig.Displays.Widths[101]);
        Assert.Equal(FakeDisplays.Area(wanted, iPhone8), rig.Windows.Frames[Explorer.Key]);
    }

    [Fact]
    public async Task WindowsHiDpiScale_WidensAndReturnsFromPhysicalPixels()
    {
        using var rig = new Rig(scale: 2.0);
        await rig.ReadyAsync();
        await rig.PullAsync(Explorer);
        rig.Windows.AttachSheet(Explorer.Key, new SizeD(OpenPanel.Width * 2, OpenPanel.Height * 2));
        rig.Journal.Clear();
        await rig.VerifyAsync();

        var widePx = FakeDisplays.Area(890, scale: 2.0);
        Assert.Equal(["width 101 890", $"move 8 {widePx.Short}"], rig.Journal);
        Assert.Equal(widePx, rig.Windows.Frames[Explorer.Key]);

        rig.Windows.DetachSheet(Explorer.Key);
        await rig.VerifyAsync();
        Assert.Equal(540, rig.Displays.Widths[101]);
        Assert.Equal(rig.PhoneArea, rig.Windows.Frames[Explorer.Key]);
    }
}

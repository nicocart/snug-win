using System.Runtime.InteropServices;
using SnugWin.Core.PhoneScreen;
using SnugWin.Core.Support;
using SnugWin.Windows.Native;

namespace SnugWin.Windows.Display;

// Called by the existing background sampler. Never read window text or change the shell.
internal sealed class BannerDpi(TimeProvider clock)
{
    internal sealed record Sample(nint Handle, RectD Bounds, uint Dpi, bool Visible);
    private (uint Id, RectD Bounds, RectD Work, int? Scale, bool Primary)[]? _layout;
    private long _pendingRetirement = long.MinValue;
    private long? _after, _last;
    private long _stable, _first;
    private Sample? _candidate;
    private volatile bool _warning;
    internal bool Warning => _warning;

    // The sampler can be delayed by sleep or miss a short-lived screen entirely.
    internal void Retired() => Interlocked.Exchange(ref _pendingRetirement, clock.GetTimestamp());

    internal void Observe(IReadOnlyList<MonitorSnapshot> screens, bool hasDesk, Func<Sample?> read)
    {
        long retired = Interlocked.Exchange(ref _pendingRetirement, long.MinValue);
        long now = clock.GetTimestamp();
        if (hasDesk)
        {
            _after = null;
            _layout = null;
            Reset();
            return;
        }
        if (retired != long.MinValue)
        {
            _after = retired;
            _layout = null;
            Reset();
        }
        if (_after is not { } end) return;
        if (clock.GetElapsedTime(end, now).TotalSeconds >= 120)
        {
            _after = null;
            Reset();
            return;
        }

        if (screens.Count(m => m.IsPrimary) != 1
            || screens.Any(m => !m.HasCompleteMetadata || !m.HasDedicatedTarget || m.Cherry is not null
                || string.Equals(m.AdapterHardwareId, CherryMonitorIdentity.AdapterHardwareId, StringComparison.OrdinalIgnoreCase)))
        {
            _layout = null;
            Reset();
            return;
        }
        var layout = screens.OrderBy(m => m.StableId)
            .Select(m => (m.StableId, m.Bounds, m.WorkArea, m.Mode.DpiScalePercent, m.IsPrimary)).ToArray();
        if (_layout is null || !_layout.SequenceEqual(layout))
        {
            _layout = layout;
            _stable = now;
            Reset();
        }
        if (clock.GetElapsedTime(_stable, now).TotalSeconds < 2
            || read() is not { Visible: true, Dpi: > 0, Bounds: { Width: >= 120, Height: >= 32 } } banner)
        { Reset(); return; }

        var b = banner.Bounds;
        var matches = screens.Where(m =>
        {
            double w = Math.Min(m.Bounds.MaxX, b.MaxX) - Math.Max(m.Bounds.X, b.X);
            double h = Math.Min(m.Bounds.MaxY, b.MaxY) - Math.Max(m.Bounds.Y, b.Y);
            return w > 0 && h > 0 && w * h > b.Width * b.Height / 2;
        }).ToArray();
        if (matches is not [var screen] || screen.Mode.DpiScalePercent is not > 0
            || b.Width >= screen.Bounds.Width * .8 || b.Height >= screen.Bounds.Height * .7
            || Math.Abs(b.MaxX - screen.WorkArea.MaxX) > screen.Bounds.Width * .15
            || Math.Abs(b.MaxY - screen.WorkArea.MaxY) > screen.Bounds.Height * .2)
        { Reset(); return; }

        int expected = (int)Math.Round(screen.Mode.DpiScalePercent.Value * .96);
        if (banner.Dpi == expected) { Reset(); return; }
        if (_candidate != banner || _last is not { } last || clock.GetElapsedTime(last, now).TotalSeconds > 1.5)
        {
            Reset();
            _candidate = banner;
            _first = now;
        }
        _last = now;
        if (!_warning && clock.GetElapsedTime(_first, now).TotalSeconds >= 1)
        {
            _warning = true;
            Log.Warn($"撤屏后通知缩放持续异常 dpi={banner.Dpi} expected={expected}");
        }
    }

    internal void Reset()
    {
        _candidate = null;
        _last = null;
        _warning = false;
    }

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(nint window);

    // EnumWindows omits immersive top-level windows on Windows 10.
    // A null title filter avoids reading any notification text.
    [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern nint FindWindowExW(nint parent, nint after, string type, string? title);

    internal static Sample? Read() => SelectBanner(
        after => FindWindowExW(0, after, "Windows.UI.Core.CoreWindow", null), Inspect);

    internal static Sample? SelectBanner(Func<nint, nint> next, Func<nint, Sample?> inspect)
    {
        nint previous = 0;
        Sample? result = null;
        // A window may disappear or move in the Z order between calls. Bound the scan.
        for (int i = 0; i < 128; i++)
        {
            nint hwnd = next(previous);
            if (hwnd == 0) return result;
            if (hwnd == previous) return null;
            previous = hwnd;
            if (inspect(hwnd) is not { } sample) continue;
            if (sample.Visible && result?.Visible == true) return null;
            if (sample.Visible || result is null) result = sample;
        }
        return null;
    }

    private static Sample? Inspect(nint hwnd)
    {
        Win32.GetWindowThreadProcessId(hwnd, out int pid);
        if (!string.Equals(System.IO.Path.GetFileName(Win32.GetProcessImagePath(pid)),
            "ShellExperienceHost.exe", StringComparison.OrdinalIgnoreCase)
            || !Win32.GetWindowRect(hwnd, out var rect) || rect.Width <= 1) return null;
        bool visible = rect.Height > 0 && Win32.IsWindowVisible(hwnd)
            && Win32.DwmGetWindowAttribute(hwnd, Win32.DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked == 0;
        return new(hwnd, new(rect.Left, rect.Top, rect.Width, rect.Height), GetDpiForWindow(hwnd), visible);
    }
}

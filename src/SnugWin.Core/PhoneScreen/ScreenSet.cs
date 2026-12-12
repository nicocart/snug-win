using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using SnugWin.Core.Support;

namespace SnugWin.Core.PhoneScreen;

public sealed record DisplayDrift(
    IReadOnlyDictionary<uint, PointD> Moves,
    IReadOnlyList<uint> Yielded)
{
    public static readonly DisplayDrift Empty = new(
        new Dictionary<uint, PointD>(),
        Array.Empty<uint>());
}

/// <summary>
/// Pure relative display layout restoration and window-following math ported from upstream v2.14.1.
/// </summary>
public static class ScreenSet
{
    /// <summary>
    /// Computes which non-Snug displays drifted out of their relative layout and should move back,
    /// skipping any move that would overlap another display or an active Snug display.
    /// </summary>
    public static DisplayDrift Drift(
        IReadOnlyList<OtherDisplay> was,
        IReadOnlyList<OtherDisplay> now,
        IReadOnlyList<RectD> snug)
    {
        var current = new Dictionary<uint, RectD>();
        foreach (var d in now)
        {
            if (d.Bounds.Width > 0 && d.Bounds.Height > 0)
                current.TryAdd(d.DisplayId, d.Bounds);
        }

        var before = new Dictionary<uint, RectD>();
        uint? zeroAnchor = null;
        foreach (var d in was)
        {
            if (d.Bounds.Width <= 0 || d.Bounds.Height <= 0 || !current.ContainsKey(d.DisplayId))
                continue;
            if (before.TryAdd(d.DisplayId, d.Bounds) && zeroAnchor is null && d.Bounds.Origin == PointD.Zero)
                zeroAnchor = d.DisplayId;
        }

        if (before.Count <= 1)
            return DisplayDrift.Empty;

        uint anchor = zeroAnchor ?? before.Keys.Min();
        if (!before.TryGetValue(anchor, out var from) || !current.TryGetValue(anchor, out var to))
            return DisplayDrift.Empty;

        double dx = to.MinX - from.MinX;
        double dy = to.MinY - from.MinY;

        var targets = new Dictionary<uint, RectD>();
        foreach (var (id, rect) in before)
        {
            if (id == anchor) continue;
            var target = rect.OffsetBy(dx, dy);
            if (current[id].Origin != target.Origin)
                targets[id] = target;
        }

        var yielded = new List<uint>();
        while (true)
        {
            uint? blocked = null;
            foreach (var (id, target) in targets.OrderBy(kv => kv.Key))
            {
                bool hits = false;
                foreach (var kv in current)
                {
                    if (kv.Key != id && !targets.ContainsKey(kv.Key) && Overlaps(kv.Value, target))
                    {
                        hits = true;
                        break;
                    }
                }
                if (!hits)
                {
                    foreach (var kv in targets)
                    {
                        if (kv.Key != id && Overlaps(kv.Value, target))
                        {
                            hits = true;
                            break;
                        }
                    }
                }
                if (!hits)
                {
                    foreach (var s in snug)
                    {
                        if (s.Width > 0 && s.Height > 0 && Overlaps(s, target))
                        {
                            hits = true;
                            break;
                        }
                    }
                }
                if (hits)
                {
                    blocked = id;
                    break;
                }
            }

            if (blocked is not { } b) break;
            targets.Remove(b);
            yielded.Add(b);
        }

        return new DisplayDrift(
            targets.ToDictionary(kv => kv.Key, kv => kv.Value.Origin),
            yielded);
    }

    public static bool Overlaps(RectD a, RectD b)
    {
        double left = Math.Max(a.MinX, b.MinX);
        double right = Math.Min(a.MaxX, b.MaxX);
        double top = Math.Max(a.MinY, b.MinY);
        double bottom = Math.Min(a.MaxY, b.MaxY);
        return right > left && bottom > top;
    }

    /// <summary>
    /// Shifts remembered window frames by the translation of the display that held their center.
    /// </summary>
    public static Dictionary<WindowKey, RectD> Following(
        IReadOnlyDictionary<WindowKey, RectD> windows,
        IReadOnlyDictionary<uint, RectD> from,
        IReadOnlyDictionary<uint, RectD> to)
    {
        var moved = new List<(RectD Was, double Dx, double Dy)>();
        foreach (var (id, was) in from)
        {
            if (was.Width <= 0 || was.Height <= 0) continue;
            if (!to.TryGetValue(id, out var now) || now.Origin == was.Origin) continue;
            moved.Add((was, now.MinX - was.MinX, now.MinY - was.MinY));
        }

        if (moved.Count == 0)
            return new Dictionary<WindowKey, RectD>(windows);

        var result = new Dictionary<WindowKey, RectD>(windows.Count);
        foreach (var (key, frame) in windows)
        {
            var center = frame.Center;
            bool shifted = false;
            foreach (var (was, dx, dy) in moved)
            {
                if (center.X >= was.MinX && center.X < was.MaxX &&
                    center.Y >= was.MinY && center.Y < was.MaxY)
                {
                    result[key] = frame.OffsetBy(dx, dy);
                    shifted = true;
                    break;
                }
            }
            if (!shifted)
                result[key] = frame;
        }

        return result;
    }

    public static Dictionary<WindowKey, RectD> FilterOutDisplay(
        IReadOnlyDictionary<WindowKey, RectD> windows,
        RectD screenBounds)
    {
        var filtered = new Dictionary<WindowKey, RectD>(windows.Count);
        foreach (var kv in windows)
        {
            if (!screenBounds.Contains(kv.Value.Center))
                filtered[kv.Key] = kv.Value;
        }
        return filtered;
    }
}

internal sealed record TopologySurroundings(
    Dictionary<WindowKey, RectD> Windows,
    IReadOnlyList<OtherDisplay> Others,
    IReadOnlyDictionary<uint, RectD> Snug);

internal static class TopologySettler
{
    internal const double TopologySettle = 1.0;

    public static async Task<TopologySurroundings> CaptureSurroundingsAsync(
        DeskEnvironment env,
        string beforeWhat,
        IReadOnlyDictionary<uint, RectD> knownSnug)
    {
        var others = env.Displays.OtherDisplays();
        Log.Info($"{beforeWhat}前别的屏：{(others.Count == 0 ? "没有" : string.Join("、", others.Select(o => $"{o.FriendlyName} {o.Mode}")))}");
        var snug = new Dictionary<uint, RectD>(knownSnug);
        foreach (var (id, bounds) in env.Displays.ActiveSnugDisplayBounds())
            snug.TryAdd(id, bounds);
        return new TopologySurroundings(await env.Windows.SnapshotAsync(), others, snug);
    }

    public static async Task SettleAsync(
        DeskEnvironment env,
        TopologySurroundings before,
        string afterWhat,
        bool permanently,
        Action? onTopologyChanging,
        Func<IReadOnlyList<RectD>> activeSnugBounds,
        WindowKey? singleExcept = null,
        IReadOnlySet<WindowKey>? extraExcludedWindows = null)
    {
        await env.Timeline.SleepAsync(TopologySettle);
        var nowMap = env.Displays.OtherDisplays().ToDictionary(o => o.DisplayId, o => o.Mode);
        var drifted = new List<(OtherDisplay Was, DisplayModeInfo Now)>();
        foreach (var was in before.Others)
        {
            if (!nowMap.TryGetValue(was.DisplayId, out var cur))
                Log.Warn($"{afterWhat}后原显示器 {was.FriendlyName} 不在活动桌面中");
            else if (!cur.IsSameAs(was.Mode))
                drifted.Add((was, cur));
        }

        if (drifted.Count > 0)
        {
            Log.Info($"{afterWhat}时系统改变了其它屏幕模式，恢复中");
            onTopologyChanging?.Invoke();
            foreach (var (was, _) in drifted)
                await env.Displays.SetModeAsync(was.DisplayId, was.Mode, permanently);
            await env.Timeline.SleepAsync(TopologySettle);
        }

        await RestorePositionsAsync(env, before, afterWhat, onTopologyChanging, activeSnugBounds);

        var wasBounds = new Dictionary<uint, RectD>();
        foreach (var o in before.Others)
            wasBounds.TryAdd(o.DisplayId, o.Bounds);
        var nowBounds = new Dictionary<uint, RectD>();
        foreach (var o in env.Displays.OtherDisplays())
            nowBounds.TryAdd(o.DisplayId, o.Bounds);
        foreach (var (id, bounds) in before.Snug)
        {
            wasBounds[id] = bounds;
            if (env.Displays.BoundsOf(id) is { } currentBounds)
                nowBounds[id] = currentBounds;
        }

        var windows = ScreenSet.Following(before.Windows, wasBounds, nowBounds);
        if (extraExcludedWindows is { Count: > 0 })
        {
            foreach (var ex in extraExcludedWindows)
                windows.Remove(ex);
        }
        await env.Windows.RestoreAsync(windows, singleExcept);
    }

    private static async Task RestorePositionsAsync(
        DeskEnvironment env,
        TopologySurroundings before,
        string afterWhat,
        Action? onTopologyChanging,
        Func<IReadOnlyList<RectD>> activeSnugBounds)
    {
        var others = env.Displays.OtherDisplays();
        var drift = ScreenSet.Drift(before.Others, others, activeSnugBounds());
        var names = new Dictionary<uint, string>();
        var nowOrigins = new Dictionary<uint, PointD>();
        foreach (var o in others)
        {
            names.TryAdd(o.DisplayId, o.FriendlyName);
            nowOrigins.TryAdd(o.DisplayId, o.Bounds.Origin);
        }

        if (drift.Yielded.Count > 0)
        {
            var yieldedNames = string.Join("、", drift.Yielded.Select(id => names.TryGetValue(id, out var n) ? n : $"#{id}"));
            Log.Info($"{afterWhat}时系统挪了 {yieldedNames}，摆回去会和别的屏叠上（在给 Snug 的屏让地方），不摆");
        }
        if (drift.Moves.Count == 0) return;

        var detail = string.Join("、", drift.Moves.OrderBy(kv => kv.Key).Select(kv =>
        {
            var name = names.TryGetValue(kv.Key, out var n) ? n : $"#{kv.Key}";
            var cur = nowOrigins.TryGetValue(kv.Key, out var pt) ? pt : PointD.Zero;
            return $"{name} ({(int)cur.X},{(int)cur.Y}) -> ({(int)kv.Value.X},{(int)kv.Value.Y})";
        }));
        Log.Info($"{afterWhat}时系统把别的屏摆到了给这组屏幕记的位置，摆回{afterWhat}前的相对位置（{detail}）");
        onTopologyChanging?.Invoke();
        if (await env.Displays.PlaceDisplaysAsync(drift.Moves))
            await env.Timeline.SleepAsync(TopologySettle);
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using SnugWin.Core.Config;
using SnugWin.Core.Persistence;
using SnugWin.Core.Support;

namespace SnugWin.Core.PhoneScreen;

public sealed class DeskSet
{
    private readonly DeskEnvironment _env;
    private readonly SerialLane _lane = new();
    private readonly Dictionary<string, PhoneDesk> _desks = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DeskTicket> _switchTickets = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<ScreenWish> _wishes = new();
    private volatile bool _remote;
    private PendingBatchRetiring? _pendingBatchRetiring;
    private bool _batchPersistOwed;
    private bool _batchSettling;

    public event Action? StateChanged;
    public event Action<DeskGone>? Gone;
    public event Action? TopologyChanging;

    public Func<string, Task>? ClearPanelsAsync
    {
        get => _env.ClearPanelsAsync;
        set => _env.ClearPanelsAsync = value;
    }

    public IReadOnlyList<ScreenWish> Wishes => _wishes;
    public ZoomSteps DefaultZoom => _env.DefaultZoom;

    public DeskSet(
        IPhoneDisplays displays,
        IWindowControl windows,
        IAppControl apps,
        SnugPaths paths,
        ITimeline? timeline = null,
        int defaultZoom = 2)
        : this(
            displays,
            windows,
            apps,
            paths,
            new ZoomSteps(Phone: defaultZoom, Tablet: ZoomSteps.DefaultTablet),
            timeline)
    {
    }

    public DeskSet(
        IPhoneDisplays displays,
        IWindowControl windows,
        IAppControl apps,
        SnugPaths paths,
        ZoomSteps defaultZoom,
        ITimeline? timeline = null)
    {
        _env = new DeskEnvironment(
            displays,
            windows,
            apps,
            timeline ?? new SystemTimeline(),
            paths,
            defaultZoom) { CheckAllReturns = CheckReturns };
    }

    public PhoneDeskState? StateOf(string screenId) =>
        _desks.TryGetValue(screenId, out var desk) ? desk.State : null;

    public IReadOnlyDictionary<string, PhoneDeskState> AllStates =>
        _desks.ToDictionary(kv => kv.Key, kv => kv.Value.State, StringComparer.OrdinalIgnoreCase);

    public bool IsAnyReady => _desks.Values.Any(d => d.State.ScreenPhase == PhoneScreenPhase.Ready);
    public bool IsAnyTouchReady => _desks.Values.Any(d => d.Behavior == ScreenBehavior.Touch && d.State.ScreenPhase == PhoneScreenPhase.Ready);
    public bool HasAnyDismissedTouch => _desks.Values.Any(d => d.Behavior == ScreenBehavior.Touch && d.State.Dismissed);

    public string StatusSummary(bool connected, bool inEpisode, bool bannerScaleWarning, string? unseenRemote)
    {
        if (_desks.Values.FirstOrDefault(d => d.State.SettlementFailed) is { } failed)
            return $"「{failed.ScreenName}」布局整理失败，请关闭该屏幕后重新启用";
        if (unseenRemote is not null) return $"重新连接 {unseenRemote} 以识别新屏幕";
        int Count(PhoneScreenPhase phase) => _desks.Values.Count(d => d.State.ScreenPhase == phase);
        int ready = Count(PhoneScreenPhase.Ready);
        if (ready == 1) return connected ? "远程中（虚拟屏已就绪）" : "虚拟屏就绪";
        if (ready > 1) return connected ? $"远程中（{ready} 块屏就绪）" : $"{ready} 块屏就绪";
        if (Count(PhoneScreenPhase.Preparing) > 0) return "正在创建虚拟屏...";
        if (Count(PhoneScreenPhase.Failed) > 0) return "建屏失败（重试中）";
        int suspended = Count(PhoneScreenPhase.Suspended);
        if (suspended > 0) return $"远程中（{suspended} 块屏等待显示布局恢复）";
        if (bannerScaleWarning) return "撤屏后 Windows 通知缩放可能异常，请检查通知是否被裁切";
        if (HasAnyDismissedTouch && inEpisode) return "远程中（已退出触屏）";
        return connected ? "远程中" : "待机中";
    }

    public PhoneDesk? DeskOfDisplay(uint displayId) =>
        _desks.Values.FirstOrDefault(d => d.State.DisplayId == displayId);

    public PhoneDesk? DeskForScreen(string? screenId)
    {
        if (!string.IsNullOrWhiteSpace(screenId) && _desks.TryGetValue(screenId, out var exact))
            return exact;
        return _desks.Values.FirstOrDefault(d => d.Behavior == ScreenBehavior.Touch) ?? _desks.Values.FirstOrDefault();
    }

    public void SetWishes(IReadOnlyList<ScreenWish> nextWishes)
    {
        _wishes.Clear();
        _wishes.AddRange(nextWishes);

        var nextById = nextWishes.ToDictionary(w => w.Id, StringComparer.OrdinalIgnoreCase);
        var toRemove = _desks.Keys
            .Where(id => !nextById.ContainsKey(id))
            .OrderBy(id => id, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var leaving = new List<PhoneDesk>();
        foreach (string id in toRemove)
        {
            if (_desks.TryGetValue(id, out var dead))
            {
                _switchTickets.Remove(id);
                _desks.Remove(id);
                dead.PrepareForShutdown();
                leaving.Add(dead);
            }
        }

        if (leaving.Count > 0)
            _ = _lane.Run(() => RetireDesksBatchAsync(leaving));

        bool needsModeReconcile = false;
        foreach (var wish in nextWishes)
        {
            if (_desks.TryGetValue(wish.Id, out var existing))
            {
                existing.UpdateWishMetadata(wish.Name, wish.Fit, wish.ZoomGroup, wish.Prepared);
                if (existing.Behavior != wish.Behavior)
                {
                    // Abort slow window-wait polling immediately and show "正在切换" synchronously
                    existing.SetWantedFlag(false);
                    if (!_switchTickets.ContainsKey(wish.Id))
                        _switchTickets[wish.Id] = existing.BeginTicket(new DeskWork(DeskWorkKind.Switching, SwitchingTo: wish.Behavior));
                    needsModeReconcile = true;
                    continue;
                }

                if (_switchTickets.Remove(wish.Id, out var cancelled))
                    existing.CancelTicket(cancelled);
                existing.SetWanted(true);
            }
            else
            {
                var desk = new PhoneDesk(
                    _env.Displays,
                    _env.Windows,
                    _env.Apps,
                    _env.Paths,
                    _env.Timeline,
                    _env.DefaultZoom.Phone,
                    wish.Fit,
                    screenId: wish.Id,
                    screenName: wish.Name,
                    behavior: wish.Behavior,
                    sharedLane: _lane,
                    prepared: wish.Prepared,
                    sharedEnv: _env,
                    zoomGroup: wish.ZoomGroup,
                    activeSnugProvider: () => CollectAllActiveSnugDisplayBounds(),
                    onBeforeAddScreen: AbandonPendingBatchRetiring);
                desk.StateChanged += _ => StateChanged?.Invoke();
                desk.Gone += g => Gone?.Invoke(g);
                desk.TopologyChanging += () => TopologyChanging?.Invoke();
                desk.SetRemote(_remote);
                desk.SetWanted(true);
                _desks[wish.Id] = desk;
            }
        }

        if (needsModeReconcile)
            _ = _lane.Run(ReconcileSwitchesAsync);

        StateChanged?.Invoke();
    }

    private async Task ReconcileSwitchesAsync()
    {
        await Task.Yield();

        var target = _wishes.ToList();
        foreach (var wish in target)
        {
            if (!_desks.TryGetValue(wish.Id, out var desk) || desk.Behavior == wish.Behavior)
                continue;

            DeskTicket? ticket = _switchTickets.Remove(wish.Id, out var popped) ? popped : null;
            await desk.SwitchModeAsync(
                wish.Behavior,
                wish.ZoomGroup,
                () =>
                {
                    var latest = _wishes.FirstOrDefault(w => string.Equals(w.Id, wish.Id, StringComparison.OrdinalIgnoreCase));
                    if (latest is null || latest.Behavior == desk.Behavior)
                    {
                        if (latest is not null && !desk.Wanted)
                            desk.SetWantedFlag(true);
                        return false;
                    }
                    return true;
                },
                ticket);
        }
    }

    public void SetRemote(bool on)
    {
        bool wasRemote = _remote;
        _remote = on;
        foreach (var desk in _desks.Values)
        {
            if (!wasRemote && on)
                desk.ResetCircuitBreaker();
            desk.SetRemote(on);
        }
        if (wasRemote && !on)
        {
            foreach (var desk in _desks.Values)
                desk.DismissNotice();
            _ = _lane.Run(EndSessionAsync);
            SettleDisplays();
        }
    }

    private async Task EndSessionAsync()
    {
        await Task.Yield();
        if (_remote) return;
        foreach (var wish in _wishes.ToList())
        {
            if (_remote) return;
            if (!wish.Prepared || wish.IsMain) continue;
            if (!_desks.TryGetValue(wish.Id, out var desk)) continue;
            await desk.EndSessionKeepScreenAsync();
        }
        if (_remote) return;
        foreach (var desk in _desks.Values.ToList())
            desk.DismissNotice();
    }

    public void ResetCircuitBreaker()
    {
        foreach (var desk in _desks.Values)
            desk.ResetCircuitBreaker();
    }

    public void SetDefaultZoom(int steps) => SetDefaultZoom(steps, ZoomGroup.Phone);

    public void SetDefaultZoom(int steps, ZoomGroup group)
    {
        _env.DefaultZoom = _env.DefaultZoom.With(group, steps);
        if (_env.ZoomBook.Forget(group))
            _env.SaveZoomBook();
    }

    public void Recover()
    {
        _ = _lane.Run(async () =>
        {
            foreach (var desk in _desks.Values.ToList())
                await desk.RecoverOwnLeftoversAsync();

            var handled = _desks.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var id in _env.Paths.EnumeratePendingScreenIds())
            {
                if (handled.Contains(id)) continue;
                await DesktopDesk.RecoverFileAsync(_env, _env.Paths.BroughtFileForScreen(id));
                var ledger = new RestoreRecordStore<PhoneRecord>(_env.Paths.RecordFileForScreen(id));
                _ = await DeskCore.PutBackLeftoverFromLedgerAsync(_env, ledger);
            }
        });
    }

    public void VerifyPlacement()
    {
        foreach (var desk in _desks.Values)
            desk.VerifyPlacement();
    }

    /// <summary>
    /// On remote disconnect (entering reconnect grace), immediately restore windows on non-main
    /// virtual screens back to the physical desktop while keeping displays online for fast reconnect.
    /// </summary>
    public void ReturnWindowsOnInterrupt()
    {
        _ = _lane.Run(async () =>
        {
            foreach (var wish in _wishes.ToList())
            {
                if (wish.IsMain) continue;
                if (!_desks.TryGetValue(wish.Id, out var desk)) continue;
                if (desk.State.Placed is null && desk.State.Brought.Count == 0) continue;
                await desk.ReturnWindowsOnInterruptAsync();
            }
        });
    }

    /// <summary>
    /// Safety net: if no remote session is active, reclaim any windows left placed or brought
    /// on non-main prepared virtual screens back to the physical desktop so nothing gets stranded.
    /// </summary>
    public void ReclaimIdlePreparedScreens()
    {
        if (_remote) return;
        bool anyStranded = false;
        foreach (var wish in _wishes)
        {
            if (!wish.Prepared || wish.IsMain) continue;
            if (_desks.TryGetValue(wish.Id, out var desk)
                && (desk.State.Placed is not null || desk.State.Brought.Count > 0)
                && desk.State.Work is null)
            {
                anyStranded = true;
                break;
            }
        }
        if (anyStranded)
            _ = _lane.Run(EndSessionAsync);
    }

    public void CheckReturns()
    {
        if (_env.LeftBehind.Entries.Count == 0 && !_desks.Values.Any(d => d.Mode is TouchDesk { WatchesReplacement: true }))
            return;
        var desks = _desks.Values.ToArray();
        _ = _lane.RunCoalesced(() => CheckReturnsAsync(_env, desks, IsResidentDesk));
    }

    internal static async Task CheckReturnsAsync(DeskEnvironment env, PhoneDesk[] desks, Func<string, bool> isResident)
    {
        bool Busy(WindowKey key) => desks.Any(d => d.State.Quitting.Contains(key.Pid) || d.State.Closing.Contains(key));
        bool IdleResident(PhoneDesk desk) => !desk.Remote && isResident(desk.ScreenId);
        bool Working() => desks.Any(d => d.State.Work is not null);
        if (Working()) return;

        // A retired or unresponsive screen can still own a pending restoration on disk.
        var claimed = desks.SelectMany(d => d.Mode.Held).ToHashSet();
        foreach (string id in env.Paths.EnumeratePendingScreenIds())
        {
            if (new RestoreRecordStore<PhoneRecord>(env.Paths.RecordFileForScreen(id)).Pending() is { } pending)
                claimed.Add(pending.Window);
            if (new JsonFileStore<List<PhoneRecord>>(env.Paths.BroughtFileForScreen(id)).LoadOrQuarantine() is { } brought)
                claimed.UnionWith(brought.Select(r => r.Window));
        }

        foreach (var desk in desks)
        {
            if (desk.Mode is not TouchDesk { WatchesReplacement: true } touch) continue;
            if (IdleResident(desk))
            {
                touch.StopWatchingReplacement();
                continue;
            }
            var next = await touch.NextReplacementAsync(claimed, Busy);
            if (next is null || IdleResident(desk) || Working() || Busy(next.Key)) continue;
            Log.Info($"{next.AppName} 换了个窗口，接着放上触摸屏：{next.Label}");
            await touch.PlaceOnItsOwnAsync(next);
            claimed.UnionWith(touch.Held);
        }

        if (env.LeftBehind.Entries.Count == 0 || Working()) return;
        env.LeftBehind.Prune(DateTimeOffset.Now);
        await RepayAppWideZoomAsync(env, Busy);
        var appIds = env.LeftBehind.Entries.Select(e => e.Record.AppId).OfType<string>().Distinct();
        foreach (var appId in appIds)
        {
            foreach (int pid in await env.Apps.PidsAsync(appId))
            {
                var frames = await env.Windows.FramesAsync(pid);
                var candidates = frames.Where(kv => !claimed.Contains(kv.Key) && !Busy(kv.Key)
                    && env.LeftBehind.Awaits(appId, kv.Key, kv.Value.Size)).ToDictionary();
                if (candidates.Count == 0) continue;
                foreach (var win in await env.Windows.ShownWindowsAsync(pid))
                {
                    if (!candidates.TryGetValue(win.Key, out var frame) || Busy(win.Key)) continue;
                    if (env.LeftBehind.Match(win, frame) is not { } idx) continue;
                    if (Working()) return;
                    foreach (var desk in desks)
                    {
                        if (!desk.Remote || desk.Mode is not TouchDesk { AwaitsReturn: true } target
                            || desk.State.DisplayId is not { } id || env.Displays.BoundsOf(id)?.Contains(frame.Center) != true)
                            continue;
                        await target.PlaceOnItsOwnAsync(win);
                        return;
                    }
                    await RestoreReturnedAsync(env, idx, win, Busy);
                    return;
                }
            }
        }
    }

    private static async Task RestoreReturnedAsync(DeskEnvironment env, int index, WindowInfo window, Func<WindowKey, bool> busy)
    {
        var entry = env.LeftBehind.Entries[index];
        var owed = entry.ReturnedAs(window.Key);
        if (owed.Zoom != 0)
        {
            if (!await env.Windows.ZoomAsync(window.Key, -owed.Zoom)) return;
            entry.Record.Zoom = 0;
            env.SaveLeftBehind();
        }
        if (await env.Windows.LookAsync(window.Key) is { FullScreen: true } && !busy(window.Key))
            await env.Windows.SetFullScreenAsync(window.Key, false);
        if (busy(window.Key) || await env.Windows.MoveAsync(window.Key, owed.Original) is not { } got) return;
        string how = entry.Record.Window == window.Key ? "同一个窗口" : "换了编号，大小是 Snug 铺成的";
        env.LeftBehind.RemoveAt(index);
        env.SaveLeftBehind();
        Log.Info($"{window.Label}（窗口 {window.Key.Handle}，{how}）回来了，放回原位 {got.Short}");
    }

    private static async Task RepayAppWideZoomAsync(DeskEnvironment env, Func<WindowKey, bool> busy)
    {
        bool changed = false;
        foreach (var e in env.LeftBehind.Entries)
        {
            if (e.Scope != ZoomScope.App || e.Record.Zoom == 0) continue;
            if (await env.Apps.IsRunningAsync(e.Record.Window.Pid) && !await DeskCore.RepayAppZoomAsync(env, e.Record, busy))
                continue;
            e.Record.Zoom = 0;
            changed = true;
        }
        if (changed) env.SaveLeftBehind();
    }

    public void SettleDisplays()
    {
        foreach (var desk in _desks.Values)
            desk.SettleDisplays();

        if ((_pendingBatchRetiring is null && !_batchPersistOwed) || _batchSettling)
            return;

        _batchSettling = true;
        _ = _lane.Run(async () =>
        {
            try
            {
                if (_pendingBatchRetiring is { } r)
                {
                    if (r.DisplayIds.Any(_env.Displays.IsOnline)) return;
                    _pendingBatchRetiring = null;
                    Log.Info($"撤掉的屏 {string.Join("、", r.DisplayIds.Select(id => $"#{id}"))} 下线了");
                    await SettleBatchTopologyAsync(r.Before, "撤屏", r.Permanently);
                }

                if (!_batchPersistOwed || _remote || _desks.Values.Any(d => d.ActiveDisplay is not null && !IsResidentDesk(d.ScreenId)))
                    return;
                var others = _env.Displays.OtherDisplays();
                if (others.Any(o => o.Asleep)) return;
                _batchPersistOwed = false;
                foreach (var other in others)
                    await _env.Displays.SetModeAsync(other.DisplayId, other.Mode, permanently: true);
            }
            finally
            {
                _batchSettling = false;
            }
        });
    }

    public void DisplaysChanged()
    {
        foreach (var desk in _desks.Values)
            desk.DisplaysChanged();
    }

    public void ShowList(string? screenId = null) => DeskForScreen(screenId)?.ShowList();
    public void ReturnToPlaced(string? screenId = null) => DeskForScreen(screenId)?.ReturnToPlaced();
    public void PutBack(string? screenId = null) => DeskForScreen(screenId)?.PutBack();
    public void PutBackBrought(string screenId, WindowKey key) => DeskForScreen(screenId)?.PutBackBrought(key);
    public void Zoom(string screenId, int delta) => DeskForScreen(screenId)?.Zoom(delta);
    public void Open(string screenId, AppInfo app) => DeskForScreen(screenId)?.Open(app);
    public void NewWindow(string screenId, RunningApp app) => DeskForScreen(screenId)?.NewWindow(app);
    public void Close(string screenId, WindowInfo window) => DeskForScreen(screenId)?.Close(window);
    public void DismissScreen(string screenId) => DeskForScreen(screenId)?.DismissScreen();
    public void DismissNotice(string screenId) => DeskForScreen(screenId)?.DismissNotice();

    public void Focus(string screenId, WindowInfo window)
    {
        if (!_desks.TryGetValue(screenId, out var desk)) return;
        if (desk.State.Quitting.Contains(window.Key.Pid) || desk.State.Closing.Contains(window.Key))
        {
            Log.Info($"{window.AppName} 正在退出或关窗口，不切换到 {window.Label}");
            return;
        }
        desk.DismissNotice();
        _ = _lane.Run(async () =>
        {
            if (!await desk.FocusAsync(window))
            {
                Log.Info($"切换到 {window.Label}：已不在屏（{screenId}）上，改成放过来");
                Pull(screenId, window);
            }
        });
    }

    public void ReenterAllDismissedTouch()
    {
        foreach (var desk in _desks.Values.Where(d => d.Behavior == ScreenBehavior.Touch && d.State.Dismissed))
            desk.ReenterScreen();
    }

    public void ReenterScreen(string? screenId = null)
    {
        if (screenId is not null)
        {
            DeskForScreen(screenId)?.ReenterScreen();
            return;
        }
        ReenterAllDismissedTouch();
    }

    public void Pull(string targetScreenId, WindowInfo window)
    {
        var target = DeskForScreen(targetScreenId);
        if (target is null) return;

        PhoneDesk? lender = null;
        bool released = false;
        DeskHandover? FindHandover(WindowKey key)
        {
            foreach (var other in _desks.Values)
            {
                if (ReferenceEquals(other, target)) continue;
                if (other.Lend(key) is { } h)
                {
                    lender = other;
                    return new DeskHandover(h.Record, () =>
                    {
                        released = true;
                        h.Release();
                    });
                }
            }
            return null;
        }

        target.PullWithHandover(window, FindHandover, afterHandoverAsync: async () =>
        {
            if (released && lender is not null)
                await lender.MatchWidthAsync();
        });
    }

    public async void Quit(string screenId, RunningApp app)
    {
        foreach (var desk in _desks.Values)
        {
            if (desk.PlacedWindowKey is { } k && k.Pid == app.Pid && !string.Equals(desk.ScreenId, screenId, StringComparison.OrdinalIgnoreCase))
                await desk.ReturnWindowIfPlacedAsync(app.Pid).ConfigureAwait(false);
            await desk.ReturnBroughtIfPidAsync(app.Pid).ConfigureAwait(false);
        }
        DeskForScreen(screenId)?.Quit(app);
    }

    public void ForceQuit(string screenId, int pid, string appName) =>
        DeskForScreen(screenId)?.ForceQuit(pid, appName);

    public void ClosePlaced(ulong windowHandle)
    {
        foreach (var desk in _desks.Values)
        {
            if (desk.PlacedWindowKey?.Handle == windowHandle)
            {
                desk.ClosePlaced(windowHandle);
                return;
            }
        }
    }

    public async Task ShutdownAsync()
    {
        var leaving = _desks.Values
            .OrderBy(d => d.ScreenId, StringComparer.OrdinalIgnoreCase)
            .ToList();
        _desks.Clear();
        _wishes.Clear();
        _switchTickets.Clear();
        foreach (var desk in leaving)
            desk.PrepareForShutdown();

        if (leaving.Count > 0)
            await _lane.Run(() => RetireDesksBatchAsync(leaving)).ConfigureAwait(false);
        await _lane.DrainAsync().ConfigureAwait(false);
    }

    private async Task RetireDesksBatchAsync(IReadOnlyList<PhoneDesk> leaving)
    {
        foreach (var desk in leaving)
            await desk.VacateForRemovalAsync();

        var toRetire = new List<(PhoneDesk Desk, uint Id, double BornAt)>();
        foreach (var desk in leaving)
        {
            if (desk.ActiveDisplay is { } active)
                toRetire.Add((desk, active.Id, active.BornAt));
        }

        if (toRetire.Count > 0)
        {
            double maxWait = 0;
            foreach (var (_, _, bornAt) in toRetire)
            {
                double remaining = PhoneScreenSpec.MinimumLifetime.TotalSeconds - (_env.Timeline.Now - bornAt);
                if (remaining > maxWait) maxWait = remaining;
            }
            if (maxWait > 0)
                await _env.Timeline.SleepAsync(maxWait);

            var before = await TopologySettler.CaptureSurroundingsAsync(
                _env,
                "撤屏",
                CollectAllActiveSnugDisplayBounds(leaving));
            TopologyChanging?.Invoke();

            var filteredWindows = new Dictionary<WindowKey, RectD>(before.Windows);
            var retiredIds = new List<uint>(toRetire.Count);
            bool allOffline = true;

            foreach (var (desk, displayId, _) in toRetire)
            {
                // Use the pre-retirement snapshot bounds rather than live BoundsOf(displayId),
                // because retiring earlier displays can shift the remaining screens' coordinates.
                if (before.Snug.TryGetValue(displayId, out var screen))
                    filteredWindows = ScreenSet.FilterOutDisplay(filteredWindows, screen);
                if (!await _env.Displays.RetireAsync(displayId))
                    allOffline = false;
                desk.ClearActiveDisplayAfterRetire();
                retiredIds.Add(displayId);
            }

            before = before with { Windows = filteredWindows };
            if (_remote) _batchPersistOwed = true;

            string listText = string.Join("、", retiredIds.Select(id => $"#{id}"));
            if (allOffline)
            {
                await SettleBatchTopologyAsync(before, "撤屏", permanently: !_remote);
                Log.Info($"已撤掉手机屏 {listText}");
            }
            else
            {
                _pendingBatchRetiring = new PendingBatchRetiring(retiredIds, before, Permanently: !_remote);
                Log.Info($"手机屏 {listText} 尚未下线，稍后自动善后");
            }
        }

        foreach (var desk in leaving)
            desk.FinalizeRemovedState();
    }

    private Task SettleBatchTopologyAsync(TopologySurroundings before, string afterWhat, bool permanently)
    {
        var extraExcluded = _desks.Values
            .Select(d => d.PlacedWindowKey)
            .Where(k => k is not null)
            .Select(k => k!.Value)
            .ToHashSet();
        return TopologySettler.SettleAsync(
            _env,
            before,
            afterWhat,
            permanently,
            () => TopologyChanging?.Invoke(),
            CollectAllActiveSnugBounds,
            extraExcludedWindows: extraExcluded);
    }

    private void AbandonPendingBatchRetiring()
    {
        if (_pendingBatchRetiring is not { } old) return;
        _pendingBatchRetiring = null;
        string listText = string.Join("、", old.DisplayIds.Select(id => $"#{id}"));
        Log.Warn($"撤掉的屏 {listText} 还没下线就又要加屏，不再等：它们下线时被挪动的窗口、被拨动的屏不会按撤屏前的样子放回");
    }

    private bool IsResidentDesk(string screenId) =>
        _wishes.Any(w => string.Equals(w.Id, screenId, StringComparison.OrdinalIgnoreCase) && (w.IsMain || w.Prepared));

    private IReadOnlyDictionary<uint, RectD> CollectAllActiveSnugDisplayBounds(IEnumerable<PhoneDesk>? extraDesks = null)
    {
        var map = new Dictionary<uint, RectD>();
        foreach (var (id, bounds) in _env.Displays.ActiveSnugDisplayBounds())
            map.TryAdd(id, bounds);
        foreach (var desk in _desks.Values)
        {
            if (desk.ActiveDisplay is { } active && _env.Displays.BoundsOf(active.Id) is { } bounds)
                map.TryAdd(active.Id, bounds);
        }
        if (extraDesks is not null)
        {
            foreach (var desk in extraDesks)
            {
                if (desk.ActiveDisplay is { } active && _env.Displays.BoundsOf(active.Id) is { } bounds)
                    map.TryAdd(active.Id, bounds);
            }
        }
        return map;
    }

    private IReadOnlyList<RectD> CollectAllActiveSnugBounds()
    {
        var result = new List<RectD>();
        foreach (var rect in _env.Displays.ActiveSnugBounds())
        {
            if (!result.Contains(rect))
                result.Add(rect);
        }
        foreach (var rect in CollectAllActiveSnugDisplayBounds().Values)
        {
            if (!result.Contains(rect))
                result.Add(rect);
        }
        return result;
    }

    private sealed record PendingBatchRetiring(
        IReadOnlyList<uint> DisplayIds,
        TopologySurroundings Before,
        bool Permanently);

    internal async Task IdleAsync()
    {
        await _lane.DrainAsync();
        foreach (var desk in _desks.Values.ToList())
            await desk.IdleAsync();
        await _lane.DrainAsync();
    }
}

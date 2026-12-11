using System;
using System.Diagnostics;

namespace SnugWin.Windows.Sensing;

/// <summary>
/// Throttles off-screen wake attempts for UU's hidden Qt home window and suppresses
/// further wakes for the rest of the session after consecutive failed reads.
/// </summary>
internal sealed class ControllerWakeGate
{
    public static readonly TimeSpan DefaultInterval = TimeSpan.FromSeconds(10);
    public const int DefaultMaxConsecutiveFailures = 2;

    private static readonly long ClockOrigin = Stopwatch.GetTimestamp();

    private readonly object _gate = new();
    private readonly TimeSpan _interval;
    private readonly int _maxConsecutiveFailures;
    private readonly Func<TimeSpan> _monotonicNow;

    private int? _sessionPid;
    private TimeSpan? _lastAttemptAt;
    private int _consecutiveFailures;
    private bool _suppressedLogged;

    public ControllerWakeGate(
        TimeSpan? interval = null,
        int maxConsecutiveFailures = DefaultMaxConsecutiveFailures,
        Func<TimeSpan>? monotonicNow = null)
    {
        var resolvedInterval = interval ?? DefaultInterval;
        _interval = resolvedInterval < TimeSpan.Zero ? TimeSpan.Zero : resolvedInterval;
        _maxConsecutiveFailures = Math.Max(1, maxConsecutiveFailures);
        _monotonicNow = monotonicNow ?? (() => Stopwatch.GetElapsedTime(ClockOrigin));
    }

    public void ObserveState(int? clientPid, bool sessionActive, bool hasControllerNames)
    {
        lock (_gate)
        {
            if (!sessionActive || clientPid is null || _sessionPid != clientPid || hasControllerNames)
            {
                ResetLocked(sessionActive ? clientPid : null);
            }
        }
    }

    public bool TryBeginWake(int clientPid) => TryBeginWakeAt(clientPid, _monotonicNow());

    internal bool TryBeginWakeAt(int clientPid, TimeSpan now)
    {
        lock (_gate)
        {
            if (_sessionPid != clientPid)
                ResetLocked(clientPid);

            if (_consecutiveFailures >= _maxConsecutiveFailures)
                return false;

            if (_lastAttemptAt is { } last && now - last < _interval)
                return false;

            _lastAttemptAt = now;
            return true;
        }
    }

    public void RecordOutcome(int clientPid, bool succeeded, out bool justSuppressed)
    {
        lock (_gate)
        {
            if (_sessionPid != clientPid)
            {
                justSuppressed = false;
                return;
            }

            if (succeeded)
            {
                _consecutiveFailures = 0;
                _suppressedLogged = false;
                justSuppressed = false;
                return;
            }

            _consecutiveFailures++;
            if (_consecutiveFailures >= _maxConsecutiveFailures && !_suppressedLogged)
            {
                _suppressedLogged = true;
                justSuppressed = true;
                return;
            }

            justSuppressed = false;
        }
    }

    private void ResetLocked(int? sessionPid)
    {
        _sessionPid = sessionPid;
        _lastAttemptAt = null;
        _consecutiveFailures = 0;
        _suppressedLogged = false;
    }
}

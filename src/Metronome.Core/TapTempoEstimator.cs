using System;
using System.Collections.Generic;
using System.Linq;

namespace Metronome.Core;

/// <summary>
/// Tap-tempo estimation: BPM is the median of the last valid tap intervals.
/// Taps closer than <see cref="MinIntervalSeconds"/> are ignored as glitches;
/// after <see cref="ResetGapSeconds"/> of inactivity the history restarts.
/// </summary>
public sealed class TapTempoEstimator
{
    public const double MinIntervalSeconds = 60.0 / MetronomeSettings.MaxBpm; // 0.2 s
    public const double MaxIntervalSeconds = 60.0 / MetronomeSettings.MinBpm; // 3.0 s
    public const double ResetGapSeconds = 2.0;
    public const int MaxIntervals = 7; // median of the last 4-8 intervals

    private readonly List<double> _intervals = new();
    private double? _lastTapSeconds;

    public int IntervalCount => _intervals.Count;

    public void Reset()
    {
        _intervals.Clear();
        _lastTapSeconds = null;
    }

    /// <summary>Registers a tap at the given monotonic time (seconds).</summary>
    public void Tap(double nowSeconds)
    {
        if (_lastTapSeconds is double last)
        {
            double interval = nowSeconds - last;
            if (interval < MinIntervalSeconds)
            {
                // Anomalous (too fast) tap: ignored entirely, history untouched.
                return;
            }
            if (interval > ResetGapSeconds)
            {
                // Inactivity: restart from this tap.
                _intervals.Clear();
            }
            else if (interval <= MaxIntervalSeconds)
            {
                _intervals.Add(interval);
                if (_intervals.Count > MaxIntervals)
                    _intervals.RemoveAt(0);
            }
            else
            {
                // Interval inside the gap window but outside the BPM range: not usable.
                _intervals.Clear();
            }
        }
        _lastTapSeconds = nowSeconds;
    }

    /// <summary>Estimated BPM, or null when there are not enough reliable taps.</summary>
    public int? EstimateBpm()
    {
        if (_intervals.Count == 0) return null;
        double median = Median(_intervals);
        if (median <= 0) return null;
        int bpm = (int)Math.Round(60.0 / median);
        return bpm is >= MetronomeSettings.MinBpm and <= MetronomeSettings.MaxBpm ? bpm : null;
    }

    internal static double Median(IReadOnlyList<double> values)
    {
        var sorted = values.OrderBy(v => v).ToList();
        int mid = sorted.Count / 2;
        return sorted.Count % 2 == 1
            ? sorted[mid]
            : (sorted[mid - 1] + sorted[mid]) / 2.0;
    }
}

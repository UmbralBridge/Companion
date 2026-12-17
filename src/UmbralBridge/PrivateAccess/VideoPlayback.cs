using System.Collections;
using System.Diagnostics;

namespace UmbralBridge.Companion.PrivateAccess;

// Compare cumulative decode time, not the rounded utilization of the whole GPU.
internal sealed class VideoPlayback
{
    private Dictionary<string, long>? _previous;
    private HashSet<string> _advancing = [];
    private long _lastSample;
    private HashSet<string> _sustained = [];

    internal bool IsDecoding(VideoControl target) => target.Available &&
        _sustained.Any(key => key.StartsWith($"pid_{target.ProcessId}_", StringComparison.OrdinalIgnoreCase));

    internal void Reset()
    {
        _previous = null;
        _advancing.Clear();
        _sustained.Clear();
    }

    internal bool? Sample(Dictionary<string, long>? current, long now)
    {
        if (now - _lastSample > 6000) Reset();
        _lastSample = now;
        if (current is null)
        {
            Reset();
            return false; // No usable counter on this system. Keep the native result.
        }
        var advancing = new HashSet<string>();
        var pending = false;
        foreach (var (engine, ticks) in current)
        {
            if (_previous is null || !_previous.TryGetValue(engine, out var before))
                pending |= ticks > 0;
            else if (ticks > before)
                advancing.Add(engine);
        }
        _sustained = advancing.Intersect(_advancing).ToHashSet();
        _advancing = advancing;
        _previous = current;
        if (_sustained.Count > 0) return true;
        return pending || advancing.Count > 0 ? null : false;
    }

    internal static Dictionary<string, long>? ReadCounters()
    {
        try
        {
            var data = new PerformanceCounterCategory("GPU Engine").ReadCategory()["Utilization Percentage"];
            if (data is null) return null;
            using var current = Process.GetCurrentProcess();
            var counters = new Dictionary<string, long>();
            foreach (DictionaryEntry entry in data)
            {
                if (entry.Value is not InstanceData instance || instance.RawValue <= 0) continue;
                var name = instance.InstanceName;
                if (!name.StartsWith("pid_", StringComparison.OrdinalIgnoreCase) ||
                    !name.Contains("_engtype_VideoDecode", StringComparison.OrdinalIgnoreCase)) continue;
                var end = name.IndexOf('_', 4);
                if (end <= 4 || !int.TryParse(name.AsSpan(4, end - 4), out var pid) || pid <= 0) continue;
                try
                {
                    using var source = Process.GetProcessById(pid);
                    if (source.SessionId == current.SessionId) counters[name] = instance.RawValue;
                }
                catch (ArgumentException) { /* Process ended between samples. */ }
            }
            return counters;
        }
        catch (Exception) { return null; }
    }
}

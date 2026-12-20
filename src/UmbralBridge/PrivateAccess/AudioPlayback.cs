using System.Diagnostics;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace UmbralBridge.Companion.PrivateAccess;

// Optional fallback for players that do not publish a Windows media session.
internal sealed class AudioPlayback
{
    private readonly Dictionary<int, long> _firstSignal = new();
    private long _lastSample;

    internal bool? Sample(HashSet<int>? sources, long now)
    {
        if (sources is null || now - _lastSample > 6000) _firstSignal.Clear();
        _lastSample = now;
        if (sources is null) return null;
        foreach (var id in _firstSignal.Keys.Where(id => !sources.Contains(id)).ToArray())
            _firstSignal.Remove(id);
        foreach (var id in sources) _firstSignal.TryAdd(id, now);
        if (_firstSignal.Count == 0) return false;
        // Pending evidence must not trigger an idle automation.
        return _firstSignal.Values.Any(start => now - start >= 4000) ? true : null;
    }

    internal IEnumerable<int> Sustained => _firstSignal.Where(p => _lastSample - p.Value >= 4000).Select(p => p.Key);

    internal static HashSet<int>? ReadSources()
    {
        try
        {
            using var current = Process.GetCurrentProcess();
            using var devices = new MMDeviceEnumerator();
            var endpoints = devices.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active);
            return CollectSources(endpoints, (device, sources) =>
            {
                using (device)
                {
                    var sessions = device.AudioSessionManager.Sessions;
                    for (var index = 0; index < sessions.Count; index++)
                    {
                        using var session = sessions[index];
                        if (session.IsSystemSoundsSession || session.State != AudioSessionState.AudioSessionStateActive ||
                            session.AudioMeterInformation.MasterPeakValue <= 0 || (int)session.GetProcessID <= 0) continue;
                        try
                        {
                            using var source = Process.GetProcessById((int)session.GetProcessID);
                            if (source.SessionId == current.SessionId) sources.Add(source.Id);
                        }
                        catch (ArgumentException) { /* The audio source exited. */ }
                    }
                }
            });
        }
        catch (Exception) { return null; }
    }

    // An unplugged endpoint should not hide activity on another output. An
    // incomplete scan without positive evidence is unknown, not silence.
    internal static HashSet<int>? CollectSources<T>(IEnumerable<T> endpoints, Action<T, HashSet<int>> read)
    {
        var sources = new HashSet<int>();
        var incomplete = false;
        foreach (var endpoint in endpoints)
        {
            try { read(endpoint, sources); }
            catch (Exception) { incomplete = true; }
        }
        return incomplete && sources.Count == 0 ? null : sources;
    }
}

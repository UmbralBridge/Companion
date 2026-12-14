using System.Net.WebSockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using HASS.Agent.Companion.SystemStatus;
using Windows.Media.Control;

namespace HASS.Agent.Companion.PrivateAccess;

/// <summary>A separate connection. No discovery, event bus, MQTT or fallback to public sensors.</summary>
internal sealed class PrivateClient : IDisposable
{
    private ClientWebSocket _socket = new();
    private int _id;

    internal static Uri Endpoint(string address)
    {
        var uri = new Uri(address, UriKind.Absolute);
        if (uri.Scheme != "https" || uri.UserInfo.Length != 0 || uri.AbsolutePath != "/"
            || uri.Query.Length != 0 || uri.Fragment.Length != 0)
        {
            throw new ArgumentException(nameof(address));
        }
        return new UriBuilder(uri) { Scheme = "wss", Path = "/api/hass_agent/device" }.Uri;
    }

    internal static bool IsHex(string value, int length) =>
        value.Length == length && value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    internal static object Hello(string credential, string code)
    {
        if (credential.Length == 0 && IsHex(code, 32)) return new { type = "pair", code };
        if (code.Length == 0 && IsHex(credential, 64)) return new { type = "resume", credential };
        throw new ArgumentException("Invalid device pairing details.");
    }

    internal static bool CanRetry(Exception error, bool knownConnection, bool authenticating, bool stopped)
    {
        if (stopped || !knownConnection || authenticating ||
            error is not (WebSocketException or OperationCanceledException)) return false;
        for (Exception? cause = error; cause is not null; cause = cause.InnerException)
        {
            if (cause is System.Security.Authentication.AuthenticationException or CryptographicException
                || cause is HttpRequestException { StatusCode: System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden })
                return false;
        }
        return true;
    }

    internal static int NextDelay(int seconds) => Math.Min(seconds * 2, 30);

    public async Task RunAsync(string address, string credential, string code, Action<string> save, Action<bool> connected, Func<(bool Hold, bool Music, bool AudioFallback, int Minutes, PrivateRules Rules)> settings, CancellationToken stop)
    {
        var endpoint = Endpoint(address);
        using var power = new PowerSignals();
        using var monitor = new MonitorPowerStateService();
        var activity = new PcActivity();
        var paired = credential.Length > 0;
        var delay = 2;
        while (!stop.IsCancellationRequested)
        {
            var authenticating = false;
            try
            {
                var reply = await ConnectAsync(endpoint, Hello(credential, code), () => authenticating = true, stop);
                var device = reply.GetProperty("device").GetString() ?? string.Empty;
                if (!IsHex(device, 32)) throw new InvalidDataException();
                if (!paired)
                {
                    credential = reply.GetProperty("credential").GetString() ?? string.Empty;
                    if (!IsHex(credential, 64)) throw new InvalidDataException();
                    save(credential);
                    paired = true;
                }
                authenticating = false;
                code = string.Empty;
                var supportsNames = reply.TryGetProperty("supports_rule_names", out var flag) && flag.ValueKind == JsonValueKind.True;
                var supportsControls = reply.TryGetProperty("supports_media_status", out var controls) && controls.ValueKind == JsonValueKind.True;
                var supportsPlayback = reply.TryGetProperty("supports_playback", out var playbackFlag) && playbackFlag.ValueKind == JsonValueKind.True;
                await ReportAsync(device, supportsNames, supportsControls, supportsPlayback, power, monitor, activity, settings, () =>
                {
                    delay = 2;
                    connected(true);
                }, stop);
            }
            catch (Exception ex) when (CanRetry(ex, paired, authenticating, stop.IsCancellationRequested))
            {
                connected(false);
                _socket.Dispose();
                _socket = new ClientWebSocket();
                await Task.Delay(TimeSpan.FromSeconds(delay), stop);
                delay = NextDelay(delay);
            }
        }
    }

    private async Task<JsonElement> ConnectAsync(Uri endpoint, object hello, Action authenticating, CancellationToken stop)
    {
        using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop))
        {
            timeout.CancelAfter(TimeSpan.FromSeconds(20));
            await _socket.ConnectAsync(endpoint, timeout.Token);
            await ReceiveAsync("device_auth_required", timeout.Token);
            authenticating();
            await SendAsync(hello, timeout.Token);
            return await ReceiveAsync("device_ok", timeout.Token);
        }
    }

    private async Task ReportAsync(string device, bool supportsNames, bool supportsControls, bool supportsPlayback, PowerSignals power, MonitorPowerStateService monitor,
        PcActivity activity, Func<(bool Hold, bool Music, bool AudioFallback, int Minutes, PrivateRules Rules)> settings, Action connected, CancellationToken stop)
    {
        GlobalSystemMediaTransportControlsSessionManager? manager = null;
        try { manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync(); }
        catch (Exception) { /* Media access can be disabled in Windows. */ }

        var audio = new AudioPlayback();
        var video = new VideoPlayback();
        Task<(Dictionary<string, long>? Video, HashSet<int>? Audio)>? probe = null;
        while (!stop.IsCancellationRequested)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);
            timeout.CancelAfter(TimeSpan.FromSeconds(6));
            var (session, native, kind) = power.State == "awake" && Unlocked() ? PcActivity.ReadMedia(manager) : default;
            var sessionPlaying = native == true;
            var media = string.Empty;
            if (sessionPlaying && session is not null && Unlocked())
            {
                try
                {
                    var properties = await session.TryGetMediaPropertiesAsync().AsTask(timeout.Token);
                    media = properties.Title ?? string.Empty;
                }
                catch (Exception) when (!timeout.IsCancellationRequested) { /* No title available. */ }
            }
            var (title, process) = Unlocked() ? SystemMetricsService.ReadActiveWindow() : ("", "");
            var options = settings();
            var state = power.State;
            var locked = SystemMetricsService.ReadSessionLocked(strict: true);
            var unlocked = state == "awake" && locked == false;
            bool? decoding = false, audible = false;
            var needsProbe = unlocked && (!sessionPlaying || kind == "music");
            Dictionary<string, long>? decoders = null;
            if (needsProbe)
            {
                var checkAudio = !sessionPlaying && options.AudioFallback;
                // Never let a slow driver stall the reporting loop or queue more probes.
                var ready = probe is null || probe.IsCompleted;
                if (ready)
                    probe = Task.Run(() => (VideoPlayback.ReadCounters(), checkAudio ? AudioPlayback.ReadSources() : null));
                if (ready && probe is not null && await Task.WhenAny(probe, Task.Delay(800, timeout.Token)) == probe)
                {
                    var sample = await probe;
                    decoders = sample.Video;
                    var now = Environment.TickCount64;
                    decoding = video.Sample(sample.Video, now);
                    var sound = audio.Sample(sample.Audio, now);
                    if (checkAudio) audible = sound;
                }
                else decoding = null;
                state = power.State;
                locked = SystemMetricsService.ReadSessionLocked(strict: true);
                unlocked = state == "awake" && locked == false;
            }
            if (!unlocked || !needsProbe)
            {
                video.Reset();
                audio.Sample(null, Environment.TickCount64);
            }
            var playback = unlocked ? PlaybackState.Resolve(native, kind, decoding, audible, options.Music) : default;
            var playing = playback.Playing;
            if (decoding == true && kind != "video")
            {
                media = "";
                session = null;
                sessionPlaying = false;
            }
            var usage = state == "awake"
                ? activity.Classify(locked, SystemMetricsService.ReadIdleTimeSeconds(),
                    playback, Environment.TickCount64, options.Hold, options.Minutes)
                : "unknown";
            var report = options.Rules.Report(unlocked, process, title, media, playing);
            var target = unlocked ? VideoControl.Foreground(decoders) : default;
            var nativeToggle = false;
            try { nativeToggle = unlocked && session?.GetPlaybackInfo()?.Controls.IsPlayPauseToggleEnabled == true; }
            catch (Exception) { /* Session closed. */ }
            var route = VideoControl.Select(sessionPlaying, nativeToggle, target.Available, playing);
            var reply = await CallAsync(new
            {
                id = ++_id, type = "hass_agent/private", op = "report", device, unlocked,
                activity = usage, power = state, display = monitor.State,
                window = report.Window, media = report.Media, rules = report.Rules,
                rule_names = options.Rules.NamesFor(report.Rules, supportsNames),
                media_playing = supportsPlayback ? playing : null,
                media_type = supportsPlayback ? playback.Type : null,
                media_counts_as_activity = supportsPlayback ? playback.CountsAsActivity : null,
                can_toggle = supportsControls ? (bool?)(route != MediaTarget.None) : null
            }, timeout.Token);
            connected();
            if (unlocked && power.State == "awake" && !stop.IsCancellationRequested && Unlocked())
            {
                switch (reply.GetProperty("action").GetString())
                {
                    case "lock":
                        LockWorkStation();
                        break;
                    case "play_pause":
                        if (route == MediaTarget.Session && session is not null)
                        {
                            try { await session.TryTogglePlayPauseAsync().AsTask(timeout.Token); }
                            catch (Exception) when (!timeout.IsCancellationRequested) { /* Player closed. */ }
                        }
                        else if (route == MediaTarget.Foreground) target.Toggle();
                        break;
                }
            }
            await power.WaitAsync(stop);
        }
    }

    private static bool Unlocked() => SystemMetricsService.ReadSessionLocked(strict: true) is false;

    [DllImport("user32.dll")]
    private static extern bool LockWorkStation();

    private async Task<JsonElement> CallAsync(object data, CancellationToken stop)
    {
        await SendAsync(data, stop);
        var reply = await ReceiveAsync("result", stop);
        if (reply.GetProperty("id").GetInt32() != _id || !reply.GetProperty("success").GetBoolean())
        {
            throw new InvalidOperationException();
        }
        return reply.GetProperty("result");
    }

    private static readonly JsonSerializerOptions WireOptions = new()
    {
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
    };

    private Task SendAsync(object data, CancellationToken stop) =>
        _socket.SendAsync(new ArraySegment<byte>(JsonSerializer.SerializeToUtf8Bytes(data, WireOptions)), WebSocketMessageType.Text, true, stop);

    private async Task<JsonElement> ReceiveAsync(string expected, CancellationToken stop)
    {
        var buffer = new byte[16384];
        var length = 0;
        while (length < buffer.Length)
        {
            var frame = await _socket.ReceiveAsync(buffer.AsMemory(length), stop);
            if (frame.MessageType == WebSocketMessageType.Close) throw new WebSocketException();
            if (frame.MessageType != WebSocketMessageType.Text)
            {
                break;
            }
            length += frame.Count;
            if (frame.EndOfMessage)
            {
                var data = JsonSerializer.Deserialize<JsonElement>(buffer.AsSpan(0, length));
                if (data.GetProperty("type").GetString() == expected)
                {
                    return data;
                }
                break;
            }
        }
        throw new InvalidDataException();
    }

    public void Dispose() => _socket.Dispose();
}

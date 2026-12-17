using System.Net.WebSockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using UmbralBridge.Companion.SystemStatus;
using Windows.Media.Control;

namespace UmbralBridge.Companion.PrivateAccess;

internal sealed class DeviceDeniedException : Exception { }

/// <summary>A separate connection. No discovery, event bus, MQTT or fallback to public sensors.</summary>
internal sealed class PrivateClient : IDisposable
{
    private ClientWebSocket _socket = new();
    private int _id;
    private readonly SemaphoreSlim _writer = new(1, 1);
    private bool _authenticated;

    // Serialize the final close frame with reports. Never wait for a peer during Windows shutdown.
    internal void Disconnect(string reason)
    {
        if (!_authenticated || _socket.State != WebSocketState.Open) return;
        using var deadline = new CancellationTokenSource(450);
        try
        {
            if (!_writer.Wait(100)) return;
            try
            {
                _socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, reason, deadline.Token)
                    .WaitAsync(deadline.Token).GetAwaiter().GetResult();
            }
            finally { _writer.Release(); }
        }
        catch (Exception) { /* The server will expire a lost connection. */ }
    }

    internal static Uri Endpoint(string address)
    {
        var uri = new Uri(address, UriKind.Absolute);
        if (uri.Scheme != "https" || uri.UserInfo.Length != 0 || uri.AbsolutePath != "/"
            || uri.Query.Length != 0 || uri.Fragment.Length != 0)
        {
            throw new ArgumentException(nameof(address));
        }
        return new UriBuilder(uri) { Scheme = "wss", Path = "/api/umbral_bridge/device" }.Uri;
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
                || cause is HttpRequestException { StatusCode: System.Net.HttpStatusCode.Unauthorized
                    or System.Net.HttpStatusCode.Forbidden or System.Net.HttpStatusCode.NotFound })
                return false;
        }
        return true;
    }

    internal static int NextDelay(int seconds) => Math.Min(seconds * 2, 30);

    internal static string ErrorKey(Exception error, bool usingSaved)
    {
        for (Exception? cause = error; cause != null; cause = cause.InnerException)
        {
            if (cause is System.Security.Authentication.AuthenticationException) return "Private.TlsError";
            if (cause is HttpRequestException { StatusCode: System.Net.HttpStatusCode.NotFound })
                return "Private.ProtocolError";
        }
        return error switch
        {
            DeviceDeniedException => usingSaved ? "Private.ResumeDenied" : "Private.CodeDenied",
            WebSocketException or OperationCanceledException or HttpRequestException => "Private.NetworkError",
            InvalidDataException or JsonException or KeyNotFoundException => "Private.ProtocolError",
            CryptographicException => "Private.StorageError",
            _ => "Private.Error"
        };
    }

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
                _authenticated = true;
                authenticating = false;
                code = string.Empty;
                var supportsNames = reply.TryGetProperty("supports_rule_names", out var flag) && flag.ValueKind == JsonValueKind.True;
                var supportsControls = reply.TryGetProperty("supports_media_status", out var controls) && controls.ValueKind == JsonValueKind.True;
                var supportsPlayback = reply.TryGetProperty("supports_playback", out var playbackFlag) && playbackFlag.ValueKind == JsonValueKind.True;
                var supportsSessions = reply.TryGetProperty("supports_sessions", out var sessionsFlag) && sessionsFlag.ValueKind == JsonValueKind.True;
                await ReportAsync(device, supportsNames, supportsControls, supportsPlayback, supportsSessions, power, monitor, activity, settings, () =>
                {
                    delay = 2;
                    connected(true);
                }, stop);
            }
            catch (Exception ex) when (CanRetry(ex, paired, authenticating, stop.IsCancellationRequested))
            {
                _authenticated = false;
                connected(false);
                _socket.Dispose();
                _socket = new ClientWebSocket();
                await Task.Delay(TimeSpan.FromSeconds(delay), stop);
                delay = NextDelay(delay);
            }
        }
    }

    internal async Task<JsonElement> ConnectAsync(Uri endpoint, object hello, Action authenticating, CancellationToken stop)
    {
        using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop))
        {
            timeout.CancelAfter(TimeSpan.FromSeconds(20));
            _socket.Options.CollectHttpResponseDetails = true;
            try { await _socket.ConnectAsync(endpoint, timeout.Token); }
            catch (WebSocketException ex) when (_socket.HttpStatusCode == System.Net.HttpStatusCode.NotFound)
            {
                throw new InvalidDataException("Private device endpoint unavailable.", ex);
            }
            await ReceiveAsync("device_auth_required", timeout.Token);
            authenticating();
            await SendAsync(hello, timeout.Token);
            return await ReceiveAsync("device_ok", timeout.Token);
        }
    }

    internal static object PowerReport(string state, bool supportsUptime, long ticks) =>
        supportsUptime ? new { type = "power", @event = state, uptime_seconds = ticks / 1000 }
                       : new { type = "power", @event = state };

    internal async Task SendPowerAsync(string state, bool supportsUptime, CancellationToken stop)
    {
        await SendAsync(PowerReport(state, supportsUptime, Environment.TickCount64), stop);
        await ReceiveAsync("power_ok", stop);
    }

    private async Task ReportAsync(string device, bool supportsNames, bool supportsControls, bool supportsPlayback, bool supportsSessions, PowerSignals power, MonitorPowerStateService monitor,
        PcActivity activity, Func<(bool Hold, bool Music, bool AudioFallback, int Minutes, PrivateRules Rules)> settings, Action connected, CancellationToken stop)
    {
        GlobalSystemMediaTransportControlsSessionManager? manager = null;
        try { manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync(); }
        catch (Exception) { /* Media access can be disabled in Windows. */ }

        var sessions = new MediaSessions();
        var audio = new AudioPlayback();
        var video = new VideoPlayback();
        Task<(Dictionary<string, long>? Video, HashSet<int>? Audio)>? probe = null;
        while (!stop.IsCancellationRequested)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);
            timeout.CancelAfter(TimeSpan.FromSeconds(6));
            var options = settings();
            var state = power.State;
            var locked = SystemMetricsService.ReadSessionLocked(strict: true);
            var unlocked = state == "awake" && locked == false;
            var (title, process) = unlocked ? SystemMetricsService.ReadActiveWindow() : ("", "");
            bool? native = null;
            List<Player> players = unlocked ? sessions.Read(manager, process, out native) : [];
            var sessionPlaying = native == true;
            var kind = players.Where(p => p.Playing).OrderByDescending(p => p.Kind == "video")
                .ThenByDescending(p => p.Kind != "music").FirstOrDefault()?.Kind;
            bool? decoding = false, audible = false;
            var needsProbe = unlocked && (!sessionPlaying || kind == "music" || sessions.HasDecoders);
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
            var target = unlocked ? VideoControl.Foreground(decoders) : default;
            if (target.Available)
            {
                (title, process) = SystemMetricsService.ReadActiveWindow();
                if (VideoControl.Foreground(decoders) != target) target = default;
            }
            if (unlocked && decoders is not null)
                sessions.UpdateDecoders(players, target, process, video.IsDecoding,
                    window => window.Matches(decoders) ? window.Caption() : null,
                    options.Rules.SendMedia && options.Rules.SendWindow);
            var ranked = sessions.Rank(players);
            var listed = ranked.Take(16).ToArray();
            var playback = unlocked ? PlaybackState.Resolve(native, kind ?? listed.FirstOrDefault()?.Kind, decoding, audible, options.Music) : default;
            var playing = playback.Playing;
            var selected = MediaSessions.Primary(listed, playing, decoding);
            if (unlocked && Unlocked())
            {
                using var metadata = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token);
                metadata.CancelAfter(800);
                await Task.WhenAll(listed.Where(p => p == selected || (supportsSessions && options.Rules.SendMedia))
                    .Select(p => p.ReadTitleAsync(metadata.Token)));
            }
            state = power.State;
            locked = SystemMetricsService.ReadSessionLocked(strict: true);
            unlocked = unlocked && state == "awake" && locked == false;
            if (!unlocked)
            {
                sessions.Clear();
                selected = null;
                playback = default;
                playing = null;
            }
            var shareSessions = supportsSessions && unlocked;
            // Window-derived titles stay in the owner-only session list.
            var media = MediaSessions.Clip(selected?.Decoder.Available == true ? "" : selected?.Title ?? "", 512);
            var usage = state == "awake"
                ? activity.Classify(locked, SystemMetricsService.ReadIdleTimeSeconds(),
                    playback, Environment.TickCount64, options.Hold, options.Minutes)
                : "unknown";
            var report = options.Rules.Report(unlocked, process, title, media, playing);
            var reply = await CallAsync(new
            {
                id = ++_id, type = "umbral_bridge/private", op = "report", device, unlocked,
                activity = usage, power = state, display = monitor.State,
                window = report.Window, media = report.Media, rules = report.Rules,
                rule_names = options.Rules.NamesFor(report.Rules, supportsNames),
                media_playing = supportsPlayback ? playing : null,
                media_type = supportsPlayback ? playback.Type : null,
                media_counts_as_activity = supportsPlayback ? playback.CountsAsActivity : null,
                media_state = shareSessions ? playing == true ? "playing" : playing is null ? "unknown" :
                    selected is null ? "stopped" : "paused" : null,
                media_player = shareSessions ? selected?.Name : null,
                media_session_count = shareSessions ? (int?)ranked.Length : null,
                media_selected = shareSessions ? selected?.Id : null,
                media_sessions = shareSessions ? listed.Select(p => new
                {
                    id = p.Id, player = p.Name, kind = p.Kind, state = p.State, toggle = p.Toggle,
                    title = options.Rules.SendMedia ? MediaSessions.Clip(p.Title, 160) : "",
                    use_window = p.Decoder.Available && p.Foreground && options.Rules.SendMedia && options.Rules.SendWindow
                }).ToArray() : null,
                can_toggle = supportsControls ? (bool?)(selected?.Toggle == true) : null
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
                        var requested = reply.TryGetProperty("session_id", out var id) ? id.GetString() : selected?.Id;
                        if (MediaSessions.Command(listed, requested) is { } player)
                            await player.ToggleAsync(timeout.Token);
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

    private async Task SendAsync(object data, CancellationToken stop)
    {
        await _writer.WaitAsync(stop).ConfigureAwait(false);
        try
        {
            await _socket.SendAsync(new ArraySegment<byte>(JsonSerializer.SerializeToUtf8Bytes(data, WireOptions)),
                WebSocketMessageType.Text, true, stop).ConfigureAwait(false);
        }
        finally { _writer.Release(); }
    }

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
                if (data.ValueKind != JsonValueKind.Object || !data.TryGetProperty("type", out var type)
                    || type.ValueKind != JsonValueKind.String) throw new InvalidDataException();
                if (type.GetString() == "device_denied" && expected == "device_ok")
                    throw new DeviceDeniedException();
                if (type.GetString() == expected)
                {
                    return data;
                }
                break;
            }
        }
        throw new InvalidDataException();
    }

    public void Dispose()
    {
        _socket.Dispose();
        _writer.Dispose();
    }
}

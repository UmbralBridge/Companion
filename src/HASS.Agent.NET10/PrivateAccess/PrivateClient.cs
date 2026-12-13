using System.Net.WebSockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using HASS.Agent.Companion.SystemStatus;
using Windows.Media.Control;

namespace HASS.Agent.Companion.PrivateAccess;

/// <summary>A separate connection. No discovery, event bus, MQTT or fallback to public sensors.</summary>
internal sealed class PrivateClient : IDisposable
{
    private readonly ClientWebSocket _socket = new();
    private int _id;

    internal static Uri Endpoint(string address)
    {
        var uri = new Uri(address, UriKind.Absolute);
        if (uri.Scheme != "https" || uri.UserInfo.Length != 0 || uri.AbsolutePath != "/"
            || uri.Query.Length != 0 || uri.Fragment.Length != 0)
        {
            throw new ArgumentException(nameof(address));
        }
        return new UriBuilder(uri) { Scheme = "wss", Path = "/api/websocket" }.Uri;
    }

    private static string DeviceId(Uri endpoint)
    {
        using var identity = WindowsIdentity.GetCurrent();
        var sid = identity.User?.Value ?? throw new InvalidOperationException();
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "HASS.Agent.NET10", "Private");
        Directory.CreateDirectory(folder);
        var entropy = Encoding.UTF8.GetBytes($"{sid}|{Environment.MachineName}|{endpoint.AbsoluteUri}");
        var path = Path.Combine(folder, Convert.ToHexString(SHA256.HashData(entropy)) + ".bin");
        if (!File.Exists(path))
        {
            var bytes = ProtectedData.Protect(RandomNumberGenerator.GetBytes(16), entropy, DataProtectionScope.CurrentUser);
            using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            file.Write(bytes);
        }
        return Convert.ToHexStringLower(ProtectedData.Unprotect(File.ReadAllBytes(path), entropy, DataProtectionScope.CurrentUser));
    }

    public async Task RunAsync(string address, string token, string code, Action connected, CancellationToken stop)
    {
        var endpoint = Endpoint(address);
        var device = DeviceId(endpoint);
        using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop))
        {
            timeout.CancelAfter(TimeSpan.FromSeconds(20));
            await _socket.ConnectAsync(endpoint, timeout.Token);
            await ReceiveAsync("auth_required", timeout.Token);
            await SendAsync(new { type = "auth", access_token = token }, timeout.Token);
            await ReceiveAsync("auth_ok", timeout.Token);
            if (code.Length > 0)
            {
                await CallAsync(new { id = ++_id, type = "hass_agent/private", op = "pair", device, code }, timeout.Token);
            }
        }
        token = code = string.Empty;
        GlobalSystemMediaTransportControlsSessionManager? manager = null;
        try { manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync(); }
        catch (Exception) { /* Media access can be disabled in Windows. */ }

        while (!stop.IsCancellationRequested)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);
            timeout.CancelAfter(TimeSpan.FromSeconds(6));
            var session = manager?.GetCurrentSession();
            var media = string.Empty;
            if (session is not null && Unlocked())
            {
                try
                {
                    var properties = await session.TryGetMediaPropertiesAsync().AsTask(timeout.Token);
                    media = properties.Title ?? string.Empty;
                }
                catch (Exception) when (!timeout.IsCancellationRequested) { /* No title available. */ }
            }
            var window = Unlocked() ? SystemMetricsService.ReadActiveWindow().Title : string.Empty;
            var unlocked = Unlocked();
            var reply = await CallAsync(new
            {
                id = ++_id, type = "hass_agent/private", op = "report", device, unlocked,
                window = unlocked ? window : string.Empty,
                media = unlocked ? media[..Math.Min(media.Length, 512)] : string.Empty
            }, timeout.Token);
            connected();
            if (unlocked && !stop.IsCancellationRequested && Unlocked())
            {
                switch (reply.GetProperty("action").GetString())
                {
                    case "lock":
                        LockWorkStation();
                        break;
                    case "play_pause" when session is not null:
                        await session.TryTogglePlayPauseAsync().AsTask(timeout.Token);
                        break;
                }
            }
            await Task.Delay(2000, stop);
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

    private Task SendAsync(object data, CancellationToken stop) =>
        _socket.SendAsync(new ArraySegment<byte>(JsonSerializer.SerializeToUtf8Bytes(data)), WebSocketMessageType.Text, true, stop);

    private async Task<JsonElement> ReceiveAsync(string expected, CancellationToken stop)
    {
        var buffer = new byte[16384];
        var length = 0;
        while (length < buffer.Length)
        {
            var frame = await _socket.ReceiveAsync(buffer.AsMemory(length), stop);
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

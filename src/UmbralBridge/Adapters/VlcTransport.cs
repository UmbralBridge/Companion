using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using UmbralBridge.AdapterSdk;

namespace UmbralBridge.Companion.PrivateAccess;

internal sealed record VlcTrack(int Item, string State, string Kind, string Title);
internal enum VlcOperation { Observe, Play, Pause }

internal interface IVlcTransport
{
    int Pid { get; }
    bool Exited => false;
    Task<VlcTrack?> ReadAsync(VlcOperation operation, Func<bool> allowed, CancellationToken token);
}

// No arbitrary URI, redirects, proxy, cookies or persistent credentials.
// Authenticate only after checking the connected peer, before sending HTTP bytes.
internal sealed class VlcTransport(int port, string password) : IVlcTransport
{
    private (int Pid, long Started)? _owner;
    public int Pid => _owner?.Pid ?? 0;

    // A timeout or a stopped track does not imply process exit. Never transfer
    // a grant to a new instance that recycled the port or process ID.
    public bool Exited
    {
        get
        {
            if (_owner is not { } owner) return false;
            try
            {
                using var process = Process.GetProcessById(owner.Pid);
                return process.HasExited || process.StartTime.ToUniversalTime().Ticks != owner.Started;
            }
            catch (ArgumentException) { return true; }
            catch (InvalidOperationException) { return true; }
            catch (System.ComponentModel.Win32Exception) { return false; }
        }
    }

    internal static string FailureKey(Exception error) => error switch
    {
        HttpRequestException { StatusCode: HttpStatusCode.Unauthorized } => "Private.VlcPasswordRejected",
        HttpRequestException { InnerException: SocketException { SocketErrorCode: SocketError.ConnectionRefused } }
            => "Private.VlcPortClosed",
        OperationCanceledException => "Private.VlcTimeout",
        _ => "Private.VlcFailed"
    };

    [DllImport("iphlpapi.dll")]
    private static extern uint GetExtendedTcpTable(byte[]? table, ref int size, bool sort,
        int family, int tableClass, int reserved);

    private static (int Pid, long Started) VerifyPeer(int port, int client)
    {
        int size = 0;
        const int ipv4 = 2, ownerPidAll = 5;
        if (GetExtendedTcpTable(null, ref size, false, ipv4, ownerPidAll, 0) != 122 ||
            size is < 4 or > 16777216) throw new IOException();
        var table = new byte[size];
        if (GetExtendedTcpTable(table, ref size, false, ipv4, ownerPidAll, 0) != 0) throw new IOException();
        int pid = 0, listener = 0;
        int count = BitConverter.ToInt32(table);
        for (int i = 0; i < count; i++)
        {
            var row = table.AsSpan(4 + 24 * i, 24);
            if (System.Buffers.Binary.BinaryPrimitives.ReadUInt16BigEndian(row[8..]) != port) continue;
            const int loopback = 0x0100007f;
            var state = BitConverter.ToInt32(row);
            if (BitConverter.ToInt32(row[4..]) != loopback) continue;
            if (state == 2) listener = BitConverter.ToInt32(row[20..]);
            if (state == 5 && BitConverter.ToInt32(row[12..]) == loopback &&
                System.Buffers.Binary.BinaryPrimitives.ReadUInt16BigEndian(row[16..]) == client)
                pid = BitConverter.ToInt32(row[20..]);
        }
        if (pid == 0 || pid != listener) throw new IOException();
        using var peer = Process.GetProcessById(pid);
        using var self = Process.GetCurrentProcess();
        if (peer.SessionId != self.SessionId || !new[] { Environment.SpecialFolder.ProgramFiles,
            Environment.SpecialFolder.ProgramFilesX86 }.Any(folder => string.Equals(peer.MainModule?.FileName,
                Path.Combine(Environment.GetFolderPath(folder), "VideoLAN", "VLC", "vlc.exe"),
                StringComparison.OrdinalIgnoreCase))) throw new IOException();
        return (pid, peer.StartTime.ToUniversalTime().Ticks);
    }

    private async ValueTask<Stream> ConnectAsync(CancellationToken token, Func<bool> allowed)
    {
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        try
        {
            await socket.ConnectAsync(IPAddress.Loopback, port, token);
            var peer = VerifyPeer(port, ((IPEndPoint)socket.LocalEndPoint!).Port);
            if ((_owner ??= peer) != peer || !allowed()) throw new IOException();
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch { socket.Dispose(); throw; }
    }

    public async Task<VlcTrack?> ReadAsync(VlcOperation operation, Func<bool> allowed, CancellationToken token)
    {
        if (!allowed() || string.IsNullOrEmpty(password) || port is < 1024 or > 65535) return null;
        var path = operation switch {
            VlcOperation.Observe => "status.json",
            VlcOperation.Play => "status.json?command=pl_forceresume",
            VlcOperation.Pause => "status.json?command=pl_forcepause",
            _ => throw new ArgumentException()
        };
        using var http = new HttpClient(new SocketsHttpHandler {
            UseProxy = false, AllowAutoRedirect = false, UseCookies = false,
            ConnectCallback = (_, ct) => ConnectAsync(ct, allowed)
        });
        http.DefaultRequestHeaders.Authorization = new("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(":" + password)));
        using var body = await http.GetStreamAsync($"http://127.0.0.1:{port}/requests/{path}", token);
        return Parse(await AdapterClient.ReadBoundedAsync(body, 128 * 1024, token));
    }

    internal static VlcTrack? Parse(byte[] data)
    {
        using var doc = JsonDocument.Parse(data, new JsonDocumentOptions { MaxDepth = 16, AllowDuplicateProperties = false });
        var root = doc.RootElement;
        if (!root.TryGetProperty("state", out var state) || state.GetString() is not ("playing" or "paused") ||
            !root.TryGetProperty("currentplid", out var item) || !item.TryGetInt32(out var id) || id < 0) return null;
        var title = "";
        string kind = "unknown";
        if (root.TryGetProperty("information", out var info) && info.TryGetProperty("category", out var categories))
        {
            foreach (var pair in categories.EnumerateObject())
            {
                if (pair.Value.ValueKind != JsonValueKind.Object) continue;
                if (pair.Name == "meta")
                {
                    if (pair.Value.TryGetProperty("title", out var name) && name.ValueKind == JsonValueKind.String)
                        title = MediaSessions.Clip(name.GetString()!, 160);
                    continue;
                }
                if (!pair.Value.TryGetProperty("Type", out var type)) continue;
                if (type.GetString() == "Video") kind = "video";
                else if (type.GetString() == "Audio" && kind == "unknown") kind = "music";
            }
        }
        return new(id, state.GetString()!, kind, title);
    }
}

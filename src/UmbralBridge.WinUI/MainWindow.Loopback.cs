#if DEBUG
using System.Net;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using UmbralBridge.Companion.PrivateAccess;

namespace UmbralBridge.Companion.PrivateAccess
{
    internal sealed partial class PrivateClient
    {
        internal void PinTestCertificate(X509Certificate2 cert)
        {
            _socket.Options.Proxy = null;
            _socket.Options.RemoteCertificateValidationCallback = (_, peer, _, _) => cert.Equals(peer);
        }
    }
}

namespace UmbralBridge.WinUI
{
    public sealed partial class MainWindow
    {
        private Action<PrivateClient>? configureTestClient;

        // Only called by --check-ui on an isolated profile. Never installs a trust anchor.
        private async Task CheckLoopbackAsync()
        {
            using var key = RSA.Create(2048);
            var request = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            var names = new SubjectAlternativeNameBuilder();
            names.AddIpAddress(IPAddress.Loopback);
            request.CertificateExtensions.Add(names.Build());
            using var ephemeral = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddMinutes(10));
            // Schannel needs a key container for the server certificate on Windows.
            using var cert = X509CertificateLoader.LoadPkcs12(ephemeral.Export(X509ContentType.Pfx), null);
            var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions { Args = [] });
            builder.Logging.ClearProviders();
            builder.WebHost.UseKestrel(options => options.Listen(IPAddress.Loopback, 0, listen => listen.UseHttps(cert)));
            await using var app = builder.Build();
            app.UseWebSockets();
            string code = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
            string token = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
            int count = 0;
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(22));
            app.Run(async context =>
            {
                if (context.Request.Path != "/api/umbral_bridge/device") { context.Response.StatusCode = 404; return; }
                using var socket = await context.WebSockets.AcceptWebSocketAsync();
                async Task Send(object payload) => await socket.SendAsync(JsonSerializer.SerializeToUtf8Bytes(payload).AsMemory(),
                    WebSocketMessageType.Text, true, limit.Token);
                async Task<JsonElement> Receive()
                {
                    var buffer = new byte[65536];
                    var frame = await socket.ReceiveAsync(buffer.AsMemory(), limit.Token);
                    return JsonSerializer.Deserialize<JsonElement>(buffer.AsSpan(0, frame.Count));
                }
                await Send(new { type = "device_auth_required" });
                var hello = await Receive();
                int attempt = Interlocked.Increment(ref count);
                if (attempt != 2 ? hello.GetProperty("code").GetString() != code :
                    hello.GetProperty("credential").GetString() != token) return;
                await Send(new { type = "device_ok", device = new string('a', 32), credential = token });
                var report = await Receive();
                if (report.GetProperty("op").GetString() != "report" ||
                    report.GetProperty("window").GetString() != "" || report.GetProperty("media").GetString() != "") return;
                await Send(new { type = "result", success = true, id = report.GetProperty("id").GetInt32(),
                    result = new { action = "none" } });
                await socket.ReceiveAsync(new byte[1024].AsMemory(), limit.Token);
            });
            await app.StartAsync(limit.Token);
            var initial = saved;
            try
            {
                configureTestClient = c => c.PinTestCertificate(cert);
                saved = saved with { Rules = rules = new(false, false, rules.Slots) };
                ServerField.Text = app.Urls.Single();
                PairingCode.Password = code;
                RememberDevice.IsChecked = true;
                for (int i = 1; i <= 2; i++)
                {
                    var run = StartSessionAsync();
                    while (!run.IsCompleted && statusKey != "Private.Sharing") await Task.Delay(50, limit.Token);
                    if (statusKey != "Private.Sharing" || !paired || count != i ||
                        credentials.TokenFor("https://example.invalid") != null)
                        throw new InvalidOperationException($"Loopback attempt {i}: {statusKey}");
                    StopSession();
                    await run.WaitAsync(limit.Token);
                    RestoreConnection();
                }
                ClearCredential();
                if (paired || credentials.HasCredential || credentials.SavedServer != null)
                    throw new InvalidOperationException("Credential persisted after forget");
                ServerField.Text = app.Urls.Single();
                PairingCode.Password = code;
                RememberDevice.IsChecked = false;
                var transient = StartSessionAsync();
                while (!transient.IsCompleted && statusKey != "Private.Sharing") await Task.Delay(50, limit.Token);
                if (statusKey != "Private.Sharing" || paired || credentials.HasCredential || count != 3)
                    throw new InvalidOperationException("Unexpected persistent pairing");
                StopSession();
                await transient.WaitAsync(limit.Token);
                Console.WriteLine("WSS pair, private report, disconnect, resume, endpoint binding, forget and transient pairing passed.");
            }
            finally
            {
                StopSession();
                configureTestClient = null;
                saved = initial;
                rules = initial.Rules;
                credentials.Forget();
                await limit.CancelAsync();
                await app.StopAsync();
            }
        }
    }
}
#endif

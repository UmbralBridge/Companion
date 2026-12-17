using System.ServiceProcess;
using UmbralBridge.Companion.PrivateAccess;

namespace UmbralBridge.Companion.PowerService;

internal sealed class PowerIntent
{
    private string _state = "awake";
    private long _expires;

    internal string Current(long now) => now < _expires ? _state : "awake";

    internal void Change(string state, long now)
    {
        // Fast startup can send Suspend after the shutdown request.
        if (state is ("suspend" or "unknown") && Current(now) is ("shutdown" or "restart")) return;
        _state = state;
        _expires = now + 15000;
    }
}

internal sealed class MachinePowerService : ServiceBase
{
    private readonly CancellationTokenSource _stop = new();
    private readonly PowerIntent _intent = new();
    private readonly SemaphoreSlim _changed = new(0, 1);
    private readonly PowerTrace _trace;
    private Task? _worker;
    private TaskCompletionSource? _ack;

    internal MachinePowerService()
    {
        ServiceName = PowerSetup.Name;
        CanHandlePowerEvent = CanShutdown = true;
        AutoLog = false;
        _trace = new PowerTrace(Signal);
    }

    protected override void OnStart(string[] args)
    {
        var connection = PowerSetup.Load();
        try
        {
            if (!_trace.Start()) _trace.Dispose();
        }
        catch (EntryPointNotFoundException) { _trace.Dispose(); }
        _worker = Task.Run(() => PublishAsync(connection.Endpoint, connection.Credential, _stop.Token));
    }

    private void Signal(string state)
    {
        lock (_intent)
        {
            _intent.Change(state, Environment.TickCount64);
            if (_changed.CurrentCount == 0) _changed.Release();
        }
    }

    private void SendFinal(string state)
    {
        Task wait;
        lock (_intent)
        {
            _ack = new(TaskCreationOptions.RunContinuationsAsynchronously);
            wait = _ack.Task;
            Signal(state);
        }
        wait.Wait(450);
    }

    protected override bool OnPowerEvent(PowerBroadcastStatus status)
    {
        if (status == PowerBroadcastStatus.Suspend) SendFinal("suspend");
        if (status is PowerBroadcastStatus.ResumeAutomatic or PowerBroadcastStatus.ResumeCritical
            or PowerBroadcastStatus.ResumeSuspend) Signal("awake");
        return true;
    }

    protected override void OnShutdown()
    {
        SendFinal("unknown");
        OnStop();
    }

    protected override void OnStop()
    {
        _stop.Cancel();
        _trace.Dispose();
        try { _worker?.GetAwaiter().GetResult(); }
        catch (OperationCanceledException) { }
    }

    // Windows pushes transitions. The timed wakeup only renews HA's eight-second
    // availability lease. No querying of the event log, users or power state.
    private async Task PublishAsync(Uri endpoint, string credential, CancellationToken stop)
    {
        int backoff = 1;
        while (!stop.IsCancellationRequested)
        {
            try
            {
                using var client = new PrivateClient();
                var hello = await client.ConnectAsync(endpoint, new { type = "resume_power", credential }, () => { }, stop);
                var uptime = hello.TryGetProperty("supports_uptime", out var feature)
                    && feature.ValueKind == System.Text.Json.JsonValueKind.True;
                while (!stop.IsCancellationRequested)
                {
                    string state;
                    TaskCompletionSource? pending;
                    lock (_intent)
                    {
                        state = _intent.Current(Environment.TickCount64);
                        pending = _ack;
                    }
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);
                    timeout.CancelAfter(TimeSpan.FromSeconds(4));
                    await client.SendPowerAsync(state, uptime, timeout.Token);
                    pending?.TrySetResult();
                    backoff = 1;
                    await _changed.WaitAsync(TimeSpan.FromSeconds(3), stop);
                }
            }
            catch (Exception) when (!stop.IsCancellationRequested)
            {
                // Never log credentials, server replies or personal data.
                await _changed.WaitAsync(TimeSpan.FromSeconds(backoff), stop);
                backoff = Math.Min(backoff * 2, 60);
            }
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _stop.Dispose();
            _changed.Dispose();
        }
        base.Dispose(disposing);
    }
}

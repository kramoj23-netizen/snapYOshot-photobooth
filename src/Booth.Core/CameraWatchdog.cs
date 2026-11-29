namespace Booth.Core;

/// <summary>
/// Keeps the camera connected: when it drops (USB knocked, battery out, camera switched off), it reconnects
/// with backoff and restarts live view. Tells the operator once when the camera is lost and once when it's back.
/// </summary>
public sealed class CameraWatchdog : IAsyncDisposable
{
    public static readonly TimeSpan[] Backoff = [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10)];
    public static readonly TimeSpan CheckEvery = TimeSpan.FromSeconds(1);
    public static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(15);

    private readonly ICamera _camera;
    private readonly TimeProvider _time;
    private readonly CancellationTokenSource _stop = new();
    private Task? _loop;

    public CameraWatchdog(ICamera camera, TimeProvider? time = null)
    {
        _camera = camera;
        _time = time ?? TimeProvider.System;
    }

    /// <summary>"Camera lost: …" and "Camera back: …" messages for the operator.</summary>
    public event EventHandler<string>? OperatorAlert;

    public int ReconnectAttempts { get; private set; }
    public bool LiveViewWanted { get; set; } = true;

    public void Start()
    {
        if (_loop != null) return;
        // Read now, not when the loop first runs: the camera may drop in between.
        bool connectedAtStart = _camera.Status is CameraStatus.Ready or CameraStatus.Busy;
        _loop = Task.Run(() => LoopAsync(connectedAtStart, _stop.Token));
    }

    private async Task LoopAsync(bool everConnected, CancellationToken ct)
    {
        bool lost = false;
        int attempt = 0;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                if (_camera.Status is CameraStatus.Disconnected or CameraStatus.Error or CameraStatus.Connecting)
                {
                    if (!lost)
                    {
                        lost = true;
                        OperatorAlert?.Invoke(this, everConnected
                            ? $"Camera lost: {_camera.Name}. Reconnecting…"
                            : $"No camera yet: {_camera.Name}. Trying to connect…");
                    }
                    ReconnectAttempts++;
                    try
                    {
                        await _camera.ConnectAsync(ct).WaitAsync(ConnectTimeout, _time, ct);
                        if (LiveViewWanted) await _camera.StartLiveViewAsync(ct);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
                    {
                        // Still gone: wait longer each time, up to 10 s.
                        await Task.Delay(Backoff[Math.Min(attempt++, Backoff.Length - 1)], _time, ct);
                        continue;
                    }
                }
                if (lost && _camera.Status is CameraStatus.Ready or CameraStatus.Busy)
                {
                    lost = false;
                    attempt = 0;
                    OperatorAlert?.Invoke(this, everConnected ? $"Camera back: {_camera.Name}." : $"Camera connected: {_camera.Name}.");
                }
                if (_camera.Status is CameraStatus.Ready or CameraStatus.Busy)
                {
                    everConnected = true;
                }
                await Task.Delay(CheckEvery, _time, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return;
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        _stop.Cancel();
        if (_loop != null)
        {
            try { await _loop; } catch (OperationCanceledException) { }
        }
        _stop.Dispose();
    }
}

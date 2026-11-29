using System.Threading.Channels;
using SkiaSharp;

namespace Booth.Core;

/// <summary>
/// Runs one guest session at a time: countdown, capture, review/retake, compose, print, end screen.
/// Time comes from a <see cref="TimeProvider"/> so the whole loop can be tested without waiting.
/// State changes are raised on a background thread; the UI marshals them.
/// </summary>
public sealed class SessionEngine
{
    public static readonly TimeSpan CaptureTimeout = TimeSpan.FromSeconds(10);
    public const int FailedScreenSeconds = 8;

    private readonly IBoothStore _store;
    private readonly ICamera _camera;
    private readonly IPrinter _printer;
    private readonly Compositor _compositor;
    private readonly EventFolders _folders;
    private readonly TimeProvider _time;
    private readonly Func<string> _newId;
    private readonly Channel<GuestCommand> _commands = Channel.CreateUnbounded<GuestCommand>();
    private readonly object _stateLock = new();
    private int _running;
    private CancellationTokenSource? _sessionCts;
    private BoothState _state = new IdleState(null);
    private LockedState? _lock;
    private int _lockVersion;

    public SessionEngine(IBoothStore store, ICamera camera, IPrinter printer, Compositor compositor,
        EventFolders folders, TimeProvider? time = null, Func<string>? newId = null)
    {
        _store = store;
        _camera = camera;
        _printer = printer;
        _compositor = compositor;
        _folders = folders;
        _time = time ?? TimeProvider.System;
        _newId = newId ?? (() => Guid.NewGuid().ToString());
        // When the camera drops or comes back, the start screen says so (between sessions only).
        _camera.StatusChanged += (_, _) => { if (!IsRunning) _ = RefreshIdleAsync(); };
    }

    public const string CameraProblem = "The camera is reconnecting. One moment, please.";
    public const string NoEventProblem = "No event is running. Open the operator screen to start one.";

    private bool CameraUsable => _camera.Status is CameraStatus.Ready or CameraStatus.Busy;

    public bool IsLocked { get { lock (_stateLock) return _lock != null; } }

    /// <summary>S08: closes the booth between sessions. Returns false while a session is running.</summary>
    public bool Lock(string heading, string message, TimeSpan? autoUnlockAfter = null)
    {
        if (IsRunning) return false;
        var unlockAt = autoUnlockAfter is { } d && d > TimeSpan.Zero ? _time.GetUtcNow() + d : (DateTimeOffset?)null;
        var state = new LockedState(heading, message, unlockAt);
        int version;
        lock (_stateLock)
        {
            if (IsRunning) return false;
            _lock = state;
            version = ++_lockVersion;
            _state = state;
        }
        StateChanged?.Invoke(this, state);
        if (autoUnlockAfter is { } after && after > TimeSpan.Zero)
        {
            _ = Task.Run(async () =>
            {
                await Task.Delay(after, _time);
                bool stillSame;
                lock (_stateLock) stillSame = _lockVersion == version && _lock != null;
                if (stillSame) await UnlockAsync();
            });
        }
        return true;
    }

    public async Task UnlockAsync()
    {
        lock (_stateLock)
        {
            _lock = null;
            _lockVersion++;
        }
        await RefreshIdleAsync();
    }

    public BoothState State { get { lock (_stateLock) return _state; } }
    public event EventHandler<BoothState>? StateChanged;

    /// <summary>Raised when something needs the operator: a failed print, a camera problem.</summary>
    public event EventHandler<string>? OperatorAlert;

    /// <summary>The running session's loop, for tests and for a clean shutdown.</summary>
    public Task? CurrentRun { get; private set; }

    public bool IsRunning => Volatile.Read(ref _running) == 1;

    /// <summary>Called on app start and when the operator changes the active event.</summary>
    public async Task RefreshIdleAsync(CancellationToken ct = default)
    {
        if (IsRunning) return;
        var ev = await _store.GetActiveEventAsync(ct);
        BoothState next;
        lock (_stateLock)
        {
            // Re-check under the lock: a session may have started, or the operator locked the booth, meanwhile.
            if (IsRunning) return;
            next = _lock ?? (BoothState)new IdleState(ev?.Name, ev == null ? NoEventProblem : CameraUsable ? null : CameraProblem);
            _state = next;
        }
        StateChanged?.Invoke(this, next);
    }

    /// <summary>S01 → S03. Returns false (and does nothing) if a session is already running or nothing is set up.</summary>
    public async Task<bool> StartAsync(string? layoutId = null, CancellationToken ct = default)
    {
        if (IsLocked) return false;
        if (Interlocked.CompareExchange(ref _running, 1, 0) != 0) return false;
        try
        {
            if (IsLocked) { Interlocked.Exchange(ref _running, 0); return false; }
            var ev = await _store.GetActiveEventAsync(ct);
            if (ev == null) { Release(new IdleState(null, NoEventProblem)); return false; }
            if (!CameraUsable) { Release(new IdleState(ev.Name, CameraProblem)); return false; }
            var settings = await _store.GetSettingsAsync(ev.Id, ct);
            var layouts = (await _store.GetLayoutsAsync(ev.Id, ct)).Where(l => l.IsEnabled && l.ShotsNeeded > 0).ToList();
            var layout = layoutId == null ? layouts.FirstOrDefault() : layouts.FirstOrDefault(l => l.Id == layoutId);
            if (layout == null) { Release(new IdleState(ev.Name, "This event has no layout with photo slots yet.")); return false; }

            try { _folders.Ensure(ev); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                OperatorAlert?.Invoke(this, $"Can't write to the photo folder {_folders.EventRoot(ev)}: {ex.Message}");
                Release(new IdleState(ev.Name, "The booth can't save photos right now. Please ask the host."));
                return false;
            }

            SessionRecord session;
            try { session = await _store.StartSessionAsync(ev.Id, layout.Id, layout.ShotsNeeded, ct); }
            catch (SessionAlreadyLiveException) { Interlocked.Exchange(ref _running, 0); return false; }

            DrainCommands(); // taps from before the session don't count
            _sessionCts = new CancellationTokenSource();
            CurrentRun = Task.Run(() => RunAsync(ev, settings, layout, session, _sessionCts.Token));
            return true;
        }
        catch
        {
            Interlocked.Exchange(ref _running, 0);
            throw;
        }
    }

    public void Send(GuestCommand command) => _commands.Writer.TryWrite(command);

    /// <summary>Operator stop. A session stopped before its print exists is kept as abandoned; after that it stays finished.</summary>
    public void Cancel() => _sessionCts?.Cancel();

    private async Task RunAsync(EventInfo ev, EventSettings s, Layout layout, SessionRecord session, CancellationToken ct)
    {
        int shots = layout.ShotsNeeded;
        bool ready = false;
        try
        {
            int retakesLeft = s.RetakesPerSession;
            for (int slot = 1; slot <= shots; slot++)
            {
                int take = 1;
                while (true)
                {
                    int countdown = slot == 1 && take == 1 ? s.CountdownFirstS : s.CountdownNextS;
                    for (int n = countdown; n >= 1; n--)
                    {
                        Set(new CountdownState(slot, shots, n, take > 1));
                        await Task.Delay(TimeSpan.FromSeconds(1), _time, ct);
                    }

                    Set(new CapturingState(slot, shots));
                    var image = await CaptureWithRetryAsync(ct);
                    var path = _folders.OriginalPath(ev, session.Id, slot, take);
                    await File.WriteAllBytesAsync(path, image.Jpeg, ct);
                    var (w, h) = ImageSize(image.Jpeg);
                    await _store.AddPhotoAsync(new PhotoRecord(_newId(), session.Id, slot, take, true, path, w, h, _time.GetUtcNow()), ct);

                    if (s.ReviewS <= 0) break;
                    bool canRetake = retakesLeft > 0;
                    var cmd = await CountdownWithCommandsAsync(s.ReviewS,
                        left => new ReviewState(slot, shots, path, left, canRetake),
                        c => c is GuestCommand.Retake && canRetake || c is GuestCommand.Done, ct);
                    if (cmd is GuestCommand.Retake)
                    {
                        retakesLeft--;
                        take++;
                        await _store.IncrementRetakesAsync(session.Id, ct);
                        continue;
                    }
                    break;
                }
            }

            Set(new ComposingState(shots));
            await _store.SetSessionStatusAsync(session.Id, SessionStatus.Composing, ct: ct);
            var photos = await _store.GetCurrentPhotosAsync(session.Id, ct);
            var bySlot = photos.ToDictionary(p => p.Slot, p => p.OriginalPath);
            var composite = await Task.Run(() => _compositor.Compose(layout, bySlot, s.MirrorSavedPhoto), ct);
            var printPath = _folders.PrintPath(ev, session.Id);
            await File.WriteAllBytesAsync(printPath, composite.Jpeg, ct);
            await _store.SetSessionStatusAsync(session.Id, SessionStatus.Ready, printPath, ct: ct);
            ready = true;

            await EndScreenAsync(s, layout, session, printPath, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            if (!ready) await SafeStatusAsync(session.Id, SessionStatus.Abandoned, "Stopped by the operator");
        }
        catch (Exception ex) when (ready)
        {
            // The print is already saved; a problem on the end screen doesn't undo the session.
            OperatorAlert?.Invoke(this, $"After the print was made: {ex.Message}");
        }
        catch (Exception ex)
        {
            await SafeStatusAsync(session.Id, SessionStatus.Failed, ex.Message);
            OperatorAlert?.Invoke(this, $"Session failed: {ex.Message}");
            var guestMessage = ex is CaptureFailedException
                ? "The camera didn't take that one. Please ask the host for help."
                : "Something went wrong with your photos. Please ask the host for help.";
            try
            {
                for (int n = FailedScreenSeconds; n >= 1; n--)
                {
                    Set(new FailedState(guestMessage, ex.Message, n));
                    await Task.Delay(TimeSpan.FromSeconds(1), _time, CancellationToken.None);
                }
            }
            catch { /* best effort */ }
        }
        finally
        {
            var ev2 = await SafeActiveEventAsync();
            Release(new IdleState(ev2?.Name, ev2 == null ? NoEventProblem : CameraUsable ? null : CameraProblem));
        }
    }

    private async Task EndScreenAsync(EventSettings s, Layout layout, SessionRecord session, string printPath, CancellationToken ct)
    {
        int copiesSent = 0, guestLeft = s.GuestMaxCopies;
        string? problem = null;
        bool extended = false;
        DrainCommands(); // a second tap on "Keep it" must not skip the end screen

        if (s.AutoPrint)
        {
            Set(new FinishedState(printPath, s.EndScreenS, true, 0, guestLeft, null));
            var (sent, err) = await PrintAsync(session.Id, PrintReason.Auto, s.AutoPrintCopies, layout, printPath, ct);
            copiesSent += sent;
            problem = err;
        }

        var deadline = _time.GetUtcNow() + TimeSpan.FromSeconds(s.EndScreenS);
        while (true)
        {
            var left = deadline - _time.GetUtcNow();
            if (left <= TimeSpan.Zero) break;
            Set(new FinishedState(printPath, (int)Math.Ceiling(left.TotalSeconds), false, copiesSent, guestLeft, problem));
            var cmd = await WaitCommandAsync(left < TimeSpan.FromSeconds(1) ? left : TimeSpan.FromSeconds(1), ct);
            switch (cmd)
            {
                case GuestCommand.Done:
                    return;
                case GuestCommand.MoreTime when !extended:
                    extended = true;
                    deadline += TimeSpan.FromSeconds(s.EndScreenS);
                    break;
                case GuestCommand.Print p when guestLeft > 0 && p.Copies > 0:
                    int copies = Math.Min(p.Copies, guestLeft);
                    guestLeft -= copies;
                    Set(new FinishedState(printPath, (int)Math.Ceiling((deadline - _time.GetUtcNow()).TotalSeconds), true, copiesSent, guestLeft, problem));
                    var (sent, err) = await PrintAsync(session.Id, PrintReason.Guest, copies, layout, printPath, ct);
                    copiesSent += sent;
                    guestLeft += copies - sent; // copies that didn't print aren't used up
                    problem = err;
                    break;
            }
        }
    }

    private async Task<(int Sent, string? Error)> PrintAsync(string sessionId, PrintReason reason, int copies, Layout layout, string path, CancellationToken ct)
    {
        var job = await _store.TryAddPrintJobAsync(new PrintJobRecord(_newId(), sessionId, reason, copies, _printer.Name,
            PrintStatus.Queued, null, null, _time.GetUtcNow()), ct);
        if (job == null) return (0, null); // already auto-printed

        try
        {
            if (_printer is IPrinterHealth health && await health.GetProblemAsync(ct) is { } printerProblem)
            {
                await _store.UpdatePrintJobAsync(job.Id, PrintStatus.Error, null, printerProblem, ct);
                OperatorAlert?.Invoke(this, $"Printer: {printerProblem}");
                return (0, "The printer needs the host. Your photo is saved.");
            }
            var result = await _printer.SubmitAsync(new PrintRequest(path, copies, layout.WidthIn, layout.HeightIn, layout.PaperSizeName), ct);
            await _store.UpdatePrintJobAsync(job.Id, result.Status, result.WindowsJobId, result.Error, ct);
            if (result.Status == PrintStatus.Error)
            {
                OperatorAlert?.Invoke(this, $"Printer: {result.Error}");
                return (0, "The printer needs the host. Your photo is saved.");
            }
            return (copies, null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            await _store.UpdatePrintJobAsync(job.Id, PrintStatus.Error, null, ex.Message, CancellationToken.None);
            OperatorAlert?.Invoke(this, $"Printer: {ex.Message}");
            return (0, "The printer needs the host. Your photo is saved.");
        }
    }

    private async Task<CapturedImage> CaptureWithRetryAsync(CancellationToken ct)
    {
        Exception? last = null;
        for (int attempt = 1; attempt <= 2; attempt++)
        {
            using var timeout = new CancellationTokenSource(CaptureTimeout, _time);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timeout.Token);
            try
            {
                return await _camera.CaptureAsync(linked.Token).WaitAsync(CaptureTimeout, _time, ct);
            }
            catch (TimeoutException)
            {
                last = new TimeoutException($"No photo from the camera within {CaptureTimeout.TotalSeconds:0} s.");
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                last = new TimeoutException($"No photo from the camera within {CaptureTimeout.TotalSeconds:0} s.");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                last = ex;
            }
        }
        throw new CaptureFailedException(last?.Message ?? "Capture failed.", last);
    }

    /// <summary>Counts down whole seconds, showing <paramref name="screen"/>; returns early on an accepted command.</summary>
    private async Task<GuestCommand?> CountdownWithCommandsAsync(int seconds, Func<int, BoothState> screen,
        Func<GuestCommand, bool> accept, CancellationToken ct)
    {
        DrainCommands(); // a tap meant for an earlier screen must not act on this one
        var deadline = _time.GetUtcNow() + TimeSpan.FromSeconds(seconds);
        while (true)
        {
            var left = deadline - _time.GetUtcNow();
            if (left <= TimeSpan.Zero) return null;
            Set(screen((int)Math.Ceiling(left.TotalSeconds)));
            var wait = left < TimeSpan.FromSeconds(1) ? left : TimeSpan.FromSeconds(1);
            var cmd = await WaitCommandAsync(wait, ct);
            if (cmd != null && accept(cmd)) return cmd;
        }
    }

    private void DrainCommands()
    {
        while (_commands.Reader.TryRead(out _)) { }
    }

    private async Task<GuestCommand?> WaitCommandAsync(TimeSpan timeout, CancellationToken ct)
    {
        using var timer = new CancellationTokenSource(timeout, _time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timer.Token);
        try
        {
            return await _commands.Reader.ReadAsync(linked.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return null;
        }
    }

    private static (int W, int H) ImageSize(byte[] jpeg)
    {
        using var codec = SKCodec.Create(new SKMemoryStream(jpeg));
        if (codec == null) return (0, 0);
        var info = codec.Info;
        return codec.EncodedOrigin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop
            or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom
            ? (info.Height, info.Width) : (info.Width, info.Height);
    }

    private void Set(BoothState state)
    {
        lock (_stateLock) _state = state;
        StateChanged?.Invoke(this, state);
    }

    private void Release(BoothState idle)
    {
        Set(idle);
        Interlocked.Exchange(ref _running, 0);
    }

    private async Task SafeStatusAsync(string sessionId, SessionStatus status, string error)
    {
        try { await _store.SetSessionStatusAsync(sessionId, status, error: error); } catch { /* logged by caller */ }
    }

    private async Task<EventInfo?> SafeActiveEventAsync()
    {
        try { return await _store.GetActiveEventAsync(); } catch { return null; }
    }
}

public sealed class CaptureFailedException(string message, Exception? inner) : Exception(message, inner);

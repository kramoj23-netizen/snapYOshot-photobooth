namespace Booth.Core;

/// <summary>Everything the session engine needs from storage. Booth.Data implements it on SQLite.</summary>
public interface IBoothStore
{
    Task<EventInfo?> GetActiveEventAsync(CancellationToken ct = default);
    Task<IReadOnlyList<EventInfo>> ListEventsAsync(CancellationToken ct = default);
    Task<EventSettings> GetSettingsAsync(string eventId, CancellationToken ct = default);
    Task<IReadOnlyList<Layout>> GetLayoutsAsync(string eventId, CancellationToken ct = default);

    /// <summary>Throws <see cref="SessionAlreadyLiveException"/> if a session is already capturing or composing.</summary>
    Task<SessionRecord> StartSessionAsync(string eventId, string layoutId, int shotsNeeded, CancellationToken ct = default);

    /// <summary>Adds a take and makes it the current one for its slot, in one transaction.</summary>
    Task AddPhotoAsync(PhotoRecord photo, CancellationToken ct = default);

    Task<IReadOnlyList<PhotoRecord>> GetCurrentPhotosAsync(string sessionId, CancellationToken ct = default);
    Task IncrementRetakesAsync(string sessionId, CancellationToken ct = default);
    Task SetSessionStatusAsync(string sessionId, SessionStatus status, string? compositePath = null, string? error = null, CancellationToken ct = default);
    Task<SessionRecord?> GetSessionAsync(string sessionId, CancellationToken ct = default);
    Task<IReadOnlyList<SessionRecord>> ListSessionsAsync(string eventId, int limit = 50, int offset = 0, CancellationToken ct = default);

    /// <summary>Returns null when the job would be a second auto-print for the session.</summary>
    Task<PrintJobRecord?> TryAddPrintJobAsync(PrintJobRecord job, CancellationToken ct = default);
    Task UpdatePrintJobAsync(string jobId, PrintStatus status, int? windowsJobId = null, string? error = null, CancellationToken ct = default);
    Task<IReadOnlyList<PrintJobRecord>> ListPrintJobsAsync(string sessionId, CancellationToken ct = default);

    /// <summary>At startup: sessions left capturing/composing become abandoned. Returns how many.</summary>
    Task<int> RecoverAsync(CancellationToken ct = default);

    /// <summary>Sessions still marked capturing or composing (only meaningful at startup, before any session runs).</summary>
    Task<IReadOnlyList<SessionRecord>> ListInterruptedSessionsAsync(CancellationToken ct = default);
}

public enum CameraStatus { Disconnected, Connecting, Ready, Busy, Error }

/// <summary>An encoded frame (JPEG or BMP) from the camera's live view.</summary>
public sealed record LiveFrame(ReadOnlyMemory<byte> EncodedImage, DateTimeOffset At);

public sealed record CapturedImage(byte[] Jpeg);

public interface ICamera : IAsyncDisposable
{
    string Name { get; }
    CameraStatus Status { get; }
    event EventHandler<CameraStatus>? StatusChanged;
    event EventHandler<LiveFrame>? LiveFrameArrived;
    Task ConnectAsync(CancellationToken ct = default);
    Task StartLiveViewAsync(CancellationToken ct = default);
    Task StopLiveViewAsync();
    Task<CapturedImage> CaptureAsync(CancellationToken ct = default);
}

public sealed record PrintRequest(string ImagePath, int Copies, double WidthIn, double HeightIn, string? PaperSizeName);

public sealed record PrintSubmitResult(PrintStatus Status, int? WindowsJobId, string? Error = null);

public interface IPrinter
{
    string Name { get; }
    Task<PrintSubmitResult> SubmitAsync(PrintRequest request, CancellationToken ct = default);
}

/// <summary>Optional: a printer that can say it's out of paper, jammed or offline before a job is sent.</summary>
public interface IPrinterHealth
{
    /// <summary>Null when the printer is ready; otherwise a short reason for the operator.</summary>
    Task<string?> GetProblemAsync(CancellationToken ct = default);
}

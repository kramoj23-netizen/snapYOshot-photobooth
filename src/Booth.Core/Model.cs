namespace Booth.Core;

public sealed record EventInfo(string Id, string Name, string FolderName, bool IsActive, DateTimeOffset CreatedAt);

/// <summary>Per-event timing and print rules. Limits match the checks in schema.sql.</summary>
public sealed record EventSettings(
    string EventId,
    int CountdownFirstS = 5,
    int CountdownNextS = 3,
    int ReviewS = 2,
    int RetakesPerSession = 1,
    bool MirrorLiveView = true,
    bool MirrorSavedPhoto = false,
    bool AutoPrint = true,
    int AutoPrintCopies = 1,
    int GuestMaxCopies = 2,
    int IdleTimeoutS = 45,
    int EndScreenS = 20,
    string ThemeJson = "{}")
{
    /// <summary>Returns one message per invalid field, keyed by field name. Empty = valid.</summary>
    public IReadOnlyDictionary<string, string> Validate()
    {
        var errors = new Dictionary<string, string>();
        void Range(string name, int value, int min, int max, string unit)
        {
            if (value < min || value > max) errors[name] = $"Must be {min} to {max} {unit}";
        }
        Range(nameof(CountdownFirstS), CountdownFirstS, 0, 30, "seconds");
        Range(nameof(CountdownNextS), CountdownNextS, 0, 30, "seconds");
        Range(nameof(ReviewS), ReviewS, 0, 15, "seconds");
        Range(nameof(RetakesPerSession), RetakesPerSession, 0, 4, "retakes");
        Range(nameof(AutoPrintCopies), AutoPrintCopies, 1, 10, "copies");
        Range(nameof(GuestMaxCopies), GuestMaxCopies, 0, 10, "copies");
        Range(nameof(IdleTimeoutS), IdleTimeoutS, 10, 600, "seconds");
        Range(nameof(EndScreenS), EndScreenS, 5, 300, "seconds");
        return errors;
    }
}

public enum CutMode { None, Strip2x6 }

public sealed record Placeholder(
    string Id,
    int Slot,
    double XIn,
    double YIn,
    double WidthIn,
    double HeightIn,
    double RotationDeg = 0,
    int ZIndex = 0);

/// <summary>
/// A print layout. With <see cref="CutMode.Strip2x6"/> the placeholders and the overlay
/// describe ONE strip (half the media along its long side); the compositor draws it twice.
/// </summary>
public sealed record Layout(
    string Id,
    string EventId,
    string Name,
    double WidthIn,
    double HeightIn,
    int Dpi,
    CutMode CutMode,
    string BackgroundColor,
    string? OverlayPath,
    IReadOnlyList<Placeholder> Placeholders,
    int SortOrder = 0,
    bool IsEnabled = true,
    string? PaperSizeName = null)
{
    public int ShotsNeeded => Placeholders.Count == 0 ? 0 : Placeholders.Max(p => p.Slot);

    /// <summary>Size of the area the placeholders live in: the whole page, or one strip.</summary>
    public (double WidthIn, double HeightIn) DesignArea => CutMode == CutMode.Strip2x6
        ? (WidthIn < HeightIn ? (WidthIn / 2, HeightIn) : (WidthIn, HeightIn / 2))
        : (WidthIn, HeightIn);
}

public enum SessionStatus { Capturing, Composing, Ready, Abandoned, Failed }

public sealed record SessionRecord(
    string Id,
    string EventId,
    string? LayoutId,
    SessionStatus Status,
    int ShotsNeeded,
    int RetakesUsed,
    string? CompositePath,
    DateTimeOffset StartedAt,
    DateTimeOffset? FinishedAt,
    string? Error);

public sealed record PhotoRecord(
    string Id,
    string SessionId,
    int Slot,
    int Take,
    bool IsCurrent,
    string OriginalPath,
    int WidthPx,
    int HeightPx,
    DateTimeOffset CapturedAt);

public enum PrintReason { Auto, Guest, Reprint }

public enum PrintStatus { Queued, Spooled, Done, Error, Cancelled }

public sealed record PrintJobRecord(
    string Id,
    string SessionId,
    PrintReason Reason,
    int Copies,
    string PrinterName,
    PrintStatus Status,
    int? WindowsJobId,
    string? Error,
    DateTimeOffset CreatedAt);

public sealed class SessionAlreadyLiveException(string message) : Exception(message);

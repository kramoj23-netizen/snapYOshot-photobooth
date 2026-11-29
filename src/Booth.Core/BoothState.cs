namespace Booth.Core;

/// <summary>What the guest screen shows. One type per screen so the UI can pick a view by type.</summary>
public abstract record BoothState;

/// <summary>S01. Waiting for a guest.</summary>
public sealed record IdleState(string? EventName, string? Problem = null) : BoothState;

/// <summary>S03. Counting down to shot <see cref="Slot"/> of <see cref="ShotsNeeded"/>.</summary>
public sealed record CountdownState(int Slot, int ShotsNeeded, int SecondsLeft, bool IsRetake) : BoothState;

/// <summary>S03, at zero: the shutter is firing and the photo downloading.</summary>
public sealed record CapturingState(int Slot, int ShotsNeeded) : BoothState;

/// <summary>S04. Showing the shot just taken.</summary>
public sealed record ReviewState(int Slot, int ShotsNeeded, string PhotoPath, int SecondsLeft, bool CanRetake) : BoothState;

/// <summary>S05. Building the print.</summary>
public sealed record ComposingState(int ShotsNeeded) : BoothState;

/// <summary>S06/S07. The finished print, with printing status and the guest's options.</summary>
public sealed record FinishedState(
    string CompositePath,
    int SecondsLeft,
    bool IsPrinting,
    int CopiesSent,
    int GuestCopiesLeft,
    string? PrintProblem) : BoothState;

/// <summary>Something went wrong. Guests see a friendly line; the operator detail goes to the log and the desk.</summary>
public sealed record FailedState(string GuestMessage, string OperatorDetail, int SecondsLeft) : BoothState;

/// <summary>S08. The operator closed the booth for a while.</summary>
public sealed record LockedState(string Heading, string Message, DateTimeOffset? UnlockAt) : BoothState;

/// <summary>Things a guest can do. Commands that don't fit the current screen are ignored.</summary>
public abstract record GuestCommand
{
    public sealed record Retake : GuestCommand;
    public sealed record Print(int Copies) : GuestCommand;
    public sealed record Done : GuestCommand;
    public sealed record MoreTime : GuestCommand;
}

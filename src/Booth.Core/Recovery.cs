namespace Booth.Core;

/// <summary>
/// Runs once at startup, before any session. A session interrupted after every photo was taken is rebuilt
/// into its print (not printed: the guest is gone; it's in the gallery for a reprint). Anything less is kept as incomplete.
/// </summary>
public static class Recovery
{
    public const string RebuiltNote = "Rebuilt after the app closed. Not printed yet.";

    public sealed record Result(int Rebuilt, int Incomplete);

    public static async Task<Result> RunAsync(IBoothStore store, Compositor compositor, EventFolders folders, CancellationToken ct = default)
    {
        var interrupted = await store.ListInterruptedSessionsAsync(ct);
        if (interrupted.Count == 0) return new Result(0, 0);
        var events = (await store.ListEventsAsync(ct)).ToDictionary(e => e.Id);
        int rebuilt = 0;

        foreach (var s in interrupted)
        {
            try
            {
                if (!events.TryGetValue(s.EventId, out var ev) || s.LayoutId == null) continue;
                var layout = (await store.GetLayoutsAsync(ev.Id, ct)).FirstOrDefault(l => l.Id == s.LayoutId);
                if (layout == null) continue;
                var photos = (await store.GetCurrentPhotosAsync(s.Id, ct)).Where(p => File.Exists(p.OriginalPath)).ToDictionary(p => p.Slot, p => p.OriginalPath);
                bool complete = Enumerable.Range(1, layout.ShotsNeeded).All(photos.ContainsKey);
                if (!complete) continue;

                folders.Ensure(ev);
                var settings = await store.GetSettingsAsync(ev.Id, ct);
                var result = compositor.Compose(layout, photos, settings.MirrorSavedPhoto);
                var printPath = folders.PrintPath(ev, s.Id);
                await File.WriteAllBytesAsync(printPath, result.Jpeg, ct);
                await store.SetSessionStatusAsync(s.Id, SessionStatus.Ready, printPath, RebuiltNote, ct);
                rebuilt++;
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                // Leave it for RecoverAsync to mark incomplete.
            }
        }

        int incomplete = await store.RecoverAsync(ct);
        return new Result(rebuilt, incomplete);
    }
}

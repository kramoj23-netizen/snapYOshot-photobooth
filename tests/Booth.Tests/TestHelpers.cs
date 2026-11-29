using System.Collections.Concurrent;
using Booth.Core;
using Booth.Data;
using Booth.Devices;
using Microsoft.Extensions.Time.Testing;

namespace Booth.Tests;

/// <summary>A temp folder with a migrated, seeded database, a fake camera and a folder printer.</summary>
public sealed class Rig : IAsyncDisposable
{
    public string Root { get; } = Path.Combine(Path.GetTempPath(), "booth-tests", Guid.NewGuid().ToString("N"));
    public FakeTimeProvider Time { get; } = new(new DateTimeOffset(2026, 11, 29, 20, 0, 0, TimeSpan.Zero));
    public SqliteBoothStore Store { get; }
    public FakeCamera Camera { get; } = new(600, 400);
    public FolderPrinter Printer { get; }
    public EventFolders Folders { get; }
    public SessionEngine Engine { get; private set; } = null!;
    public ConcurrentQueue<BoothState> States { get; } = new();

    private Rig()
    {
        Directory.CreateDirectory(Root);
        Store = new SqliteBoothStore(Path.Combine(Root, "booth.db"), Time);
        Printer = new FolderPrinter(Path.Combine(Root, "printed"));
        Folders = new EventFolders(Path.Combine(Root, "data"));
    }

    public static async Task<Rig> CreateAsync(Func<EventSettings, EventSettings>? settings = null)
    {
        var rig = new Rig();
        await rig.Store.MigrateAsync(rig.Folders.DataRoot);
        await rig.Store.SeedDemoIfEmptyAsync();
        await rig.Camera.ConnectAsync();
        // The engine is created after the camera connects so its status-change refresh doesn't race the test.
        rig.Engine = new SessionEngine(rig.Store, rig.Camera, rig.Printer, new Compositor(), rig.Folders, rig.Time);
        rig.Engine.StateChanged += (_, s) => rig.States.Enqueue(s);
        if (settings != null)
        {
            var ev = (await rig.Store.GetActiveEventAsync())!;
            await rig.Store.SaveSettingsAsync(settings(await rig.Store.GetSettingsAsync(ev.Id)));
        }
        return rig;
    }

    /// <summary>Moves the fake clock forward in small steps, giving the engine real time to react, until <paramref name="done"/>.</summary>
    public async Task PumpUntilAsync(Func<bool> done, int maxSteps = 4000)
    {
        for (int i = 0; i < maxSteps; i++)
        {
            if (done()) return;
            Time.Advance(TimeSpan.FromMilliseconds(250));
            await Task.Delay(2);
        }
        throw new TimeoutException("The engine never reached the expected state. States: " +
            string.Join(" > ", States.Select(s => s.GetType().Name).Distinct()));
    }

    public async Task RunSessionToEndAsync()
    {
        await PumpUntilAsync(() => Engine.CurrentRun?.IsCompleted == true);
        await Engine.CurrentRun!;
    }

    public async ValueTask DisposeAsync()
    {
        await Camera.DisposeAsync();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(Root, true); } catch (IOException) { }
    }
}

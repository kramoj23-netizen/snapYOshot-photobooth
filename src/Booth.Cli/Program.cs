using Booth.Core;
using Booth.Data;
using Booth.Devices;

// Headless booth: runs real sessions with the test camera and prints into a folder.
// Usage: dotnet run --project src/Booth.Cli -- [output-folder] [--strip] [--sessions N]
var argsList = args.ToList();
bool strip = argsList.Remove("--strip");
int sessions = 1;
int idx = argsList.IndexOf("--sessions");
if (idx >= 0) { sessions = int.Parse(argsList[idx + 1], System.Globalization.CultureInfo.InvariantCulture); argsList.RemoveRange(idx, 2); }
var root = Path.GetFullPath(argsList.FirstOrDefault() ?? "sample-output");
Directory.CreateDirectory(root);

var store = new SqliteBoothStore(Path.Combine(root, "booth.db"));
var folders = new EventFolders(Path.Combine(root, "data"));
await store.MigrateAsync(folders.DataRoot);
if (await store.SeedDemoIfEmptyAsync()) Console.WriteLine("Seeded the demo event.");
int recovered = await store.RecoverAsync();
if (recovered > 0) Console.WriteLine($"Recovered {recovered} interrupted session(s).");

var ev = (await store.GetActiveEventAsync())!;
await store.SaveSettingsAsync((await store.GetSettingsAsync(ev.Id)) with
{
    CountdownFirstS = 2, CountdownNextS = 1, ReviewS = 1, EndScreenS = 5, AutoPrint = true, AutoPrintCopies = 1,
});
var layout = (await store.GetLayoutsAsync(ev.Id)).First(l => l.CutMode == (strip ? CutMode.Strip2x6 : CutMode.None));

await using var camera = new FakeCamera { CaptureDelay = TimeSpan.FromMilliseconds(300) };
await camera.ConnectAsync();
var printer = new FolderPrinter(Path.Combine(root, "printed"));
var engine = new SessionEngine(store, camera, printer, new Compositor(), folders);

string last = "";
engine.StateChanged += (_, s) =>
{
    var line = s switch
    {
        CountdownState c => $"  shot {c.Slot}/{c.ShotsNeeded}: {c.SecondsLeft}",
        CapturingState c => $"  shot {c.Slot}/{c.ShotsNeeded}: click",
        ReviewState r => $"  review shot {r.Slot}",
        ComposingState => "  building the print",
        FinishedState f when f.IsPrinting => "  printing",
        FinishedState f => $"  done: {f.CopiesSent} cop{(f.CopiesSent == 1 ? "y" : "ies")} printed{(f.PrintProblem is { } p ? " / " + p : "")}",
        FailedState f => $"  FAILED: {f.OperatorDetail}",
        IdleState => "  back to the start screen",
        _ => s.ToString(),
    };
    if (line != last) Console.WriteLine(last = line);
    if (s is FinishedState { IsPrinting: false }) engine.Send(new GuestCommand.Done());
};
engine.OperatorAlert += (_, a) => Console.WriteLine($"  OPERATOR: {a}");

for (int i = 1; i <= sessions; i++)
{
    Console.WriteLine($"Session {i} on \"{ev.Name}\", layout \"{layout.Name}\"");
    if (!await engine.StartAsync(layout.Id)) { Console.WriteLine("  could not start"); return 1; }
    await engine.CurrentRun!;
}

var done = await store.ListSessionsAsync(ev.Id, 1);
Console.WriteLine($"Print file: {done[0].CompositePath}");
return 0;

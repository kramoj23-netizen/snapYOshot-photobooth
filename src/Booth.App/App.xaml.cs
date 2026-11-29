using System.Drawing.Printing;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using Booth.Core;
using Booth.Data;
using Booth.Devices;
using Booth.Devices.Windows;

namespace Booth.App;

/// <summary>
/// Composition root. Command line:
///   --design             open the design-check window instead of the booth
///   --windowed           don't go full screen (development)
///   --camera fake|webcam pick the camera (default: the saved setting, else webcam, else the test camera)
///   --printer "Name"     a Windows printer (default: the saved setting, else the Windows default printer)
///   --print-to-folder    "print" into a folder instead of a printer
///   --data "D:\Booth"    where the database and event folders live (default: %ProgramData%\Booth)
/// </summary>
public partial class App : Application
{
    public static string DataRoot { get; private set; } = "";
    public static SqliteBoothStore Store { get; private set; } = null!;
    public static SessionEngine Engine { get; private set; } = null!;
    public static ICamera Camera { get; private set; } = null!;
    public static IPrinter Printer { get; private set; } = null!;
    public static List<string> StartupAlerts { get; } = [];

    /// <summary>Set only when the operator chose "Close the app" behind the PIN. Until then the full-screen booth refuses to close.</summary>
    public static bool AllowExit { get; set; }

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnUnhandled;
        var args = e.Args.ToList();

        if (args.Contains("--design"))
        {
            MainWindow = new DesignWindow();
            MainWindow.Show();
            return;
        }

        try
        {
            await StartBoothAsync(args);
        }
        catch (Exception ex)
        {
            Log.Error("Startup failed", ex);
            MessageBox.Show($"The booth couldn't start:\n\n{ex.Message}\n\nDetails are in the log folder.", "Booth",
                MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    private async Task StartBoothAsync(List<string> args)
    {
        DataRoot = Option(args, "--data") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Booth");
        Directory.CreateDirectory(DataRoot);
        Log.Init(Path.Combine(DataRoot, "logs"));
        Log.Info($"Starting. Data folder: {DataRoot}");

        Store = new SqliteBoothStore(Path.Combine(DataRoot, "booth.db"));
        var folders = new EventFolders(Path.Combine(DataRoot, "events"));
        await Store.MigrateAsync(folders.DataRoot);
        if (await Store.SeedDemoIfEmptyAsync()) Log.Info("Seeded the demo event.");
        int recovered = await Store.RecoverAsync();
        if (recovered > 0) StartupAlerts.Add($"{recovered} session(s) were interrupted when the app last closed. Their photos are kept.");

        var saved = await Store.GetAppSettingsAsync();
        Camera = await ConnectCameraAsync(Option(args, "--camera") ?? saved.CameraKind, saved.CameraId);
        Printer = PickPrinter(args, saved.PrinterName);
        Log.Info($"Camera: {Camera.Name}. Printer: {Printer.Name}.");

        Engine = new SessionEngine(Store, Camera, Printer, new Compositor(), folders);
        Engine.OperatorAlert += (_, msg) => Log.Warn(msg);

        var stage = new StageWindow(new StageViewModel(Engine, Camera, Store), fullScreen: !args.Contains("--windowed"));
        MainWindow = stage;
        stage.Show();
        await Engine.RefreshIdleAsync();
        try { await Camera.StartLiveViewAsync(); }
        catch (Exception ex) { StartupAlerts.Add($"Live view didn't start: {ex.Message}"); }
    }

    private static async Task<ICamera> ConnectCameraAsync(string kind, string? id)
    {
        if (kind == "fake")
        {
            var fake = new FakeCamera();
            await fake.ConnectAsync();
            return fake;
        }
        try
        {
            var webcam = new WebcamCamera(id);
            await webcam.ConnectAsync();
            return webcam;
        }
        catch (Exception ex)
        {
            // Canon support arrives in milestone 2. Until a camera works, the booth still runs on the test camera.
            StartupAlerts.Add($"No camera: {ex.Message} Using the test camera instead.");
            var fake = new FakeCamera();
            await fake.ConnectAsync();
            return fake;
        }
    }

    private static IPrinter PickPrinter(List<string> args, string? savedName)
    {
        if (args.Contains("--print-to-folder"))
            return new FolderPrinter(Path.Combine(DataRoot, "printed"));
        var name = Option(args, "--printer") ?? savedName;
        if (string.IsNullOrEmpty(name))
        {
            try { name = new PrinterSettings().PrinterName; } catch { name = null; }
        }
        if (string.IsNullOrEmpty(name) || !WindowsPrinter.ListPrinters().Contains(name))
        {
            StartupAlerts.Add("No printer found. Prints are saved to the 'printed' folder instead.");
            return new FolderPrinter(Path.Combine(DataRoot, "printed"));
        }
        return new WindowsPrinter(name);
    }

    private static string? Option(List<string> args, string name)
    {
        int i = args.IndexOf(name);
        return i >= 0 && i + 1 < args.Count ? args[i + 1] : null;
    }

    private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        // A booth must keep running at an event: log it, tell the operator, carry on.
        Log.Error("Unhandled UI error", e.Exception);
        e.Handled = true;
    }

    protected override async void OnExit(ExitEventArgs e)
    {
        try
        {
            Engine?.Cancel();
            if (Camera != null) await Camera.DisposeAsync();
        }
        catch (Exception ex) { Log.Error("Shutdown", ex); }
        base.OnExit(e);
    }
}

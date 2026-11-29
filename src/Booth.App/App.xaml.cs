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
///   --camera fake|webcam|canon  pick the camera (default: the saved setting; see Operator > Camera)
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
    public static CameraWatchdog? Watchdog { get; private set; }
    public static EventFolders Folders { get; private set; } = null!;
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
            MessageBox.Show($"The booth couldn't start:\n\n{ex.Message}\n\nDetails are in the log folder.", "snapYOshot",
                MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    private async Task StartBoothAsync(List<string> args)
    {
        DataRoot = Option(args, "--data") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "snapYOshot");
        Directory.CreateDirectory(DataRoot);
        Log.Init(Path.Combine(DataRoot, "logs"));
        Log.Info($"Starting. Data folder: {DataRoot}");

        Store = new SqliteBoothStore(Path.Combine(DataRoot, "snapyoshot.db"));
        var folders = new EventFolders(Path.Combine(DataRoot, "events"));
        Folders = folders;
        await Store.MigrateAsync(folders.DataRoot);
        if (await Store.SeedDemoIfEmptyAsync()) Log.Info("Seeded the demo event.");
        var recovered = await Recovery.RunAsync(Store, new Compositor(), folders);
        if (recovered.Rebuilt > 0)
            StartupAlerts.Add($"{recovered.Rebuilt} session(s) were interrupted after every photo was taken. Their prints were rebuilt; reprint them from the gallery.");
        if (recovered.Incomplete > 0)
            StartupAlerts.Add($"{recovered.Incomplete} session(s) were interrupted before all photos were taken. Their photos are kept.");

        var saved = await Store.GetAppSettingsAsync();
        Camera = await ConnectCameraAsync(Option(args, "--camera") ?? saved.CameraKind, saved.CameraId);
        Printer = PickPrinter(args, saved.PrinterName);
        Log.Info($"Camera: {Camera.Name}. Printer: {Printer.Name}.");

        Engine = new SessionEngine(Store, Camera, Printer, new Compositor(), folders);
        Engine.OperatorAlert += (_, msg) => Log.Warn(msg);
        Watchdog = new CameraWatchdog(Camera);
        Watchdog.OperatorAlert += (_, msg) => Log.Warn(msg);

        var stage = new StageWindow(new StageViewModel(Engine, Camera, Store), fullScreen: !args.Contains("--windowed"));
        MainWindow = stage;
        stage.Show();
        await Engine.RefreshIdleAsync();
        if (Camera.Status == CameraStatus.Ready)
        {
            try { await Camera.StartLiveViewAsync(); }
            catch (Exception ex) { stage.ViewModel.AddAlert($"Live view didn't start: {ex.Message}"); }
        }
        Watchdog.OperatorAlert += (_, msg) => Current.Dispatcher.BeginInvoke(() => stage.ViewModel.AddAlert(msg));
        Watchdog.Start(); // from here on, a dropped camera is reconnected automatically
    }

    private static async Task<ICamera> ConnectCameraAsync(string kind, string? id)
    {
        ICamera camera = kind switch
        {
            "fake" => new FakeCamera(),
            "canon" => new CanonCamera(id),
            _ => new WebcamCamera(id),
        };
        try
        {
            await camera.ConnectAsync();
        }
        catch (Exception ex)
        {
            // Not fatal: the booth starts with "camera reconnecting" and the watchdog keeps trying.
            StartupAlerts.Add($"Camera not connected yet: {ex.Message}");
        }
        return camera;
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
            if (Watchdog != null) await Watchdog.DisposeAsync();
            if (Camera != null) await Camera.DisposeAsync();
        }
        catch (Exception ex) { Log.Error("Shutdown", ex); }
        base.OnExit(e);
    }
}

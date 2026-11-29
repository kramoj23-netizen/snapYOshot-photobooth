using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Booth.Core;
using Booth.Data;

namespace Booth.App;

/// <summary>Everything the guest screens bind to. Engine events arrive on worker threads and are marshalled here.</summary>
public sealed class StageViewModel : INotifyPropertyChanged
{
    private readonly SessionEngine _engine;
    private readonly ICamera _camera;
    private int _frameInFlight;
    private BoothState _state = new IdleState(null);
    private ImageSource? _liveView;
    private bool _mirrorLiveView = true;
    private int _copies = 1;
    private string? _lastComposite;
    private ImageSource? _composite;

    public StageViewModel(SessionEngine engine, ICamera camera, SqliteBoothStore store)
    {
        _engine = engine;
        _camera = camera;
        Store = store;
        StartCommand = new RelayCommand(async () =>
        {
            var ev = await store.GetActiveEventAsync();
            if (ev != null) MirrorLiveView = (await store.GetSettingsAsync(ev.Id)).MirrorLiveView;
            await engine.StartAsync();
        }, () => State is IdleState { Problem: null });
        RetakeCommand = new RelayCommand(() => engine.Send(new GuestCommand.Retake()));
        KeepCommand = new RelayCommand(() => engine.Send(new GuestCommand.Done()));
        PrintCommand = new RelayCommand(() => engine.Send(new GuestCommand.Print(Copies)),
            () => State is FinishedState { IsPrinting: false, GuestCopiesLeft: > 0 });
        DoneCommand = new RelayCommand(() => engine.Send(new GuestCommand.Done()));
        MoreTimeCommand = new RelayCommand(() => engine.Send(new GuestCommand.MoreTime()));
        FewerCopiesCommand = new RelayCommand(() => Copies--, () => Copies > 1);
        MoreCopiesCommand = new RelayCommand(() => Copies++, () => State is FinishedState f && Copies < f.GuestCopiesLeft);
        OperatorCommand = new RelayCommand(() => OperatorRequested?.Invoke(this, EventArgs.Empty));
        _lockTimer.Tick += (_, _) => UpdateLockCountdown();

        engine.StateChanged += (_, s) => Application.Current.Dispatcher.BeginInvoke(() => State = s);
        engine.OperatorAlert += (_, a) => Application.Current.Dispatcher.BeginInvoke(() => AddAlert(a));
        camera.LiveFrameArrived += OnLiveFrame;
        foreach (var a in App.StartupAlerts) AddAlert(a);
    }

    public SqliteBoothStore Store { get; }

    public BoothState State
    {
        get => _state;
        private set
        {
            _state = value;
            if (value is FinishedState f)
            {
                if (f.CompositePath != _lastComposite)
                {
                    _lastComposite = f.CompositePath;
                    Composite = ImageLoader.Load(f.CompositePath, 1600);
                    Copies = 1;
                }
                if (Copies > Math.Max(1, f.GuestCopiesLeft)) Copies = Math.Max(1, f.GuestCopiesLeft);
            }
            OnChanged();
            OnChanged(nameof(IsLiveViewVisible));
            UpdateLockCountdown();
            CommandManager.InvalidateRequerySuggested();
        }
    }

    public ImageSource? LiveView { get => _liveView; private set { _liveView = value; OnChanged(); } }
    public ImageSource? Composite { get => _composite; private set { _composite = value; OnChanged(); } }
    public bool IsLiveViewVisible => State is CountdownState or CapturingState;
    public bool MirrorLiveView { get => _mirrorLiveView; set { _mirrorLiveView = value; OnChanged(); OnChanged(nameof(LiveViewScaleX)); } }
    public double LiveViewScaleX => MirrorLiveView ? -1 : 1;
    public int Copies { get => _copies; set { _copies = Math.Max(1, value); OnChanged(); CommandManager.InvalidateRequerySuggested(); } }

    /// <summary>Messages for the operator only. Guests see just a small dot on the operator corner.</summary>
    public ObservableCollection<string> OperatorAlerts { get; } = [];
    public bool HasOperatorAlerts => OperatorAlerts.Count > 0;

    public ICommand StartCommand { get; }
    public ICommand RetakeCommand { get; }
    public ICommand KeepCommand { get; }
    public ICommand PrintCommand { get; }
    public ICommand DoneCommand { get; }
    public ICommand MoreTimeCommand { get; }
    public ICommand FewerCopiesCommand { get; }
    public ICommand MoreCopiesCommand { get; }
    public ICommand OperatorCommand { get; }

    /// <summary>The lock screen's small operator button: the window opens the PIN prompt.</summary>
    public event EventHandler? OperatorRequested;

    /// <summary>"Back in 12 min" on the lock screen, refreshed every second.</summary>
    public string? LockCountdown { get => _lockCountdown; private set { _lockCountdown = value; OnChanged(); } }
    private string? _lockCountdown;
    private readonly System.Windows.Threading.DispatcherTimer _lockTimer = new() { Interval = TimeSpan.FromSeconds(1) };

    private void UpdateLockCountdown()
    {
        if (State is not LockedState { UnlockAt: { } at })
        {
            LockCountdown = null;
            _lockTimer.Stop();
            return;
        }
        var left = at - DateTimeOffset.UtcNow;
        LockCountdown = left <= TimeSpan.Zero ? "Opening…"
            : left.TotalMinutes >= 1 ? $"Back in {Math.Ceiling(left.TotalMinutes):0} min"
            : $"Back in {Math.Ceiling(left.TotalSeconds):0} s";
        if (!_lockTimer.IsEnabled) _lockTimer.Start();
    }

    public void AddAlert(string message)
    {
        OperatorAlerts.Insert(0, $"{DateTime.Now:HH:mm}  {message}");
        while (OperatorAlerts.Count > 50) OperatorAlerts.RemoveAt(OperatorAlerts.Count - 1);
        OnChanged(nameof(HasOperatorAlerts));
    }

    public void ClearAlerts()
    {
        OperatorAlerts.Clear();
        OnChanged(nameof(HasOperatorAlerts));
    }

    public Task RefreshIdleAsync() => _engine.RefreshIdleAsync();

    private void OnLiveFrame(object? sender, LiveFrame frame)
    {
        if (!IsLiveViewVisible) return;
        // Drop frames while the previous one is still being decoded or drawn, so live view never lags behind.
        if (Interlocked.CompareExchange(ref _frameInFlight, 1, 0) != 0) return;
        try
        {
            var image = ImageLoader.Decode(frame.EncodedImage, 1280);
            Application.Current.Dispatcher.BeginInvoke(() =>
            {
                LiveView = image;
                Interlocked.Exchange(ref _frameInFlight, 0);
            });
        }
        catch
        {
            Interlocked.Exchange(ref _frameInFlight, 0);
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnChanged([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public static class ImageLoader
{
    /// <summary>Loads a file fully into memory (no file lock), downscaled to <paramref name="maxWidth"/>, frozen for any thread.</summary>
    public static ImageSource? Load(string path, int maxWidth)
    {
        if (!File.Exists(path)) return null;
        var bmp = new BitmapImage();
        bmp.BeginInit();
        bmp.CacheOption = BitmapCacheOption.OnLoad;
        bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
        bmp.DecodePixelWidth = maxWidth;
        bmp.UriSource = new Uri(path, UriKind.Absolute);
        bmp.EndInit();
        bmp.Freeze();
        return bmp;
    }

    public static ImageSource Decode(ReadOnlyMemory<byte> encoded, int maxWidth)
    {
        using var ms = new MemoryStream(encoded.ToArray());
        var bmp = new BitmapImage();
        bmp.BeginInit();
        bmp.CacheOption = BitmapCacheOption.OnLoad;
        bmp.DecodePixelWidth = maxWidth;
        bmp.StreamSource = ms;
        bmp.EndInit();
        bmp.Freeze();
        return bmp;
    }
}

public sealed class RelayCommand(Func<Task> run, Func<bool>? canRun = null) : ICommand
{
    private bool _busy;

    public RelayCommand(Action run, Func<bool>? canRun = null) : this(() => { run(); return Task.CompletedTask; }, canRun) { }

    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }

    public bool CanExecute(object? parameter) => !_busy && (canRun?.Invoke() ?? true);

    public async void Execute(object? parameter)
    {
        // Ignore a second tap while the first is still running.
        if (_busy) return;
        _busy = true;
        CommandManager.InvalidateRequerySuggested();
        try { await run(); }
        catch (Exception ex) { Log.Error("Command failed", ex); }
        finally
        {
            _busy = false;
            CommandManager.InvalidateRequerySuggested();
        }
    }
}

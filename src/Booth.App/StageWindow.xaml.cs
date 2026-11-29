using System.Windows;
using System.Windows.Input;
using Booth.Core;

namespace Booth.App;

public partial class StageWindow : Window
{
    private static readonly TimeSpan TapWindow = TimeSpan.FromSeconds(3);
    private const int TapsNeeded = 5;
    private readonly Queue<DateTime> _taps = new();
    private readonly StageViewModel _vm;
    private readonly bool _fullScreen;
    private KioskKeyboard? _keys;

    public StageViewModel ViewModel => _vm;

    public StageWindow(StageViewModel vm, bool fullScreen)
    {
        InitializeComponent();
        _vm = vm;
        _fullScreen = fullScreen;
        DataContext = vm;
        Closing += (_, e) =>
        {
            // Alt+F4 or any other close request from the guest side is refused in kiosk mode.
            if (_fullScreen && !App.AllowExit)
            {
                e.Cancel = true;
                Log.Warn("Blocked an attempt to close the booth window without the operator PIN.");
            }
        };
        if (fullScreen)
        {
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            WindowState = WindowState.Maximized;
            Topmost = true;
            Loaded += (_, _) => _keys = new KioskKeyboard();
        }
        Closed += (_, _) => _keys?.Dispose();
        vm.OperatorRequested += (_, _) => _ = OpenOperatorAsync();
    }

    private void OnCornerTapped(object sender, MouseButtonEventArgs e)
    {
        var now = DateTime.UtcNow;
        _taps.Enqueue(now);
        while (_taps.Count > 0 && now - _taps.Peek() > TapWindow) _taps.Dequeue();
        if (_taps.Count >= TapsNeeded)
        {
            _taps.Clear();
            _ = OpenOperatorAsync();
        }
    }

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        // F12 opens the operator screen too (behind the PIN), for a keyboard at setup time.
        if (e.Key == Key.F12) _ = OpenOperatorAsync();
        if (e.Key == Key.Escape && !_fullScreen) Close();
    }

    private async Task OpenOperatorAsync()
    {
        var settings = await App.Store.GetAppSettingsAsync();
        if (settings.PinHash != null)
        {
            var pin = new PinDialog(settings.PinHash, settings.PinSalt) { Owner = this };
            if (pin.ShowDialog() != true) return;
        }
        Topmost = false;
        // The operator may need Alt+Tab or the Windows key while setting up.
        _keys?.Dispose();
        _keys = null;
        var desk = new DeskWindow(_vm) { Owner = this };
        desk.ShowDialog();
        Topmost = _fullScreen;
        if (_fullScreen) _keys = new KioskKeyboard();
        await _vm.RefreshIdleAsync();
    }
}

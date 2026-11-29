using System.Windows;
using System.Windows.Input;
using Booth.Core;

namespace Booth.App;

public partial class PinDialog : Window
{
    /// <summary>Shared so the lockout survives closing and reopening the dialog.</summary>
    private static readonly PinGate Gate = new();
    private readonly string? _hash;
    private readonly string? _salt;

    public PinDialog(string? hash, string? salt)
    {
        InitializeComponent();
        _hash = hash;
        _salt = salt;
        Loaded += (_, _) => PinBox.Focus();
    }

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) OnUnlock(sender, e);
    }

    private void OnUnlock(object sender, RoutedEventArgs e)
    {
        if (Gate.TryEnter(PinBox.Password, _hash, _salt))
        {
            DialogResult = true;
            return;
        }
        PinBox.Clear();
        var locked = Gate.LockedFor;
        Message.Text = locked > TimeSpan.Zero
            ? $"Too many tries. Wait {Math.Ceiling(locked.TotalSeconds):0} seconds."
            : "That PIN isn't right. Try again.";
        Message.Visibility = Visibility.Visible;
        Log.Warn("Wrong operator PIN entered.");
    }
}

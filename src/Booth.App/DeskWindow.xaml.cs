using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Booth.Core;

namespace Booth.App;

/// <summary>
/// Operator screens S09-S16. In this milestone Events, Security, Gallery and Alerts work;
/// the rest are placeholders that say what is coming. Pages are built in code to keep the shell small.
/// </summary>
public partial class DeskWindow : Window
{
    private readonly StageViewModel _vm;

    public DeskWindow(StageViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        CameraPill.Text = $"Camera: {App.Camera.Name}";
        PrinterPill.Text = $"Printer: {App.Printer.Name}";
        Nav.SelectedIndex = 0;
    }

    private async void OnNavChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Nav.SelectedItem is not ListBoxItem item) return;
        PageTitle.Text = item.Content as string;
        try
        {
            Page.Content = (item.Tag as string) switch
            {
                "S09" => await EventsPageAsync(),
                "S15" => await SecurityPageAsync(),
                "S16" => await GalleryPageAsync(),
                "Alerts" => AlertsPage(),
                "S10" => await CapturePageAsync(),
                "S11" => Stub("Design print layouts: place up to four photo slots, add your overlay, set the 2x6 strip cut.",
                              "Two layouts come ready to use: a four-up 6x4 and a classic 2x6 strip."),
                "S12" => Stub("Change the welcome, countdown and end screens: background, colours, wording."),
                "S13" => Stub("Pick and test the camera. Canon DSLR support with live view is next.",
                              $"Now using: {App.Camera.Name}. Start the app with --camera webcam or --camera fake to switch."),
                "S14" => Stub("Pick the printer and paper size (including the 2-inch cut), auto-print and copy limits.",
                              $"Now using: {App.Printer.Name}. Start the app with --printer \"Printer name\" to switch."),
                _ => Stub("Coming soon."),
            };
        }
        catch (Exception ex)
        {
            Log.Error("Operator page", ex);
            Page.Content = Stub("This page couldn't load.", ex.Message);
        }
    }

    // ---------- S09 Events ----------

    private async Task<UIElement> EventsPageAsync()
    {
        var panel = new StackPanel();
        panel.Children.Add(Muted("Pick which event the booth is running. Photos for each event go in their own folder."));

        var events = await App.Store.ListEventsAsync();
        if (events.Count == 0) panel.Children.Add(Body("No events yet. Create one for your next booking."));
        foreach (var ev in events)
        {
            var row = new DockPanel { Margin = new Thickness(0, 12, 0, 0), LastChildFill = true };
            var action = new Button
            {
                Content = ev.IsActive ? "Running" : "Run this event",
                IsEnabled = !ev.IsActive,
                Style = Res<Style>(ev.IsActive ? "DeskButton.Ghost" : "DeskButton.Secondary"),
                MinWidth = 140,
            };
            action.Click += async (_, _) =>
            {
                await App.Store.ActivateEventAsync(ev.Id);
                await _vm.RefreshIdleAsync();
                Page.Content = await EventsPageAsync();
            };
            DockPanel.SetDock(action, Dock.Right);
            row.Children.Add(action);
            var text = new StackPanel();
            text.Children.Add(new TextBlock { Text = ev.Name, Style = Res<Style>("DeskText.Body"), FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            text.Children.Add(Muted($"Created {ev.CreatedAt.ToLocalTime():d MMM yyyy} · folder {ev.FolderName}"));
            row.Children.Add(text);
            panel.Children.Add(row);
        }

        panel.Children.Add(Section("New event"));
        var name = new TextBox { Style = Res<Style>("DeskTextBox"), Width = 360, HorizontalAlignment = HorizontalAlignment.Left, MaxLength = 200 };
        System.Windows.Automation.AutomationProperties.SetName(name, "Event name");
        var error = Muted("");
        error.Foreground = Res<System.Windows.Media.Brush>("Brush.Danger");
        var create = new Button { Content = "Create event", Style = Res<Style>("DeskButton.Primary"), Margin = new Thickness(12, 0, 0, 0) };
        create.Click += async (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(name.Text)) { error.Text = "Give the event a name, like \"Smith wedding\"."; return; }
            await App.Store.CreateEventAsync(name.Text, DateOnly.FromDateTime(DateTime.Now));
            Page.Content = await EventsPageAsync();
        };
        var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 4) };
        line.Children.Add(name);
        line.Children.Add(create);
        panel.Children.Add(line);
        panel.Children.Add(error);
        panel.Children.Add(Muted("New events start with no layouts yet. The layout editor is coming next; until then, run the demo event."));
        return panel;
    }

    // ---------- S10 Capture (read-only for now) ----------

    private async Task<UIElement> CapturePageAsync()
    {
        var ev = await App.Store.GetActiveEventAsync();
        if (ev == null) return Stub("No event is running. Pick one under Events.");
        var s = await App.Store.GetSettingsAsync(ev.Id);
        return Stub("Editing these settings is coming next. Current values for this event:",
            $"Countdown before photo 1: {s.CountdownFirstS} s\nBefore the next photos: {s.CountdownNextS} s\n" +
            $"Review each photo: {s.ReviewS} s\nRetakes per session: {s.RetakesPerSession}\nMirror live view: {(s.MirrorLiveView ? "on" : "off")}\n" +
            $"Auto-print: {(s.AutoPrint ? $"on, {s.AutoPrintCopies} cop{(s.AutoPrintCopies == 1 ? "y" : "ies")}" : "off")}\n" +
            $"Extra copies a guest can print: {s.GuestMaxCopies}\nEnd screen: {s.EndScreenS} s");
    }

    // ---------- S15 Security ----------

    private async Task<UIElement> SecurityPageAsync()
    {
        var settings = await App.Store.GetAppSettingsAsync();
        var panel = new StackPanel();
        panel.Children.Add(Muted(settings.PinHash == null
            ? "No PIN yet: anyone who taps the corner five times can open this screen. Set one before your first event."
            : "A PIN is set. Change it here."));
        var pin1 = new PasswordBox { MaxLength = 8, Width = 200, MinHeight = 44, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 12, 0, 0) };
        var pin2 = new PasswordBox { MaxLength = 8, Width = 200, MinHeight = 44, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0) };
        System.Windows.Automation.AutomationProperties.SetName(pin1, "New PIN");
        System.Windows.Automation.AutomationProperties.SetName(pin2, "New PIN again");
        var msg = Muted("");
        var save = new Button { Content = "Save PIN", Style = Res<Style>("DeskButton.Primary"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 12, 0, 0) };
        save.Click += async (_, _) =>
        {
            if (!Pin.IsValidFormat(pin1.Password)) { msg.Text = "A PIN is 4 to 8 digits."; return; }
            if (pin1.Password != pin2.Password) { msg.Text = "The two PINs don't match."; return; }
            await App.Store.SetPinAsync(pin1.Password);
            msg.Text = "PIN saved.";
            pin1.Clear();
            pin2.Clear();
        };
        panel.Children.Add(Body("New PIN (4 to 8 digits)"));
        panel.Children.Add(pin1);
        panel.Children.Add(pin2);
        panel.Children.Add(save);
        panel.Children.Add(msg);
        panel.Children.Add(Section("Kiosk lock"));
        panel.Children.Add(Muted("Full screen and always on top are on. Blocking the Windows key and Alt+Tab is coming next."));
        return panel;
    }

    // ---------- S16 Gallery (list only for now) ----------

    private async Task<UIElement> GalleryPageAsync()
    {
        var ev = await App.Store.GetActiveEventAsync();
        if (ev == null) return Stub("No event is running.");
        var sessions = await App.Store.ListSessionsAsync(ev.Id, 100);
        var panel = new StackPanel();
        panel.Children.Add(Muted(sessions.Count == 0 ? "No sessions yet for this event." : $"{sessions.Count} most recent sessions. Reprinting from here is coming next."));
        foreach (var s in sessions)
        {
            var jobs = await App.Store.ListPrintJobsAsync(s.Id);
            int printed = jobs.Where(j => j.Status is PrintStatus.Done or PrintStatus.Spooled).Sum(j => j.Copies);
            var status = s.Status switch
            {
                SessionStatus.Ready => "Finished",
                SessionStatus.Abandoned => "Incomplete",
                SessionStatus.Failed => "Failed",
                _ => "In progress",
            };
            panel.Children.Add(Body($"{s.StartedAt.ToLocalTime():HH:mm:ss}   {status}   {printed} printed{(s.Error is { } err ? "   · " + err : "")}"));
        }
        return panel;
    }

    // ---------- Alerts ----------

    private UIElement AlertsPage()
    {
        var panel = new StackPanel();
        var clear = new Button { Content = "Clear alerts", Style = Res<Style>("DeskButton.Secondary"), HorizontalAlignment = HorizontalAlignment.Left };
        clear.Click += (_, _) => _vm.ClearAlerts();
        panel.Children.Add(clear);
        var list = new ItemsControl { Margin = new Thickness(0, 12, 0, 0) };
        list.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(nameof(StageViewModel.OperatorAlerts)) { Source = _vm });
        list.ItemTemplate = new DataTemplate
        {
            VisualTree = new FrameworkElementFactory(typeof(TextBlock)),
        };
        list.ItemTemplate.VisualTree.SetBinding(TextBlock.TextProperty, new Binding());
        list.ItemTemplate.VisualTree.SetValue(TextBlock.StyleProperty, Res<Style>("DeskText.Body"));
        list.ItemTemplate.VisualTree.SetValue(TextBlock.MarginProperty, new Thickness(0, 4, 0, 4));
        panel.Children.Add(list);
        panel.Children.Add(Muted("Guests never see these. A dot in the booth's top-left corner means there's something new here."));
        return panel;
    }

    // ---------- buttons ----------

    private void OnBackToBooth(object sender, RoutedEventArgs e) => Close();

    private void OnExitApp(object sender, RoutedEventArgs e)
    {
        var running = App.Engine.IsRunning ? " A guest session is in progress and will be kept as incomplete." : "";
        if (MessageBox.Show(this, $"Close the booth app?{running}", "Close the app", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
        {
            App.AllowExit = true;
            Application.Current.Shutdown();
        }
    }

    // ---------- helpers ----------

    private T Res<T>(string key) => (T)FindResource(key);

    private TextBlock Body(string text) => new() { Text = text, Style = Res<Style>("DeskText.Body"), Margin = new Thickness(0, 6, 0, 0) };
    private TextBlock Muted(string text) => new() { Text = text, Style = Res<Style>("DeskText.Muted"), Margin = new Thickness(0, 6, 0, 0) };
    private TextBlock Section(string text) => new() { Text = text, Style = Res<Style>("DeskText.Section"), Margin = new Thickness(0, 32, 0, 0) };

    private UIElement Stub(string what, string? detail = null)
    {
        var panel = new StackPanel();
        panel.Children.Add(Body(what));
        if (detail != null) panel.Children.Add(Muted(detail));
        return panel;
    }
}

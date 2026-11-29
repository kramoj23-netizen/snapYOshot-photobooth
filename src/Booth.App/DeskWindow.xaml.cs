using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Booth.Core;
using Booth.Data;
using Booth.Devices;
using Booth.Devices.Windows;
using IOPath = System.IO.Path;

namespace Booth.App;

/// <summary>
/// Operator screens S08-S16. Pages are built in code from the <see cref="Ui"/> helpers to keep the shell small.
/// S12 (screen editor) is the only placeholder left after milestone 2.
/// </summary>
public partial class DeskWindow : Window
{
    private readonly StageViewModel _vm;
    private readonly Ui _ui;

    public DeskWindow(StageViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        _ui = new Ui(this);
        CameraPill.Text = $"Camera: {App.Camera.Name} ({App.Camera.Status})";
        PrinterPill.Text = $"Printer: {App.Printer.Name}";
        App.Camera.StatusChanged += OnCameraStatus;
        Closed += (_, _) => App.Camera.StatusChanged -= OnCameraStatus;
        Nav.SelectedIndex = 0;
    }

    private void OnCameraStatus(object? sender, CameraStatus s) =>
        Dispatcher.BeginInvoke(() => CameraPill.Text = $"Camera: {App.Camera.Name} ({s})");

    private async void OnNavChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Nav.SelectedItem is not ListBoxItem item) return;
        PageTitle.Text = item.Content as string;
        await ShowPageAsync(item.Tag as string);
    }

    private async Task ShowPageAsync(string? tag)
    {
        try
        {
            Page.Content = tag switch
            {
                "S09" => await EventsPageAsync(),
                "S10" => await CapturePageAsync(),
                "S11" => await LayoutsPageAsync(),
                "S12" => Stub("Change the welcome, countdown and end screens: background, colours, wording. Coming next."),
                "S13" => await CameraPageAsync(),
                "S14" => await PrintingPageAsync(),
                "S15" => await SecurityPageAsync(),
                "S16" => await GalleryPageAsync(),
                "S08" => LockPage(),
                "Alerts" => AlertsPage(),
                _ => Stub("Coming soon."),
            };
        }
        catch (Exception ex)
        {
            Log.Error("Operator page", ex);
            Page.Content = Stub("This page couldn't load.", ex.Message);
        }
    }

    private async Task ReloadAsync() => await ShowPageAsync((Nav.SelectedItem as ListBoxItem)?.Tag as string);

    // ---------- S09 Events ----------

    private async Task<UIElement> EventsPageAsync()
    {
        var panel = new StackPanel();
        panel.Children.Add(_ui.Muted("Pick which event the booth is running. Photos for each event go in their own folder."));

        var events = await App.Store.ListEventsAsync();
        if (events.Count == 0) panel.Children.Add(_ui.Body("No events yet. Create one for your next booking."));
        foreach (var ev in events) panel.Children.Add(EventRow(ev));

        panel.Children.Add(_ui.Section("New event"));
        var name = _ui.Text("Event name", "", 360);
        name.MaxLength = SqliteBoothStore.MaxEventNameLength;
        var error = _ui.Error();
        var create = _ui.Button("Create event", "Primary", async (_, _) =>
        {
            try
            {
                var ev = await App.Store.CreateEventAsync(name.Text, DateOnly.FromDateTime(DateTime.Now));
                // A new event starts with a copy of the running event's layouts and settings, so it works straight away.
                await CopyFromActiveAsync(ev);
                await ReloadAsync();
            }
            catch (ArgumentException ex) { error.Text = ex.Message; }
        });
        panel.Children.Add(Ui.Row(name, create));
        panel.Children.Add(error);
        panel.Children.Add(_ui.Muted("New events copy the layouts and settings of the event that's running now. Change them under Capture and Layouts."));
        return panel;
    }

    private UIElement EventRow(EventInfo ev)
    {
        var block = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
        var row = new DockPanel { LastChildFill = true };
        var actions = new StackPanel { Orientation = Orientation.Horizontal };
        DockPanel.SetDock(actions, Dock.Right);
        var run = _ui.Button(ev.IsActive ? "Running" : "Run this event", ev.IsActive ? "Ghost" : "Secondary", async (_, _) =>
        {
            await App.Store.ActivateEventAsync(ev.Id);
            await _vm.RefreshIdleAsync();
            await ReloadAsync();
        });
        run.IsEnabled = !ev.IsActive;
        var extra = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 8, 0, 0) };
        actions.Children.Add(run);
        actions.Children.Add(_ui.Button("Rename", "Ghost", (_, _) => { extra.Children.Clear(); extra.Children.Add(RenameForm(ev)); extra.Visibility = Visibility.Visible; }));
        var del = _ui.Button("Delete…", "Ghost", async (_, _) => { extra.Children.Clear(); extra.Children.Add(await DeleteFormAsync(ev)); extra.Visibility = Visibility.Visible; });
        del.IsEnabled = !ev.IsActive;
        if (ev.IsActive) del.ToolTip = "Run a different event before deleting this one.";
        actions.Children.Add(del);
        row.Children.Add(actions);

        var text = new StackPanel();
        text.Children.Add(new TextBlock { Text = ev.Name, Style = _ui.Res<Style>("DeskText.Body"), FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        text.Children.Add(_ui.Muted($"Created {ev.CreatedAt.ToLocalTime():d MMM yyyy} · folder {ev.FolderName}"));
        row.Children.Add(text);
        block.Children.Add(row);
        block.Children.Add(extra);
        return block;
    }

    private UIElement RenameForm(EventInfo ev)
    {
        var name = _ui.Text("New name", ev.Name, 360);
        name.MaxLength = SqliteBoothStore.MaxEventNameLength;
        var error = _ui.Error();
        var p = new StackPanel();
        p.Children.Add(Ui.Row(name, _ui.Button("Save name", "Primary", async (_, _) =>
        {
            try
            {
                await App.Store.RenameEventAsync(ev.Id, name.Text);
                await _vm.RefreshIdleAsync();
                await ReloadAsync();
            }
            catch (ArgumentException ex) { error.Text = ex.Message; }
        }), _ui.Button("Cancel", "Ghost", async (_, _) => await ReloadAsync())));
        p.Children.Add(_ui.Muted("The folder keeps its original name, so nothing already saved moves."));
        p.Children.Add(error);
        return p;
    }

    private async Task<UIElement> DeleteFormAsync(EventInfo ev)
    {
        var sessions = await App.Store.ListSessionsAsync(ev.Id, 100000);
        var folder = App.Folders.EventRoot(ev);
        int files = System.IO.Directory.Exists(folder) ? System.IO.Directory.GetFiles(folder, "*", System.IO.SearchOption.AllDirectories).Length : 0;
        var p = new StackPanel();
        p.Children.Add(_ui.Body($"This deletes {sessions.Count} session(s) and {files} file(s) in {folder}. It can't be undone."));
        var confirm = _ui.Text("Type the event name to confirm", "", 360);
        var go = _ui.Button("Delete for good", "Danger");
        go.IsEnabled = false;
        confirm.TextChanged += (_, _) => go.IsEnabled = confirm.Text.Trim() == ev.Name;
        var error = _ui.Error();
        go.Click += async (_, _) =>
        {
            try
            {
                await App.Store.DeleteEventAsync(ev.Id);
                if (System.IO.Directory.Exists(folder)) System.IO.Directory.Delete(folder, recursive: true);
                Log.Info($"Deleted event \"{ev.Name}\" ({sessions.Count} sessions, folder {folder}).");
                await ReloadAsync();
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.IO.IOException or UnauthorizedAccessException)
            {
                error.Text = ex.Message;
            }
        };
        p.Children.Add(_ui.Muted($"Type {ev.Name} to confirm:"));
        p.Children.Add(Ui.Row(confirm, go, _ui.Button("Keep it", "Ghost", async (_, _) => await ReloadAsync())));
        p.Children.Add(error);
        return p;
    }

    private static async Task CopyFromActiveAsync(EventInfo target)
    {
        var source = await App.Store.GetActiveEventAsync();
        if (source == null) return;
        var settings = await App.Store.GetSettingsAsync(source.Id);
        await App.Store.SaveSettingsAsync(settings with { EventId = target.Id });
        foreach (var l in await App.Store.GetLayoutsAsync(source.Id))
        {
            string? overlay = null;
            if (l.OverlayPath != null && System.IO.File.Exists(l.OverlayPath))
            {
                App.Folders.Ensure(target);
                overlay = IOPath.Combine(App.Folders.Layouts(target), IOPath.GetFileName(l.OverlayPath));
                System.IO.File.Copy(l.OverlayPath, overlay, overwrite: true);
            }
            await App.Store.SaveLayoutAsync(l with
            {
                Id = Guid.NewGuid().ToString(),
                EventId = target.Id,
                OverlayPath = overlay,
                Placeholders = l.Placeholders.Select(p => p with { Id = Guid.NewGuid().ToString() }).ToList(),
            });
        }
    }

    // ---------- S10 Capture ----------

    private async Task<UIElement> CapturePageAsync()
    {
        var ev = await App.Store.GetActiveEventAsync();
        if (ev == null) return Stub("No event is running. Pick one under Events.");
        var s = await App.Store.GetSettingsAsync(ev.Id);
        var panel = new StackPanel();
        panel.Children.Add(_ui.Muted($"Settings for \"{ev.Name}\". Guests see the change from the next session."));

        var fields = new Dictionary<string, (TextBox Box, TextBlock Error)>();
        StackPanel NumberField(string key, string label, int value, string help)
        {
            var box = _ui.Text(label, value.ToString(System.Globalization.CultureInfo.CurrentCulture), 120);
            var (p, err) = _ui.Field(label, box, help);
            fields[key] = (box, err);
            return p;
        }

        panel.Children.Add(_ui.Section("Timing"));
        panel.Children.Add(Ui.Row(
            NumberField(nameof(EventSettings.CountdownFirstS), "Before photo 1 (s)", s.CountdownFirstS, "0 to 30"),
            NumberField(nameof(EventSettings.CountdownNextS), "Before the next photos (s)", s.CountdownNextS, "0 to 30"),
            NumberField(nameof(EventSettings.ReviewS), "Show each photo (s)", s.ReviewS, "0 to 15; 0 skips the review"),
            NumberField(nameof(EventSettings.EndScreenS), "End screen (s)", s.EndScreenS, "5 to 300")));
        panel.Children.Add(Ui.Row(
            NumberField(nameof(EventSettings.RetakesPerSession), "Retakes per session", s.RetakesPerSession, "0 to 4")));

        panel.Children.Add(_ui.Section("Mirror"));
        var mirrorLive = _ui.Toggle("Mirror the live view (like a mirror, recommended)", s.MirrorLiveView);
        var mirrorSaved = _ui.Toggle("Mirror the saved photos too (text in the scene will read backwards)", s.MirrorSavedPhoto);
        panel.Children.Add(mirrorLive);
        panel.Children.Add(mirrorSaved);

        panel.Children.Add(_ui.Section("Printing"));
        var autoPrint = _ui.Toggle("Print automatically at the end of each session", s.AutoPrint);
        panel.Children.Add(autoPrint);
        panel.Children.Add(Ui.Row(
            NumberField(nameof(EventSettings.AutoPrintCopies), "Copies printed automatically", s.AutoPrintCopies, "1 to 10"),
            NumberField(nameof(EventSettings.GuestMaxCopies), "Extra copies a guest can print", s.GuestMaxCopies, "0 to 10; 0 hides the Print button")));

        var saved = _ui.Ok();
        var general = _ui.Error();
        panel.Children.Add(Ui.Row(_ui.Button("Save", "Primary", async (_, _) =>
        {
            Ui.Show(general, null);
            saved.Text = "";
            int Get(string key)
            {
                var (box, err) = fields[key];
                if (Ui.TryInt(box, out var v)) { Ui.Show(err, null); return v; }
                Ui.Show(err, "Enter a whole number.");
                return int.MinValue; // fails validation below
            }
            var next = s with
            {
                CountdownFirstS = Get(nameof(EventSettings.CountdownFirstS)),
                CountdownNextS = Get(nameof(EventSettings.CountdownNextS)),
                ReviewS = Get(nameof(EventSettings.ReviewS)),
                EndScreenS = Get(nameof(EventSettings.EndScreenS)),
                RetakesPerSession = Get(nameof(EventSettings.RetakesPerSession)),
                AutoPrintCopies = Get(nameof(EventSettings.AutoPrintCopies)),
                GuestMaxCopies = Get(nameof(EventSettings.GuestMaxCopies)),
                MirrorLiveView = mirrorLive.IsChecked == true,
                MirrorSavedPhoto = mirrorSaved.IsChecked == true,
                AutoPrint = autoPrint.IsChecked == true,
            };
            var errors = next.Validate();
            foreach (var (key, (_, err)) in fields)
                if (errors.TryGetValue(key, out var msg) && string.IsNullOrEmpty(err.Text)) Ui.Show(err, msg);
            if (errors.Count > 0) { Ui.Show(general, "Fix the highlighted fields."); return; }
            await App.Store.SaveSettingsAsync(next);
            s = next;
            saved.Text = "Saved.";
        })));
        panel.Children.Add(general);
        panel.Children.Add(saved);
        return panel;
    }

    // ---------- S11 Layouts ----------

    private async Task<UIElement> LayoutsPageAsync()
    {
        var ev = await App.Store.GetActiveEventAsync();
        if (ev == null) return Stub("No event is running. Pick one under Events.");
        var layouts = await App.Store.GetLayoutsAsync(ev.Id);
        var panel = new StackPanel();
        panel.Children.Add(_ui.Muted($"Layouts for \"{ev.Name}\". The booth uses the first one that's switched on."));
        if (layouts.Count == 0) panel.Children.Add(_ui.Body("No layouts yet. Create one below."));

        foreach (var l in layouts)
        {
            var row = new DockPanel { Margin = new Thickness(0, 12, 0, 0), LastChildFill = true };
            var actions = new StackPanel { Orientation = Orientation.Horizontal };
            DockPanel.SetDock(actions, Dock.Right);
            var on = _ui.Toggle("On", l.IsEnabled);
            on.Margin = new Thickness(0, 0, 16, 8);
            on.Click += async (_, _) => { await App.Store.SaveLayoutAsync(l with { IsEnabled = on.IsChecked == true }); await _vm.RefreshIdleAsync(); };
            actions.Children.Add(on);
            actions.Children.Add(_ui.Button("Edit", "Secondary", (_, _) => OpenEditor(ev, LayoutDraft.From(l))));
            actions.Children.Add(_ui.Button("Duplicate", "Ghost", async (_, _) =>
            {
                await App.Store.SaveLayoutAsync(l with
                {
                    Id = Guid.NewGuid().ToString(),
                    Name = l.Name + " (copy)",
                    SortOrder = layouts.Max(x => x.SortOrder) + 1,
                    Placeholders = l.Placeholders.Select(p => p with { Id = Guid.NewGuid().ToString() }).ToList(),
                });
                await ReloadAsync();
            }));
            actions.Children.Add(_ui.Button("Delete", "Ghost", async (_, _) =>
            {
                if (MessageBox.Show(this, $"Delete the layout \"{l.Name}\"? Sessions already taken keep their prints.", "Delete layout",
                        MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                await App.Store.DeleteLayoutAsync(l.Id);
                await _vm.RefreshIdleAsync();
                await ReloadAsync();
            }));
            row.Children.Add(actions);
            var text = new StackPanel();
            text.Children.Add(new TextBlock { Text = l.Name, Style = _ui.Res<Style>("DeskText.Body"), FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            text.Children.Add(_ui.Muted($"{Ui.Num(l.WidthIn)}×{Ui.Num(l.HeightIn)} in{(l.CutMode == CutMode.Strip2x6 ? ", two 2x6 strips" : "")} · {l.ShotsNeeded} photo(s)" +
                (l.PaperSizeName != null ? $" · paper: {l.PaperSizeName}" : "")));
            row.Children.Add(text);
            panel.Children.Add(row);
        }

        panel.Children.Add(_ui.Section("New layout"));
        var preset = _ui.Combo("Page size", LayoutDraft.Presets.Select(p => (object)p.Name), LayoutDraft.Presets[0].Name);
        panel.Children.Add(Ui.Row(preset, _ui.Button("Create", "Primary", (_, _) =>
        {
            var d = new LayoutDraft(Guid.NewGuid().ToString(), ev.Id) { SortOrder = layouts.Count == 0 ? 0 : layouts.Max(x => x.SortOrder) + 1 };
            d.ApplyPreset(LayoutDraft.Presets.First(p => p.Name == preset.SelectedItem as string));
            d.AddSlot();
            OpenEditor(ev, d);
        })));
        return panel;
    }

    private void OpenEditor(EventInfo ev, LayoutDraft draft)
    {
        PageTitle.Text = $"Layouts › {draft.Name}";
        Page.Content = new LayoutEditorView(this, ev, draft, () =>
        {
            PageTitle.Text = "Layouts";
            _ = _vm.RefreshIdleAsync();
            _ = ReloadAsync();
        });
    }

    // ---------- S13 Camera ----------

    private async Task<UIElement> CameraPageAsync()
    {
        var settings = await App.Store.GetAppSettingsAsync();
        var panel = new StackPanel();
        panel.Children.Add(_ui.Body($"Now using: {App.Camera.Name}. Status: {App.Camera.Status}."));
        panel.Children.Add(_ui.Muted("If the camera drops, the booth reconnects by itself and shows \"one moment\" to guests meanwhile."));

        panel.Children.Add(_ui.Section("Test shot"));
        var image = new Image { MaxHeight = 320, MaxWidth = 480, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0) };
        var result = _ui.Muted("");
        panel.Children.Add(_ui.Button("Take a test shot", "Secondary", async (_, _) =>
        {
            if (App.Engine.IsRunning) { result.Text = "A guest session is running. Try again when it ends."; return; }
            result.Text = "Taking a photo…";
            try
            {
                var shot = await App.Camera.CaptureAsync().WaitAsync(SessionEngine.CaptureTimeout);
                image.Source = ImageLoader.Decode(shot.Jpeg, 960);
                result.Text = $"OK: {shot.Jpeg.Length / 1024} KB.";
            }
            catch (Exception ex) { result.Text = $"No photo: {ex.Message}"; }
        }));
        panel.Children.Add(result);
        panel.Children.Add(image);

        panel.Children.Add(_ui.Section("Which camera"));
        var kinds = new[] { "Canon (EDSDK)", "Webcam" };
        var kind = _ui.Combo("Camera type", kinds, settings.CameraKind == "canon" ? kinds[0] : kinds[1]);
        var webcams = new List<object> { "(first webcam found)" };
        try { webcams.AddRange(WebcamCamera.ListDevices()); } catch (Exception ex) { Log.Error("Listing webcams", ex); }
        var device = _ui.Combo("Webcam", webcams, settings.CameraKind == "webcam" && settings.CameraId != null ? settings.CameraId : webcams[0], 360);
        var canonName = _ui.Text("Canon model filter", settings.CameraKind == "canon" ? settings.CameraId ?? "" : "", 200);
        panel.Children.Add(_ui.Field("Type", kind).Panel);
        panel.Children.Add(_ui.Field("Webcam", device, "Used when the type is Webcam.").Panel);
        panel.Children.Add(_ui.Field("Canon model (optional)", canonName, "Part of the name, e.g. \"R8\", if more than one Canon is plugged in.").Panel);
        panel.Children.Add(_ui.Muted("Canon needs EDSDK.dll and EdsImage.dll from Canon's developer site next to snapYOshot.exe."));
        var note = _ui.Ok();
        panel.Children.Add(_ui.Button("Save camera choice", "Primary", async (_, _) =>
        {
            bool canon = kind.SelectedItem as string == kinds[0];
            string? id = canon
                ? (string.IsNullOrWhiteSpace(canonName.Text) ? null : canonName.Text.Trim())
                : (device.SelectedItem as string is { } d && !d.StartsWith('(') ? d : null);
            await App.Store.SetDevicesAsync(canon ? "canon" : "webcam", id, settings.PrinterName);
            note.Text = "Saved. Close and reopen the app to switch cameras.";
        }));
        panel.Children.Add(note);
        return panel;
    }

    // ---------- S14 Printing ----------

    private async Task<UIElement> PrintingPageAsync()
    {
        var settings = await App.Store.GetAppSettingsAsync();
        var panel = new StackPanel();
        panel.Children.Add(_ui.Body($"Now printing to: {App.Printer.Name}."));
        var health = _ui.Muted("");
        async Task CheckHealth()
        {
            health.Text = App.Printer is IPrinterHealth h
                ? (await h.GetProblemAsync() is { } p ? $"Problem: {p}" : "Ready (as far as the printer reports).")
                : "This printer can't report its status.";
        }
        panel.Children.Add(Ui.Row(health, _ui.Button("Check again", "Ghost", async (_, _) => await CheckHealth())));
        await CheckHealth();

        panel.Children.Add(_ui.Section("Test print"));
        var ev = await App.Store.GetActiveEventAsync();
        var layouts = ev == null ? [] : (await App.Store.GetLayoutsAsync(ev.Id)).Where(l => l.ShotsNeeded > 0).ToList();
        var which = _ui.Combo("Layout to test", layouts.Select(l => (object)l.Name), layouts.FirstOrDefault()?.Name);
        var printResult = _ui.Muted("");
        panel.Children.Add(Ui.Row(which, _ui.Button("Print one test page", "Secondary", async (_, _) =>
        {
            var layout = layouts.FirstOrDefault(l => l.Name == which.SelectedItem as string);
            if (layout == null) { printResult.Text = "Pick a layout first."; return; }
            printResult.Text = "Sending…";
            try
            {
                var dir = IOPath.Combine(IOPath.GetTempPath(), "booth-testprint");
                System.IO.Directory.CreateDirectory(dir);
                var cam = new FakeCamera();
                await cam.ConnectAsync();
                var photos = new Dictionary<int, string>();
                for (int i = 1; i <= layout.ShotsNeeded; i++)
                {
                    var path = IOPath.Combine(dir, $"sample{i}.jpg");
                    await System.IO.File.WriteAllBytesAsync(path, (await cam.CaptureAsync()).Jpeg);
                    photos[i] = path;
                }
                var composed = new Compositor().Compose(layout, photos, mirror: false);
                var file = IOPath.Combine(dir, "test-print.jpg");
                await System.IO.File.WriteAllBytesAsync(file, composed.Jpeg);
                var r = await App.Printer.SubmitAsync(new PrintRequest(file, 1, layout.WidthIn, layout.HeightIn, layout.PaperSizeName));
                printResult.Text = r.Status == PrintStatus.Error ? $"Didn't print: {r.Error}" : "Sent. Check the size and the cut.";
            }
            catch (Exception ex) { printResult.Text = $"Didn't print: {ex.Message}"; }
        })));
        panel.Children.Add(printResult);
        panel.Children.Add(_ui.Muted("Each layout's paper size (including the 2-inch cut) is set in the layout editor."));

        panel.Children.Add(_ui.Section("Which printer"));
        var printers = new List<object> { "(no printer: save prints to a folder)" };
        try { printers.AddRange(WindowsPrinter.ListPrinters()); } catch (Exception ex) { Log.Error("Listing printers", ex); }
        var choice = _ui.Combo("Printer", printers, settings.PrinterName ?? printers[0], 360);
        var note = _ui.Ok();
        panel.Children.Add(Ui.Row(choice, _ui.Button("Save printer choice", "Primary", async (_, _) =>
        {
            var name = choice.SelectedItem as string is { } p && !p.StartsWith('(') ? p : null;
            await App.Store.SetDevicesAsync(settings.CameraKind, settings.CameraId, name);
            note.Text = "Saved. Close and reopen the app to switch printers.";
        })));
        panel.Children.Add(note);
        panel.Children.Add(_ui.Muted("Auto-print and copy limits are per event, under Capture."));
        return panel;
    }

    // ---------- S15 Security ----------

    private async Task<UIElement> SecurityPageAsync()
    {
        var settings = await App.Store.GetAppSettingsAsync();
        var panel = new StackPanel();
        panel.Children.Add(_ui.Muted(settings.PinHash == null
            ? "No PIN yet: anyone who taps the corner five times can open this screen. Set one before your first event."
            : "A PIN is set. Change it here."));
        var pin1 = new PasswordBox { MaxLength = 8, Width = 200, MinHeight = 44, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 12, 0, 0) };
        var pin2 = new PasswordBox { MaxLength = 8, Width = 200, MinHeight = 44, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0) };
        AutomationPropertiesHelper.Name(pin1, "New PIN");
        AutomationPropertiesHelper.Name(pin2, "New PIN again");
        var msg = _ui.Muted("");
        panel.Children.Add(_ui.Body("New PIN (4 to 8 digits)"));
        panel.Children.Add(pin1);
        panel.Children.Add(pin2);
        panel.Children.Add(_ui.Button("Save PIN", "Primary", async (_, _) =>
        {
            if (!Pin.IsValidFormat(pin1.Password)) { msg.Text = "A PIN is 4 to 8 digits."; return; }
            if (pin1.Password != pin2.Password) { msg.Text = "The two PINs don't match."; return; }
            await App.Store.SetPinAsync(pin1.Password);
            msg.Text = "PIN saved.";
            pin1.Clear();
            pin2.Clear();
        }));
        panel.Children.Add(msg);
        panel.Children.Add(_ui.Section("Kiosk lock"));
        panel.Children.Add(_ui.Muted("In full screen the booth blocks the Windows keys, Alt+Tab, Alt+F4 and Ctrl+Esc. They work again while this operator screen is open. " +
            "Ctrl+Alt+Del and screen-edge swipes need the Windows account settings in kiosk-setup.md."));
        return panel;
    }

    // ---------- S16 Gallery ----------

    private async Task<UIElement> GalleryPageAsync()
    {
        var ev = await App.Store.GetActiveEventAsync();
        if (ev == null) return Stub("No event is running.");
        var sessions = await App.Store.ListSessionsAsync(ev.Id, 100);
        var panel = new StackPanel();
        panel.Children.Add(_ui.Muted(sessions.Count == 0 ? "No sessions yet for this event." : $"The {sessions.Count} most recent sessions."));
        var layouts = (await App.Store.GetLayoutsAsync(ev.Id)).ToDictionary(l => l.Id);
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
            var row = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
            if (s.Status == SessionStatus.Ready && s.CompositePath != null && System.IO.File.Exists(s.CompositePath))
            {
                var reprint = _ui.Button("Reprint", "Secondary");
                var outcome = _ui.Muted("");
                reprint.Click += async (_, _) =>
                {
                    reprint.IsEnabled = false;
                    try
                    {
                        var layout = s.LayoutId != null && layouts.TryGetValue(s.LayoutId, out var l) ? l : null;
                        var job = (await App.Store.TryAddPrintJobAsync(new PrintJobRecord(Guid.NewGuid().ToString(), s.Id, PrintReason.Reprint, 1,
                            App.Printer.Name, PrintStatus.Queued, null, null, DateTimeOffset.UtcNow)))!;
                        if (App.Printer is IPrinterHealth h && await h.GetProblemAsync() is { } problem)
                        {
                            await App.Store.UpdatePrintJobAsync(job.Id, PrintStatus.Error, null, problem);
                            outcome.Text = problem;
                        }
                        else
                        {
                            var r = await App.Printer.SubmitAsync(new PrintRequest(s.CompositePath, 1, layout?.WidthIn ?? 0, layout?.HeightIn ?? 0, layout?.PaperSizeName));
                            await App.Store.UpdatePrintJobAsync(job.Id, r.Status, r.WindowsJobId, r.Error);
                            outcome.Text = r.Status == PrintStatus.Error ? r.Error ?? "Didn't print." : "Sent.";
                        }
                    }
                    catch (Exception ex) { outcome.Text = $"Didn't print: {ex.Message}"; }
                    finally { reprint.IsEnabled = true; }
                };
                var right = new StackPanel { Orientation = Orientation.Horizontal };
                right.Children.Add(outcome);
                right.Children.Add(reprint);
                DockPanel.SetDock(right, Dock.Right);
                row.Children.Add(right);
                var thumb = new Image { Source = ImageLoader.Load(s.CompositePath, 240), Height = 72, Margin = new Thickness(0, 0, 12, 0) };
                AutomationPropertiesHelper.Name(thumb, $"Print from {s.StartedAt.ToLocalTime():HH:mm}");
                DockPanel.SetDock(thumb, Dock.Left);
                row.Children.Add(thumb);
            }
            row.Children.Add(_ui.Body($"{s.StartedAt.ToLocalTime():HH:mm:ss}   {status}   {printed} printed{(s.Error is { } err ? "   · " + err : "")}"));
            panel.Children.Add(row);
        }
        return panel;
    }

    // ---------- S08 Lock ----------

    private UIElement LockPage()
    {
        var panel = new StackPanel();
        if (App.Engine.IsLocked)
        {
            panel.Children.Add(_ui.Body("The booth is locked. Guests see your message."));
            panel.Children.Add(_ui.Button("Unlock now", "Primary", async (_, _) => { await App.Engine.UnlockAsync(); await ReloadAsync(); }));
            return panel;
        }
        panel.Children.Add(_ui.Muted("Close the booth for a while: a break, changing paper, speeches. Guests see the message instead of Tap to snap."));
        var heading = _ui.Text("Heading", "Back in a snap", 360);
        var message = _ui.Text("Message", "We're taking a quick break. Come back soon!", 480);
        var minutes = _ui.Text("Reopen after (minutes)", "0", 90);
        var (minutesField, minutesErr) = _ui.Field("Reopen by itself after (minutes)", minutes, "0 keeps it locked until you unlock it.");
        panel.Children.Add(_ui.Field("Heading", heading).Panel);
        panel.Children.Add(_ui.Field("Message", message).Panel);
        panel.Children.Add(minutesField);
        var result = _ui.Error();
        panel.Children.Add(_ui.Button("Lock the booth", "Primary", async (_, _) =>
        {
            if (!Ui.TryInt(minutes, out var m) || m < 0 || m > 600) { Ui.Show(minutesErr, "0 to 600 minutes."); return; }
            if (string.IsNullOrWhiteSpace(heading.Text)) { result.Text = "Add a heading."; return; }
            if (!App.Engine.Lock(heading.Text.Trim(), message.Text.Trim(), m > 0 ? TimeSpan.FromMinutes(m) : null))
            {
                result.Text = "A guest session is running. Try again when it ends.";
                return;
            }
            await ReloadAsync();
        }));
        panel.Children.Add(result);
        return panel;
    }

    // ---------- Alerts ----------

    private UIElement AlertsPage()
    {
        var panel = new StackPanel();
        panel.Children.Add(_ui.Button("Clear alerts", "Secondary", (_, _) => _vm.ClearAlerts()));
        var list = new ItemsControl { Margin = new Thickness(0, 12, 0, 0) };
        list.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(nameof(StageViewModel.OperatorAlerts)) { Source = _vm });
        var factory = new FrameworkElementFactory(typeof(TextBlock));
        factory.SetBinding(TextBlock.TextProperty, new Binding());
        factory.SetValue(TextBlock.StyleProperty, _ui.Res<Style>("DeskText.Body"));
        factory.SetValue(TextBlock.MarginProperty, new Thickness(0, 4, 0, 4));
        list.ItemTemplate = new DataTemplate { VisualTree = factory };
        panel.Children.Add(list);
        panel.Children.Add(_ui.Muted("Guests never see these. A dot in the booth's top-left corner means there's something new here."));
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

    private UIElement Stub(string what, string? detail = null)
    {
        var panel = new StackPanel();
        panel.Children.Add(_ui.Body(what));
        if (detail != null) panel.Children.Add(_ui.Muted(detail));
        return panel;
    }
}

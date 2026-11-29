using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Booth.Core;
using Booth.Devices;
using Booth.Devices.Windows;
using Microsoft.Win32;
using IOPath = System.IO.Path;

namespace Booth.App;

/// <summary>
/// S11 layout editor. The rules (snapping, limits, renumbering, checks) live in <see cref="LayoutDraft"/>;
/// this view draws the page and turns mouse, touch and keys into draft calls.
/// Keys: arrows nudge 0.01 in (Shift: 0.1 in), Delete removes, Ctrl+D duplicates.
/// UNTESTED on Windows.
/// </summary>
public sealed class LayoutEditorView : DockPanel
{
    private const double MaxCanvasW = 760, MaxCanvasH = 560;
    private readonly LayoutDraft _draft;
    private readonly EventInfo _event;
    private readonly Action _close;
    private readonly Ui _ui;
    private readonly Canvas _canvas = new() { ClipToBounds = true, Focusable = true, FocusVisualStyle = null };
    private readonly Border _page = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top };
    private readonly StackPanel _side = new() { Width = 340, Margin = new Thickness(24, 0, 0, 0) };
    private readonly TextBlock _problems;
    private readonly TextBlock _overlayNote;
    private double _scale;
    private string? _selected;
    private Point _dragStart;
    private (double X, double Y, double W, double H) _dragFrom;
    private enum Drag { None, Move, Resize }
    private Drag _drag;

    public LayoutEditorView(FrameworkElement host, EventInfo ev, LayoutDraft draft, Action close)
    {
        _ui = new Ui(host);
        _event = ev;
        _draft = draft;
        _close = close;
        _problems = _ui.Error();
        _overlayNote = _ui.Muted("");

        // Top bar
        var name = _ui.Text("Layout name", draft.Name, 320);
        name.TextChanged += (_, _) => _draft.Name = name.Text;
        var presets = _ui.Combo("Page size", LayoutDraft.Presets.Select(p => (object)p.Name),
            LayoutDraft.Presets.FirstOrDefault(p => p.WidthIn == draft.WidthIn && p.HeightIn == draft.HeightIn && p.Cut == draft.Cut)?.Name, 260);
        presets.SelectionChanged += (_, _) =>
        {
            var p = LayoutDraft.Presets.FirstOrDefault(x => x.Name == presets.SelectedItem as string);
            if (p == null) return;
            _draft.ApplyPreset(p);
            Render();
        };
        var top = new StackPanel { Margin = new Thickness(0, 0, 0, 16) };
        top.Children.Add(Ui.Row(_ui.Field("Name", name).Panel, _ui.Field("Page", presets).Panel));
        top.Children.Add(Ui.Row(
            _ui.Button("Save layout", "Primary", async (_, _) => await SaveAsync()),
            _ui.Button("Preview a print", "Secondary", (_, _) => Preview()),
            _ui.Button("Cancel", "Ghost", (_, _) => _close())));
        top.Children.Add(_problems);
        SetDock(top, Dock.Top);
        Children.Add(top);

        SetDock(_side, Dock.Right);
        Children.Add(_side);

        _page.Child = _canvas;
        var pageHost = new Border { Background = _ui.Res<Brush>("Brush.Surface"), Padding = new Thickness(24), CornerRadius = new CornerRadius(10) };
        pageHost.Child = _page;
        Children.Add(pageHost);

        _canvas.MouseLeftButtonDown += (_, _) => { _selected = null; _canvas.Focus(); Render(); };
        _canvas.MouseMove += OnMouseMove;
        _canvas.MouseLeftButtonUp += (_, _) => EndDrag();
        _canvas.PreviewKeyDown += OnKey;
        AutomationPropertiesHelper.Name(_canvas, "Layout canvas. Arrow keys move the selected photo slot.");

        Render();
    }

    // ---------- drawing ----------

    private void Render()
    {
        var (aw, ah) = _draft.Area;
        _scale = Math.Min(MaxCanvasW / aw, MaxCanvasH / ah);
        _canvas.Width = aw * _scale;
        _canvas.Height = ah * _scale;
        _canvas.Background = new SolidColorBrush(ParseColor(_draft.BackgroundColor));
        _page.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 8, ShadowDepth = 1, Opacity = 0.2 };
        _canvas.Children.Clear();

        foreach (var s in _draft.SlotsByZ) _canvas.Children.Add(SlotElement(s));

        if (_draft.OverlayPath is { } overlay && System.IO.File.Exists(overlay))
        {
            var img = new Image { Source = ImageLoader.Load(overlay, 1600), Width = _canvas.Width, Height = _canvas.Height, Stretch = Stretch.Fill, IsHitTestVisible = false, Opacity = 0.85 };
            _canvas.Children.Add(img);
        }

        if (_draft.Cut == CutMode.Strip2x6)
        {
            // This canvas is one strip; the print shows it twice. Mark the cut edge.
            var cut = new Line { X1 = _canvas.Width - 1, X2 = _canvas.Width - 1, Y1 = 0, Y2 = _canvas.Height, Stroke = _ui.Res<Brush>("Brush.Focus"), StrokeDashArray = [4, 4], IsHitTestVisible = false };
            if (_draft.WidthIn > _draft.HeightIn) { cut.X1 = 0; cut.X2 = _canvas.Width; cut.Y1 = cut.Y2 = _canvas.Height - 1; }
            _canvas.Children.Add(cut);
        }

        RenderSide();
        Ui.Show(_problems, null);
    }

    private FrameworkElement SlotElement(LayoutDraft.Slot s)
    {
        bool selected = s.Id == _selected;
        var label = new TextBlock
        {
            Text = s.Number.ToString(System.Globalization.CultureInfo.InvariantCulture),
            FontSize = Math.Max(14, Math.Min(s.Width, s.Height) * _scale * 0.35),
            FontWeight = FontWeights.Bold,
            Foreground = _ui.Res<Brush>("Brush.TextMuted"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var grid = new Grid();
        grid.Children.Add(label);
        var handle = new Border
        {
            Width = 16, Height = 16, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
            Background = _ui.Res<Brush>("Brush.Selection"), Cursor = Cursors.SizeNWSE, Visibility = selected ? Visibility.Visible : Visibility.Collapsed,
        };
        handle.MouseLeftButtonDown += (_, e) => { BeginDrag(s, e, Drag.Resize); e.Handled = true; };
        grid.Children.Add(handle);

        var box = new Border
        {
            Width = s.Width * _scale,
            Height = s.Height * _scale,
            Background = new SolidColorBrush(((SolidColorBrush)_ui.Res<Brush>("Brush.Border")).Color) { Opacity = 0.8 },
            BorderBrush = selected ? _ui.Res<Brush>("Brush.Selection") : _ui.Res<Brush>("Brush.BorderInput"),
            BorderThickness = new Thickness(selected ? 2 : 1),
            Child = grid,
            Cursor = Cursors.SizeAll,
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = new RotateTransform(s.Rotation),
        };
        AutomationPropertiesHelper.Name(box, $"Photo slot {s.Number}, {Ui.Num(s.Width)} by {Ui.Num(s.Height)} inches");
        Canvas.SetLeft(box, s.X * _scale);
        Canvas.SetTop(box, s.Y * _scale);
        box.MouseLeftButtonDown += (_, e) => { BeginDrag(s, e, Drag.Move); e.Handled = true; };
        return box;
    }

    private void RenderSide()
    {
        _side.Children.Clear();
        _side.Children.Add(_ui.Section("Photo slots"));
        _side.Children.Add(_ui.Muted($"{_draft.Slots.Count} of {LayoutDraft.MaxSlots}. Guests are photographed in slot order."));
        var add = _ui.Button("Add a photo slot", "Secondary", (_, _) => { var s = _draft.AddSlot(); _selected = s?.Id; Render(); });
        add.IsEnabled = _draft.CanAdd;
        if (!_draft.CanAdd) add.ToolTip = "A layout holds up to four photos.";
        _side.Children.Add(add);

        var sel = _draft.Slots.FirstOrDefault(s => s.Id == _selected);
        if (sel != null)
        {
            _side.Children.Add(_ui.Section($"Slot {sel.Number}"));
            TextBox x = _ui.Text("Left, inches", Ui.Num(sel.X), 90), y = _ui.Text("Top, inches", Ui.Num(sel.Y), 90);
            TextBox w = _ui.Text("Width, inches", Ui.Num(sel.Width), 90), h = _ui.Text("Height, inches", Ui.Num(sel.Height), 90);
            TextBox r = _ui.Text("Rotation, degrees", Ui.Num(sel.Rotation), 90);
            void Apply()
            {
                if (Ui.TryDouble(x, out var vx) && Ui.TryDouble(y, out var vy)) _draft.MoveTo(sel.Id, vx, vy, snap: false);
                if (Ui.TryDouble(w, out var vw) && Ui.TryDouble(h, out var vh)) _draft.Resize(sel.Id, vw, vh);
                if (Ui.TryDouble(r, out var vr)) _draft.Rotate(sel.Id, vr);
                Render();
            }
            foreach (var t in new[] { x, y, w, h, r })
            {
                t.KeyDown += (_, e) => { if (e.Key == Key.Enter) Apply(); };
                t.LostKeyboardFocus += (_, _) => Apply();
            }
            _side.Children.Add(Ui.Row(_ui.Field("Left (in)", x).Panel, _ui.Field("Top (in)", y).Panel));
            _side.Children.Add(Ui.Row(_ui.Field("Width (in)", w).Panel, _ui.Field("Height (in)", h).Panel));
            _side.Children.Add(Ui.Row(_ui.Field("Rotation (°)", r).Panel));

            var shot = _ui.Combo("Shot number", Enumerable.Range(1, _draft.Slots.Count).Select(i => (object)i), sel.Number, 90);
            shot.SelectionChanged += (_, _) => { if (shot.SelectedItem is int n && n != sel.Number) { _draft.SetShotNumber(sel.Id, n); Render(); } };
            _side.Children.Add(_ui.Field("Taken as photo", shot, "Which shot of the session fills this slot.").Panel);

            _side.Children.Add(_ui.Muted("Shape"));
            _side.Children.Add(Ui.Row(
                _ui.Button("3:2", "Secondary", (_, _) => { _draft.SetAspect(sel.Id, 1.5); Render(); }),
                _ui.Button("4:3", "Secondary", (_, _) => { _draft.SetAspect(sel.Id, 4.0 / 3); Render(); }),
                _ui.Button("1:1", "Secondary", (_, _) => { _draft.SetAspect(sel.Id, 1); Render(); }),
                _ui.Button("Turn ↻", "Secondary", (_, _) => { _draft.FlipOrientation(sel.Id); Render(); })));
            _side.Children.Add(Ui.Row(
                _ui.Button("Forward", "Ghost", (_, _) => { _draft.BringForward(sel.Id); Render(); }),
                _ui.Button("Backward", "Ghost", (_, _) => { _draft.SendBackward(sel.Id); Render(); })));
            var dup = _ui.Button("Duplicate", "Secondary", (_, _) => { var d = _draft.Duplicate(sel.Id); if (d != null) _selected = d.Id; Render(); });
            dup.IsEnabled = _draft.CanAdd;
            _side.Children.Add(Ui.Row(dup, _ui.Button("Remove", "Danger", (_, _) => { _draft.Remove(sel.Id); _selected = null; Render(); })));
        }
        else if (_draft.Slots.Count > 0)
        {
            _side.Children.Add(_ui.Muted("Click a slot to move, resize or rotate it."));
        }

        _side.Children.Add(_ui.Section("Page"));
        var bg = _ui.Text("Background colour", _draft.BackgroundColor, 120);
        bg.LostKeyboardFocus += (_, _) => { _draft.BackgroundColor = bg.Text.Trim(); Render(); };
        _side.Children.Add(_ui.Field("Background (#RRGGBB)", bg).Panel);

        var (aw, ah) = _draft.Area;
        _side.Children.Add(_ui.Muted($"Overlay: a PNG with see-through holes, {Math.Round(aw * _draft.Dpi)}×{Math.Round(ah * _draft.Dpi)} px{(_draft.Cut == CutMode.Strip2x6 ? " (one strip)" : "")}."));
        _side.Children.Add(Ui.Row(
            _ui.Button(_draft.OverlayPath == null ? "Add overlay…" : "Replace overlay…", "Secondary", (_, _) => ImportOverlay()),
            _ui.Button("Remove overlay", "Ghost", (_, _) => { _draft.OverlayPath = null; _overlayNote.Text = ""; Render(); })));
        _side.Children.Add(_overlayNote);

        if (App.Printer is WindowsPrinter wp)
        {
            var sizes = new List<object> { "(printer's default)" };
            try { sizes.AddRange(WindowsPrinter.ListPaperSizes(wp.Name)); } catch (Exception ex) { Log.Error("Paper sizes", ex); }
            var paper = _ui.Combo("Paper size", sizes, _draft.PaperSizeName ?? "(printer's default)", 300);
            paper.SelectionChanged += (_, _) => _draft.PaperSizeName = paper.SelectedItem as string is { } p && !p.StartsWith('(') ? p : null;
            _side.Children.Add(_ui.Field("Paper size on the printer", paper,
                _draft.Cut == CutMode.Strip2x6 ? "Pick the size with the 2-inch cut (the name depends on the printer)." : null).Panel);
        }
        else
        {
            _side.Children.Add(_ui.Muted("Paper size: choose a Windows printer under Printing first."));
        }
    }

    // ---------- gestures ----------

    private void BeginDrag(LayoutDraft.Slot s, MouseButtonEventArgs e, Drag kind)
    {
        if (_selected != s.Id)
        {
            _selected = s.Id;
            Render();
        }
        _drag = kind;
        _dragStart = e.GetPosition(_canvas);
        _dragFrom = (s.X, s.Y, s.Width, s.Height);
        _canvas.CaptureMouse();
        _canvas.Focus();
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (_drag == Drag.None || _selected == null) return;
        var p = e.GetPosition(_canvas);
        double dx = (p.X - _dragStart.X) / _scale, dy = (p.Y - _dragStart.Y) / _scale;
        if (_drag == Drag.Move) _draft.MoveTo(_selected, _dragFrom.X + dx, _dragFrom.Y + dy);
        else _draft.Resize(_selected, _dragFrom.W + dx, _dragFrom.H + dy, keepAspect: !Keyboard.IsKeyDown(Key.LeftShift) && !Keyboard.IsKeyDown(Key.RightShift));
        RenderSlotsOnly();
    }

    private void EndDrag()
    {
        if (_drag == Drag.None) return;
        _drag = Drag.None;
        _canvas.ReleaseMouseCapture();
        Render();
    }

    /// <summary>During a drag, only the slots move; rebuilding the side panel on every mouse move would be wasteful.</summary>
    private void RenderSlotsOnly()
    {
        foreach (var el in _canvas.Children.OfType<Border>().ToList()) _canvas.Children.Remove(el);
        int i = 0;
        foreach (var s in _draft.SlotsByZ) _canvas.Children.Insert(i++, SlotElement(s));
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (_selected == null) return;
        double step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 0.1 : 0.01;
        switch (e.Key)
        {
            case Key.Left: _draft.Nudge(_selected, -step, 0); break;
            case Key.Right: _draft.Nudge(_selected, step, 0); break;
            case Key.Up: _draft.Nudge(_selected, 0, -step); break;
            case Key.Down: _draft.Nudge(_selected, 0, step); break;
            case Key.Delete: _draft.Remove(_selected); _selected = null; break;
            case Key.D when Keyboard.Modifiers.HasFlag(ModifierKeys.Control):
                var d = _draft.Duplicate(_selected);
                if (d != null) _selected = d.Id;
                break;
            default: return;
        }
        e.Handled = true;
        Render();
    }

    // ---------- actions ----------

    private void ImportOverlay()
    {
        var dlg = new OpenFileDialog { Filter = "PNG image (*.png)|*.png", Title = "Choose an overlay" };
        if (dlg.ShowDialog() != true) return;
        try
        {
            var decoder = BitmapDecoder.Create(new Uri(dlg.FileName), BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
            var frame = decoder.Frames[0];
            App.Folders.Ensure(_event);
            var dest = IOPath.Combine(App.Folders.Layouts(_event), $"{_draft.Id}-overlay-{DateTime.Now:yyyyMMddHHmmss}.png");
            System.IO.File.Copy(dlg.FileName, dest, overwrite: true);
            _draft.OverlayPath = dest;
            Render();
            _overlayNote.Text = _draft.CheckOverlay(frame.PixelWidth, frame.PixelHeight) ?? "Overlay fits.";
        }
        catch (Exception ex) when (ex is System.IO.IOException or NotSupportedException or UnauthorizedAccessException)
        {
            _overlayNote.Text = $"Couldn't use that file: {ex.Message}";
        }
    }

    private void Preview()
    {
        var problems = _draft.Validate();
        if (problems.Count > 0) { Ui.Show(_problems, string.Join(" ", problems)); return; }
        try
        {
            var dir = IOPath.Combine(IOPath.GetTempPath(), "booth-preview");
            System.IO.Directory.CreateDirectory(dir);
            var cam = new FakeCamera();
            cam.ConnectAsync().GetAwaiter().GetResult();
            var photos = new Dictionary<int, string>();
            foreach (var s in _draft.Slots)
            {
                var path = IOPath.Combine(dir, $"sample{s.Number}.jpg");
                System.IO.File.WriteAllBytes(path, cam.CaptureAsync().GetAwaiter().GetResult().Jpeg);
                photos[s.Number] = path;
            }
            var result = new Compositor().Compose(_draft.ToLayout(), photos, mirror: false);
            var file = IOPath.Combine(dir, "preview.jpg");
            System.IO.File.WriteAllBytes(file, result.Jpeg);
            var win = new Window
            {
                Title = $"Preview: {_draft.Name} ({result.WidthPx}×{result.HeightPx} px)",
                Width = 900, Height = 700, WindowStartupLocation = WindowStartupLocation.CenterOwner, Owner = Window.GetWindow(this), Topmost = true,
                Content = new Image { Source = ImageLoader.Load(file, 1800), Stretch = Stretch.Uniform, Margin = new Thickness(16) },
            };
            win.ShowDialog();
        }
        catch (Exception ex)
        {
            Ui.Show(_problems, $"Preview failed: {ex.Message}");
        }
    }

    private async Task SaveAsync()
    {
        var problems = _draft.Validate();
        if (problems.Count > 0) { Ui.Show(_problems, string.Join(" ", problems)); return; }
        await App.Store.SaveLayoutAsync(_draft.ToLayout());
        _close();
    }

    private static Color ParseColor(string hex)
    {
        try { return (Color)ColorConverter.ConvertFromString(hex); }
        catch (FormatException) { return Colors.White; }
    }
}

internal static class AutomationPropertiesHelper
{
    public static void Name(DependencyObject d, string name) => System.Windows.Automation.AutomationProperties.SetName(d, name);
}

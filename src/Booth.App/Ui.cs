using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Booth.App;

/// <summary>Small factory for operator-screen controls, so every page uses the same styles and accessible names.</summary>
public sealed class Ui(FrameworkElement host)
{
    public T Res<T>(string key) => (T)host.FindResource(key);

    public TextBlock Body(string text) => new() { Text = text, Style = Res<Style>("DeskText.Body"), Margin = new Thickness(0, 6, 0, 0) };
    public TextBlock Muted(string text) => new() { Text = text, Style = Res<Style>("DeskText.Muted"), Margin = new Thickness(0, 6, 0, 0) };
    public TextBlock Section(string text) => new() { Text = text, Style = Res<Style>("DeskText.Section"), Margin = new Thickness(0, 28, 0, 4) };

    public TextBlock Error(string text = "")
    {
        var t = Muted(text);
        t.Foreground = Res<Brush>("Brush.Danger");
        return t;
    }

    public TextBlock Ok(string text = "")
    {
        var t = Muted(text);
        t.Foreground = Res<Brush>("Brush.Success");
        return t;
    }

    public Button Button(string text, string kind = "Secondary", RoutedEventHandler? click = null)
    {
        var b = new Button { Content = text, Style = Res<Style>("DeskButton." + kind), Margin = new Thickness(0, 0, 8, 8), HorizontalAlignment = HorizontalAlignment.Left };
        if (click != null) b.Click += click;
        return b;
    }

    public TextBox Text(string name, string value = "", double width = 240)
    {
        var t = new TextBox { Style = Res<Style>("DeskTextBox"), Text = value, Width = width, HorizontalAlignment = HorizontalAlignment.Left };
        AutomationProperties.SetName(t, name);
        return t;
    }

    public CheckBox Toggle(string label, bool on)
    {
        var c = new CheckBox { Style = Res<Style>("DeskToggle"), Content = label, IsChecked = on, Margin = new Thickness(0, 4, 0, 4) };
        return c;
    }

    public ComboBox Combo(string name, IEnumerable<object> items, object? selected = null, double width = 280)
    {
        var c = new ComboBox { Width = width, MinHeight = 44, HorizontalAlignment = HorizontalAlignment.Left, VerticalContentAlignment = VerticalAlignment.Center };
        foreach (var i in items) c.Items.Add(i);
        if (selected != null) c.SelectedItem = selected;
        AutomationProperties.SetName(c, name);
        return c;
    }

    /// <summary>A labelled field: label above, control, optional help and an error line below.</summary>
    public (StackPanel Panel, TextBlock Error) Field(string label, FrameworkElement control, string? help = null)
    {
        var p = new StackPanel { Margin = new Thickness(0, 10, 24, 0) };
        var l = new TextBlock { Text = label, Style = Res<Style>("DeskText.Body"), FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) };
        p.Children.Add(l);
        p.Children.Add(control);
        if (help != null) p.Children.Add(new TextBlock { Text = help, Style = Res<Style>("DeskText.Muted"), FontSize = 12 });
        var err = Error();
        err.Visibility = Visibility.Collapsed;
        p.Children.Add(err);
        return (p, err);
    }

    public static void Show(TextBlock t, string? message)
    {
        t.Text = message ?? "";
        t.Visibility = string.IsNullOrEmpty(message) ? Visibility.Collapsed : Visibility.Visible;
    }

    public static bool TryInt(TextBox t, out int value) =>
        int.TryParse(t.Text.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out value);

    public static bool TryDouble(TextBox t, out double value) =>
        double.TryParse(t.Text.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out value);

    public static string Num(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

    public static WrapPanel Row(params UIElement[] children)
    {
        var w = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var c in children) w.Children.Add(c);
        return w;
    }
}

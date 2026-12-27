using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;

namespace NINA.Plugin.QualitySessionMeter.UI;

/// <summary>One line of the options page: a label, the control, its unit, and a sentence below that says what it does.</summary>
[ContentProperty(nameof(Field))]
public sealed class SettingRow : Grid {
    private readonly TextBlock label = new() { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) };
    private readonly TextBlock unit = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
    private readonly TextBlock help = new() { TextWrapping = TextWrapping.Wrap, MaxWidth = 560, HorizontalAlignment = HorizontalAlignment.Left, Opacity = .8, Margin = new Thickness(0, 3, 0, 0) };
    private readonly StackPanel line = new() { Orientation = Orientation.Horizontal };
    private UIElement field;

    public SettingRow() {
        Margin = new Thickness(0, 6, 0, 6);
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(210) });
        ColumnDefinitions.Add(new ColumnDefinition());
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto, MinHeight = 26 });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        SetColumn(line, 1); SetColumn(help, 1); SetRow(help, 1);
        line.Children.Add(unit);
        Children.Add(label); Children.Add(line);
    }

    public string Label { get => label.Text; set => label.Text = value; }
    public string Unit { get => unit.Text; set => unit.Text = value; }
    public string Help {
        get => help.Text;
        set { help.Text = value; if (!Children.Contains(help)) Children.Add(help); }
    }
    public UIElement Field {
        get => field;
        set {
            if (field != null) line.Children.Remove(field);
            field = value;
            if (value == null) return;
            line.Children.Insert(0, value);
            // Screen readers announce the visible label together with the control.
            System.Windows.Automation.AutomationProperties.SetLabeledBy(value, label);
            if (value is TextBox box && double.IsNaN(box.Width)) { box.Width = 70; box.VerticalAlignment = VerticalAlignment.Center; }
        }
    }
}

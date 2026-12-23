using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using MyDataAdministrator.Presentation.Resources;

namespace MyDataAdministrator.Presentation.Controls;

/// <summary>
/// Chooses columns by marking them: <see cref="Value"/> holds their names separated by commas, in the order they were marked.
/// </summary>
public sealed class ColumnListPicker : Button
{
    /// <summary>The names to choose from.</summary>
    public static readonly StyledProperty<IReadOnlyList<string>?> ChoicesProperty =
        AvaloniaProperty.Register<ColumnListPicker, IReadOnlyList<string>?>(nameof(Choices));

    /// <summary>The chosen names.</summary>
    public static readonly StyledProperty<string?> ValueProperty =
        AvaloniaProperty.Register<ColumnListPicker, string?>(nameof(Value), defaultBindingMode: BindingMode.TwoWay);

    /// <inheritdoc cref="ChoicesProperty"/>
    public IReadOnlyList<string>? Choices
    {
        get => GetValue(ChoicesProperty);
        set => SetValue(ChoicesProperty, value);
    }

    /// <inheritdoc cref="ValueProperty"/>
    public string? Value
    {
        get => GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    /// <inheritdoc />
    protected override Type StyleKeyOverride => typeof(Button);

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        ArgumentNullException.ThrowIfNull(change);
        base.OnPropertyChanged(change);
        if (change.Property == ValueProperty)
        {
            Content = string.IsNullOrWhiteSpace(Value) ? Strings.DesignerChooseColumns : Value;
        }
    }

    /// <inheritdoc />
    protected override void OnInitialized()
    {
        base.OnInitialized();
        Content ??= Strings.DesignerChooseColumns;
    }

    /// <inheritdoc />
    protected override void OnClick()
    {
        base.OnClick();
        var list = new StackPanel();
        var chosen = Chosen();
        foreach (var name in Choices ?? [])
        {
            var box = new CheckBox { Content = new TextBlock { Text = name }, IsChecked = chosen.Contains(name) };
            box.IsCheckedChanged += (_, _) => Mark(name, box.IsChecked == true);
            list.Children.Add(box);
        }

        if (list.Children.Count == 0)
        {
            list.Children.Add(new TextBlock { Text = Strings.DesignerNoColumns });
        }

        new Flyout { Content = new ScrollViewer { Content = list, MaxHeight = 260, MinWidth = 180 } }.ShowAt(this);
    }

    private List<string> Chosen() => [.. (Value ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];

    private void Mark(string name, bool marked)
    {
        var chosen = Chosen();
        chosen.Remove(name);
        if (marked)
        {
            chosen.Add(name);
        }

        SetCurrentValue(ValueProperty, string.Join(", ", chosen));
    }
}

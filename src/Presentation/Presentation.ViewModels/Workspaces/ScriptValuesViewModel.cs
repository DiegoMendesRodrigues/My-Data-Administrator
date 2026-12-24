using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Presentation.Resources;

namespace MyDataAdministrator.Presentation.ViewModels.Workspaces;

/// <summary>The type a parameter value is sent with.</summary>
public enum ScriptValueType
{
    /// <summary>Text.</summary>
    Text,

    /// <summary>Whole or decimal number.</summary>
    Number,

    /// <summary>Date, with or without time.</summary>
    Date,

    /// <summary>Yes or no.</summary>
    Boolean,

    /// <summary>No value.</summary>
    Null,
}

/// <summary>A type as the list shows it.</summary>
/// <param name="Value">The type.</param>
/// <param name="Label">Its name.</param>
public sealed record ScriptValueTypeChoice(ScriptValueType Value, string Label)
{
    /// <inheritdoc />
    public override string ToString() => Label;
}

/// <summary>A value remembered for a field, in memory only.</summary>
/// <param name="Text">What was typed.</param>
/// <param name="Type">The type chosen.</param>
public sealed record ScriptValue(string Text, ScriptValueType Type);

/// <summary>One field of the window.</summary>
public sealed partial class ScriptFieldViewModel : ObservableObject
{
    internal ScriptFieldViewModel(ScriptField field, ScriptValue? last, Action changed)
    {
        Field = field;
        _text = last?.Text ?? string.Empty;
        _type = Types.First(t => t.Value == (last?.Type ?? ScriptValueType.Text));
        _changed = changed;
    }

    private readonly Action _changed;

    internal ScriptField Field { get; }

    /// <summary>The name as it is written in the script.</summary>
    public string Label => Field.Kind == ScriptFieldKind.Parameter ? ":" + Field.Name : "${" + Field.Name + "}";

    /// <summary>Whether the value has a type (variables are only text).</summary>
    public bool IsParameter => Field.Kind == ScriptFieldKind.Parameter;

    /// <summary>The types of a parameter.</summary>
    public IReadOnlyList<ScriptValueTypeChoice> Types { get; } =
    [
        new(ScriptValueType.Text, Strings.ValueTypeText),
        new(ScriptValueType.Number, Strings.ValueTypeNumber),
        new(ScriptValueType.Date, Strings.ValueTypeDate),
        new(ScriptValueType.Boolean, Strings.ValueTypeBoolean),
        new(ScriptValueType.Null, Strings.ValueTypeNull),
    ];

    /// <summary>What is typed.</summary>
    [ObservableProperty]
    private string _text;

    /// <summary>The type of a parameter.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasText))]
    private ScriptValueTypeChoice _type;

    /// <summary>Whether something can be typed (no value needs no text).</summary>
    public bool HasText => Type.Value != ScriptValueType.Null;

    partial void OnTextChanged(string value) => _changed();

    partial void OnTypeChanged(ScriptValueTypeChoice value) => _changed();

    // Null when the text is not of the type; numbers and dates accept the local format and the invariant one.
    internal bool TryValue(out object? value)
    {
        value = null;
        var text = Text.Trim();
        switch (IsParameter ? Type.Value : ScriptValueType.Text)
        {
            case ScriptValueType.Null:
                return true;
            case ScriptValueType.Number:
                if (long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var whole))
                {
                    value = whole;
                    return true;
                }

                var number = text.Contains(',', StringComparison.Ordinal) && !text.Contains('.', StringComparison.Ordinal) ? text.Replace(',', '.') : text;
                if (decimal.TryParse(number, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var exact))
                {
                    value = exact;
                    return true;
                }

                return false;
            case ScriptValueType.Date:
                if (DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                    || DateTime.TryParse(text, CultureInfo.CurrentCulture, DateTimeStyles.None, out date))
                {
                    value = DateTime.SpecifyKind(date, DateTimeKind.Unspecified);
                    return true;
                }

                return false;
            case ScriptValueType.Boolean:
                var known = text.ToUpperInvariant() switch { "TRUE" or "1" or "SIM" or "YES" => true, "FALSE" or "0" or "NÃO" or "NAO" or "NO" => false, _ => (bool?)null };
                value = known;
                return known is not null;
            default:
                value = Text;
                return true;
        }
    }
}

/// <summary>
/// The values a script asks for before it runs (ADR-MDA-067). A variable is written into the SQL, which is shown as it will
/// run; a parameter travels apart from it. What was typed is remembered per connection, in memory only.
/// </summary>
public sealed partial class ScriptValuesViewModel : ObservableObject
{
    private readonly Func<IReadOnlyDictionary<string, string>, string> _preview;
    private readonly Dictionary<string, ScriptValue> _memory;

    internal ScriptValuesViewModel(
        IReadOnlyList<ScriptField> fields, Dictionary<string, ScriptValue> memory, Func<IReadOnlyDictionary<string, string>, string> preview)
    {
        _preview = preview;
        _memory = memory;
        Fields = [.. fields.Select(f => new ScriptFieldViewModel(f, memory.GetValueOrDefault(Key(f)), Changed))];
    }

    /// <summary>One entry per parameter or variable.</summary>
    public IReadOnlyList<ScriptFieldViewModel> Fields { get; }

    /// <summary>Why it cannot run yet.</summary>
    [ObservableProperty]
    private string? _problem;

    /// <summary>Whether the script has variables, whose result is shown.</summary>
    public bool HasVariables => Fields.Any(f => !f.IsParameter);

    /// <summary>The script with the variables written in.</summary>
    public string Preview => HasVariables ? _preview(Variables()) : string.Empty;

    /// <summary>Raised when the window should close; the value says whether to run.</summary>
    public event EventHandler<bool>? Closed;

#pragma warning disable CA1822 // Bound from XAML.
    /// <summary>Window title.</summary>
    public string TitleText => Strings.ValuesTitle;

    /// <summary>What the window is for.</summary>
    public string HelpText => Strings.ValuesHelp;

    /// <summary>Heading of the resulting SQL.</summary>
    public string PreviewText => Strings.ValuesPreview;

    /// <summary>Run button.</summary>
    public string RunText => Strings.MenuExecute;

    /// <summary>Cancel button.</summary>
    public string CancelText => Strings.ValuesCancel;
#pragma warning restore CA1822

    internal IReadOnlyDictionary<string, string> Variables() =>
        Fields.Where(f => !f.IsParameter).ToDictionary(f => f.Field.Name, f => f.Text, StringComparer.Ordinal);

    internal IReadOnlyDictionary<string, object?> Parameters() =>
        Fields.Where(f => f.IsParameter).ToDictionary(f => f.Field.Name, f => f.TryValue(out var v) ? v : null, StringComparer.Ordinal);

    private static string Key(ScriptField field) => field.Kind + ":" + field.Name;

    private void Changed()
    {
        Problem = null;
        OnPropertyChanged(nameof(Preview));
    }

    [RelayCommand]
    private void Run()
    {
        if (Fields.FirstOrDefault(f => !f.TryValue(out _)) is { } wrong)
        {
            Problem = Strings.Format(Strings.ValuesWrong, wrong.Label, wrong.Type.Label);
            return;
        }

        foreach (var field in Fields)
        {
            _memory[Key(field.Field)] = new ScriptValue(field.Text, field.Type.Value);
        }

        Closed?.Invoke(this, true);
    }

    [RelayCommand]
    private void Cancel() => Closed?.Invoke(this, false);
}

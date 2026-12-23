using CommunityToolkit.Mvvm.ComponentModel;

namespace MyDataAdministrator.Presentation.ViewModels.TableDesigner;

/// <summary>A column being designed; also what the column window edits.</summary>
public sealed partial class DesignColumn : ObservableObject
{
    /// <summary>Name.</summary>
    [ObservableProperty]
    private string _name = string.Empty;

    /// <summary>Type name of the connected database.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FullType))]
    private string _type = string.Empty;

    /// <summary>Length, or precision and scale.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FullType))]
    private string _length = string.Empty;

    /// <summary>Whether NULL is refused.</summary>
    [ObservableProperty]
    private bool _notNull;

    /// <summary>Whether the value is generated.</summary>
    [ObservableProperty]
    private bool _autoIncrement;

    /// <summary>Default expression.</summary>
    [ObservableProperty]
    private string _defaultValue = string.Empty;

    /// <summary>Description.</summary>
    [ObservableProperty]
    private string _comment = string.Empty;

    /// <summary>Whether it is (part of) the primary key.</summary>
    [ObservableProperty]
    private bool _primaryKey;

    /// <summary>Whether its values are unique on their own.</summary>
    [ObservableProperty]
    private bool _unique;

    /// <summary>Position, from 1.</summary>
    [ObservableProperty]
    private int _position;

    /// <summary>The length usually given to <paramref name="type"/>, or empty.</summary>
    public static string SuggestedLength(string? type) => type?.Trim().ToUpperInvariant() switch
    {
        "VARCHAR" or "NVARCHAR" or "VARCHAR2" or "NVARCHAR2" or "VARBINARY" or "BIT VARYING" or "RAW" => "255",
        "CHAR" or "NCHAR" or "BINARY" => "1",
        "DECIMAL" or "NUMERIC" => "10,2",
        _ => string.Empty,
    };

    partial void OnTypeChanged(string? oldValue, string newValue)
    {
        if (Length.Length == 0 || Length == SuggestedLength(oldValue))
        {
            Length = SuggestedLength(newValue);
        }
    }

    /// <summary>The type with its length.</summary>
    public string FullType => string.IsNullOrWhiteSpace(Length) ? Type.Trim() : $"{Type.Trim()}({Length.Trim()})";

    // Set when the line shows a column that exists; a copy keeps it.
    internal Application.Contracts.Schema.SchemaColumn? Origin { get; set; }

    internal string LoadedType { get; set; } = string.Empty;

    internal string LoadedDefault { get; set; } = string.Empty;

    /// <summary>A copy, so the column window can be cancelled.</summary>
    public DesignColumn Copy() => (DesignColumn)MemberwiseClone();
}

/// <summary>A unique key or a check of the table.</summary>
public sealed partial class DesignKey : ObservableObject
{
    /// <summary>The kinds, as shown.</summary>
    public static IReadOnlyList<string> Kinds { get; } = ["UNIQUE", "CHECK"];

    /// <summary>Kind.</summary>
    [ObservableProperty]
    private string _kind = "UNIQUE";

    /// <summary>Constraint name, or empty.</summary>
    [ObservableProperty]
    private string _name = string.Empty;

    /// <summary>Columns separated by commas, or the expression of a check.</summary>
    [ObservableProperty]
    private string _columns = string.Empty;

    /// <summary>Columns of the table, to choose from.</summary>
    [ObservableProperty]
    private IReadOnlyList<string> _choices = [];

    /// <summary>Whether it is a check, which has an expression instead of columns.</summary>
    public bool IsCheck => Kind == "CHECK";

    partial void OnKindChanged(string value) => OnPropertyChanged(nameof(IsCheck));

    internal object? Origin { get; set; }

    internal string SuggestedName { get; set; } = string.Empty;
}

/// <summary>A foreign key of the table.</summary>
public sealed partial class DesignForeignKey : ObservableObject
{
    /// <summary>What can happen to the rows that reference a changed row.</summary>
    public static IReadOnlyList<string> Actions { get; } = ["NO ACTION", "RESTRICT", "CASCADE", "SET NULL", "SET DEFAULT"];

    /// <summary>Constraint name, or empty.</summary>
    [ObservableProperty]
    private string _name = string.Empty;

    /// <summary>Columns of this table, separated by commas.</summary>
    [ObservableProperty]
    private string _columns = string.Empty;

    /// <summary>Referenced table.</summary>
    [ObservableProperty]
    private string _referencedTable = string.Empty;

    /// <summary>Referenced columns, separated by commas.</summary>
    [ObservableProperty]
    private string _referencedColumns = string.Empty;

    /// <summary>On delete.</summary>
    [ObservableProperty]
    private string _onDelete = "NO ACTION";

    /// <summary>On update.</summary>
    [ObservableProperty]
    private string _onUpdate = "NO ACTION";

    /// <summary>Columns of this table, to choose from.</summary>
    [ObservableProperty]
    private IReadOnlyList<string> _choices = [];

    /// <summary>Tables of the schema, to choose from.</summary>
    [ObservableProperty]
    private IReadOnlyList<string> _tableChoices = [];

    /// <summary>Columns of the referenced table, to choose from.</summary>
    [ObservableProperty]
    private IReadOnlyList<string> _referencedChoices = [];

    internal object? Origin { get; set; }

    internal string SuggestedName { get; set; } = string.Empty;
}

/// <summary>An index of the table.</summary>
public sealed partial class DesignIndex : ObservableObject
{
    /// <summary>Index name.</summary>
    [ObservableProperty]
    private string _name = string.Empty;

    /// <summary>Columns separated by commas.</summary>
    [ObservableProperty]
    private string _columns = string.Empty;

    /// <summary>Whether values are unique.</summary>
    [ObservableProperty]
    private bool _unique;

    /// <summary>Columns of the table, to choose from.</summary>
    [ObservableProperty]
    private IReadOnlyList<string> _choices = [];

    internal object? Origin { get; set; }

    internal string SuggestedName { get; set; } = string.Empty;
}

/// <summary>A virtual column, key or reference: it exists only in the application.</summary>
public sealed partial class DesignVirtual : ObservableObject
{
    /// <summary>Name, or the other table.</summary>
    [ObservableProperty]
    private string _name = string.Empty;

    /// <summary>Data type of a virtual column, or the columns.</summary>
    [ObservableProperty]
    private string _columns = string.Empty;

    /// <summary>Expression of a virtual column, or the other data source.</summary>
    [ObservableProperty]
    private string _detail = string.Empty;

    /// <summary>Columns to choose from.</summary>
    [ObservableProperty]
    private IReadOnlyList<string> _choices = [];

    /// <summary>Tables of the schema, to choose from.</summary>
    [ObservableProperty]
    private IReadOnlyList<string> _tableChoices = [];

    /// <summary>Type names to choose from.</summary>
    [ObservableProperty]
    private IReadOnlyList<string> _types = [];
}

using System.Globalization;
using System.Text.RegularExpressions;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Catalog;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Connectors.Relational;

/// <summary>A folder of a relational catalog: the reads and the statements of its actions (ADR-MDA-071).</summary>
/// <param name="Folder">The folder and its actions.</param>
/// <param name="ListSql">The read; see <see cref="CatalogItem.FromColumns"/> for the columns. A <c>definition</c> column is the DDL.</param>
public sealed record CatalogQuery(CatalogFolder Folder, string ListSql)
{
    /// <summary>A read that returns no row when the server does not have what the folder lists, so the list is empty.</summary>
    public string? GuardSql { get; init; }

    /// <summary>A second read for the definition of one object, and the column that holds it.</summary>
    public Func<CatalogScriptContext, (string Sql, int Column)>? DefinitionSql { get; init; }

    /// <summary>The statement of each action of the folder.</summary>
    public IReadOnlyDictionary<CatalogActionKind, Func<CatalogScriptContext, string>> Scripts { get; init; } =
        new Dictionary<CatalogActionKind, Func<CatalogScriptContext, string>>();
}

/// <summary>What a statement is built from: the object and the checked values, always quoted by the dialect.</summary>
public sealed class CatalogScriptContext(BrowseDialect dialect, CatalogItem? item, IReadOnlyDictionary<string, string> values)
{
    private readonly SqlLiteralFormatter _literals = new(dialect);

    /// <summary>The object of the action.</summary>
    public CatalogItem Item => item ?? throw new InvalidOperationException("This action has no object.");

    /// <summary>Quotes a name.</summary>
    public string Q(string? name) => dialect.Quote(name ?? string.Empty);

    /// <summary>Writes a text literal.</summary>
    public string L(string? text) => _literals.FormatLiteral(text ?? string.Empty, out _);

    /// <summary>A value of the form, or <c>null</c> when it was left empty.</summary>
    public string? Value(string name) => values.TryGetValue(name, out var value) && value.Length > 0 ? value : null;

    /// <summary>A yes-or-no value.</summary>
    public bool Flag(string name) => Value(name) == "true";

    /// <summary>A list of names, each part of a qualified name quoted on its own.</summary>
    public string Names(string name) =>
        string.Join(", ", (Value(name) ?? string.Empty).Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(Qualified));

    /// <summary>A name that may carry a schema (<c>schema.name</c>).</summary>
    public string Qualified(string name) => string.Join('.', name.Split('.').Select(Q));

    /// <summary>A whole number of a property of the object; an object without it cannot be acted on.</summary>
    public long Number(string property) =>
        long.Parse(property == "item_key" ? Item.Key : Item.Property(property) ?? string.Empty, CultureInfo.InvariantCulture);
}

/// <summary>Catalog folders of a relational server, read through the connector's own executor.</summary>
public sealed class RelationalCatalogProvider(IQueryExecutor executor, BrowseDialect dialect, IReadOnlyList<CatalogQuery> queries) : ICatalogProvider
{
    /// <summary>Objects read from one folder; a longer list is cut and marked.</summary>
    public const int MaxItems = 6000;

    private const int MaxTextLength = 2000;
    private const int MaxNameLength = 128;

    /// <inheritdoc />
    public IReadOnlyList<CatalogFolder> Folders { get; } = [.. queries.Select(q => q.Folder)];

    /// <summary>The same provider without some folders, for a service that lacks them.</summary>
    public RelationalCatalogProvider Without(params CatalogFolderKind[] folders) =>
        new(executor, dialect, [.. queries.Where(q => !folders.Contains(q.Folder.Kind))]);

    /// <inheritdoc />
    public async Task<Result<CatalogListing>> ListAsync(IDatabaseSession session, CatalogFolderKind folder, CancellationToken cancellationToken)
    {
        if (Find(folder) is not { } query)
        {
            return Error.Unsupported("catalog.unsupported", "This connector does not have this folder.");
        }

        if (query.GuardSql is { } guard)
        {
            var present = await ReadAsync(session, guard, cancellationToken);
            if (present.IsFailure)
            {
                return present.IsCancelled ? Result<CatalogListing>.Cancelled() : present.Error!;
            }

            if (present.Value.Rows.Count == 0)
            {
                return new CatalogListing([], false);
            }
        }

        var read = await ReadAsync(session, query.ListSql, cancellationToken);
        if (read.IsFailure)
        {
            return read.IsCancelled ? Result<CatalogListing>.Cancelled() : read.Error!;
        }

        var (columns, rows) = read.Value;
        var items = rows.Take(MaxItems)
            .Select(row => CatalogItem.FromColumns(columns.Select((c, i) => (c, i < row.Count ? row[i] : null))))
            .ToList();
        return new CatalogListing(items, rows.Count > MaxItems);
    }

    /// <inheritdoc />
    public async Task<Result<string?>> GetDefinitionAsync(
        IDatabaseSession session, CatalogFolderKind folder, CatalogItem item, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (Find(folder) is not { } query)
        {
            return Error.Unsupported("catalog.unsupported", "This connector does not have this folder.");
        }

        if (query.DefinitionSql is not { } definition)
        {
            return Result<string?>.Success(item.Property("definition"));
        }

        var (sql, column) = definition(new CatalogScriptContext(dialect, item, new Dictionary<string, string>()));
        var read = await ReadAsync(session, sql, cancellationToken);
        if (read.IsFailure)
        {
            return read.IsCancelled ? Result<string?>.Cancelled() : read.Error!;
        }

        var rows = read.Value.Rows;
        return Result<string?>.Success(rows.Count > 0 && column < rows[0].Count ? rows[0][column] as string : null);
    }

    /// <inheritdoc />
    public Result<CatalogScript> BuildAction(
        CatalogFolderKind folder, CatalogActionKind action, CatalogItem? item, IReadOnlyDictionary<string, string> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        if (Find(folder) is not { } query
            || query.Folder.Actions.FirstOrDefault(a => a.Kind == action) is not { } declared
            || !query.Scripts.TryGetValue(action, out var script)
            || (declared.OnItem && item is null))
        {
            return Error.Unsupported("catalog.action_unsupported", "This action is not available here.");
        }

        var checkedValues = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var parameter in declared.Parameters)
        {
            var value = values.GetValueOrDefault(parameter.Name) ?? string.Empty;
            if (parameter.Type != CatalogParameterType.Secret)
            {
                value = value.Trim();
            }

            if (Check(parameter, value) is { } error)
            {
                return error;
            }

            checkedValues[parameter.Name] = value;
        }

        var masked = new Dictionary<string, string>(checkedValues, StringComparer.Ordinal);
        foreach (var secret in declared.Parameters.Where(p => p.Type == CatalogParameterType.Secret))
        {
            if (masked[secret.Name].Length > 0)
            {
                masked[secret.Name] = "********";
            }
        }

        try
        {
            var text = script(new CatalogScriptContext(dialect, item, checkedValues));
            var display = script(new CatalogScriptContext(dialect, item, masked));
            return new CatalogScript(text, display, declared.Destructive, item?.Name ?? checkedValues.GetValueOrDefault("name") ?? string.Empty);
        }
        catch (Exception ex) when (ex is FormatException or OverflowException or ArgumentException)
        {
            return Error.Validation("catalog.object_invalid", "The object cannot be acted on.");
        }
    }

    private static Error? Check(CatalogParameter parameter, string value)
    {
        Error Invalid(string reason) => Error.Validation("catalog.value_invalid", $"{parameter.Name}: {reason}");
        if (value.Length == 0)
        {
            return parameter.Required ? Invalid("required.") : null;
        }

        if (value.Any(char.IsControl) || value.Length > MaxTextLength)
        {
            return Invalid("invalid characters or too long.");
        }

        if (parameter.Pattern is { } pattern && !Regex.IsMatch(value, "^(?:" + pattern + ")$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)))
        {
            return Invalid("not an accepted value.");
        }

        return parameter.Type switch
        {
            CatalogParameterType.Identifier when value.Length > MaxNameLength => Invalid("name too long."),
            CatalogParameterType.IdentifierList when value.Split(',', '.').Any(n => n.Trim().Length is 0 or > MaxNameLength) => Invalid("invalid list."),
            CatalogParameterType.Choice when parameter.Choices?.Contains(value) != true => Invalid("not one of the choices."),
            CatalogParameterType.Boolean when value is not ("true" or "false") => Invalid("not yes or no."),
            CatalogParameterType.Integer when !long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out _) => Invalid("not a whole number."),
            _ => null,
        };
    }

    private CatalogQuery? Find(CatalogFolderKind folder) => queries.FirstOrDefault(q => q.Folder.Kind == folder);

    private async Task<Result<(IReadOnlyList<string> Columns, IReadOnlyList<IReadOnlyList<object?>> Rows)>> ReadAsync(
        IDatabaseSession session, string sql, CancellationToken cancellationToken)
    {
        var command = new DatabaseCommand(sql, new Dictionary<string, object?>(), 60, true);
        var run = await executor.ExecuteAsync(session, command, null, cancellationToken);
        if (run.IsFailure)
        {
            return run.IsCancelled
                ? Result<(IReadOnlyList<string>, IReadOnlyList<IReadOnlyList<object?>>)>.Cancelled()
                : run.Error!;
        }

        var rows = new List<IReadOnlyList<object?>>();
        IReadOnlyList<string> columns = [];
        if (run.Value.ResultSets.Count > 0)
        {
            var set = run.Value.ResultSets[0];
            columns = [.. set.Columns.Select(c => c.Name)];
            await foreach (var row in set.Rows.WithCancellation(cancellationToken))
            {
                rows.Add(row);
            }
        }

        return (columns, rows);
    }
}

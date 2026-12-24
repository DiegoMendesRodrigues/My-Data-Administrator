using System.Text.Json;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Queries;

namespace MyDataAdministrator.Application.Snippets;

/// <summary>
/// The code templates of the user. A template is kept in clear text in the local database, so one that looks like it
/// carries a credential is refused, the same rule as the SQL history.
/// </summary>
internal sealed class SqlSnippetUseCases(
    ISqlSnippetRepository snippets,
    IPreferenceRepository preferences,
    ISqlCredentialDetector credentials) : ISqlSnippetUseCases
{
    private const string DisabledKey = "snippets.disabled";
    private const int MaxAbbreviation = 30;
    private const int MaxDescription = 200;
    private const int MaxBody = 16 * 1024;
    private const int MaxSnippets = 500;
    private const int MaxFileCharacters = 1024 * 1024;
    private const int FileVersion = 1;

    private static readonly JsonSerializerOptions FileOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public async Task<Result<SnippetSettings>> LoadAsync(CancellationToken cancellationToken)
    {
        var list = await snippets.ListAsync(cancellationToken);
        if (list.IsFailure)
        {
            return list.Error!;
        }

        var disabled = await preferences.GetAsync(DisabledKey, cancellationToken);
        if (disabled.IsFailure)
        {
            return disabled.Error!;
        }

        return new SnippetSettings(list.Value, (disabled.Value ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries));
    }

    public async Task<Result<UserSnippet>> SaveAsync(UserSnippet snippet, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(snippet);
        var list = await snippets.ListAsync(cancellationToken);
        if (list.IsFailure)
        {
            return list.Error!;
        }

        var clean = Clean(snippet);
        if (Validate(clean) is { } error)
        {
            return error;
        }

        if (list.Value.Any(s => s.Id != clean.Id && SameSlot(s, clean)))
        {
            return Error.Conflict("snippet.duplicate", "There is already a template with this abbreviation for this dialect.");
        }

        if (clean.Id == Guid.Empty)
        {
            if (list.Value.Count >= MaxSnippets)
            {
                return Error.Validation("snippet.too_many", "There are too many templates.");
            }

            clean = clean with { Id = Guid.NewGuid() };
        }

        var saved = await snippets.SaveAsync(clean, cancellationToken);
        return saved.IsFailure ? saved.Error! : clean;
    }

    public Task<Result<Unit>> DeleteAsync(Guid id, CancellationToken cancellationToken) => snippets.DeleteAsync(id, cancellationToken);

    public async Task<Result<Unit>> SetBuiltInEnabledAsync(string abbreviation, bool enabled, CancellationToken cancellationToken)
    {
        var current = await preferences.GetAsync(DisabledKey, cancellationToken);
        if (current.IsFailure)
        {
            return current.Error!;
        }

        var disabled = (current.Value ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
        if (enabled ? disabled.Remove(abbreviation) : disabled.Add(abbreviation))
        {
            return await preferences.SetAsync(DisabledKey, string.Join(',', disabled.Order(StringComparer.Ordinal)), cancellationToken);
        }

        return Unit.Value;
    }

    public async Task<Result<string>> ExportAsync(CancellationToken cancellationToken)
    {
        var list = await snippets.ListAsync(cancellationToken);
        if (list.IsFailure)
        {
            return list.Error!;
        }

        var file = new SnippetFile(FileVersion, [.. list.Value.Select(s => new SnippetEntry(s.Abbreviation, s.Description, s.Body, s.Dialect, s.Enabled))]);
        return JsonSerializer.Serialize(file, FileOptions);
    }

    public async Task<Result<SnippetImportResult>> ImportAsync(string content, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        SnippetFile? file = null;
        if (content.Length <= MaxFileCharacters)
        {
            try
            {
                file = JsonSerializer.Deserialize<SnippetFile>(content, FileOptions);
            }
            catch (JsonException)
            {
                // Not a file of templates: reported below.
            }
        }

        if (file is not { FormatVersion: FileVersion, Snippets: { } entries })
        {
            return Error.Validation("snippet.file_invalid", "The file is not a file of templates of this version.");
        }

        var list = await snippets.ListAsync(cancellationToken);
        if (list.IsFailure)
        {
            return list.Error!;
        }

        var known = list.Value.ToList();
        int imported = 0, skipped = 0, invalid = 0;
        foreach (var entry in entries)
        {
            if (entry is null)
            {
                invalid++;
                continue;
            }

            var snippet = Clean(new UserSnippet(Guid.NewGuid(), entry.Abbreviation!, entry.Description!, entry.Body!, entry.Dialect, entry.Enabled));
            if (Validate(snippet) is not null || known.Count >= MaxSnippets)
            {
                invalid++;
            }
            else if (known.Any(s => SameSlot(s, snippet)))
            {
                skipped++;
            }
            else
            {
                var saved = await snippets.SaveAsync(snippet, cancellationToken);
                if (saved.IsFailure)
                {
                    return saved.Error!;
                }

                known.Add(snippet);
                imported++;
            }
        }

        return new SnippetImportResult(imported, skipped, invalid);
    }

    private static UserSnippet Clean(UserSnippet snippet) => snippet with
    {
        Abbreviation = (snippet.Abbreviation ?? string.Empty).Trim(),
        Description = (snippet.Description ?? string.Empty).Trim(),
        Body = (snippet.Body ?? string.Empty).Replace("\r\n", "\n", StringComparison.Ordinal),
        Dialect = string.IsNullOrWhiteSpace(snippet.Dialect) ? null : snippet.Dialect.Trim(),
    };

    private static bool SameSlot(UserSnippet a, UserSnippet b) =>
        string.Equals(a.Abbreviation, b.Abbreviation, StringComparison.OrdinalIgnoreCase) && a.Dialect == b.Dialect;

    private Error? Validate(UserSnippet snippet)
    {
        if (snippet.Abbreviation.Length is 0 or > MaxAbbreviation || !snippet.Abbreviation.All(c => char.IsLetterOrDigit(c) || c == '_'))
        {
            return Error.Validation("snippet.abbreviation_invalid", "The abbreviation has up to 30 letters, digits or underscores.");
        }

        if (snippet.Body.Trim().Length == 0 || snippet.Body.Length > MaxBody || snippet.Body.Contains('\0', StringComparison.Ordinal))
        {
            return Error.Validation("snippet.body_invalid", "The command is empty or too long.");
        }

        if (snippet.Description.Length > MaxDescription || snippet.Dialect is { Length: > 30 })
        {
            return Error.Validation("snippet.description_invalid", "The description is too long.");
        }

        return credentials.MayContainCredentials(snippet.Body)
            ? Error.Validation("snippet.credentials", "Templates cannot carry passwords or keys.")
            : null;
    }

    private sealed record SnippetFile(int FormatVersion, IReadOnlyList<SnippetEntry>? Snippets);

    private sealed record SnippetEntry(string? Abbreviation, string? Description, string? Body, string? Dialect, bool Enabled);
}

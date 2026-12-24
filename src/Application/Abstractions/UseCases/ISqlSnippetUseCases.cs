using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Queries;

namespace MyDataAdministrator.Application.Abstractions.UseCases;

/// <summary>The templates of the user and the built-in ones that were turned off.</summary>
/// <param name="Snippets">The templates of the user.</param>
/// <param name="DisabledBuiltIns">Abbreviations of the built-in templates not to offer.</param>
public sealed record SnippetSettings(IReadOnlyList<UserSnippet> Snippets, IReadOnlyList<string> DisabledBuiltIns);

/// <summary>Outcome of an import.</summary>
/// <param name="Imported">Templates added.</param>
/// <param name="Skipped">Already there (same abbreviation and dialect).</param>
/// <param name="Invalid">Refused.</param>
public sealed record SnippetImportResult(int Imported, int Skipped, int Invalid);

/// <summary>Manages the code templates. Nothing here runs a command.</summary>
public interface ISqlSnippetUseCases
{
    /// <summary>Reads the templates.</summary>
    Task<Result<SnippetSettings>> LoadAsync(CancellationToken cancellationToken);

    /// <summary>Validates and saves; an empty identifier makes a new template.</summary>
    Task<Result<UserSnippet>> SaveAsync(UserSnippet snippet, CancellationToken cancellationToken);

    /// <summary>Removes a template of the user.</summary>
    Task<Result<Unit>> DeleteAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Turns a built-in template on or off; it is never removed.</summary>
    Task<Result<Unit>> SetBuiltInEnabledAsync(string abbreviation, bool enabled, CancellationToken cancellationToken);

    /// <summary>The templates of the user as the text of a file.</summary>
    Task<Result<string>> ExportAsync(CancellationToken cancellationToken);

    /// <summary>Adds the templates of a file, keeping the ones already there.</summary>
    Task<Result<SnippetImportResult>> ImportAsync(string content, CancellationToken cancellationToken);
}

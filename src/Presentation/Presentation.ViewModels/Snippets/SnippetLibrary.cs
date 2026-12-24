using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;

namespace MyDataAdministrator.Presentation.ViewModels.Snippets;

/// <summary>
/// The code templates the editor offers: those of the user first, then the built-in ones that are on. Kept in memory, so
/// Tab answers at once; read again after a change.
/// </summary>
public sealed class SnippetLibrary(IUseCaseRunner useCases, ISqlSnippetCatalog catalog, ISqlDialectRegistry dialects, IFileDialogService files)
{
    private Task? _loading;

    internal IUseCaseRunner UseCases => useCases;

    internal IFileDialogService Files => files;

    internal ISqlSnippetCatalog Catalog => catalog;

    internal ISqlDialectRegistry Dialects => dialects;

    /// <summary>The templates as last read.</summary>
    internal SnippetSettings Settings { get; private set; } = new([], []);

    /// <summary>Reads the templates once.</summary>
    public Task EnsureLoadedAsync() => _loading ??= ReloadAsync();

    /// <summary>Reads the templates again; on a failure the ones in memory stay.</summary>
    public async Task ReloadAsync()
    {
        var loaded = await useCases.RunAsync<ISqlSnippetUseCases, Result<SnippetSettings>>(uc => uc.LoadAsync(CancellationToken.None));
        if (loaded.IsSuccess)
        {
            Settings = loaded.Value;
        }
    }

    /// <summary>The templates of a dialect; a template of the user takes the place of a built-in one of the same name.</summary>
    public IReadOnlyList<SqlSnippet> For(string dialectId)
    {
        var builtIn = catalog.BuiltIn(dialectId);
        if (builtIn.Count == 0)
        {
            // Not SQL: no template at all.
            return [];
        }

        var mine = Settings.Snippets
            .Where(s => s.Enabled && (s.Dialect is null || s.Dialect == dialectId))
            .OrderBy(s => s.Dialect is null)
            .DistinctBy(s => s.Abbreviation, StringComparer.OrdinalIgnoreCase)
            .Select(s => new SqlSnippet(s.Abbreviation, s.Description, s.Body))
            .ToList();
        var taken = mine.Select(s => s.Abbreviation).ToHashSet(StringComparer.OrdinalIgnoreCase);
        mine.AddRange(builtIn
            .Where(s => !taken.Contains(s.Abbreviation) && !Settings.DisabledBuiltIns.Contains(s.Abbreviation, StringComparer.Ordinal))
            .Select(s => s with { Description = DescriptionOf(s.Abbreviation) }));
        return mine;
    }

    /// <summary>Splits a body into its pieces.</summary>
    public IReadOnlyList<SqlSnippetPart> Parse(string body) => catalog.Parse(body);

    internal static string DescriptionOf(string abbreviation) => abbreviation switch
    {
        "sel" => Strings.SnippetSel,
        "selw" => Strings.SnippetSelw,
        "cnt" => Strings.SnippetCnt,
        "grp" => Strings.SnippetGrp,
        "jn" => Strings.SnippetJn,
        "lj" => Strings.SnippetLj,
        "ins" => Strings.SnippetIns,
        "upd" => Strings.SnippetUpd,
        "del" => Strings.SnippetDel,
        "ct" => Strings.SnippetCt,
        _ => string.Empty,
    };
}

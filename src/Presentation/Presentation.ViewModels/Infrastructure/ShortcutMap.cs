using CommunityToolkit.Mvvm.ComponentModel;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Presentation.ViewModels.Infrastructure;

/// <summary>The keys in force: the defaults and what the user changed.</summary>
public sealed class ShortcutMap(IUseCaseRunner useCases) : ObservableObject
{
    private Dictionary<string, string> _changes = [];
    private int _version;

    /// <summary>
    /// The keys of every function, replaced on each change: the menus bind to it, since a change of the indexer alone does not
    /// reach a compiled binding.
    /// </summary>
    public IReadOnlyDictionary<string, string?> Keys => ShortcutRegistry.All.ToDictionary(c => c.Id, c => this[c.Id]);

    /// <summary>Keys of a function, or <c>null</c> when it has none.</summary>
    public string? this[string id] => _changes.TryGetValue(id, out var changed)
        ? changed.Length == 0 ? null : changed
        : ShortcutRegistry.All.FirstOrDefault(c => c.Id == id)?.Default;

    /// <summary>The function the keys start where <paramref name="active"/> says it can, or <c>null</c>.</summary>
    public ShortcutCommand? Find(string gesture, Func<ShortcutScope, bool> active) =>
        ShortcutRegistry.All.FirstOrDefault(c => !c.Fixed && this[c.Id] == gesture && active(c.Scope));

    /// <summary>Reads the saved changes; a failure keeps the defaults.</summary>
    public async Task LoadAsync()
    {
        var read = await useCases.RunAsync<IShortcutUseCases, Result<IReadOnlyDictionary<string, string>>>(u => u.GetAsync(CancellationToken.None));
        // A choice made while the saved ones were being read is newer than them.
        if (read.IsSuccess && _version == 0)
        {
            var editable = ShortcutRegistry.All.Where(c => !c.Fixed).Select(c => c.Id).ToHashSet();
            Apply(read.Value.Where(p => editable.Contains(p.Key) && (p.Value.Length == 0 || ShortcutRegistry.IsAllowed(p.Value))).ToDictionary());
        }
    }

    /// <summary>Gives the keys (or none) to a function, taking them from any other, and saves.</summary>
    public Task<Result<Unit>> SetAsync(string id, string? gesture)
    {
        var changes = new Dictionary<string, string>(_changes);
        if (gesture is not null)
        {
            foreach (var other in ShortcutRegistry.All.Where(c => c.Id != id && !c.Fixed && this[c.Id] == gesture))
            {
                changes[other.Id] = string.Empty;
            }
        }

        changes[id] = gesture ?? string.Empty;
        foreach (var command in ShortcutRegistry.All)
        {
            if (changes.TryGetValue(command.Id, out var value) && value == (command.Default ?? string.Empty))
            {
                changes.Remove(command.Id);
            }
        }

        return SaveAsync(changes);
    }

    /// <summary>Goes back to the keys out of the box.</summary>
    public Task<Result<Unit>> RestoreDefaultsAsync() => SaveAsync([]);

    private async Task<Result<Unit>> SaveAsync(Dictionary<string, string> changes)
    {
        _version++;
        Apply(changes);
        return await useCases.RunAsync<IShortcutUseCases, Result<Unit>>(u => u.SaveAsync(changes, CancellationToken.None));
    }

    private void Apply(Dictionary<string, string> changes)
    {
        _changes = changes;
        OnPropertyChanged(nameof(Keys));
    }
}

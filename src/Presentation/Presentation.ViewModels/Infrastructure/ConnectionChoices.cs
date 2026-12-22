using System.Collections.ObjectModel;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Pages;

namespace MyDataAdministrator.Presentation.ViewModels.Infrastructure;

/// <summary>The connection filter of the pages that list what ran: "all connections" and every saved connection, by name.</summary>
internal sealed class ConnectionChoices(IUseCaseRunner useCases)
{
    private readonly Dictionary<Guid, string> _names = [];

    /// <summary>The choices; the value of the first one is empty.</summary>
    public ObservableCollection<ChoiceItem> Items { get; } = [];

    /// <summary>Reads the saved connections again and returns the choice to select: the same one, or all when it is gone.</summary>
    public async Task<ChoiceItem> ReloadAsync(Func<ChoiceItem?> selected)
    {
        var result = await useCases.RunAsync<IListConnectionsUseCase, Result<IReadOnlyList<ConnectionProfileDto>>>(
            uc => uc.ExecuteAsync(CancellationToken.None));

        // Read after the wait and before clearing, which makes the list drop its selection.
        var keep = selected()?.Value ?? string.Empty;
        Items.Clear();
        _names.Clear();
        Items.Add(new ChoiceItem(string.Empty, Strings.HistoryAllConnections));
        if (result.IsSuccess)
        {
            foreach (var profile in result.Value.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                _names[profile.Id] = profile.Name;
                Items.Add(new ChoiceItem(profile.Id.ToString(), profile.Name));
            }
        }

        return Items.FirstOrDefault(c => c.Value == keep) ?? Items[0];
    }

    /// <summary>Name of a connection, or the text for one that was deleted.</summary>
    public string NameOf(Guid? connectionId) =>
        connectionId is { } id && _names.TryGetValue(id, out var name) ? name : Strings.HistoryDeletedConnection;

    /// <summary>The connection of a choice; null for all.</summary>
    public static Guid? IdOf(ChoiceItem? choice) => Guid.TryParse(choice?.Value, out var id) ? id : null;
}

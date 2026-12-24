using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Access;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.Presentation.ViewModels.Pages;

/// <summary>A privilege line of the screen.</summary>
/// <param name="Type">Kind of object.</param>
/// <param name="Object">Schema and name.</param>
/// <param name="Privilege">Privilege.</param>
/// <param name="Grantable">With the grant option.</param>
/// <param name="Origin">Direct, or through whom.</param>
public sealed record PrivilegeRow(string Type, string Object, string Privilege, string Grantable, string Origin);

/// <summary>The tab of one user or role (ADR-MDA-069): attributes, roles and privileges, read only.</summary>
public sealed partial class PrincipalViewModel(IUseCaseRunner useCases, SessionWorkspaceViewModel workspace, string name) : PageViewModel
{
    /// <summary>The session.</summary>
    public SessionWorkspaceViewModel Workspace { get; } = workspace;

    /// <summary>User or role.</summary>
    public string Name { get; } = name;

    /// <inheritdoc />
    public override string Title => Name;

    /// <inheritdoc />
    public override string? IconConnectorId => Workspace.Profile.ConnectorId;

    /// <summary>Lines of the general attributes.</summary>
    [ObservableProperty]
    private string _general = string.Empty;

    /// <summary>Roles it belongs to.</summary>
    [ObservableProperty]
    private string _memberOf = string.Empty;

    /// <summary>Who belongs to it.</summary>
    [ObservableProperty]
    private string _members = string.Empty;

    /// <summary>The grants.</summary>
    [ObservableProperty]
    private IReadOnlyList<PrivilegeRow> _privileges = [];

    /// <summary>Result of the last read.</summary>
    [ObservableProperty]
    private string? _status;

    /// <summary>Whether <see cref="Status"/> is a failure.</summary>
    [ObservableProperty]
    private bool _statusIsError;

#pragma warning disable CA1822 // Bound from XAML.
    /// <summary>What the screen shows and what it does not.</summary>
    public string Intro => Strings.SecurityIntro;
#pragma warning restore CA1822

    /// <inheritdoc />
    public override Task OnNavigatedToAsync() => LoadAsync();

    [RelayCommand]
    private async Task LoadAsync()
    {
        var session = Workspace.Session.SessionId.Value;
        var read = await useCases.RunAsync<IAccessControlUseCases, Result<PrincipalDetailsDto>>(
            uc => uc.GetPrincipalAsync(session, Name, CancellationToken.None));
        StatusIsError = !read.IsSuccess;
        if (!read.IsSuccess)
        {
            Status = read.Error?.Message;
            return;
        }

        var details = read.Value;
        General = Describe(details.Principal);
        MemberOf = Names(details.MemberOf);
        Members = Names(details.Members);
        Privileges = [.. details.Privileges.Select(p => new PrivilegeRow(
            p.ObjectType,
            p.Schema is { } schema ? $"{schema}.{p.Object}" : p.Object ?? string.Empty,
            p.Privilege,
            p.Grantable ? Strings.SecurityYes : string.Empty,
            p.Direct ? Strings.SecurityDirect : Strings.Format(Strings.SecurityThrough, p.Grantee)))];
        var when = details.CollectedAtUtc.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);
        Status = details.Truncated
            ? Strings.Format(Strings.SecurityTruncated, details.Privileges.Count)
            : Strings.Format(Strings.SecurityReadAt, when);
    }

    private static string Describe(PrincipalDto p)
    {
        static string Flag(string label, bool value) => $"{label}: {(value ? Strings.SecurityYes : Strings.SecurityNo)}";
        return string.Join(Environment.NewLine,
            Flag(Strings.SecurityCanLogin, p.CanLogin),
            Flag(Strings.SecuritySuperuser, p.Superuser),
            Flag(Strings.SecurityCreateDatabase, p.CreateDatabase),
            Flag(Strings.SecurityCreateRole, p.CreateRole),
            Flag(Strings.SecurityReplication, p.Replication),
            Flag(Strings.SecurityInherit, p.Inherit),
            $"{Strings.SecurityConnectionLimit}: {(p.ConnectionLimit is null or < 0 ? Strings.SecurityNoLimit : p.ConnectionLimit.Value.ToString(CultureInfo.CurrentCulture))}",
            $"{Strings.SecurityValidUntil}: {p.ValidUntil ?? Strings.SecurityNoLimit}");
    }

    private static string Names(IReadOnlyList<MembershipDto> memberships) => memberships.Count == 0
        ? Strings.SecurityNone
        : string.Join(", ", memberships.Select(m => m.AdminOption ? $"{m.Name} (ADMIN)" : m.Name));
}

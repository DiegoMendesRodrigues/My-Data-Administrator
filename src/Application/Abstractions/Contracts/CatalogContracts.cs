using MyDataAdministrator.Application.Contracts.Queries;

namespace MyDataAdministrator.Application.Contracts.Catalog;

/// <summary>Where a catalog folder sits in the explorer (ADR-MDA-071).</summary>
public enum CatalogGroup
{
    /// <summary>A folder of the database, beside the schemas.</summary>
    Database,

    /// <summary>Under "Informações do sistema".</summary>
    SystemInfo,

    /// <summary>Under "Administrar".</summary>
    Administer,
}

/// <summary>The closed set of catalog folders: the connector says which it reads and the interface names them.</summary>
public enum CatalogFolderKind
{
    /// <summary>Databases of the server.</summary>
    Databases,

    /// <summary>Event triggers, or triggers of the database.</summary>
    EventTriggers,

    /// <summary>Publications of logical replication.</summary>
    Publications,

    /// <summary>Subscriptions of logical replication.</summary>
    Subscriptions,

    /// <summary>Installed extensions.</summary>
    Extensions,

    /// <summary>Tablespaces or storage.</summary>
    Tablespaces,

    /// <summary>Filegroups and files.</summary>
    FileGroups,

    /// <summary>Assemblies.</summary>
    Assemblies,

    /// <summary>Linked servers and database links.</summary>
    LinkedServers,

    /// <summary>Directory objects.</summary>
    Directories,

    /// <summary>Buffer pools.</summary>
    BufferPools,

    /// <summary>Roles that the security folder does not show.</summary>
    Roles,

    /// <summary>Event monitors.</summary>
    EventMonitors,

    /// <summary>Attached databases.</summary>
    AttachedDatabases,

    /// <summary>Users that the security folder does not show.</summary>
    Users,

    /// <summary>Buckets, containers or tables with their details.</summary>
    Containers,

    /// <summary>Jobs of the server's own scheduler.</summary>
    ServerJobs,

    /// <summary>Tasks running now.</summary>
    ActiveTasks,

    /// <summary>Access methods.</summary>
    AccessMethods,

    /// <summary>Encodings.</summary>
    Encodings,

    /// <summary>Character sets.</summary>
    CharacterSets,

    /// <summary>Collations.</summary>
    Collations,

    /// <summary>Languages.</summary>
    Languages,

    /// <summary>Extensions that can be installed.</summary>
    AvailableExtensions,

    /// <summary>Configuration parameters.</summary>
    Settings,

    /// <summary>Status counters.</summary>
    Status,

    /// <summary>Storage engines.</summary>
    Engines,

    /// <summary>Plugins and modules.</summary>
    Plugins,

    /// <summary>Properties of the server.</summary>
    ServerProperties,

    /// <summary>Options the server was built with.</summary>
    Options,

    /// <summary>Functions built in.</summary>
    Functions,

    /// <summary>Connected clients.</summary>
    Clients,

    /// <summary>Nodes of a cluster.</summary>
    Nodes,
}

/// <summary>What can be done in a folder or on one of its objects.</summary>
public enum CatalogActionKind
{
    /// <summary>Creates an object.</summary>
    Create,

    /// <summary>Drops the object.</summary>
    Drop,

    /// <summary>Turns the object on.</summary>
    Enable,

    /// <summary>Turns the object off.</summary>
    Disable,

    /// <summary>Updates an extension to its default version.</summary>
    Update,

    /// <summary>Reads the publication again in a subscription.</summary>
    Refresh,

    /// <summary>Installs an available extension.</summary>
    Install,
}

/// <summary>The type of a value the user gives to an action. No value is ever written raw into a script.</summary>
public enum CatalogParameterType
{
    /// <summary>A name, quoted as an identifier.</summary>
    Identifier,

    /// <summary>A value written as a literal (a path, a host).</summary>
    Text,

    /// <summary>One of a fixed list.</summary>
    Choice,

    /// <summary>Yes or no.</summary>
    Boolean,

    /// <summary>A whole number.</summary>
    Integer,

    /// <summary>A password: masked in the preview and never kept.</summary>
    Secret,

    /// <summary>Names separated by commas, each quoted as an identifier.</summary>
    IdentifierList,
}

/// <summary>One value of the form of an action.</summary>
/// <param name="Name">Key of the value, also the key of its label.</param>
/// <param name="Type">How it is checked and written.</param>
/// <param name="Required">Whether it must be given.</param>
/// <param name="Choices">The values of a <see cref="CatalogParameterType.Choice"/>.</param>
/// <param name="Default">Value the form starts with.</param>
public sealed record CatalogParameter(
    string Name,
    CatalogParameterType Type,
    bool Required = true,
    IReadOnlyList<string>? Choices = null,
    string? Default = null)
{
    /// <summary>Regular expression a given value must match entirely, or <c>null</c>.</summary>
    public string? Pattern { get; init; }
}

/// <summary>An action of a folder.</summary>
/// <param name="Kind">What it does.</param>
/// <param name="OnItem">Whether it acts on an object; otherwise on the folder (create).</param>
/// <param name="Destructive">Whether it destroys data or structure.</param>
/// <param name="Parameters">The values it asks for.</param>
public sealed record CatalogAction(CatalogActionKind Kind, bool OnItem, bool Destructive, IReadOnlyList<CatalogParameter> Parameters)
{
    /// <summary>The statement is only shown to be copied: it is not run by the application (for example a Db2 command).</summary>
    public bool CopyOnly { get; init; }
}

/// <summary>A folder the connector reads.</summary>
/// <param name="Kind">Which folder.</param>
/// <param name="Group">Where it sits.</param>
/// <param name="Actions">What can be done in it.</param>
public sealed record CatalogFolder(CatalogFolderKind Kind, CatalogGroup Group, IReadOnlyList<CatalogAction> Actions);

/// <summary>One property of an object, as the server reports it.</summary>
/// <param name="Name">Column alias, also the key of its label.</param>
/// <param name="Value">Text, or <c>null</c>.</param>
public sealed record CatalogProperty(string Name, string? Value);

/// <summary>An object of a folder.</summary>
/// <param name="Key">What identifies it in the folder.</param>
/// <param name="Name">Name shown.</param>
/// <param name="Enabled">Whether it is on, for those that can be turned off.</param>
/// <param name="Properties">The rest of what the server says.</param>
public sealed record CatalogItem(string Key, string Name, bool? Enabled, IReadOnlyList<CatalogProperty> Properties)
{
    /// <summary>
    /// Builds an item from the columns of a read: <c>name</c> is the name, <c>item_key</c> the key (the name when absent),
    /// <c>enabled</c> whether it is on; every other column is a property, with its name in lower case.
    /// </summary>
    public static CatalogItem FromColumns(IEnumerable<(string Column, object? Value)> columns)
    {
        ArgumentNullException.ThrowIfNull(columns);
        string? name = null, key = null;
        bool? enabled = null;
        var properties = new List<CatalogProperty>();
        foreach (var (column, value) in columns)
        {
            var alias = column.ToLowerInvariant();
            var text = TextOf(value);
            switch (alias)
            {
                case "name":
                    name = text?.TrimEnd();
                    break;
                case "item_key":
                    key = text;
                    break;
                case "enabled":
                    enabled = text is null ? null : text.ToUpperInvariant() is "TRUE" or "1" or "T" or "YES" or "Y" or "ENABLED";
                    break;
                default:
                    properties.Add(new CatalogProperty(alias, text));
                    break;
            }
        }

        return new CatalogItem(key ?? name ?? string.Empty, name ?? key ?? string.Empty, enabled, properties);
    }

    private static string? TextOf(object? value) => value switch
    {
        null or DBNull => null,
        bool flag => flag ? "true" : "false",
        DateTime date => date.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture),
        DateTimeOffset date => date.ToString("yyyy-MM-dd HH:mm:ss zzz", System.Globalization.CultureInfo.InvariantCulture),
        byte[] bytes => "0x" + Convert.ToHexString(bytes),
        System.Collections.IEnumerable list and not string => string.Join(", ", list.Cast<object?>().Select(TextOf)),
        _ => Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture),
    };

    /// <summary>The value of a property, or <c>null</c>.</summary>
    public string? Property(string name) =>
        Properties.FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase))?.Value;
}

/// <summary>The objects of a folder.</summary>
/// <param name="Items">In the order of the server.</param>
/// <param name="Truncated">Whether there are more than the limit.</param>
public sealed record CatalogListing(IReadOnlyList<CatalogItem> Items, bool Truncated);

/// <summary>The script of an action: one statement.</summary>
/// <param name="Text">What runs.</param>
/// <param name="DisplayText">What is shown: the same with every secret masked.</param>
/// <param name="Destructive">Whether it destroys data or structure.</param>
/// <param name="Target">Readable target.</param>
public sealed record CatalogScript(string Text, string DisplayText, bool Destructive, string Target);

/// <summary>An action to preview or run. It carries no script: the script is generated from these fields each time.</summary>
/// <param name="SessionId">Open session.</param>
/// <param name="Folder">The folder.</param>
/// <param name="Action">The action.</param>
/// <param name="ItemKey">The object, for actions on one.</param>
/// <param name="Values">The values of the form.</param>
/// <param name="ConfirmationToken">Token of the preview the user confirmed.</param>
public sealed record CatalogActionRequest(
    Guid SessionId,
    CatalogFolderKind Folder,
    CatalogActionKind Action,
    string? ItemKey,
    IReadOnlyDictionary<string, string> Values,
    string? ConfirmationToken = null);

/// <summary>What the user sees before confirming.</summary>
/// <param name="Script">The statement, with secrets masked.</param>
/// <param name="Target">Readable target.</param>
/// <param name="Destructive">Whether it destroys data or structure.</param>
/// <param name="Production">Whether the connection is production.</param>
/// <param name="Blocked">Whether the connection is read-only.</param>
/// <param name="Confirmation">Token to send back to run it; absent when blocked or copy only.</param>
/// <param name="CopyOnly">Whether the text is only to be copied.</param>
public sealed record CatalogPreviewDto(
    string Script,
    string Target,
    bool Destructive,
    bool Production,
    bool Blocked,
    ConfirmationRequestDto? Confirmation,
    bool CopyOnly = false);

/// <summary>Outcome of an action.</summary>
/// <param name="Applied">Whether it ran.</param>
/// <param name="ErrorCode">Error code, when not.</param>
/// <param name="Message">Error message, when not.</param>
/// <param name="ErrorKind">Why it failed, as in the administrative actions.</param>
/// <param name="Confirmation">Set when nothing ran because the user must confirm first.</param>
public sealed record CatalogResultDto(bool Applied, string? ErrorCode, string? Message, string? ErrorKind, ConfirmationRequestDto? Confirmation);

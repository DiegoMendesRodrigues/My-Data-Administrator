namespace MyDataAdministrator.Infrastructure.Persistence.Sqlite.Records;

internal sealed class ProjectRecord
{
    public required string Id { get; set; }

    public required string Name { get; set; }

    public required string RootPath { get; set; }

    public required string OpenedAtUtc { get; set; }
}

internal sealed class ProjectConnectionRecord
{
    public required string ProjectId { get; set; }

    public required string Alias { get; set; }

    public required string ConnectionId { get; set; }
}

internal sealed class FavoriteObjectRecord
{
    public required string Id { get; set; }

    public required string ConnectionId { get; set; }

    public required string DatabaseName { get; set; }

    public required string ObjectId { get; set; }

    public required string Kind { get; set; }

    public required string DisplayName { get; set; }

    public required string Label { get; set; }

    public required string Folder { get; set; }
}

internal sealed class ScriptBookmarkRecord
{
    public required string Id { get; set; }

    public required string ProjectId { get; set; }

    public required string RelativePath { get; set; }

    public int Line { get; set; }

    public required string LineHash { get; set; }

    public required string Label { get; set; }
}

internal sealed class GitTrustRecord
{
    public required string ProjectId { get; set; }

    public required string ConfigHash { get; set; }

    public required string ApprovedAtUtc { get; set; }
}

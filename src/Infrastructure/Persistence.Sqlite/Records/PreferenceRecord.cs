namespace MyDataAdministrator.Infrastructure.Persistence.Sqlite.Records;

/// <summary>Row of <c>preferences</c>: a key-value setting. Never holds secrets.</summary>
internal sealed class PreferenceRecord
{
    public required string Key { get; set; }

    public required string Value { get; set; }

    public required string UpdatedAtUtc { get; set; }
}

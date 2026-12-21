using System.Text.Json;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.Connectors;

/// <summary>Kind of read a key-value command asks for.</summary>
public enum KeyValueCommandKind
{
    /// <summary>List the keys that match a glob pattern, with type and time to live.</summary>
    Scan,

    /// <summary>Read the value of one key, at most <see cref="KeyValueCommand.Limit"/> items.</summary>
    Read,

    /// <summary>Read one section of the server information.</summary>
    Info,
}

/// <summary>
/// A read-only key-value command (ADR-MDA-024), a JSON envelope with exactly one verb:
/// <c>{"scan":"user:*","type":"hash","database":0,"skip":0,"limit":100}</c>, <c>{"read":"user:1","limit":100}</c> or
/// <c>{"info":"memory"}</c>. Nothing here can write, delete or expire a key.
/// </summary>
/// <param name="Kind">The verb.</param>
/// <param name="Argument">Pattern (scan), key (read) or section (info).</param>
/// <param name="Database">Database number, or null for the one of the session.</param>
/// <param name="Type">Only keys of this type (scan), or null.</param>
/// <param name="Skip">Keys to skip (scan).</param>
/// <param name="Limit">Maximum rows or items.</param>
public sealed record KeyValueCommand(KeyValueCommandKind Kind, string Argument, int? Database, string? Type, int Skip, int Limit)
{
    /// <summary>Most rows or items one command may return.</summary>
    public const int MaxLimit = 10_001;

    /// <summary>Limit used when the command names none.</summary>
    public const int DefaultLimit = 1_000;

    /// <summary>Sections of <c>INFO</c> that may be read.</summary>
    public static readonly IReadOnlyList<string> InfoSections = ["server", "clients", "memory", "stats", "keyspace", "replication", "cpu"];

    private static readonly string[] Types = ["string", "hash", "list", "set", "zset", "stream"];

    private static readonly HashSet<string> Keys = ["scan", "read", "info", "database", "type", "skip", "limit"];

    /// <summary>Parses and validates the envelope. Never throws.</summary>
    public static Result<KeyValueCommand> Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        try
        {
            using var doc = JsonDocument.Parse(text, new JsonDocumentOptions { MaxDepth = 8 });
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                return Invalid("The command must be a JSON object.");
            }

            KeyValueCommandKind? kind = null;
            string? argument = null, type = null;
            int? database = null;
            var skip = 0;
            var limit = DefaultLimit;
            foreach (var property in doc.RootElement.EnumerateObject())
            {
                var value = property.Value;
                if (!Keys.Contains(property.Name))
                {
                    return Invalid($"'{property.Name}' is not part of a read command (scan, read, info, database, type, skip, limit).");
                }

                switch (property.Name)
                {
                    case "scan" or "read" or "info":
                        if (kind is not null || value.ValueKind != JsonValueKind.String || string.IsNullOrEmpty(value.GetString()))
                        {
                            return Invalid("The command must have exactly one of scan, read or info, as a non-empty string.");
                        }

                        kind = property.Name switch { "scan" => KeyValueCommandKind.Scan, "read" => KeyValueCommandKind.Read, _ => KeyValueCommandKind.Info };
                        argument = value.GetString();
                        break;
                    case "type":
                        type = value.ValueKind == JsonValueKind.String ? value.GetString()?.ToLowerInvariant() : null;
                        if (type is null || !Types.Contains(type))
                        {
                            return Invalid("'type' must be string, hash, list, set, zset or stream.");
                        }

                        break;
                    case "database":
                        if (!value.TryGetInt32(out var db) || db is < 0 or > 255)
                        {
                            return Invalid("'database' must be a number from 0 to 255.");
                        }

                        database = db;
                        break;
                    case "skip":
                        if (!value.TryGetInt32(out skip) || skip < 0)
                        {
                            return Invalid("'skip' must be a whole number from 0.");
                        }

                        break;
                    default:
                        if (!value.TryGetInt32(out limit) || limit < 1 || limit > MaxLimit)
                        {
                            return Invalid($"'limit' must be a whole number from 1 to {MaxLimit}.");
                        }

                        break;
                }
            }

            if (kind is null || argument is null)
            {
                return Invalid("The command must have one of scan, read or info.");
            }

            if (kind == KeyValueCommandKind.Info && !InfoSections.Contains(argument, StringComparer.OrdinalIgnoreCase))
            {
                return Invalid($"'info' must be one of: {string.Join(", ", InfoSections)}.");
            }

            if (kind != KeyValueCommandKind.Scan && (type is not null || skip != 0))
            {
                return Invalid("'type' and 'skip' only apply to scan.");
            }

            return new KeyValueCommand(kind.Value, argument, database, type, skip, limit);
        }
        catch (JsonException)
        {
            return new Error("keyvalue.syntax", "The command is not valid JSON.", ErrorCategory.Syntax);
        }
    }

    private static Error Invalid(string message) => new("keyvalue.command_invalid", message, ErrorCategory.Validation);
}

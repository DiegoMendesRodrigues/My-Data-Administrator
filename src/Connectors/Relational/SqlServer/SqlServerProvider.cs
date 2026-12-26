using System.Data;
using System.Data.Common;
using Microsoft.Data.SqlClient;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Relational;

namespace MyDataAdministrator.Connectors.SqlServer;

/// <summary>SqlClient specifics: error numbers (https://learn.microsoft.com/sql/relational-databases/errors-events/database-engine-events-and-errors).</summary>
internal sealed class SqlServerProvider(string connectorId, string displayName) : AdoNetProvider(connectorId, displayName)
{
    /// <summary>A cancelled statement leaves the transaction open (XACT_ABORT is off).</summary>
    public override bool CancelAbortsTransaction => false;

    public Error ReadOnlyViolation { get; } = Error.Forbidden(
        $"{connectorId}.read_only",
        "The session is read-only: the statement changed data, so it was rolled back.");

    public Error TransactionControlInReadOnly { get; } = Error.Forbidden(
        $"{connectorId}.read_only_transaction",
        "The session is read-only: the statement ended the protective transaction. Use a login without write permission for full protection.");

    public override Error MapException(DbException exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        if (exception is not SqlException sql)
        {
            return new Error($"{ErrorPrefix}.driver", exception.Message, ErrorCategory.Provider);
        }

        var code = $"{ErrorPrefix}.{sql.Number}";
        var message = sql.Message;
        return sql.Number switch
        {
            0 when message.Contains("cancelled", StringComparison.OrdinalIgnoreCase) => Error.Cancelled,
            3980 => Error.Cancelled,
            -2 => new Error(code, "The command timed out.", ErrorCategory.Timeout, IsTransient: true),
            102 or 105 or 156 or 170 or 207 or 4145 => new Error(code, message, ErrorCategory.Syntax),
            18456 or 18452 or 18486 or 18487 or 18488 => new Error(code, message, ErrorCategory.Authentication),
            4060 or 911 or 3701 or 15248 or 4902 => Error.NotFound(code, message),
            3726 or 4712 or 5074 => new Error(code, message, ErrorCategory.Dependency),
            2714 or 1913 or 15335 => Error.Conflict(code, message),
            229 or 230 or 262 or 297 or 300 or 916 => new Error(code, message, ErrorCategory.Authorization),
            2627 or 2601 or 547 or 515 => new Error(code, message, ErrorCategory.Constraint),
            1205 => new Error(code, message, ErrorCategory.Conflict, IsTransient: true),
            8134 or 8114 or 245 or 241 or 242 or 8115 or 220 or 232 => new Error(code, message, ErrorCategory.Conversion),
            -1 or 2 or 53 or 40 or 64 or 233 or 10053 or 10054 or 10060 or 10061 or 11001 => Unreachable(message),
            _ => new Error(code, message, ErrorCategory.Provider, IsTransient: sql.IsTransient),
        };
    }

    public override Result<IsolationLevel> ParseIsolationLevel(string? level) =>
        level?.Trim().ToUpperInvariant() switch
        {
            null or "" => IsolationLevel.ReadCommitted,
            "SNAPSHOT" => IsolationLevel.Snapshot,
            _ => base.ParseIsolationLevel(level),
        };

    public override object? ReadValue(DbDataReader reader, int ordinal)
    {
        ArgumentNullException.ThrowIfNull(reader);

        // CLR types (geography, geometry, hierarchyid) need Microsoft.SqlServer.Types, which is not shipped.
        var type = reader.GetDataTypeName(ordinal);
        if (type.EndsWith("geography", StringComparison.OrdinalIgnoreCase)
            || type.EndsWith("geometry", StringComparison.OrdinalIgnoreCase)
            || type.EndsWith("hierarchyid", StringComparison.OrdinalIgnoreCase))
        {
            var geography = type.EndsWith("geography", StringComparison.OrdinalIgnoreCase);
            if (geography || type.EndsWith("geometry", StringComparison.OrdinalIgnoreCase))
            {
                // The bytes of the type, not the object of Microsoft.SqlServer.Types (ADR-MDA-079); a curve stays as before.
                if (reader.IsDBNull(ordinal))
                {
                    return null;
                }

                if (reader is SqlDataReader sql && SqlServerSpatial.Read(sql.GetSqlBytes(ordinal).Value, geography) is { } shape)
                {
                    return shape;
                }
            }

            // The driver reports the type qualified by database and schema (db.sys.geography).
            return reader.IsDBNull(ordinal) ? null : $"<{type[(type.LastIndexOf('.') + 1)..]}>";
        }

        return base.ReadValue(reader, ordinal);
    }
}

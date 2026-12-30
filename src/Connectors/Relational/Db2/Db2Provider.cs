using System.Data.Common;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Isolation;
using MyDataAdministrator.Connectors.Relational;

namespace MyDataAdministrator.Connectors.Db2;

/// <summary>
/// Db2 specifics (ADR-MDA-040): the driver runs in the helper process, so every failure arrives as a
/// <see cref="RemoteDbException"/> with the SQLSTATE and the native SQLCODE; here they become typed errors.
/// </summary>
internal sealed class Db2Provider(string connectorId, string displayName) : AdoNetProvider(connectorId, displayName)
{
    /// <summary>Interrupting a statement keeps the transaction.</summary>
    public override bool CancelAbortsTransaction => false;

    /// <summary>Db2 has no <c>BOOLEAN</c> column in the portable scripts: <c>true</c> and <c>false</c> go as 1 and 0; a GUID goes as text.</summary>
    public override object? NormalizeParameter(object? value) => value switch
    {
        bool b => b ? (short)1 : (short)0,
        Guid guid => guid.ToString(),
        DateTimeOffset offset => offset.UtcDateTime,
        DateOnly date => date.ToDateTime(TimeOnly.MinValue),
        TimeOnly time => time.ToTimeSpan(),
        _ => value,
    };

    /// <summary>The driver refuses a trailing semicolon after a statement; a compound block keeps its own terminator.</summary>
    public override string PrepareCommandText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var trimmed = text.TrimEnd();
        var words = trimmed.Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length > 0 && words[0].Equals("BEGIN", StringComparison.OrdinalIgnoreCase))
        {
            return trimmed;
        }

        while (trimmed.EndsWith(';'))
        {
            trimmed = trimmed[..^1].TrimEnd();
        }

        return trimmed;
    }

    public Error ReadOnlyViolation { get; } = Error.Forbidden(
        "db2.read_only", "The session is read-only: the statement changed data, so it was rolled back.");

    /// <summary>SQLSTATE classes and SQLCODEs (https://www.ibm.com/docs/en/db2/11.5?topic=messages-sql).</summary>
    public override Error MapException(DbException exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        if (exception is not RemoteDbException remote)
        {
            return exception.InnerException is { } inner && MapOtherException(inner) is { } mapped
                ? mapped
                : new Error($"{ErrorPrefix}.driver", exception.Message, ErrorCategory.Provider);
        }

        switch (remote.Kind)
        {
            case RemoteFailureKind.ClientLibraryMissing:
                return new Error(
                    $"{ErrorPrefix}.client_missing",
                    $"The {DisplayName} client was not found. Install the IBM client (Data Server Driver) and set the 'client_path' option to its folder.",
                    ErrorCategory.Dependency);
            case RemoteFailureKind.HostStartFailed:
                return new Error($"{ErrorPrefix}.host_failed", remote.Message, ErrorCategory.Dependency);
            case RemoteFailureKind.HostCrashed or RemoteFailureKind.HostUnresponsive:
                return new Error($"{ErrorPrefix}.host_lost", remote.Message, ErrorCategory.Network, IsTransient: true);
            case RemoteFailureKind.CancelTimeout:
                return new Error($"{ErrorPrefix}.cancel_timeout", remote.Message, ErrorCategory.Timeout);
            case RemoteFailureKind.Protocol:
                return new Error($"{ErrorPrefix}.protocol", remote.Message, ErrorCategory.Provider);
        }

        var state = remote.SqlState ?? string.Empty;
        var sqlCode = remote.ErrorCode;
        var code = $"{ErrorPrefix}.{(state.Length > 0 ? state : sqlCode.ToString(System.Globalization.CultureInfo.InvariantCulture))}";
        var message = remote.Message;
        return (sqlCode, state) switch
        {
            (-952, _) or (_, "57014") => Error.Cancelled,
            (-30082 or -1403, _) or (_, "28000" or "28501") => new Error(code, message, ErrorCategory.Authentication),
            (-551 or -552 or -553, _) or (_, "42501") => new Error(code, message, ErrorCategory.Authorization),
            (_, "42704" or "42S02" or "42703" or "42S22" or "42883") => Error.NotFound(code, message),
            (_, "42710" or "42S01" or "42S21") => Error.Conflict(code, message),
            (_, "23000" or "23502" or "23503" or "23505" or "23513") => new Error(code, message, ErrorCategory.Constraint),
            (_, "40001" or "40003" or "57033" or "57011") => new Error(code, message, ErrorCategory.Conflict, IsTransient: true),
            (_, "08001" or "08003" or "08004" or "08S01" or "08004") => Unreachable(message),
            (_, _) when state.StartsWith("42", StringComparison.Ordinal) => new Error(code, message, ErrorCategory.Syntax),
            (_, _) when state.StartsWith("22", StringComparison.Ordinal) => new Error(code, message, ErrorCategory.Conversion),
            (_, _) when state.StartsWith("08", StringComparison.Ordinal) => Unreachable(message),
            _ => new Error(code, message, ErrorCategory.Provider),
        };
    }
}

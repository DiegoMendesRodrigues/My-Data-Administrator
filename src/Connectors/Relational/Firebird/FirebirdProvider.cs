using System.Data.Common;
using FirebirdSql.Data.FirebirdClient;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Relational;

namespace MyDataAdministrator.Connectors.Firebird;

/// <summary>FirebirdClient specifics (ADR-MDA-033): SQLSTATE and ISC error mapping, and parameter types the driver binds.</summary>
internal sealed class FirebirdProvider(string connectorId, string displayName) : AdoNetProvider(connectorId, displayName)
{
    /// <summary>Cancelling stops the statement and keeps the transaction.</summary>
    public override bool CancelAbortsTransaction => false;

    /// <summary>A date and time with offset goes as the same instant in UTC (the zone type of Firebird 4 needs the zone name).</summary>
    public override object? NormalizeParameter(object? value) => value switch
    {
        DateTimeOffset offset => offset.UtcDateTime,
        DateOnly date => date.ToDateTime(TimeOnly.MinValue),
        TimeOnly time => time.ToTimeSpan(),
        _ => value,
    };

    /// <summary>SQLSTATE classes and ISC codes (https://firebirdsql.org/file/documentation/html/en/firebirddocs/langref/firebird-50-language-reference.html).</summary>
    public override Error MapException(DbException exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        if (exception is FbException fb)
        {
            var state = fb.SQLSTATE ?? string.Empty;
            var code = $"{ErrorPrefix}.{(state.Length > 0 ? state : fb.ErrorCode.ToString(System.Globalization.CultureInfo.InvariantCulture))}";
            var message = fb.Message;
            return (fb.ErrorCode, state) switch
            {
                (335544450 or 335544794 or 335544451, _) or (_, "HY008") => Error.Cancelled,
                (335544472 or 335544634, _) or (_, "28000") => new Error(code, message, ErrorCategory.Authentication),
                (335544344 or 335544375 or 335544529, _) => Error.NotFound(code, message),
                (335544721 or 335544726 or 335544741, _) => Unreachable(message),
                (335544345 or 335544336 or 335544451, _) or (_, "40001") => new Error(code, message, ErrorCategory.Conflict, IsTransient: true),
                (335544665 or 335544466 or 335544347 or 335544558, _) or (_, "23000") => new Error(code, message, ErrorCategory.Constraint),
                (335544352 or 335544790, _) => new Error(code, message, ErrorCategory.Authorization),
                (_, "42S02" or "42S22" or "42S12") => Error.NotFound(code, message),
                (_, "42000") => new Error(code, message, ErrorCategory.Syntax),
                (_, _) when state.StartsWith("22", StringComparison.Ordinal) => new Error(code, message, ErrorCategory.Conversion),
                (_, _) when state.StartsWith("08", StringComparison.Ordinal) => Unreachable(message),
                _ => new Error(code, message, ErrorCategory.Provider),
            };
        }

        return exception.InnerException is { } inner && MapOtherException(inner) is { } mapped
            ? mapped
            : new Error($"{ErrorPrefix}.driver", exception.Message, ErrorCategory.Provider);
    }
}

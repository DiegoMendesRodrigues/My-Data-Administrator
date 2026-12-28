using System.Data.Common;
using System.Text.RegularExpressions;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Isolation;
using MyDataAdministrator.Connectors.Relational;

namespace MyDataAdministrator.Connectors.Odbc;

/// <summary>ODBC specifics (ADR-MDA-090): the driver runs in the helper process and failures are read by their SQLSTATE.</summary>
internal sealed partial class OdbcProvider() : AdoNetProvider(OdbcConnector.Id, "ODBC")
{
    /// <summary>ODBC binds by position: the name is only a label.</summary>
    public override string ParameterName(string name) => name;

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
                    $"{ErrorPrefix}.driver_manager_missing",
                    "The ODBC driver manager was not found. On Linux, install unixODBC and the driver of your database.",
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

        // .NET does not fill SqlState for ODBC, but the message starts with "ERROR [state]".
        var state = remote.SqlState ?? StateInMessage().Match(remote.Message).Groups[1].Value;
        var code = $"{ErrorPrefix}.{(state.Length > 0 ? state : "driver")}";
        var message = remote.Message;
        return state switch
        {
            "HY008" => Error.Cancelled,
            "HYT00" or "HYT01" => new Error(code, message, ErrorCategory.Timeout, IsTransient: true),
            "28000" or "28P01" => new Error(code, message, ErrorCategory.Authentication),
            "42501" => new Error(code, message, ErrorCategory.Authorization),
            "IM002" or "IM003" => Error.NotFound($"{ErrorPrefix}.driver_not_found", "The data source or ODBC driver was not found on this computer."),
            "42S02" or "42S22" => Error.NotFound(code, message),
            "42S01" or "42S21" => Error.Conflict(code, message),
            "40001" => new Error(code, message, ErrorCategory.Conflict, IsTransient: true),
            _ when state.StartsWith("08", StringComparison.Ordinal) => Unreachable(message),
            _ when state.StartsWith("23", StringComparison.Ordinal) => new Error(code, message, ErrorCategory.Constraint),
            _ when state.StartsWith("22", StringComparison.Ordinal) => new Error(code, message, ErrorCategory.Conversion),
            _ when state.StartsWith("42", StringComparison.Ordinal) => new Error(code, message, ErrorCategory.Syntax),
            _ => new Error(code, message, ErrorCategory.Provider),
        };
    }

    [GeneratedRegex(@"^ERROR \[([0-9A-Z]{5})\]", RegexOptions.CultureInvariant)]
    private static partial Regex StateInMessage();
}

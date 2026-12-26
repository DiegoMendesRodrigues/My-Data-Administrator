using System.Buffers.Binary;
using System.Data.Common;
using MyDataAdministrator.Application.Abstractions.Spatial;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Relational;
using MySqlConnector;

namespace MyDataAdministrator.Connectors.MySql;

/// <summary>
/// MySqlConnector specifics shared by MySQL and MariaDB: server error numbers
/// (https://dev.mysql.com/doc/mysql-errors/8.4/en/server-error-reference.html).
/// </summary>
internal sealed class MySqlFamilyProvider(string connectorId, string displayName, string? dialectId = null) : AdoNetProvider(connectorId, displayName)
{
    /// <summary>KILL QUERY interrupts the statement, not the transaction.</summary>
    public override bool CancelAbortsTransaction => false;

    public string ConnectorId { get; } = connectorId;

    /// <summary>Dialect of the structure it reads and writes: a managed MySQL service shares the dialect of MySQL.</summary>
    public string DialectId { get; } = dialectId ?? connectorId;

    /// <summary>
    /// Zero dates are allowed (see the connection factory), so every date arrives as <see cref="MySqlDateTime"/>: the rest
    /// of the application expects a <see cref="DateTime"/>. A date that does not exist stays as the text of the server.
    /// </summary>
    public override object? ReadValue(DbDataReader reader, int ordinal)
    {
        var value = Normalize(base.ReadValue(reader, ordinal));

        // The stored form of a geometry is 4 bytes of SRID followed by WKB, with X the longitude (ADR-MDA-079).
        return value is byte[] { Length: >= 9 } bytes && reader.GetDataTypeName(ordinal) == "GEOMETRY"
            ? new SpatialValue(BinaryPrimitives.ReadInt32LittleEndian(bytes), bytes[4..])
            : value;
    }

    internal static object? Normalize(object? value) => value is MySqlDateTime date
        ? date.IsValidDateTime ? date.GetDateTime() : "0000-00-00"
        : value;

    public override Error MapException(DbException exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        if (exception is not MySqlException mysql)
        {
            return new Error($"{ErrorPrefix}.driver", exception.Message, ErrorCategory.Provider);
        }

        var number = mysql.Number;
        var code = $"{ErrorPrefix}.{number}";
        var message = mysql.Message;
        return number switch
        {
            1317 => Error.Cancelled,
            1064 or 1054 or 1149 => new Error(code, message, ErrorCategory.Syntax),
            1045 or 1698 or 1251 => new Error(code, message, ErrorCategory.Authentication),
            1049 or 1146 or 1051 or 1091 => Error.NotFound(code, message),
            1050 or 1061 => Error.Conflict(code, message),
            1701 => new Error(code, message, ErrorCategory.Dependency),
            1044 or 1142 or 1143 or 1227 => new Error(code, message, ErrorCategory.Authorization),
            1792 => Error.Forbidden(code, "The session is read-only: " + message),
            1062 or 1451 or 1452 or 1048 or 3819 or 4025 => new Error(code, message, ErrorCategory.Constraint),
            1213 or 1205 => new Error(code, message, ErrorCategory.Conflict, IsTransient: true),
            1292 or 1366 or 1264 or 1365 or 1406 => new Error(code, message, ErrorCategory.Conversion),
            1040 or 1203 => new Error(code, message, ErrorCategory.Provider, IsTransient: true),
            // 1927 and 4031: the server ended the connection (killed, or idle for too long).
            1042 or 2002 or 2003 or 2006 or 2013 or 1927 or 4031 => Unreachable(message),
            _ when mysql.ErrorCode == MySqlErrorCode.UnableToConnectToHost => Unreachable(message),
            _ => new Error(code, message, ErrorCategory.Provider, IsTransient: mysql.IsTransient),
        };
    }
}

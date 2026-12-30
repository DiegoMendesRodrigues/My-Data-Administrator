using System.Data.Common;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Relational;
using Oracle.ManagedDataAccess.Client;
using Oracle.ManagedDataAccess.Types;

namespace MyDataAdministrator.Connectors.Oracle;

/// <summary>
/// ODP.NET specifics (ADR-MDA-032): ORA error mapping, binding by name, no trailing semicolon, long text and
/// binary typed explicitly, and LOB and NUMBER values read as plain CLR values.
/// </summary>
internal sealed class OracleProvider(string connectorId, string displayName) : AdoNetProvider(connectorId, displayName)
{
    public override string PingCommandText => "SELECT 1 FROM DUAL";

    /// <summary>Largest text, in characters, read from a LOB cell; the rest is cut and marked.</summary>
    private const int MaxLobCharacters = 1_048_576;

    private const int MaxVarchar = 4_000;
    private const int MaxRaw = 2_000;

    /// <summary>CANCEL stops the statement; the transaction stays.</summary>
    public override bool CancelAbortsTransaction => false;

    /// <inheritdoc />
    public override bool CancelWithCommand => true;

    /// <summary>Parameters are bound by name, without the colon of the text.</summary>
    public override string ParameterName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return name.TrimStart(':');
    }

    /// <inheritdoc />
    public override void ConfigureCommand(DbCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command is OracleCommand oracle)
        {
            // Names, not positions, so that one parameter may appear twice in a catalog query; LONG columns come whole.
            oracle.BindByName = true;
            oracle.InitialLONGFetchSize = -1;
        }
    }

    /// <summary>
    /// ODP.NET refuses a trailing semicolon after an SQL statement but needs the one that ends a PL/SQL block, so the
    /// semicolon goes away only from statements that are not blocks; a closing <c>/</c> line is not part of the text sent.
    /// </summary>
    public override string PrepareCommandText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var trimmed = text.TrimEnd();
        if (IsBlock(trimmed))
        {
            var lastLine = trimmed.LastIndexOf('\n');
            return trimmed[(lastLine + 1)..].Trim() == "/" && lastLine >= 0 ? trimmed[..lastLine].TrimEnd() : trimmed;
        }

        while (trimmed.EndsWith(';'))
        {
            trimmed = trimmed[..^1].TrimEnd();
        }

        return trimmed;
    }

    private static bool IsBlock(string text)
    {
        var words = text.Split((char[]?)null, 7, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
        {
            return false;
        }

        if (words[0].Equals("BEGIN", StringComparison.OrdinalIgnoreCase) || words[0].Equals("DECLARE", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (!words[0].Equals("CREATE", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var i = 1;
        if (words.Length > 2 && words[1].Equals("OR", StringComparison.OrdinalIgnoreCase) && words[2].Equals("REPLACE", StringComparison.OrdinalIgnoreCase))
        {
            i = 3;
        }

        if (words.Length > i && words[i].Equals("EDITIONABLE", StringComparison.OrdinalIgnoreCase) || words.Length > i && words[i].Equals("NONEDITIONABLE", StringComparison.OrdinalIgnoreCase))
        {
            i++;
        }

        return words.Length > i && words[i].ToUpperInvariant() is "PROCEDURE" or "FUNCTION" or "PACKAGE" or "TRIGGER" or "TYPE" or "LIBRARY";
    }

    /// <summary>Oracle has no boolean column before 23ai: <c>true</c> and <c>false</c> go as 1 and 0; a GUID goes as RAW(16).</summary>
    public override object? NormalizeParameter(object? value) => value switch
    {
        bool b => b ? 1 : 0,
        Guid guid => guid.ToByteArray(),
        DateOnly date => date.ToDateTime(TimeOnly.MinValue),
        _ => value,
    };

    /// <inheritdoc />
    public override void ConfigureParameter(DbParameter parameter, object? value)
    {
        ArgumentNullException.ThrowIfNull(parameter);
        if (parameter is not OracleParameter oracle)
        {
            return;
        }

        switch (value)
        {
            case string { Length: > MaxVarchar }:
                oracle.OracleDbType = OracleDbType.Clob;
                break;
            case byte[] { Length: > MaxRaw }:
                oracle.OracleDbType = OracleDbType.Blob;
                break;
            case byte[]:
                oracle.OracleDbType = OracleDbType.Raw;
                break;
            case DateTime:
                // Without this the driver binds a DATE and the fraction of the second is lost.
                oracle.OracleDbType = OracleDbType.TimeStamp;
                break;
            case DateTimeOffset:
                oracle.OracleDbType = OracleDbType.TimeStampTZ;
                break;
        }
    }

    /// <inheritdoc />
    public override object? ReadStreamValue(DbDataReader reader, int ordinal)
    {
        ArgumentNullException.ThrowIfNull(reader);
        return reader.GetFieldType(ordinal) == typeof(string) && !reader.IsDBNull(ordinal) ? reader.GetString(ordinal) : ReadValue(reader, ordinal);
    }

    /// <inheritdoc />
    public override object? ReadValue(DbDataReader reader, int ordinal)
    {
        ArgumentNullException.ThrowIfNull(reader);
        try
        {
            if (reader.IsDBNull(ordinal))
            {
                return null;
            }

            var value = reader.GetValue(ordinal);
            return value switch
            {
                // The driver gives a CLOB as a string: a page of rows keeps only its beginning.
                string text => Truncate(text),
                OracleClob clob => Truncate(clob.Value),
                OracleBlob blob => blob.Value,
                OracleBFile => "[BFILE]",
                OracleXmlType xml => xml.Value,
                _ => value,
            };
        }
        catch (OverflowException) when (reader is OracleDataReader oracle)
        {
            // A NUMBER wider than a .NET decimal: its text keeps every digit.
            return oracle.GetOracleDecimal(ordinal).ToString();
        }
        catch (Exception ex) when (ex is InvalidCastException or FormatException or OverflowException or OracleException)
        {
            return base.ReadValue(reader, ordinal);
        }
    }

    private static object Truncate(string text) =>
        text.Length <= MaxLobCharacters ? text : new TruncatedText(text[..MaxLobCharacters], text.Length);

    /// <summary>ORA numbers (https://docs.oracle.com/en/error-help/db/).</summary>
    public override Error MapException(DbException exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        if (exception is OracleException oracle)
        {
            var code = $"{ErrorPrefix}.ORA-{oracle.Number:D5}";
            var message = oracle.Message;
            return oracle.Number switch
            {
                1013 => Error.Cancelled,
                900 or 901 or 902 or 903 or 904 or 905 or 906 or 907 or 908 or 909 or 911 or 917 or 923 or 933 or 936 or 1747 =>
                    new Error(code, message, ErrorCategory.Syntax),
                1017 or 1005 or 28000 or 28001 or 28009 or 1045 => new Error(code, message, ErrorCategory.Authentication),
                1031 or 1950 or 1990 or 1994 or 28003 => new Error(code, message, ErrorCategory.Authorization),
                1456 => Error.Forbidden(code, "The session is read-only: " + message),
                942 or 4043 or 4042 or 2289 or 1918 or 12514 or 12505 => Error.NotFound(code, message),
                955 or 957 or 1430 or 2260 => Error.Conflict(code, message),
                2449 or 2266 or 2297 => new Error(code, message, ErrorCategory.Dependency),
                1 or 1400 or 1407 or 2290 or 2291 or 2292 or 2299 => new Error(code, message, ErrorCategory.Constraint),
                1722 or 1438 or 1840 or 1861 or 1830 or 1843 or 12899 or 1401 or 1839 => new Error(code, message, ErrorCategory.Conversion),
                60 or 54 or 30006 or 8177 => new Error(code, message, ErrorCategory.Conflict, IsTransient: true),
                12637 or 1033 or 1034 or 1089 or 3113 or 3114 or 3135 or 12170 or 12541 or 12543 or 12545 or 12560 or 12571 => Unreachable(message),
                _ => new Error(code, message, ErrorCategory.Provider, IsTransient: oracle.IsRecoverable),
            };
        }

        return exception.InnerException is { } inner && MapOtherException(inner) is { } mapped
            ? mapped
            : new Error($"{ErrorPrefix}.driver", exception.Message, ErrorCategory.Provider);
    }
}

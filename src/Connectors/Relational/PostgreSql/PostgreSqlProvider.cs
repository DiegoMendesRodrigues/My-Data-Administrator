using System.Data.Common;
using MyDataAdministrator.Application.Abstractions.Spatial;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Relational;
using Npgsql;

namespace MyDataAdministrator.Connectors.PostgreSql;

/// <summary>Npgsql specifics: SQLSTATE mapping (https://www.postgresql.org/docs/current/errcodes-appendix.html).</summary>
internal sealed class PostgreSqlProvider(string connectorId, string displayName) : AdoNetProvider(connectorId, displayName)
{
    /// <summary>
    /// Npgsql writes a <see cref="DateTimeOffset"/> to <c>timestamptz</c> only with offset zero (PostgreSQL keeps the instant, not the
    /// offset), so the value goes as the same instant in UTC.
    /// </summary>
    public override object? NormalizeParameter(object? value) => value is DateTimeOffset offset ? offset.ToUniversalTime() : value;

    public override void ConfigureBoundCommand(DbCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!command.CommandText.StartsWith("INSERT INTO", StringComparison.Ordinal))
        {
            return;
        }

        // Untyped text takes the type of its column (uuid, jsonb, inet, enum); typed as text the server refuses it.
        foreach (var parameter in command.Parameters.OfType<NpgsqlParameter>().Where(p => p.Value is string))
        {
            parameter.NpgsqlDbType = NpgsqlTypes.NpgsqlDbType.Unknown;
        }
    }

    /// <summary>Npgsql has no CLR type for PostGIS and throws when asked: it is not asked.</summary>
    public override Type FieldType(DbDataReader reader, int ordinal)
    {
        ArgumentNullException.ThrowIfNull(reader);
        return PostgreSqlSpatial.IsPostGis(reader.GetDataTypeName(ordinal)) ? typeof(SpatialValue) : base.FieldType(reader, ordinal);
    }

    /// <inheritdoc />
    public override object? ReadValue(DbDataReader reader, int ordinal)
    {
        ArgumentNullException.ThrowIfNull(reader);
        if (PostgreSqlSpatial.IsPostGis(reader.GetDataTypeName(ordinal)))
        {
            return reader.IsDBNull(ordinal) ? null : PostgreSqlSpatial.Read(reader, ordinal);
        }

        return PostgreSqlSpatial.Convert(base.ReadValue(reader, ordinal));
    }

    /// <inheritdoc />
    public override Error MapException(DbException exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        if (exception is PostgresException pg)
        {
            var code = $"{ErrorPrefix}.{pg.SqlState}";
            var message = pg.MessageText;
            return pg.SqlState switch
            {
                "57014" => Error.Cancelled,
                "42601" => new Error(code, message, ErrorCategory.Syntax),
                "42501" => new Error(code, message, ErrorCategory.Authorization),
                "25006" => Error.Forbidden(code, "The session is read-only: " + message),
                "28000" or "28P01" => new Error(code, message, ErrorCategory.Authentication),
                "3D000" or "42P01" or "42704" => Error.NotFound(code, message),
                "2BP01" => new Error(code, message, ErrorCategory.Dependency),
                "42P07" or "42710" => Error.Conflict(code, message),
                "40001" or "40P01" => new Error(code, message, ErrorCategory.Conflict, IsTransient: true),
                // The server ended the session: shutdown, crash of another backend or an idle timeout.
                "57P01" or "57P02" or "57P05" or "25P03" => Unreachable(message),
                "53300" or "57P03" => new Error(code, message, ErrorCategory.Provider, IsTransient: true),
                _ when pg.SqlState.StartsWith("23", StringComparison.Ordinal) => new Error(code, message, ErrorCategory.Constraint),
                _ when pg.SqlState.StartsWith("08", StringComparison.Ordinal) => Unreachable(message),
                _ when pg.SqlState.StartsWith("22", StringComparison.Ordinal) => new Error(code, message, ErrorCategory.Conversion),
                _ => new Error(code, message, ErrorCategory.Provider),
            };
        }

        return exception.InnerException is { } inner && MapOtherException(inner) is { } mapped
            ? mapped
            : new Error($"{ErrorPrefix}.driver", exception.Message, ErrorCategory.Provider, IsTransient: exception.IsTransient);
    }
}

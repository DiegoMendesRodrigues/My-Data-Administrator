using System.Data.Common;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Connectors.Relational;

/// <summary>
/// Base of the catalog readers over an <see cref="AdoNetSession"/> (RF-MDA-040, ADR-MDA-025): checks that the session
/// belongs to the connector, runs the read as one operation of the session and offers the query helper.
/// </summary>
/// <param name="provider">The connector's provider.</param>
public abstract class AdoNetSchemaReader(AdoNetProvider provider) : ISchemaReader
{
    /// <inheritdoc />
    public Task<Result<SchemaSnapshot>> ReadAsync(IDatabaseSession session, string? schema, CancellationToken cancellationToken)
    {
        if (session is not AdoNetSession adoNet || !ReferenceEquals(adoNet.Provider, provider))
        {
            return Task.FromResult<Result<SchemaSnapshot>>(provider.SessionMismatch);
        }

        return adoNet.RunAsync(
            (connection, transaction, token) => ReadCoreAsync(connection, transaction, schema, token),
            cancellationToken);
    }

    /// <summary>Reads the structure; <paramref name="schema"/> is <c>null</c> for the default scope of the dialect.</summary>
    /// <param name="connection">Open connection of the session.</param>
    /// <param name="transaction">Transaction of the session, if any.</param>
    /// <param name="schema">Schema filter.</param>
    /// <param name="cancellationToken">Cancellation.</param>
    /// <returns>The snapshot.</returns>
    protected abstract Task<Result<SchemaSnapshot>> ReadCoreAsync(
        DbConnection connection, DbTransaction? transaction, string? schema, CancellationToken cancellationToken);

    /// <summary>Runs a catalog query with named parameters and maps each row.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="connection">Connection.</param>
    /// <param name="transaction">Transaction, if any.</param>
    /// <param name="sql">Statement.</param>
    /// <param name="parameters">Parameter names (without prefix) and values.</param>
    /// <param name="read">Row mapper.</param>
    /// <param name="cancellationToken">Cancellation.</param>
    /// <returns>The mapped rows.</returns>
    protected async Task<List<T>> QueryAsync<T>(
        DbConnection connection,
        DbTransaction? transaction,
        string sql,
        IReadOnlyDictionary<string, object?> parameters,
        Func<DbDataReader, T> read,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(read);
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        provider.ConfigureCommand(command);
        foreach (var (name, value) in parameters)
        {
            var parameter = command.CreateParameter();
            parameter.ParameterName = provider.ParameterName(name);
            parameter.Value = value ?? DBNull.Value;
            command.Parameters.Add(parameter);
        }

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        var rows = new List<T>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            rows.Add(read(reader));
        }

        return rows;
    }

    /// <summary>Reads a nullable text column.</summary>
    /// <param name="reader">Reader.</param>
    /// <param name="ordinal">Column.</param>
    /// <returns>The text, or <c>null</c>.</returns>
    protected static string? Text(DbDataReader reader, int ordinal) => CatalogValue.Text(reader, ordinal);

    /// <summary>Reads a nullable integer column of any numeric width.</summary>
    /// <param name="reader">Reader.</param>
    /// <param name="ordinal">Column.</param>
    /// <returns>The value, or <c>null</c>.</returns>
    protected static int? Number(DbDataReader reader, int ordinal) => CatalogValue.Number(reader, ordinal);

    /// <summary>Reads an integer column of any numeric width.</summary>
    /// <param name="reader">Reader.</param>
    /// <param name="ordinal">Column.</param>
    /// <returns>The value.</returns>
    protected static int Int(DbDataReader reader, int ordinal)
    {
        ArgumentNullException.ThrowIfNull(reader);
        return Convert.ToInt32(reader.GetValue(ordinal), System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>Reads a boolean column that the driver may return as a number.</summary>
    /// <param name="reader">Reader.</param>
    /// <param name="ordinal">Column.</param>
    /// <returns>The value.</returns>
    protected static bool Flag(DbDataReader reader, int ordinal)
    {
        ArgumentNullException.ThrowIfNull(reader);
        return Convert.ToBoolean(reader.GetValue(ordinal), System.Globalization.CultureInfo.InvariantCulture);
    }
}

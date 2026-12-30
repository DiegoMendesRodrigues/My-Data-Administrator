using Cassandra;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Connectors.Cassandra;

/// <summary>
/// The one place that sends a CQL write; only the editor and the container administration call it (an architecture test checks
/// it). A write is sent once.
/// </summary>
internal static class CassandraWrites
{
    /// <summary>
    /// Runs one statement. For a conditional statement (LWT) the result is <c>false</c> when the condition did not hold and
    /// nothing was written.
    /// </summary>
    public static async Task<Result<bool>> WriteAsync(
        CassandraSession session, string statement, IReadOnlyList<string> values, CancellationToken cancellationToken)
    {
        Statement bound;
        try
        {
            if (values.Count == 0)
            {
                bound = new SimpleStatement(statement);
            }
            else
            {
                var prepared = await session.Driver.PrepareAsync(statement).WaitAsync(cancellationToken).ConfigureAwait(false);
                bound = prepared.Bind([.. values.Cast<object>()]);
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Preparing changes nothing.
            return CassandraErrors.From(ex, cancellationToken.IsCancellationRequested);
        }

        try
        {
            bound.SetIdempotence(false);
            var rows = await session.Driver.ExecuteAsync(bound).WaitAsync(cancellationToken).ConfigureAwait(false);
            if (rows.Columns is { Length: > 0 } && rows.Columns[0].Name == "[applied]")
            {
                return rows.First().GetValue<bool>("[applied]");
            }

            return true;
        }
        catch (Exception ex) when (ex is SyntaxError or InvalidQueryException or UnauthorizedException or AlreadyExistsException or InvalidConfigurationInQueryException)
        {
            return ItemEditErrors.Rejected(Common.ErrorText.Limit(ex.Message));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return ItemEditErrors.ResultUnknown;
        }
    }

    /// <summary>An identifier as CQL writes it, keeping its case.</summary>
    public static string Quote(string identifier) => "\"" + identifier.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
}

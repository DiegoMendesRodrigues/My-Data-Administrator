using System.Globalization;
using System.Text;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.Relational;

namespace MyDataAdministrator.Connectors.PostgreSql;

/// <summary>
/// <c>ST_Transform</c> on the server (ADR-MDA-079). The functions are called with the schema of the extension, so an extension
/// outside the <c>search_path</c> works; the shapes travel as <c>bytea</c> parameters and the SRID is an integer.
/// </summary>
public sealed class PostGisReprojector : ISpatialReprojector
{
    /// <inheritdoc />
    public DatabaseCommand BuildLocateCommand() => new(
        "SELECT n.nspname FROM pg_catalog.pg_extension e JOIN pg_catalog.pg_namespace n ON n.oid = e.extnamespace WHERE e.extname = 'postgis'",
        new Dictionary<string, object?>(), null, IsReadOnlyIntent: true);

    /// <inheritdoc />
    public DatabaseCommand BuildReprojectCommand(string location, int srid, IReadOnlyList<byte[]> shapes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(location);
        ArgumentNullException.ThrowIfNull(shapes);
        var schema = SqlIdentifier.DoubleQuoted(location);
        var parameters = new Dictionary<string, object?>();
        var values = new StringBuilder();
        for (var i = 0; i < shapes.Count; i++)
        {
            var name = "p" + i.ToString(CultureInfo.InvariantCulture);
            parameters[name] = shapes[i];
            values.Append(i > 0 ? ", " : string.Empty).Append(CultureInfo.InvariantCulture, $"({i}, @{name}::bytea)");
        }

        var text = string.Create(
            CultureInfo.InvariantCulture,
            $"SELECT v.i, {schema}.ST_AsBinary({schema}.ST_Transform({schema}.ST_SetSRID({schema}.ST_Force2D({schema}.ST_GeomFromEWKB(v.g)), {srid}), 4326)) FROM (VALUES {values}) AS v(i, g) ORDER BY v.i");
        return new DatabaseCommand(text, parameters, null, IsReadOnlyIntent: true);
    }
}

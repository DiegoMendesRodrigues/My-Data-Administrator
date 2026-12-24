using System.Text.RegularExpressions;
using MyDataAdministrator.Application.Abstractions.Sql;

namespace MyDataAdministrator.Engines.Sql;

/// <summary>The built-in code templates; only the row limit and a few type names change between dialects.</summary>
public sealed partial class SqlSnippetCatalog : ISqlSnippetCatalog
{
    /// <inheritdoc />
    public IReadOnlyList<SqlSnippet> BuiltIn(string dialectId)
    {
        if (dialectId is SqlDialectIds.MongoDb or SqlDialectIds.Redis)
        {
            return [];
        }

        var text = dialectId switch
        {
            SqlDialectIds.TSql => "NVARCHAR(100)",
            SqlDialectIds.Oracle => "VARCHAR2(100)",
            SqlDialectIds.Sqlite => "TEXT",
            _ => "VARCHAR(100)",
        };
        return
        [
            Of("sel", Limited(dialectId, "*", "FROM ${tabela}${cursor}")),
            Of("selw", Limited(dialectId, "*", "FROM ${tabela}\nWHERE ${coluna} = ${valor}")),
            Of("cnt", "SELECT COUNT(*) AS total\nFROM ${tabela};"),
            Of("grp", "SELECT ${coluna}, COUNT(*) AS total\nFROM ${tabela}\nGROUP BY ${coluna}\nORDER BY total DESC;"),
            Of("jn", "SELECT *\nFROM ${tabela} a\nJOIN ${outra_tabela} b ON b.${coluna} = a.id;"),
            Of("lj", "SELECT *\nFROM ${tabela} a\nLEFT JOIN ${outra_tabela} b ON b.${coluna} = a.id;"),
            Of("ins", "INSERT INTO ${tabela} (${colunas})\nVALUES (${valores});"),
            Of("upd", "UPDATE ${tabela}\nSET ${coluna} = ${valor}\nWHERE ${condicao};"),
            Of("del", "DELETE FROM ${tabela}\nWHERE ${condicao};"),
            Of("ct", $"CREATE TABLE ${{tabela}} (\n    id INTEGER NOT NULL PRIMARY KEY,\n    ${{coluna}} {text}${{cursor}}\n);"),
        ];
    }

    /// <inheritdoc />
    public IReadOnlyList<SqlSnippetPart> Parse(string body)
    {
        ArgumentNullException.ThrowIfNull(body);
        var parts = new List<SqlSnippetPart>();
        var position = 0;
        var caret = false;
        var normalized = body.Replace("\r\n", "\n", StringComparison.Ordinal);
        foreach (Match match in Field().Matches(normalized))
        {
            if (match.Index > position)
            {
                parts.Add(new SqlSnippetPart(SqlSnippetPartKind.Text, normalized[position..match.Index]));
            }

            var name = match.Groups[1].Value;
            if (name != "cursor")
            {
                parts.Add(new SqlSnippetPart(SqlSnippetPartKind.Field, name));
            }
            else if (!caret)
            {
                caret = true;
                parts.Add(new SqlSnippetPart(SqlSnippetPartKind.Caret, string.Empty));
            }

            position = match.Index + match.Length;
        }

        if (position < normalized.Length)
        {
            parts.Add(new SqlSnippetPart(SqlSnippetPartKind.Text, normalized[position..]));
        }

        return parts;
    }

    private static SqlSnippet Of(string abbreviation, string body) => new(abbreviation, string.Empty, body);

    // The first 100 rows, written the way each dialect does it.
    private static string Limited(string dialectId, string columns, string rest) => dialectId switch
    {
        SqlDialectIds.TSql => $"SELECT TOP (100) {columns}\n{rest};",
        SqlDialectIds.Firebird => $"SELECT FIRST 100 {columns}\n{rest};",
        SqlDialectIds.PgSql or SqlDialectIds.MySql or SqlDialectIds.MariaDb or SqlDialectIds.Sqlite or SqlDialectIds.DuckDb =>
            $"SELECT {columns}\n{rest}\nLIMIT 100;",
        _ => $"SELECT {columns}\n{rest}\nFETCH FIRST 100 ROWS ONLY;",
    };

    [GeneratedRegex(@"\$\{([\p{L}\p{N}_]{1,40})\}")]
    private static partial Regex Field();
}

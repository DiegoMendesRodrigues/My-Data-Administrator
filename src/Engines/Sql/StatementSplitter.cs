using MyDataAdministrator.Application.Abstractions.Sql;

namespace MyDataAdministrator.Engines.Sql;

/// <summary>Splits a text with the lexical rules of the dialect (no parser, ADR-MDA-008).</summary>
internal sealed class StatementSplitter : IStatementSplitter
{
    public SqlSplitResult Split(string dialectId, string sql)
    {
        ArgumentNullException.ThrowIfNull(dialectId);
        ArgumentNullException.ThrowIfNull(sql);

        var profile = SqlLexerProfile.For(dialectId);

        // The splitter reads backslashes the way the dialect usually does (MySQL: escapes); the
        // classifier is the one that reads both ways, and it classifies each piece that goes out.
        var scan = StatementScanner.Scan(sql, profile, backslashEscapes: profile.BackslashAmbiguous, collectTokens: false);
        var spans = new List<SqlStatementSpan>(scan.Statements.Count);
        foreach (var statement in scan.Statements)
        {
            spans.Add(new SqlStatementSpan(statement.Start, statement.Length, statement.ExtentEnd));
        }

        return new SqlSplitResult(spans, scan.IsComplete, scan.HasBatchRepeat);
    }
}

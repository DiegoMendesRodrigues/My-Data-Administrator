using MyDataAdministrator.Application.Abstractions.Sql;

namespace MyDataAdministrator.Engines.Sql;

/// <summary>
/// Reads the typed transaction control of a statement (ADR-MDA-089). On SQL Server it is only a first answer, since the
/// connector asks the server after each command.
/// </summary>
internal sealed class TransactionControlDetector(ISqlDialectRegistry dialects) : ITransactionControlDetector
{
    public TransactionEffect Detect(string connectorId, string statementText)
    {
        ArgumentNullException.ThrowIfNull(statementText);
        var dialect = dialects.Resolve(connectorId).Id;
        if (dialect is SqlDialectIds.MongoDb or SqlDialectIds.Redis)
        {
            return TransactionEffect.None;
        }

        var profile = SqlLexerProfile.For(dialect);

        // The text is one statement of the splitter: a ";" inside it belongs to a body, whose END ends no transaction.
        var statements = StatementScanner.Scan(statementText, profile, backslashEscapes: false, collectTokens: true).Statements;
        return statements.Count == 0 ? TransactionEffect.None : Read(dialect, profile, [.. statements[0].Tokens.Select(t => t.Text)]);
    }

    private static TransactionEffect Read(string dialect, SqlLexerProfile profile, IReadOnlyList<string> words)
    {
        var first = words[0];
        var second = words.Count > 1 ? words[1] : string.Empty;
        if (profile.OptionalTerminator)
        {
            // T-SQL: BEGIN alone opens a block, not a transaction.
            return first == "BEGIN" && second is "TRAN" or "TRANSACTION" or "DISTRIBUTED" ? TransactionEffect.Begins
                : first == "SET" && second == "IMPLICIT_TRANSACTIONS" && words.Contains("ON") ? TransactionEffect.ManualCommitOn
                : first is "COMMIT" or "ROLLBACK" ? TransactionEffect.Ends
                : TransactionEffect.None;
        }

        switch (first)
        {
            // A PL/SQL block and a MariaDB compound statement open nothing by themselves.
            case "BEGIN" when !profile.SlashTerminator && second != "NOT":
            case "START" when second == "TRANSACTION":
            case "XA" when second is "START" or "BEGIN":
                return TransactionEffect.Begins;
            case "SET" when second == "TRANSACTION" && (dialect == SqlDialectIds.Oracle || dialect == SqlDialectIds.Firebird):
                return TransactionEffect.Begins;
            case "SET" when dialect == SqlDialectIds.MySql || dialect == SqlDialectIds.MariaDb:
                return AutoCommit(words);
            case "COMMIT":
            case "ROLLBACK":
                if (words.Contains("TO"))
                {
                    return TransactionEffect.None;
                }

                // AND CHAIN and RETAIN start the next one at once.
                var chains = words.Contains("RETAIN") || (words.Contains("CHAIN") && !words.Contains("NO"));
                return chains ? TransactionEffect.Begins : TransactionEffect.Ends;
            case "END" or "ABORT":
                return TransactionEffect.Ends;
            case "XA" or "PREPARE" when second is "COMMIT" or "ROLLBACK" or "TRANSACTION":
                return TransactionEffect.Ends;
            default:
                return TransactionEffect.None;
        }
    }

    private static TransactionEffect AutoCommit(IReadOnlyList<string> words)
    {
        for (var i = 1; i < words.Count - 2; i++)
        {
            if (words[i] != "AUTOCOMMIT")
            {
                continue;
            }

            var at = words[i + 1] == ":" ? i + 2 : i + 1;
            if (at + 1 < words.Count && words[at] == "=")
            {
                return words[at + 1] is "0" or "OFF" or "FALSE" ? TransactionEffect.ManualCommitOn : TransactionEffect.ManualCommitOff;
            }
        }

        return TransactionEffect.None;
    }
}

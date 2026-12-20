using MyDataAdministrator.Application.Abstractions.Sql;

namespace MyDataAdministrator.Presentation.ViewModels.Workspaces;

/// <summary>Picks the statement the caret belongs to (RF-MDA-022, Ctrl+Enter without a selection).</summary>
public static class CurrentStatementLocator
{
    /// <summary>
    /// A statement owns the text from its start up to the start of the next one (its extent), so a caret right
    /// after the terminator, or in a comment before the next statement, still counts as inside it. A caret
    /// before the first statement picks the first one.
    /// </summary>
    /// <returns>The statement, or <c>null</c> when the text has none.</returns>
    public static SqlStatementSpan? Find(IReadOnlyList<SqlStatementSpan> statements, int caret)
    {
        ArgumentNullException.ThrowIfNull(statements);
        if (statements.Count == 0)
        {
            return null;
        }

        for (var i = statements.Count - 1; i >= 0; i--)
        {
            if (caret >= statements[i].Start)
            {
                return statements[i];
            }
        }

        return statements[0];
    }
}

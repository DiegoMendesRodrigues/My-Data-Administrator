using MyDataAdministrator.Presentation.Resources;

namespace MyDataAdministrator.Presentation.ViewModels.Infrastructure;

/// <summary>Localized outcome of an execution, the same in the history and in the audit trail.</summary>
internal static class OutcomeText
{
    /// <summary>The label of an outcome; one that is not known is shown as it is.</summary>
    public static string Of(string outcome) => outcome switch
    {
        "Succeeded" => Strings.HistoryOutcomeSucceeded,
        "Failed" => Strings.HistoryOutcomeFailed,
        "Cancelled" => Strings.HistoryOutcomeCancelled,
        "Blocked" => Strings.HistoryOutcomeBlocked,
        var other => other,
    };
}

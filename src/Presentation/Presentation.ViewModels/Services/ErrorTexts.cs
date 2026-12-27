using MyDataAdministrator.Presentation.Resources;

namespace MyDataAdministrator.Presentation.ViewModels.Services;

/// <summary>What the user reads for a connection failure; any other error keeps the message it came with.</summary>
internal static class ErrorTexts
{
    public static string Describe(string? code, string? message) => code switch
    {
        "session.not_found" => Strings.ErrorSessionNotOpen,
        "transfer.spatial_unsupported" => Strings.ErrorTransferSpatial,
        "transfer.skip_needs_key" => Strings.ErrorTransferSkipNeedsKey,
        "transfer.target_too_large" => Strings.ErrorTransferTargetTooLarge,
        "transfer.replace_needs_transaction" => Strings.ErrorTransferReplaceNeedsTransaction,
        "transfer.key_not_comparable" => Strings.ErrorTransferKeyNotComparable,
        "transfer.target_referenced" => Strings.Format(Strings.ErrorTransferTargetReferenced, message ?? string.Empty),
        "aggregate.overflow" => Strings.ErrorAggregateOverflow,
        "aggregate.not_numeric" => Strings.ErrorAggregateNotNumeric,
        "aggregate.not_comparable" => Strings.ErrorAggregateNotComparable,
        "aggregate.column_kind" => Strings.ErrorAggregateKind,
        "aggregate.column_ambiguous" => Strings.ErrorAggregateAmbiguous,
        "aggregate.requires_single_read" => Strings.ErrorAggregateSingleRead,
        "aggregate.unsupported" => Strings.ErrorAggregateUnsupported,
        { } c when c.EndsWith(".session_closed", StringComparison.Ordinal) => Strings.ErrorSessionNotOpen,
        { } c when c.EndsWith(".connection_lost_in_transaction", StringComparison.Ordinal) => Strings.ErrorLostInTransaction,
        "transaction.commit_unknown" => Strings.ErrorCommitUnknown,
        { } c when c.EndsWith(".unreachable", StringComparison.Ordinal) => Strings.Format(Strings.ErrorUnreachable, message ?? string.Empty),
        _ => message ?? string.Empty,
    };
}

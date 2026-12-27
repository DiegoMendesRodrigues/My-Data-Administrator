using MyDataAdministrator.Presentation.Resources;

namespace MyDataAdministrator.Presentation.ViewModels.Services;

/// <summary>What the user reads for a connection failure; any other error keeps the message it came with.</summary>
internal static class ErrorTexts
{
    public static string Describe(string? code, string? message) => code switch
    {
        "project.folder_invalid" => Strings.ProjectFolderInvalid,
        "project.folder_refused" => Strings.ProjectFolderRefused,
        "project.folder_missing" => Strings.ProjectFolderMissing,
        "project.already_exists" => Strings.ProjectAlreadyExists,
        "project.name_invalid" => Strings.ProjectNameInvalid,
        "project.name_taken" => Strings.ProjectNameTaken,
        "project.path_refused" => Strings.ProjectPathRefused,
        "project.link_refused" => Strings.ProjectLinkRefused,
        "project.io_failed" => Strings.ProjectIoFailed,
        "project.file_too_large" => Strings.ProjectFileTooLarge,
        "project.connector_mismatch" => Strings.ProjectMismatch,
        "project.not_found" => Strings.ProjectNotFound,
        "project.manifest_invalid" => Strings.ProjectManifestBroken,
        "project.manifest_read_only" => Strings.ProjectManifestBroken,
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

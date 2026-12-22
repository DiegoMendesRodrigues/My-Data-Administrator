using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Common;

/// <summary>Errors raised by the application layer.</summary>
internal static class ApplicationErrors
{
    public static Error ConnectorUnknown(string connectorId) =>
        Error.Validation("connection.connector_unknown", $"Connector '{connectorId}' is not available.");

    public static Error EnvironmentInvalid(string value) =>
        Error.Validation("connection.environment_invalid", $"Unknown environment '{value}'.");

    public static Error AuthenticationInvalid(string value) =>
        Error.Validation("connection.authentication_invalid", $"Unknown authentication method '{value}'.");

    public static Error ConnectionInUse { get; } =
        Error.Conflict("connection.in_use", "Close the open sessions of this connection first.");

    public static Error SecretRequired { get; } =
        Error.Validation("connection.secret_required", "Type the new password, or keep the stored one.");

    public static Error ObjectIdRequired { get; } =
        Error.Validation("metadata.object_required", "Choose an object.");

    public static Error SessionNotFound { get; } =
        Error.NotFound("session.not_found", "The session is not open.");

    public static Error SqlRequired { get; } =
        Error.Validation("query.sql_required", "There is no command to execute.");

    public static Error ConfirmationRequired { get; } =
        Error.Validation("query.confirmation_required", "This command needs your confirmation before it runs.");

    public static Error BatchRepeatUnsupported { get; } =
        Error.Validation("query.batch_repeat_unsupported", "Repeating a batch with GO n is not supported; remove the count.");

    public static Error SqlTooLong(int max) =>
        Error.Validation("query.sql_too_long", $"The command exceeds the limit of {max} characters.");

    public static Error TimeoutOutOfRange(int max) =>
        Error.Validation("query.timeout_out_of_range", $"Command timeout must be between 1 and {max} seconds.");

    public static Error RowsOutOfRange { get; } =
        Error.Validation("query.rows_out_of_range", "The number of rows must be at least 1.");

    public static Error NotARead { get; } =
        Error.Validation("query.not_read", "Only a command that reads can be run again from its result.");

    public static Error ReadOnlyViolation { get; } =
        Error.Forbidden(
            "query.read_only_violation",
            "This connection is read-only; the command was not executed because it may change data or schema.");

    public static Error HistoryModeInvalid(string value) =>
        Error.Validation("history.mode_invalid", $"Unknown history mode '{value}'.");

    public static Error HistorySettingsOutOfRange { get; } =
        Error.Validation(
            "history.settings_out_of_range",
            "Retention must be 1 to 3650 days and the entry limit 100 to 1,000,000.");

    public static Error QueryTimeout { get; } =
        new("query.timeout", "The command exceeded its time limit.", ErrorCategory.Timeout, IsTransient: true);

    public static Error PageSizeOutOfRange(int max) =>
        Error.Validation("metadata.page_size_out_of_range", $"Page size must be between 1 and {max}.");

    public static Error CapabilityUnsupported(string key) =>
        Error.Unsupported("capability.unsupported", $"The connector does not support '{key}' for this connection.");

    public static Error InvalidIdentifier(string name) =>
        Error.Validation("request.invalid_identifier", $"The {name} identifier is empty.");
}

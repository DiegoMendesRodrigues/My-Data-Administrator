namespace MyDataAdministrator.BuildingBlocks;

/// <summary>
/// An expected failure, safe to show to the user. <see cref="Detail"/> may carry technical
/// information and must never contain secrets.
/// </summary>
/// <param name="Code">Stable, dot-separated identifier, e.g. <c>connection.name_required</c>.</param>
/// <param name="Message">Human-readable message.</param>
/// <param name="Category">Common classification.</param>
/// <param name="Detail">Optional technical detail, already sanitized.</param>
/// <param name="IsTransient">Whether retrying the same operation may succeed.</param>
public sealed record Error(
    string Code,
    string Message,
    ErrorCategory Category,
    string? Detail = null,
    bool IsTransient = false)
{
    /// <summary>Creates a validation error.</summary>
    public static Error Validation(string code, string message) =>
        new(code, message, ErrorCategory.Validation);

    /// <summary>Creates a not-found error.</summary>
    public static Error NotFound(string code, string message) =>
        new(code, message, ErrorCategory.NotFound);

    /// <summary>Creates a conflict error.</summary>
    public static Error Conflict(string code, string message) =>
        new(code, message, ErrorCategory.Conflict);

    /// <summary>Creates an unsupported-capability error.</summary>
    public static Error Unsupported(string code, string message) =>
        new(code, message, ErrorCategory.UnsupportedCapability);

    /// <summary>Creates an authorization error.</summary>
    public static Error Forbidden(string code, string message) =>
        new(code, message, ErrorCategory.Authorization);

    /// <summary>The standard cancellation error.</summary>
    public static Error Cancelled { get; } =
        new("operation.cancelled", "The operation was cancelled.", ErrorCategory.Cancellation);
}

using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Security;

/// <summary>Errors shared by the secret store adapters. Messages never contain secret values.</summary>
public static class SecretStoreErrors
{
    /// <summary>The referenced secret does not exist.</summary>
    public static Error NotFound { get; } =
        Error.NotFound("secret.not_found", "The secret was not found in the operating-system secret store.");

    /// <summary>The reference belongs to another store or has an invalid key.</summary>
    public static Error InvalidReference { get; } =
        Error.Validation("secret.invalid_reference", "The secret reference is not valid for this secret store.");

    /// <summary>The secret is empty.</summary>
    public static Error Empty { get; } = Error.Validation("secret.empty", "The secret is empty.");

    /// <summary>The secret is longer than the store accepts.</summary>
    public static Error TooLong(int maxLength) =>
        Error.Validation("secret.too_long", $"The secret is longer than {maxLength} characters, the limit of the secret store.");

    /// <summary>The operating-system secret store cannot be used.</summary>
    public static Error Unavailable(string detail) =>
        new("secret.store_unavailable", "The operating-system secret store is not available.", ErrorCategory.Dependency, detail);

    /// <summary>The store rejected the operation.</summary>
    public static Error OperationFailed(string detail) =>
        new("secret.operation_failed", "The operating-system secret store rejected the operation.", ErrorCategory.Dependency, detail);
}

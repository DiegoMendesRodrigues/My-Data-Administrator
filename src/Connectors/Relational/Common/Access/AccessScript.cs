using MyDataAdministrator.Application.Contracts.Access;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Connectors.Relational.Access;

/// <summary>What the dialects share: the checks of names and privileges, before anything is written as SQL.</summary>
internal static class AccessScript
{
    private const int MaxName = 128;

    public static Error Invalid(string what) => Error.Validation("access.invalid", what);

    public static bool IsName(string? name) => name is { Length: > 0 and <= MaxName } && !name.Any(char.IsControl);

    public static bool IsPassword(NewPassword? password) =>
        password is { Value.Length: > 0 and <= MaxName } && !password.Value.Any(char.IsControl);

    public static bool IsPrivilege(IReadOnlyDictionary<string, IReadOnlyList<string>> allowed, AccessChange change) =>
        change.ObjectType is { } type && allowed.TryGetValue(type, out var names) && change.Privilege is { } privilege
        && names.Contains(privilege, StringComparer.Ordinal);
}

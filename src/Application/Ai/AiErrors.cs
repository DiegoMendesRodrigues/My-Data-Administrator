using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Ai;

/// <summary>Errors of the AI use cases.</summary>
internal static class AiErrors
{
    public static Error Disabled { get; } = Error.Forbidden("ai.disabled", "AI is turned off.");

    public static Error KeyMissing { get; } = new("ai.key_missing", "This provider needs an API key; type it in the AI page.", ErrorCategory.Dependency);

    public static Error TooManyRequests { get; } = new("ai.local_rate_limited", "Too many requests in the last minute; wait a moment.", ErrorCategory.Provider);
}

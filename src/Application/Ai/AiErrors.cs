using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Ai;

/// <summary>Errors of the AI use cases.</summary>
internal static class AiErrors
{
    public static Error Disabled { get; } = Error.Forbidden("ai.disabled", "AI is turned off.");
}

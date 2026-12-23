using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.DataTransfer;

/// <summary>Tells the failures that mean "the connection dropped" from the ones the server answered.</summary>
internal static class ConnectionLoss
{
    public static bool Is(Error error) =>
        error.Category == ErrorCategory.Network || error.Code.EndsWith(".connection_lost_in_transaction", StringComparison.Ordinal);
}

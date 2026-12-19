namespace MyDataAdministrator.BuildingBlocks;

/// <summary>
/// The result value of an operation that produces nothing.
/// </summary>
public readonly record struct Unit
{
    /// <summary>The only value of <see cref="Unit"/>.</summary>
    public static Unit Value => default;
}

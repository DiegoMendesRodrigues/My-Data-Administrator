namespace MyDataAdministrator.BuildingBlocks;

/// <summary>What <see cref="List{T}"/> has and <see cref="IReadOnlyList{T}"/> does not.</summary>
public static class ReadOnlyListExtensions
{
    /// <summary>Position of the first item equal to <paramref name="item"/>, or -1, without copying the list.</summary>
    /// <param name="list">List.</param>
    /// <param name="item">Item to find.</param>
    public static int IndexOf<T>(this IReadOnlyList<T> list, T item)
    {
        ArgumentNullException.ThrowIfNull(list);
        for (var i = 0; i < list.Count; i++)
        {
            if (EqualityComparer<T>.Default.Equals(list[i], item))
            {
                return i;
            }
        }

        return -1;
    }
}

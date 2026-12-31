using System.Collections.Concurrent;
using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace MyDataAdministrator.Presentation.Controls.Services;

/// <summary>
/// Turns a connector ID into the logo of its vendor (<c>Assets/Vendors</c>). The logos are trademarks of their owners, not
/// covered by the license of this project (<c>THIRD-PARTY-NOTICES.md</c>).
/// </summary>
public sealed class ConnectorIconConverter : IValueConverter
{
    private readonly ConcurrentDictionary<string, Bitmap?> _cache = new(StringComparer.Ordinal);

    /// <summary>The shared instance.</summary>
    public static ConnectorIconConverter Instance { get; } = new();

    /// <summary>Set by the screenshot generator of the store listing, which may not show third-party logos.</summary>
    internal static bool HideLogos { get; set; }

    /// <inheritdoc />
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is string id && !HideLogos ? _cache.GetOrAdd(id, Load) : null;

    /// <inheritdoc />
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();

    private static Bitmap? Load(string connectorId)
    {
        // Variants of a cloud service share the logo of the service.
        var name = connectorId switch
        {
            "aurora-mysql" or "aurora-postgresql" or "aurora-dsql" => "aurora",
            "azure-sql" => "azuresql",
            "azure-sql-mi" => "azuresqlmi",
            _ when connectorId.StartsWith("cloudsql-", StringComparison.Ordinal) => "cloudsql",
            _ => connectorId,
        };
        var uri = new Uri($"avares://MyDataAdministrator.Presentation.Controls/Assets/Vendors/{name}.png");
        if (!AssetLoader.Exists(uri))
        {
            return null;
        }

        using var stream = AssetLoader.Open(uri);
        return Bitmap.DecodeToWidth(stream, 96);
    }
}

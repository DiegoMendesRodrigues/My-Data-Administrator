using System.Globalization;
using MyDataAdministrator.Presentation.Resources;

namespace MyDataAdministrator.Presentation.ViewModels.Infrastructure;

/// <summary>A duration as a person reads it: milliseconds, seconds or minutes.</summary>
internal static class DurationText
{
    public static string Of(long milliseconds)
    {
        var culture = Strings.Culture ?? CultureInfo.CurrentCulture;
        if (milliseconds < 1_000)
        {
            return Strings.Format(Strings.DurationMilliseconds, milliseconds);
        }

        return milliseconds < 60_000
            ? Strings.Format(Strings.DurationSeconds, (milliseconds / 1000.0).ToString("0.#", culture))
            : Strings.Format(Strings.DurationMinutes, milliseconds / 60_000, milliseconds / 1_000 % 60);
    }
}

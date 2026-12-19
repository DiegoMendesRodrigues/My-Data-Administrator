using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Presentation.Resources;

namespace MyDataAdministrator.Presentation.ViewModels.Pages;

/// <summary>Localized names and visual groups of environments (RF-MDA-002).</summary>
public static class EnvironmentLabels
{
    /// <summary>Localized name of an <see cref="EnvironmentKind"/> name.</summary>
    public static string Label(string name) => name switch
    {
        nameof(EnvironmentKind.Local) => Strings.EnvironmentLocal,
        nameof(EnvironmentKind.Development) => Strings.EnvironmentDevelopment,
        nameof(EnvironmentKind.Test) => Strings.EnvironmentTest,
        nameof(EnvironmentKind.Staging) => Strings.EnvironmentStaging,
        nameof(EnvironmentKind.Production) => Strings.EnvironmentProduction,
        nameof(EnvironmentKind.Cloud) => Strings.EnvironmentCloud,
        _ => Strings.EnvironmentOther,
    };

    /// <summary>Whether the environment is production: shown in the critical color.</summary>
    public static bool IsProduction(string name) => name == nameof(EnvironmentKind.Production);

    /// <summary>Whether the environment is staging: shown in the caution color.</summary>
    public static bool IsStaging(string name) => name == nameof(EnvironmentKind.Staging);

    /// <summary>Whether the environment is for development (local, development, test): shown in the success color.</summary>
    public static bool IsDevelopment(string name) =>
        name is nameof(EnvironmentKind.Local) or nameof(EnvironmentKind.Development) or nameof(EnvironmentKind.Test);
}

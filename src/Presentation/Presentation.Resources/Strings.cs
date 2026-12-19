using System.Globalization;
using System.Resources;

namespace MyDataAdministrator.Presentation.Resources;

/// <summary>
/// Localized user-interface strings. Brazilian Portuguese is the neutral language; English is a
/// satellite. Keep the keys in <c>Strings.resx</c> and <c>Strings.en.resx</c> in sync with this class.
/// </summary>
public static class Strings
{
    private static readonly ResourceManager Manager =
        new("MyDataAdministrator.Presentation.Resources.Strings", typeof(Strings).Assembly);

    /// <summary>Culture used for lookups; <see langword="null"/> follows the current UI culture.</summary>
    public static CultureInfo? Culture { get; set; }

    /// <summary>My Data Administrator</summary>
    public static string AppTitle => Get(nameof(AppTitle));

    /// <summary>Início</summary>
    public static string NavHome => Get(nameof(NavHome));

    /// <summary>Conexões</summary>
    public static string NavConnections => Get(nameof(NavConnections));

    /// <summary>Sobre</summary>
    public static string NavAbout => Get(nameof(NavAbout));

    /// <summary>Bem-vindo ao My Data Administrator</summary>
    public static string HomeTitle => Get(nameof(HomeTitle));

    /// <summary>Administre, desenvolva, explore e analise seus bancos de dados em um só lugar.</summary>
    public static string HomeSubtitle => Get(nameof(HomeSubtitle));

    /// <summary>Comece pela página Conexões.</summary>
    public static string HomeConnectionsHint => Get(nameof(HomeConnectionsHint));

    /// <summary>Conexões</summary>
    public static string ConnectionsTitle => Get(nameof(ConnectionsTitle));

    /// <summary>Nenhuma conexão cadastrada.</summary>
    public static string ConnectionsEmpty => Get(nameof(ConnectionsEmpty));

    /// <summary>Atualizar</summary>
    public static string ConnectionsRefresh => Get(nameof(ConnectionsRefresh));

    /// <summary>Carregando conexões…</summary>
    public static string ConnectionsLoading => Get(nameof(ConnectionsLoading));

    /// <summary>Não foi possível carregar as conexões: {0}</summary>
    public static string ConnectionsLoadFailed => Get(nameof(ConnectionsLoadFailed));

    /// <summary>Somente leitura</summary>
    public static string ConnectionsReadOnly => Get(nameof(ConnectionsReadOnly));

    /// <summary>Sobre</summary>
    public static string AboutTitle => Get(nameof(AboutTitle));

    /// <summary>Versão {0}</summary>
    public static string AboutVersion => Get(nameof(AboutVersion));

    /// <summary>Plataforma desktop open source para administração, desenvolvimento, exploração e análise de bancos de dados.</summary>
    public static string AboutDescription => Get(nameof(AboutDescription));

    /// <summary>Licenciado sob a Apache License 2.0.</summary>
    public static string AboutLicense => Get(nameof(AboutLicense));

    /// <summary>Pasta de dados: {0}</summary>
    public static string AboutDataFolder => Get(nameof(AboutDataFolder));

    /// <summary>Não foi possível iniciar</summary>
    public static string StartupErrorTitle => Get(nameof(StartupErrorTitle));

    /// <summary>Fechar</summary>
    public static string StartupErrorClose => Get(nameof(StartupErrorClose));

    /// <summary>Formats a localized string with the current culture.</summary>
    public static string Format(string format, params object?[] args) =>
        string.Format(Culture ?? CultureInfo.CurrentCulture, format, args);

    private static string Get(string key) =>
        Manager.GetString(key, Culture) ?? throw new MissingManifestResourceException($"Missing UI string '{key}'.");
}

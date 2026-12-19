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

    /// <summary>Nova conexão</summary>
    public static string ConnectionsNew => Get(nameof(ConnectionsNew));

    /// <summary>Testar</summary>
    public static string ConnectionsTest => Get(nameof(ConnectionsTest));

    /// <summary>Abrir sessão</summary>
    public static string ConnectionsOpen => Get(nameof(ConnectionsOpen));

    /// <summary>Testando...</summary>
    public static string ConnectionsTesting => Get(nameof(ConnectionsTesting));

    /// <summary>Conexão OK: {0} {1} ({2} ms)</summary>
    public static string ConnectionsTestSucceeded => Get(nameof(ConnectionsTestSucceeded));

    /// <summary>Falha no teste: {0}</summary>
    public static string ConnectionsTestFailed => Get(nameof(ConnectionsTestFailed));

    /// <summary>Não foi possível abrir a sessão: {0}</summary>
    public static string ConnectionsOpenFailed => Get(nameof(ConnectionsOpenFailed));

    /// <summary>Nova conexão</summary>
    public static string EditorTitle => Get(nameof(EditorTitle));

    /// <summary>Nome</summary>
    public static string EditorName => Get(nameof(EditorName));

    /// <summary>Conector</summary>
    public static string EditorConnector => Get(nameof(EditorConnector));

    /// <summary>Ambiente</summary>
    public static string EditorEnvironment => Get(nameof(EditorEnvironment));

    /// <summary>Autenticação</summary>
    public static string EditorAuthentication => Get(nameof(EditorAuthentication));

    /// <summary>Endereço ou arquivo</summary>
    public static string EditorEndpoint => Get(nameof(EditorEndpoint));

    /// <summary>Procurar...</summary>
    public static string EditorBrowse => Get(nameof(EditorBrowse));

    /// <summary>Banco de dados (opcional)</summary>
    public static string EditorDatabase => Get(nameof(EditorDatabase));

    /// <summary>Usuário</summary>
    public static string EditorUserName => Get(nameof(EditorUserName));

    /// <summary>Senha</summary>
    public static string EditorSecret => Get(nameof(EditorSecret));

    /// <summary>Guardada no cofre do sistema operacional, nunca no banco local.</summary>
    public static string EditorSecretHint => Get(nameof(EditorSecretHint));

    /// <summary>Somente leitura</summary>
    public static string EditorReadOnly => Get(nameof(EditorReadOnly));

    /// <summary>Exigir TLS</summary>
    public static string EditorRequireTls => Get(nameof(EditorRequireTls));

    /// <summary>Salvar</summary>
    public static string EditorSave => Get(nameof(EditorSave));

    /// <summary>Cancelar</summary>
    public static string EditorCancel => Get(nameof(EditorCancel));

    /// <summary>Não foi possível salvar: {0}</summary>
    public static string EditorSaveFailed => Get(nameof(EditorSaveFailed));

    /// <summary>Informe um nome.</summary>
    public static string EditorNameRequired => Get(nameof(EditorNameRequired));

    /// <summary>Informe o endereço ou arquivo.</summary>
    public static string EditorEndpointRequired => Get(nameof(EditorEndpointRequired));

    /// <summary>Escolha um conector.</summary>
    public static string EditorConnectorRequired => Get(nameof(EditorConnectorRequired));

    /// <summary>Bancos de dados</summary>
    public static string EditorDatabaseFiles => Get(nameof(EditorDatabaseFiles));

    /// <summary>Todos os arquivos</summary>
    public static string EditorAllFiles => Get(nameof(EditorAllFiles));

    /// <summary>Local</summary>
    public static string EnvironmentLocal => Get(nameof(EnvironmentLocal));

    /// <summary>Desenvolvimento</summary>
    public static string EnvironmentDevelopment => Get(nameof(EnvironmentDevelopment));

    /// <summary>Teste</summary>
    public static string EnvironmentTest => Get(nameof(EnvironmentTest));

    /// <summary>Homologação</summary>
    public static string EnvironmentStaging => Get(nameof(EnvironmentStaging));

    /// <summary>Produção</summary>
    public static string EnvironmentProduction => Get(nameof(EnvironmentProduction));

    /// <summary>Nuvem</summary>
    public static string EnvironmentCloud => Get(nameof(EnvironmentCloud));

    /// <summary>Outro</summary>
    public static string EnvironmentOther => Get(nameof(EnvironmentOther));

    /// <summary>Sem autenticação</summary>
    public static string AuthenticationNone => Get(nameof(AuthenticationNone));

    /// <summary>Usuário e senha</summary>
    public static string AuthenticationUsernamePassword => Get(nameof(AuthenticationUsernamePassword));

    /// <summary>Integrada</summary>
    public static string AuthenticationIntegrated => Get(nameof(AuthenticationIntegrated));

    /// <summary>Certificado</summary>
    public static string AuthenticationCertificate => Get(nameof(AuthenticationCertificate));

    /// <summary>Token</summary>
    public static string AuthenticationToken => Get(nameof(AuthenticationToken));

    /// <summary>Identidade externa</summary>
    public static string AuthenticationExternalIdentity => Get(nameof(AuthenticationExternalIdentity));

    /// <summary>Objetos</summary>
    public static string WorkspaceObjects => Get(nameof(WorkspaceObjects));

    /// <summary>Digite o SQL e pressione Executar (Ctrl+Enter).</summary>
    public static string WorkspaceSqlHint => Get(nameof(WorkspaceSqlHint));

    /// <summary>Executar</summary>
    public static string WorkspaceExecute => Get(nameof(WorkspaceExecute));

    /// <summary>Cancelar</summary>
    public static string WorkspaceCancel => Get(nameof(WorkspaceCancel));

    /// <summary>Fechar sessão</summary>
    public static string WorkspaceClose => Get(nameof(WorkspaceClose));

    /// <summary>Executando...</summary>
    public static string WorkspaceRunning => Get(nameof(WorkspaceRunning));

    /// <summary>{0} linha(s) em {1} ms</summary>
    public static string WorkspaceRowsReturned => Get(nameof(WorkspaceRowsReturned));

    /// <summary>{0} linha(s) afetada(s) em {1} ms</summary>
    public static string WorkspaceRowsAffected => Get(nameof(WorkspaceRowsAffected));

    /// <summary>Concluído em {0} ms</summary>
    public static string WorkspaceCompleted => Get(nameof(WorkspaceCompleted));

    /// <summary>Mostrando as primeiras {0} linhas.</summary>
    public static string WorkspaceMoreRows => Get(nameof(WorkspaceMoreRows));

    /// <summary>Erro: {0}</summary>
    public static string WorkspaceFailed => Get(nameof(WorkspaceFailed));

    /// <summary>Execução cancelada.</summary>
    public static string WorkspaceCancelled => Get(nameof(WorkspaceCancelled));

    /// <summary>Não foi possível carregar os objetos: {0}</summary>
    public static string WorkspaceMetadataFailed => Get(nameof(WorkspaceMetadataFailed));

    /// <summary>Não foi possível fechar a sessão: {0}</summary>
    public static string WorkspaceCloseFailed => Get(nameof(WorkspaceCloseFailed));

    /// <summary>Somente leitura</summary>
    public static string WorkspaceReadOnly => Get(nameof(WorkspaceReadOnly));

    /// <summary>Resultado {0}</summary>
    public static string WorkspaceResultSet => Get(nameof(WorkspaceResultSet));

    /// <summary>Carregando...</summary>
    public static string WorkspaceLoading => Get(nameof(WorkspaceLoading));

    /// <summary>NULL</summary>
    public static string WorkspaceNull => Get(nameof(WorkspaceNull));

    /// <summary>Formats a localized string with the current culture.</summary>
    public static string Format(string format, params object?[] args) =>
        string.Format(Culture ?? CultureInfo.CurrentCulture, format, args);

    private static string Get(string key) =>
        Manager.GetString(key, Culture) ?? throw new MissingManifestResourceException($"Missing UI string '{key}'.");
}

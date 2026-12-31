using System.Globalization;
using System.Resources;

namespace MyDataAdministrator.Presentation.Resources;

/// <summary>
/// Localized user-interface strings. Brazilian Portuguese is the neutral language; European Portuguese, English,
/// Spanish, German and French are satellites. Keep the keys of every <c>Strings*.resx</c> in sync with this class.
/// </summary>
public static class Strings
{
    private static readonly ResourceManager Manager =
        new("MyDataAdministrator.Presentation.Resources.Strings", typeof(Strings).Assembly);

    /// <summary>Culture used for lookups; <see langword="null"/> follows the current UI culture.</summary>
    public static CultureInfo? Culture { get; set; }

    /// <summary>My Data Administrator</summary>
    public static string AppTitle => Get(nameof(AppTitle));

    /// <summary>Conexões</summary>
    public static string NavConnections => Get(nameof(NavConnections));

    /// <summary>Sobre</summary>
    public static string NavAbout => Get(nameof(NavAbout));

    /// <summary>Nenhuma conexão cadastrada.</summary>
    public static string ConnectionsEmpty => Get(nameof(ConnectionsEmpty));

    /// <summary>Carregando conexões…</summary>
    public static string ConnectionsLoading => Get(nameof(ConnectionsLoading));

    /// <summary>Não foi possível carregar as conexões: {0}</summary>
    public static string ConnectionsLoadFailed => Get(nameof(ConnectionsLoadFailed));

    /// <summary>Somente leitura</summary>
    public static string ConnectionsReadOnly => Get(nameof(ConnectionsReadOnly));

    /// <summary>Versão {0}</summary>
    public static string AboutVersion => Get(nameof(AboutVersion));

    /// <summary>Plataforma desktop open source para administração, desenvolvimento, exploração e análise de bancos de dados.</summary>
    public static string AboutDescription => Get(nameof(AboutDescription));

    /// <summary>Licenciado sob a Apache License 2.0.</summary>
    public static string AboutLicense => Get(nameof(AboutLicense));

    /// <summary>Não foi possível iniciar</summary>
    public static string StartupErrorTitle => Get(nameof(StartupErrorTitle));

    /// <summary>Fechar</summary>
    public static string StartupErrorClose => Get(nameof(StartupErrorClose));

    /// <summary>StartupNewDatabase</summary>
    public static string StartupNewDatabase => Get(nameof(StartupNewDatabase));

    /// <summary>DatabaseUnprotected</summary>
    public static string DatabaseUnprotected => Get(nameof(DatabaseUnprotected));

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

    /// <summary>Ambiente</summary>
    public static string EditorEnvironment => Get(nameof(EditorEnvironment));

    /// <summary>Autenticação</summary>
    public static string EditorAuthentication => Get(nameof(EditorAuthentication));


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

    /// <summary>Cancelar</summary>
    public static string EditorCancel => Get(nameof(EditorCancel));

    /// <summary>Não foi possível salvar: {0}</summary>
    public static string EditorSaveFailed => Get(nameof(EditorSaveFailed));

    /// <summary>Informe um nome.</summary>
    public static string EditorNameRequired => Get(nameof(EditorNameRequired));


    /// <summary>Porta</summary>
    public static string EditorPort => Get(nameof(EditorPort));

    /// <summary>Padrão: {0}</summary>
    public static string EditorPortDefault => Get(nameof(EditorPortDefault));

    /// <summary>Informe uma porta entre 1 e 65535.</summary>
    public static string EditorPortInvalid => Get(nameof(EditorPortInvalid));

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

    /// <summary>Digite o SQL e pressione Executar (Ctrl+Enter).</summary>
    public static string WorkspaceSqlHint => Get(nameof(WorkspaceSqlHint));

    /// <summary>O realce de sintaxe não está disponível; o editor segue sem cores.</summary>
    public static string EditorNoHighlight => Get(nameof(EditorNoHighlight));

    /// <summary>O editor avançado não está disponível; usando um editor simples. O texto foi mantido.</summary>
    public static string EditorSimplified => Get(nameof(EditorSimplified));

    /// <summary>Substituir...</summary>
    public static string ReplaceLabel => Get(nameof(ReplaceLabel));

    /// <summary>1 resultado</summary>
    public static string Search1Match => Get(nameof(Search1Match));

    /// <summary>Erro: </summary>
    public static string SearchErrorText => Get(nameof(SearchErrorText));

    /// <summary>Próximo (F3)</summary>
    public static string SearchFindNextText => Get(nameof(SearchFindNextText));

    /// <summary>Anterior (Shift+F3)</summary>
    public static string SearchFindPreviousText => Get(nameof(SearchFindPreviousText));

    /// <summary>Localizar...</summary>
    public static string SearchLabel => Get(nameof(SearchLabel));

    /// <summary>Diferenciar maiúsculas e minúsculas</summary>
    public static string SearchMatchCaseText => Get(nameof(SearchMatchCaseText));

    /// <summary>Palavras inteiras</summary>
    public static string SearchMatchWholeWordsText => Get(nameof(SearchMatchWholeWordsText));

    /// <summary>Nenhum resultado</summary>
    public static string SearchNoMatchesFoundText => Get(nameof(SearchNoMatchesFoundText));

    /// <summary>Substituir tudo (Alt+A)</summary>
    public static string SearchReplaceAll => Get(nameof(SearchReplaceAll));

    /// <summary>Substituir próximo (Alt+R)</summary>
    public static string SearchReplaceNext => Get(nameof(SearchReplaceNext));

    /// <summary>Alternar entre localizar e substituir</summary>
    public static string SearchToggleReplace => Get(nameof(SearchToggleReplace));

    /// <summary>Usar expressões regulares</summary>
    public static string SearchUseRegexText => Get(nameof(SearchUseRegexText));

    /// <summary>{0} resultados</summary>
    public static string SearchXMatches => Get(nameof(SearchXMatches));

    /// <summary>{0} de {1}</summary>
    public static string SearchXOfY => Get(nameof(SearchXOfY));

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

    /// <summary>Instrução {0}: {1}</summary>
    public static string WorkspaceStatementFailed => Get(nameof(WorkspaceStatementFailed));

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

    /// <summary>Editar</summary>
    public static string ConnectionsEdit => Get(nameof(ConnectionsEdit));

    /// <summary>Duplicar</summary>
    public static string ConnectionsDuplicate => Get(nameof(ConnectionsDuplicate));

    /// <summary>Excluir</summary>
    public static string ConnectionsDelete => Get(nameof(ConnectionsDelete));

    /// <summary>Excluir a conexão "{0}" ({1}) e a senha salva? Não é possível desfazer.</summary>
    public static string ConnectionsDeleteConfirm => Get(nameof(ConnectionsDeleteConfirm));

    /// <summary>Não foi possível excluir: {0}</summary>
    public static string ConnectionsDeleteFailed => Get(nameof(ConnectionsDeleteFailed));

    /// <summary>Não foi possível duplicar: {0}</summary>
    public static string ConnectionsDuplicateFailed => Get(nameof(ConnectionsDuplicateFailed));

    /// <summary>{0} (cópia)</summary>
    public static string ConnectionsCopyName => Get(nameof(ConnectionsCopyName));

    /// <summary>Filtrar por nome, grupo, conector ou endereço</summary>
    public static string ConnectionsFilter => Get(nameof(ConnectionsFilter));

    /// <summary>Sem grupo</summary>
    public static string ConnectionsUngrouped => Get(nameof(ConnectionsUngrouped));

    /// <summary>Nenhuma conexão corresponde ao filtro.</summary>
    public static string ConnectionsNoMatch => Get(nameof(ConnectionsNoMatch));

    /// <summary>Editar conexão</summary>
    public static string EditorEditTitle => Get(nameof(EditorEditTitle));

    /// <summary>Grupo (opcional)</summary>
    public static string EditorGroup => Get(nameof(EditorGroup));

    /// <summary>Deixe em branco para manter a senha salva.</summary>
    public static string EditorKeepSecretHint => Get(nameof(EditorKeepSecretHint));

    /// <summary>Remover a senha salva</summary>
    public static string EditorClearSecret => Get(nameof(EditorClearSecret));

    /// <summary>Histórico</summary>
    public static string NavHistory => Get(nameof(NavHistory));

    /// <summary>hexadecimal, up to 8 KiB</summary>
    public static string EditBinaryHint => Get(nameof(EditBinaryHint));

    /// <summary>Paste cells</summary>
    public static string EditPaste => Get(nameof(EditPaste));

    /// <summary>Select the first row to paste into.</summary>
    public static string EditPasteNeedsRow => Get(nameof(EditPasteNeedsRow));

    /// <summary>The pasted text has more rows than the page has from the selected row.</summary>
    public static string EditPasteTooManyRows => Get(nameof(EditPasteTooManyRows));

    /// <summary>The pasted text has more columns than the table has from the first column.</summary>
    public static string EditPasteTooManyColumns => Get(nameof(EditPasteTooManyColumns));

    /// <summary>The pasted text falls on a column that cannot be edited: {0}.</summary>
    public static string EditPasteNotEditable => Get(nameof(EditPasteNotEditable));

    /// <summary>{0} row(s) changed in the pending list.</summary>
    public static string EditPasted => Get(nameof(EditPasted));

    /// <summary>Audit</summary>
    public static string NavAudit => Get(nameof(NavAudit));

    /// <summary>All outcomes</summary>
    public static string AuditAllOutcomes => Get(nameof(AuditAllOutcomes));

    /// <summary>Outcome</summary>
    public static string AuditOutcomeLabel => Get(nameof(AuditOutcomeLabel));

    /// <summary>No audit events.</summary>
    public static string AuditEmpty => Get(nameof(AuditEmpty));

    /// <summary>Delete the audit events of the selection? This cannot be undone.</summary>
    public static string AuditClearConfirm => Get(nameof(AuditClearConfirm));

    /// <summary>Audit trail</summary>
    public static string AuditSettingsTitle => Get(nameof(AuditSettingsTitle));

    /// <summary>Record audit events</summary>
    public static string AuditEnabled => Get(nameof(AuditEnabled));

    /// <summary>Most events kept</summary>
    public static string AuditMaxEntries => Get(nameof(AuditMaxEntries));

    /// <summary>Audit preferences saved.</summary>
    public static string AuditSaved => Get(nameof(AuditSaved));

    /// <summary>{0} event(s) deleted.</summary>
    public static string AuditCleared => Get(nameof(AuditCleared));

    /// <summary>Failed: {0}</summary>
    public static string AuditActionFailed => Get(nameof(AuditActionFailed));

    /// <summary>Records only operations that change data or schema, blocks and confirmations: operation, target, environment, risk, outcome and a hash of the text. It never keeps SQL text or values. It is a local accident-prevention record; the final authorization belongs to the database.</summary>
    public static string AuditExplanation => Get(nameof(AuditExplanation));

    /// <summary>Todas as conexões</summary>
    public static string HistoryAllConnections => Get(nameof(HistoryAllConnections));

    /// <summary>Conexão</summary>
    public static string HistoryConnectionLabel => Get(nameof(HistoryConnectionLabel));

    /// <summary>Nenhuma execução registrada.</summary>
    public static string HistoryEmpty => Get(nameof(HistoryEmpty));

    /// <summary>Não foi possível carregar o histórico: {0}</summary>
    public static string HistoryLoadFailed => Get(nameof(HistoryLoadFailed));

    /// <summary>(texto não gravado)</summary>
    public static string HistoryTextNotKept => Get(nameof(HistoryTextNotKept));

    /// <summary>(conexão excluída)</summary>
    public static string HistoryDeletedConnection => Get(nameof(HistoryDeletedConnection));

    /// <summary>Sucesso</summary>
    public static string HistoryOutcomeSucceeded => Get(nameof(HistoryOutcomeSucceeded));

    /// <summary>Falha</summary>
    public static string HistoryOutcomeFailed => Get(nameof(HistoryOutcomeFailed));

    /// <summary>Cancelada</summary>
    public static string HistoryOutcomeCancelled => Get(nameof(HistoryOutcomeCancelled));

    /// <summary>Bloqueada</summary>
    public static string HistoryOutcomeBlocked => Get(nameof(HistoryOutcomeBlocked));

    /// <summary>Abrir no editor</summary>
    public static string HistoryOpen => Get(nameof(HistoryOpen));

    /// <summary>Excluir</summary>
    public static string HistoryDelete => Get(nameof(HistoryDelete));

    /// <summary>Limpar histórico</summary>
    public static string HistoryClear => Get(nameof(HistoryClear));

    /// <summary>Excluir o histórico de {0}? Isso não pode ser desfeito.</summary>
    public static string HistoryClearConfirm => Get(nameof(HistoryClearConfirm));

    /// <summary>Confirmar</summary>
    public static string HistoryConfirm => Get(nameof(HistoryConfirm));

    /// <summary>Cancelar</summary>
    public static string HistoryCancel => Get(nameof(HistoryCancel));

    /// <summary>{0} entradas removidas.</summary>
    public static string HistoryCleared => Get(nameof(HistoryCleared));

    /// <summary>Abra uma sessão da conexão "{0}" para usar este comando.</summary>
    public static string HistoryNoSession => Get(nameof(HistoryNoSession));

    /// <summary>Comando adicionado ao editor de "{0}".</summary>
    public static string HistoryOpened => Get(nameof(HistoryOpened));

    /// <summary>Não foi possível concluir a ação: {0}</summary>
    public static string HistoryActionFailed => Get(nameof(HistoryActionFailed));

    /// <summary>Configuração do histórico</summary>
    public static string HistorySettingsTitle => Get(nameof(HistorySettingsTitle));

    /// <summary>Modo</summary>
    public static string HistoryMode => Get(nameof(HistoryMode));

    /// <summary>Texto completo</summary>
    public static string HistoryModeFull => Get(nameof(HistoryModeFull));

    /// <summary>Somente metadados</summary>
    public static string HistoryModeMetadataOnly => Get(nameof(HistoryModeMetadataOnly));

    /// <summary>Desligado</summary>
    public static string HistoryModeOff => Get(nameof(HistoryModeOff));

    /// <summary>Grava o texto dos comandos, exceto os que parecem conter credenciais (CREATE USER, SET PASSWORD...). O texto fica no disco deste computador.</summary>
    public static string HistoryModeFullHelp => Get(nameof(HistoryModeFullHelp));

    /// <summary>Grava só data, duração, resultado e um hash do comando, nunca o texto.</summary>
    public static string HistoryModeMetadataOnlyHelp => Get(nameof(HistoryModeMetadataOnlyHelp));

    /// <summary>Não grava nada. Os rascunhos do editor também não são salvos automaticamente.</summary>
    public static string HistoryModeOffHelp => Get(nameof(HistoryModeOffHelp));

    /// <summary>Dias de retenção</summary>
    public static string HistoryRetentionDays => Get(nameof(HistoryRetentionDays));

    /// <summary>Máximo de entradas</summary>
    public static string HistoryMaxEntries => Get(nameof(HistoryMaxEntries));

    /// <summary>Salvar configuração</summary>
    public static string HistorySave => Get(nameof(HistorySave));

    /// <summary>Configuração salva.</summary>
    public static string HistorySaved => Get(nameof(HistorySaved));

    /// <summary>{0} linhas</summary>
    public static string HistoryRows => Get(nameof(HistoryRows));

    /// <summary>{0} instruções</summary>
    public static string HistoryStatements => Get(nameof(HistoryStatements));

    /// <summary>Sem título {0}</summary>
    public static string EditorUntitled => Get(nameof(EditorUntitled));

    /// <summary>Scripts SQL</summary>
    public static string EditorSqlFiles => Get(nameof(EditorSqlFiles));

    /// <summary>{0} não é UTF-8 válido; foi lido como Latin-1 e será salvo assim.</summary>
    public static string EditorLatin1Fallback => Get(nameof(EditorLatin1Fallback));

    /// <summary>Não foi possível abrir o arquivo: {0}</summary>
    public static string ScriptOpenFailed => Get(nameof(ScriptOpenFailed));

    /// <summary>Não foi possível salvar o arquivo: {0}</summary>
    public static string ScriptSaveFailed => Get(nameof(ScriptSaveFailed));

    /// <summary>{0} salvo.</summary>
    public static string EditorSaved => Get(nameof(EditorSaved));

    /// <summary>Salvar as alterações de {0} antes de fechar?</summary>
    public static string TabSavePrompt => Get(nameof(TabSavePrompt));

    /// <summary>Salvar</summary>
    public static string TabSave => Get(nameof(TabSave));

    /// <summary>Descartar</summary>
    public static string TabDiscard => Get(nameof(TabDiscard));

    /// <summary>Cancelar</summary>
    public static string TabKeepOpen => Get(nameof(TabKeepOpen));

    /// <summary>Nova aba</summary>
    public static string TabNew => Get(nameof(TabNew));

    /// <summary>Fechar aba</summary>
    public static string TabClose => Get(nameof(TabClose));

    /// <summary>Abrir arquivo…</summary>
    public static string TabOpenFile => Get(nameof(TabOpenFile));

    /// <summary>Salvar como…</summary>
    public static string TabSaveAs => Get(nameof(TabSaveAs));

    /// <summary>{0} aba(s) com alterações não salvas. Se você fechar a sessão, essas alterações serão perdidas.</summary>
    public static string SessionCloseUnsaved => Get(nameof(SessionCloseUnsaved));

    /// <summary>Fechar mesmo assim</summary>
    public static string SessionCloseAnyway => Get(nameof(SessionCloseAnyway));

    /// <summary>Quebrar em linhas</summary>
    public static string EditorBreakLines => Get(nameof(EditorBreakLines));

    /// <summary>{0} quebras de linha inseridas; a linha mais longa agora tem {1} caracteres.</summary>
    public static string EditorBreakDone => Get(nameof(EditorBreakDone));

    /// <summary>Não há ponto seguro para quebrar a linha (por exemplo, um texto entre aspas muito longo).</summary>
    public static string EditorBreakNothing => Get(nameof(EditorBreakNothing));

    /// <summary>O texto tem aspas ou comentário sem fechar; corrija antes de quebrar as linhas.</summary>
    public static string EditorBreakIncomplete => Get(nameof(EditorBreakIncomplete));

    /// <summary>Uma linha do documento tem {0} caracteres. Para manter o editor ágil, ele ficou somente leitura e com quebra de linha; você ainda pode executar, copiar e salvar.</summary>
    public static string EditorLongLine => Get(nameof(EditorLongLine));

    /// <summary>O documento é grande: o realce de sintaxe foi desligado para manter o editor ágil.</summary>
    public static string EditorLargeDocument => Get(nameof(EditorLargeDocument));

    /// <summary>Confirmação necessária antes de executar.</summary>
    public static string ConfirmNeeded => Get(nameof(ConfirmNeeded));

    /// <summary>Execução cancelada; nada foi enviado ao servidor.</summary>
    public static string ConfirmCancelledStatus => Get(nameof(ConfirmCancelledStatus));

    /// <summary>Este comando é destrutivo: remove dados ou objetos.</summary>
    public static string ConfirmDestructive => Get(nameof(ConfirmDestructive));

    /// <summary>Este comando altera dados.</summary>
    public static string ConfirmWrite => Get(nameof(ConfirmWrite));

    /// <summary>Este comando altera a estrutura do banco.</summary>
    public static string ConfirmSchema => Get(nameof(ConfirmSchema));

    /// <summary>Este comando é administrativo.</summary>
    public static string ConfirmAdministrative => Get(nameof(ConfirmAdministrative));

    /// <summary>Não foi possível classificar este comando; ele pode alterar dados.</summary>
    public static string ConfirmUnknown => Get(nameof(ConfirmUnknown));

    /// <summary>Alvo: {0}.</summary>
    public static string ConfirmTarget => Get(nameof(ConfirmTarget));

    /// <summary>A conexão é de produção.</summary>
    public static string ConfirmProduction => Get(nameof(ConfirmProduction));


    /// <summary>Executar mesmo assim</summary>
    public static string ConfirmRun => Get(nameof(ConfirmRun));

    /// <summary>Cancelar</summary>
    public static string ConfirmCancel => Get(nameof(ConfirmCancel));

    /// <summary>Create table…</summary>
    public static string AdminCreateTable => Get(nameof(AdminCreateTable));

    /// <summary>Rename table…</summary>
    public static string AdminRenameTable => Get(nameof(AdminRenameTable));

    /// <summary>Empty table…</summary>
    public static string AdminTruncateTable => Get(nameof(AdminTruncateTable));

    /// <summary>Drop table…</summary>
    public static string AdminDropTable => Get(nameof(AdminDropTable));

    /// <summary>Create index…</summary>
    public static string AdminCreateIndex => Get(nameof(AdminCreateIndex));

    /// <summary>Drop index…</summary>
    public static string AdminDropIndex => Get(nameof(AdminDropIndex));

    /// <summary>Name</summary>
    public static string AdminName => Get(nameof(AdminName));

    /// <summary>New name</summary>
    public static string AdminNewName => Get(nameof(AdminNewName));

    /// <summary>Index name</summary>
    public static string AdminIndexName => Get(nameof(AdminIndexName));

    /// <summary>Index columns (comma separated)</summary>
    public static string AdminIndexColumns => Get(nameof(AdminIndexColumns));

    /// <summary>Unique index</summary>
    public static string AdminUnique => Get(nameof(AdminUnique));

    /// <summary>Add column</summary>
    public static string AdminAddColumn => Get(nameof(AdminAddColumn));

    /// <summary>Remove</summary>
    public static string AdminRemoveColumn => Get(nameof(AdminRemoveColumn));

    /// <summary>Column</summary>
    public static string AdminColumnName => Get(nameof(AdminColumnName));

    /// <summary>Primary key</summary>
    public static string AdminColumnPk => Get(nameof(AdminColumnPk));

    /// <summary>Not null</summary>
    public static string AdminColumnNotNull => Get(nameof(AdminColumnNotNull));

    /// <summary>Length</summary>
    public static string AdminColumnLength => Get(nameof(AdminColumnLength));

    /// <summary>Show script</summary>
    public static string AdminPreview => Get(nameof(AdminPreview));

    /// <summary>Script that will run</summary>
    public static string AdminScriptTitle => Get(nameof(AdminScriptTitle));

    /// <summary>Run</summary>
    public static string AdminRun => Get(nameof(AdminRun));

    /// <summary>Cancel</summary>
    public static string AdminCancel => Get(nameof(AdminCancel));

    /// <summary>Action completed.</summary>
    public static string AdminDone => Get(nameof(AdminDone));

    /// <summary>The script changed or the confirmation expired; check the script again.</summary>
    public static string AdminExpired => Get(nameof(AdminExpired));

    /// <summary>The connection is read-only: this action cannot run.</summary>
    public static string AdminBlocked => Get(nameof(AdminBlocked));

    /// <summary>Failed: {0}</summary>
    public static string AdminFailed => Get(nameof(AdminFailed));

    /// <summary>The server refused the operation for lack of permission: {0}</summary>
    public static string AdminErrPermission => Get(nameof(AdminErrPermission));

    /// <summary>Other objects depend on it: {0}</summary>
    public static string AdminErrDependency => Get(nameof(AdminErrDependency));

    /// <summary>The object already exists: {0}</summary>
    public static string AdminErrExists => Get(nameof(AdminErrExists));

    /// <summary>The object does not exist (or is not visible to this user): {0}</summary>
    public static string AdminErrNotFound => Get(nameof(AdminErrNotFound));

    /// <summary>This action is not supported by this database: {0}</summary>
    public static string AdminErrUnsupported => Get(nameof(AdminErrUnsupported));

    /// <summary>SQLite has no TRUNCATE: rows are removed with DELETE (triggers fire and AUTOINCREMENT counters do not restart).</summary>
    public static string AdminNoteSqliteTruncate => Get(nameof(AdminNoteSqliteTruncate));

    /// <summary>The database has no TRUNCATE: rows are removed with DELETE (triggers fire).</summary>
    public static string AdminNoteTruncateIsDelete => Get(nameof(AdminNoteTruncateIsDelete));

    /// <summary>This database commits the statement at once: it cannot be undone.</summary>
    public static string AdminNoteImplicitCommit => Get(nameof(AdminNoteImplicitCommit));

    /// <summary>The tool does not update views, procedures or other objects that use the table.</summary>
    public static string AdminNoteRenameDependents => Get(nameof(AdminNoteRenameDependents));

    /// <summary>In PostgreSQL a quoted name with capitals becomes case sensitive.</summary>
    public static string AdminNoteCaseSensitive => Get(nameof(AdminNoteCaseSensitive));

    /// <summary>This database does not keep the zone offset: the column will be DATETIME(6).</summary>
    public static string AdminNoteNoOffset => Get(nameof(AdminNoteNoOffset));

    /// <summary>Import file</summary>
    public static string ImportButton => Get(nameof(ImportButton));

    /// <summary>The first row is the header</summary>
    public static string ImportHasHeader => Get(nameof(ImportHasHeader));

    /// <summary>Latin-1 encoding (instead of UTF-8)</summary>
    public static string ImportLatin1 => Get(nameof(ImportLatin1));

    /// <summary>An empty field in a text column becomes NULL</summary>
    public static string ImportEmptyNull => Get(nameof(ImportEmptyNull));

    /// <summary>Sheet</summary>
    public static string ImportSheet => Get(nameof(ImportSheet));

    /// <summary>Preview (first rows)</summary>
    public static string ImportPreviewTitle => Get(nameof(ImportPreviewTitle));

    /// <summary>Mapping: table column ← file column</summary>
    public static string ImportMappingTitle => Get(nameof(ImportMappingTitle));

    /// <summary>(do not import)</summary>
    public static string ImportNotMapped => Get(nameof(ImportNotMapped));

    /// <summary>type cannot be imported</summary>
    public static string ImportNotMappable => Get(nameof(ImportNotMappable));

    /// <summary>primary key</summary>
    public static string ImportPrimaryKey => Get(nameof(ImportPrimaryKey));

    /// <summary>Analyze</summary>
    public static string ImportAnalyze => Get(nameof(ImportAnalyze));

    /// <summary>Cancel</summary>
    public static string ImportCancel => Get(nameof(ImportCancel));

    /// <summary>Data files (CSV, TSV, JSON, JSONL, XLSX)</summary>
    public static string ImportFilterAll => Get(nameof(ImportFilterAll));

    /// <summary>Unrecognized format by extension (use .csv, .tsv, .json, .jsonl or .xlsx).</summary>
    public static string ImportFormatUnknown => Get(nameof(ImportFormatUnknown));

    /// <summary>Analyzing… {0} rows read.</summary>
    public static string ImportAnalyzing => Get(nameof(ImportAnalyzing));

    /// <summary>Importing… {0} rows.</summary>
    public static string ImportRunning => Get(nameof(ImportRunning));

    /// <summary>Import cancelled; nothing was changed.</summary>
    public static string ImportCancelled => Get(nameof(ImportCancelled));

    /// <summary>{0} rows read: {1} valid, {2} with errors{3}.</summary>
    public static string ImportSummary => Get(nameof(ImportSummary));

    /// <summary> (reading limited to the row maximum)</summary>
    public static string ImportTruncated => Get(nameof(ImportTruncated));

    /// <summary>Columns that take their default: {0}.</summary>
    public static string ImportDefaults => Get(nameof(ImportDefaults));

    /// <summary>{0}: {1} in {2} row(s) (from line {3})</summary>
    public static string ImportErrorLine => Get(nameof(ImportErrorLine));

    /// <summary>{0} row(s) inserted, {1} skipped.</summary>
    public static string ImportDone => Get(nameof(ImportDone));

    /// <summary>Import failed: {0}</summary>
    public static string ImportFailed => Get(nameof(ImportFailed));

    /// <summary>Import failed (line {0}): {1}</summary>
    public static string ImportFailedLine => Get(nameof(ImportFailedLine));

    /// <summary>{0} row(s) already inserted stay.</summary>
    public static string ImportPartial => Get(nameof(ImportPartial));

    /// <summary>Edit row</summary>
    public static string EditEditRow => Get(nameof(EditEditRow));

    /// <summary>New row</summary>
    public static string EditNewRow => Get(nameof(EditNewRow));

    /// <summary>Delete row</summary>
    public static string EditDeleteRow => Get(nameof(EditDeleteRow));

    /// <summary>Save changes ({0})</summary>
    public static string EditSave => Get(nameof(EditSave));

    /// <summary>Cancel edit</summary>
    public static string EditCancel => Get(nameof(EditCancel));

    /// <summary>NULL</summary>
    public static string EditSetNull => Get(nameof(EditSetNull));

    /// <summary>Remove</summary>
    public static string EditRemove => Get(nameof(EditRemove));

    /// <summary>Pending changes</summary>
    public static string EditPendingTitle => Get(nameof(EditPendingTitle));

    /// <summary>This table has no primary key: the data is read-only.</summary>
    public static string EditNoKey => Get(nameof(EditNoKey));

    /// <summary>Views are read-only.</summary>
    public static string EditNotTable => Get(nameof(EditNotTable));

    /// <summary>The connection is read-only.</summary>
    public static string EditReadOnlyProfile => Get(nameof(EditReadOnlyProfile));

    /// <summary>Save or discard the pending changes before continuing.</summary>
    public static string EditSaveOrDiscard => Get(nameof(EditSaveOrDiscard));

    /// <summary>No cell was changed.</summary>
    public static string EditNothingChanged => Get(nameof(EditNothingChanged));

    /// <summary>Select a row.</summary>
    public static string EditSelectRow => Get(nameof(EditSelectRow));

    /// <summary>Update row {0}: {1}</summary>
    public static string EditSummaryUpdate => Get(nameof(EditSummaryUpdate));

    /// <summary>Insert row: {0}</summary>
    public static string EditSummaryInsert => Get(nameof(EditSummaryInsert));

    /// <summary>{0} change(s) applied.</summary>
    public static string EditApplied => Get(nameof(EditApplied));

    /// <summary>Save failed: {0}</summary>
    public static string EditFailed => Get(nameof(EditFailed));

    /// <summary>Change {0} failed: {1}</summary>
    public static string EditFailedAt => Get(nameof(EditFailedAt));

    /// <summary>This connection cannot undo: what was already applied stays.</summary>
    public static string EditNoTransaction => Get(nameof(EditNoTransaction));

    /// <summary>type not editable</summary>
    public static string EditNotEditable => Get(nameof(EditNotEditable));

    /// <summary>Numbers and dates in ISO format (1234.50, 2026-12-20T08:30:00). In a new row an empty field uses the column default.</summary>
    public static string EditFieldHint => Get(nameof(EditFieldHint));

    /// <summary>Excel (XLSX)</summary>
    public static string ExportFilterXlsx => Get(nameof(ExportFilterXlsx));

    /// <summary>Header</summary>
    public static string ExportHeader => Get(nameof(ExportHeader));

    /// <summary>UTF-8 BOM (Excel)</summary>
    public static string ExportBom => Get(nameof(ExportBom));

    /// <summary>Protect formulas</summary>
    public static string ExportProtect => Get(nameof(ExportProtect));

    /// <summary>Cancel export</summary>
    public static string ExportCancel => Get(nameof(ExportCancel));

    /// <summary>Exporting... {0} rows</summary>
    public static string ExportRunning => Get(nameof(ExportRunning));

    /// <summary>{0} rows exported ({1} KiB).</summary>
    public static string ExportDone => Get(nameof(ExportDone));

    /// <summary>Export limited to {0} rows.</summary>
    public static string ExportDoneTruncated => Get(nameof(ExportDoneTruncated));

    /// <summary>{0} conversion warning(s): {1}.</summary>
    public static string ExportWarnings => Get(nameof(ExportWarnings));

    /// <summary>Export failed: {0}</summary>
    public static string ExportFailed => Get(nameof(ExportFailed));

    /// <summary>Export cancelled.</summary>
    public static string ExportCancelled => Get(nameof(ExportCancelled));

    /// <summary>CSV (comma separated)</summary>
    public static string ExportFilterCsv => Get(nameof(ExportFilterCsv));

    /// <summary>TSV (tab separated)</summary>
    public static string ExportFilterTsv => Get(nameof(ExportFilterTsv));

    /// <summary>JSON</summary>
    public static string ExportFilterJson => Get(nameof(ExportFilterJson));

    /// <summary>JSON Lines (one object per line)</summary>
    public static string ExportFilterJsonLines => Get(nameof(ExportFilterJsonLines));

    /// <summary>SQL script (INSERT)</summary>
    public static string ExportFilterInsert => Get(nameof(ExportFilterInsert));

    /// <summary>Page {0}</summary>
    public static string BrowsePage => Get(nameof(BrowsePage));

    /// <summary>{0} rows on this page</summary>
    public static string BrowseRows => Get(nameof(BrowseRows));

    /// <summary>Could not open the data: {0}</summary>
    public static string BrowseFailed => Get(nameof(BrowseFailed));

    /// <summary>Read cancelled.</summary>
    public static string BrowseCancelled => Get(nameof(BrowseCancelled));

    /// <summary>No primary key and no sort: the row order is up to the server and may change between pages.</summary>
    public static string BrowseNoOrder => Get(nameof(BrowseNoOrder));

    /// <summary>equals</summary>
    public static string BrowseOpEquals => Get(nameof(BrowseOpEquals));

    /// <summary>is not</summary>
    public static string BrowseOpNotEquals => Get(nameof(BrowseOpNotEquals));

    /// <summary>contains</summary>
    public static string BrowseOpContains => Get(nameof(BrowseOpContains));

    /// <summary>starts with</summary>
    public static string BrowseOpStartsWith => Get(nameof(BrowseOpStartsWith));

    /// <summary>less than</summary>
    public static string BrowseOpLess => Get(nameof(BrowseOpLess));

    /// <summary>at most</summary>
    public static string BrowseOpLessOrEqual => Get(nameof(BrowseOpLessOrEqual));

    /// <summary>greater than</summary>
    public static string BrowseOpGreater => Get(nameof(BrowseOpGreater));

    /// <summary>at least</summary>
    public static string BrowseOpGreaterOrEqual => Get(nameof(BrowseOpGreaterOrEqual));

    /// <summary>is null</summary>
    public static string BrowseOpIsNull => Get(nameof(BrowseOpIsNull));

    /// <summary>is not null</summary>
    public static string BrowseOpIsNotNull => Get(nameof(BrowseOpIsNotNull));

    /// <summary>Model</summary>
    public static string NavModel => Get(nameof(NavModel));

    /// <summary>Read the structure of the database of an open connection (tables, columns, keys, indexes) and keep it in a model file, or open a saved model. Nothing is changed in the database.</summary>
    public static string ModelIntro => Get(nameof(ModelIntro));

    /// <summary>Open connection</summary>
    public static string ModelConnection => Get(nameof(ModelConnection));

    /// <summary>Schema (optional)</summary>
    public static string ModelSchemaFilter => Get(nameof(ModelSchemaFilter));

    /// <summary>Read structure</summary>
    public static string ModelRead => Get(nameof(ModelRead));

    /// <summary>Save model...</summary>
    public static string ModelSave => Get(nameof(ModelSave));

    /// <summary>Open model...</summary>
    public static string ModelOpen => Get(nameof(ModelOpen));

    /// <summary>Reading the structure...</summary>
    public static string ModelReading => Get(nameof(ModelReading));

    /// <summary>{0} tables read from {1}.</summary>
    public static string ModelReadDone => Get(nameof(ModelReadDone));

    /// <summary>Model saved to {0}.</summary>
    public static string ModelSaved => Get(nameof(ModelSaved));

    /// <summary>Model opened from {0}: {1} tables.</summary>
    public static string ModelOpened => Get(nameof(ModelOpened));

    /// <summary>Read the structure of an open connection or open a model file.</summary>
    public static string ModelEmpty => Get(nameof(ModelEmpty));

    /// <summary>Open a connection in Connections to read its structure.</summary>
    public static string ModelNoConnection => Get(nameof(ModelNoConnection));

    /// <summary>Dialect {0} · version {1} · database {2}</summary>
    public static string ModelSummary => Get(nameof(ModelSummary));

    /// <summary>Reading warnings</summary>
    public static string ModelWarnings => Get(nameof(ModelWarnings));

    /// <summary>{0} columns</summary>
    public static string ModelColumnCount => Get(nameof(ModelColumnCount));

    /// <summary>Primary key</summary>
    public static string ModelPrimaryKey => Get(nameof(ModelPrimaryKey));

    /// <summary>Unique key</summary>
    public static string ModelUniqueKey => Get(nameof(ModelUniqueKey));

    /// <summary>Foreign key</summary>
    public static string ModelForeignKey => Get(nameof(ModelForeignKey));

    /// <summary>Index</summary>
    public static string ModelIndex => Get(nameof(ModelIndex));

    /// <summary>Unique index</summary>
    public static string ModelUniqueIndex => Get(nameof(ModelUniqueIndex));

    /// <summary>Check constraint</summary>
    public static string ModelCheck => Get(nameof(ModelCheck));

    /// <summary>NOT NULL</summary>
    public static string ModelNotNull => Get(nameof(ModelNotNull));

    /// <summary>generated by the database</summary>
    public static string ModelIdentity => Get(nameof(ModelIdentity));

    /// <summary>default {0}</summary>
    public static string ModelDefault => Get(nameof(ModelDefault));

    /// <summary>My Data Administrator models</summary>
    public static string ModelFileType => Get(nameof(ModelFileType));

    /// <summary>Structure</summary>
    public static string ModelTree => Get(nameof(ModelTree));

    /// <summary>Generate DDL for</summary>
    public static string ModelScriptTarget => Get(nameof(ModelScriptTarget));

    /// <summary>Generate DDL</summary>
    public static string ModelScriptGenerate => Get(nameof(ModelScriptGenerate));

    /// <summary>DDL preview (nothing is run)</summary>
    public static string ModelScriptTitle => Get(nameof(ModelScriptTitle));

    /// <summary>{0} statements generated for {1}.</summary>
    public static string ModelScriptDone => Get(nameof(ModelScriptDone));

    /// <summary>{0} statements generated, but {1} incompatibilities prevent applying them as they are.</summary>
    public static string ModelScriptBlocked => Get(nameof(ModelScriptBlocked));

    /// <summary>Incompatible</summary>
    public static string ModelScriptIncompatible => Get(nameof(ModelScriptIncompatible));

    /// <summary>Warning</summary>
    public static string ModelScriptWarning => Get(nameof(ModelScriptWarning));

    /// <summary>DDL notes</summary>
    public static string ModelScriptNotes => Get(nameof(ModelScriptNotes));

    /// <summary>The text of a code of the batch transfer (ADR-MDA-073), or <paramref name="fallback"/> without one.</summary>
    public static string Batch(string code, string fallback) => Manager.GetString("Batch_" + code.Replace('.', '_'), Culture) ?? fallback;

    /// <summary>Formats a localized string with the current culture.</summary>
    public static string Format(string format, params object?[] args) =>
        string.Format(Culture ?? CultureInfo.CurrentCulture, format, args);

    /// <summary>UI text NavCompare.</summary>
    public static string NavCompare => Get(nameof(NavCompare));

    /// <summary>UI text CompareIntro.</summary>
    public static string CompareIntro => Get(nameof(CompareIntro));

    /// <summary>UI text CompareDesired.</summary>
    public static string CompareDesired => Get(nameof(CompareDesired));

    /// <summary>UI text CompareCurrent.</summary>
    public static string CompareCurrent => Get(nameof(CompareCurrent));

    /// <summary>UI text CompareOpenModel.</summary>
    public static string CompareOpenModel => Get(nameof(CompareOpenModel));

    /// <summary>UI text CompareRun.</summary>
    public static string CompareRun => Get(nameof(CompareRun));

    /// <summary>UI text CompareNoSource.</summary>
    public static string CompareNoSource => Get(nameof(CompareNoSource));

    /// <summary>UI text CompareReading.</summary>
    public static string CompareReading => Get(nameof(CompareReading));

    /// <summary>UI text CompareDifferences.</summary>
    public static string CompareDifferences => Get(nameof(CompareDifferences));

    /// <summary>UI text CompareIncompatibilities.</summary>
    public static string CompareIncompatibilities => Get(nameof(CompareIncompatibilities));

    /// <summary>UI text CompareNotVerifiable.</summary>
    public static string CompareNotVerifiable => Get(nameof(CompareNotVerifiable));

    /// <summary>UI text CompareDestructive.</summary>
    public static string CompareDestructive => Get(nameof(CompareDestructive));

    /// <summary>UI text CompareNoChanges.</summary>
    public static string CompareNoChanges => Get(nameof(CompareNoChanges));

    /// <summary>UI text CompareDone.</summary>
    public static string CompareDone => Get(nameof(CompareDone));

    /// <summary>UI text CompareScriptTitle.</summary>
    public static string CompareScriptTitle => Get(nameof(CompareScriptTitle));

    /// <summary>UI text CompareResults.</summary>
    public static string CompareResults => Get(nameof(CompareResults));

    /// <summary>UI text CompareApply.</summary>
    public static string CompareApply => Get(nameof(CompareApply));

    /// <summary>UI text CompareAskConfirm.</summary>
    public static string CompareAskConfirm => Get(nameof(CompareAskConfirm));

    /// <summary>UI text CompareConfirm.</summary>
    public static string CompareConfirm => Get(nameof(CompareConfirm));

    /// <summary>UI text CompareConfirmProduction.</summary>
    public static string CompareConfirmProduction => Get(nameof(CompareConfirmProduction));

    /// <summary>UI text CompareConfirmButton.</summary>
    public static string CompareConfirmButton => Get(nameof(CompareConfirmButton));

    /// <summary>UI text CompareCancelButton.</summary>
    public static string CompareCancelButton => Get(nameof(CompareCancelButton));

    /// <summary>UI text CompareCancelled.</summary>
    public static string CompareCancelled => Get(nameof(CompareCancelled));

    /// <summary>UI text CompareApplying.</summary>
    public static string CompareApplying => Get(nameof(CompareApplying));

    /// <summary>UI text CompareReadOnly.</summary>
    public static string CompareReadOnly => Get(nameof(CompareReadOnly));

    /// <summary>UI text CompareIncompatible.</summary>
    public static string CompareIncompatible => Get(nameof(CompareIncompatible));

    /// <summary>UI text CompareApplied.</summary>
    public static string CompareApplied => Get(nameof(CompareApplied));

    /// <summary>UI text CompareChanged.</summary>
    public static string CompareChanged => Get(nameof(CompareChanged));

    /// <summary>UI text CompareRolledBack.</summary>
    public static string CompareRolledBack => Get(nameof(CompareRolledBack));

    /// <summary>UI text ComparePartial.</summary>
    public static string ComparePartial => Get(nameof(ComparePartial));

    /// <summary>UI text CompareFailedFirst.</summary>
    public static string CompareFailedFirst => Get(nameof(CompareFailedFirst));

    /// <summary>UI text CompareHistory.</summary>
    public static string CompareHistory => Get(nameof(CompareHistory));

    /// <summary>UI text CompareHistoryLine.</summary>
    public static string CompareHistoryLine => Get(nameof(CompareHistoryLine));

    /// <summary>UI text MigrationApplied.</summary>
    public static string MigrationApplied => Get(nameof(MigrationApplied));

    /// <summary>UI text MigrationPartiallyApplied.</summary>
    public static string MigrationPartiallyApplied => Get(nameof(MigrationPartiallyApplied));

    /// <summary>UI text MigrationRolledBack.</summary>
    public static string MigrationRolledBack => Get(nameof(MigrationRolledBack));

    /// <summary>UI text MigrationFailed.</summary>
    public static string MigrationFailed => Get(nameof(MigrationFailed));

    /// <summary>UI text MigrationCancelled.</summary>
    public static string MigrationCancelled => Get(nameof(MigrationCancelled));

    /// <summary>UI text NavTransfer.</summary>
    public static string NavTransfer => Get(nameof(NavTransfer));

    /// <summary>UI text TransferIntro.</summary>
    public static string TransferIntro => Get(nameof(TransferIntro));

    /// <summary>UI text TransferSource.</summary>
    public static string TransferSource => Get(nameof(TransferSource));

    /// <summary>UI text TransferTarget.</summary>
    public static string TransferTarget => Get(nameof(TransferTarget));

    /// <summary>UI text TransferSourceTable.</summary>
    public static string TransferSourceTable => Get(nameof(TransferSourceTable));

    /// <summary>UI text TransferTargetTable.</summary>
    public static string TransferTargetTable => Get(nameof(TransferTargetTable));

    /// <summary>UI text TransferAnalyze.</summary>
    public static string TransferAnalyze => Get(nameof(TransferAnalyze));

    /// <summary>UI text TransferNeedTwo.</summary>
    public static string TransferNeedTwo => Get(nameof(TransferNeedTwo));

    /// <summary>UI text TransferAnalyzing.</summary>
    public static string TransferAnalyzing => Get(nameof(TransferAnalyzing));

    /// <summary>UI text TransferAskConfirm.</summary>
    public static string TransferAskConfirm => Get(nameof(TransferAskConfirm));

    /// <summary>UI text TransferConfirmButton.</summary>
    public static string TransferConfirmButton => Get(nameof(TransferConfirmButton));

    /// <summary>UI text TransferRunning.</summary>
    public static string TransferRunning => Get(nameof(TransferRunning));

    /// <summary>UI text TransferProgress.</summary>
    public static string TransferProgress => Get(nameof(TransferProgress));

    /// <summary>UI text TransferCancelled.</summary>
    public static string TransferCancelled => Get(nameof(TransferCancelled));

    /// <summary>UI text TransferDone.</summary>
    public static string TransferDone => Get(nameof(TransferDone));

    /// <summary>UI text TransferFailedRolledBack.</summary>
    public static string TransferFailedRolledBack => Get(nameof(TransferFailedRolledBack));

    /// <summary>UI text TransferFailedPartial.</summary>
    public static string TransferFailedPartial => Get(nameof(TransferFailedPartial));

    /// <summary>UI text TransferSummaryRows.</summary>
    public static string TransferSummaryRows => Get(nameof(TransferSummaryRows));

    /// <summary>UI text TransferSummaryMapping.</summary>
    public static string TransferSummaryMapping => Get(nameof(TransferSummaryMapping));

    /// <summary>UI text TransferSummaryTransaction.</summary>
    public static string TransferSummaryTransaction => Get(nameof(TransferSummaryTransaction));

    /// <summary>UI text TransferSummaryNoTransaction.</summary>
    public static string TransferSummaryNoTransaction => Get(nameof(TransferSummaryNoTransaction));

    /// <summary>UI text TransferSummaryUnmappedTarget.</summary>
    public static string TransferSummaryUnmappedTarget => Get(nameof(TransferSummaryUnmappedTarget));

    /// <summary>UI text TransferSummaryUnmappedSource.</summary>
    public static string TransferSummaryUnmappedSource => Get(nameof(TransferSummaryUnmappedSource));

    /// <summary>UI text TransferSummaryProduction.</summary>
    public static string TransferSummaryProduction => Get(nameof(TransferSummaryProduction));

    /// <summary>UI text ModelDiagram.</summary>
    public static string ModelDiagram => Get(nameof(ModelDiagram));

    /// <summary>UI text ModelDiagramHint.</summary>
    public static string ModelDiagramHint => Get(nameof(ModelDiagramHint));

    /// <summary>UI text ModelExportPng.</summary>
    public static string ModelExportPng => Get(nameof(ModelExportPng));

    /// <summary>UI text ModelExportSvg.</summary>
    public static string ModelExportSvg => Get(nameof(ModelExportSvg));

    /// <summary>UI text ModelExportPdf.</summary>
    public static string ModelExportPdf => Get(nameof(ModelExportPdf));

    /// <summary>UI text ModelDiagramSaved.</summary>
    public static string ModelDiagramSaved => Get(nameof(ModelDiagramSaved));

    /// <summary>UI text ConnectionsNewSession.</summary>
    public static string ConnectionsNewSession => Get(nameof(ConnectionsNewSession));

    /// <summary>UI text ConnectionsAlreadyOpen.</summary>
    public static string ConnectionsAlreadyOpen => Get(nameof(ConnectionsAlreadyOpen));

    /// <summary>Arquivo</summary>
    public static string MenuFile => Get(nameof(MenuFile));

    /// <summary>Editar</summary>
    public static string MenuEdit => Get(nameof(MenuEdit));

    /// <summary>Navegar</summary>
    public static string MenuNavigate => Get(nameof(MenuNavigate));

    /// <summary>Editor SQL</summary>
    public static string MenuSql => Get(nameof(MenuSql));

    /// <summary>Banco de Dados</summary>
    public static string MenuDatabase => Get(nameof(MenuDatabase));

    /// <summary>Janela</summary>
    public static string MenuWindow => Get(nameof(MenuWindow));

    /// <summary>Ajuda</summary>
    public static string MenuHelp => Get(nameof(MenuHelp));

    /// <summary>Nova conexão…</summary>
    public static string MenuNewConnection => Get(nameof(MenuNewConnection));

    /// <summary>Novo script SQL</summary>
    public static string MenuNewScript => Get(nameof(MenuNewScript));

    /// <summary>Abrir script…</summary>
    public static string MenuOpenScript => Get(nameof(MenuOpenScript));

    /// <summary>Salvar</summary>
    public static string MenuSave => Get(nameof(MenuSave));

    /// <summary>Salvar como…</summary>
    public static string MenuSaveAs => Get(nameof(MenuSaveAs));

    /// <summary>Fechar aba</summary>
    public static string MenuCloseTab => Get(nameof(MenuCloseTab));

    /// <summary>Atualizar</summary>
    public static string MenuRefresh => Get(nameof(MenuRefresh));

    /// <summary>Importar dados…</summary>
    public static string MenuImport => Get(nameof(MenuImport));

    /// <summary>Exportar dados…</summary>
    public static string MenuExport => Get(nameof(MenuExport));

    /// <summary>Preferências</summary>
    public static string MenuPreferences => Get(nameof(MenuPreferences));

    /// <summary>Sair</summary>
    public static string MenuExit => Get(nameof(MenuExit));

    /// <summary>Desfazer</summary>
    public static string MenuUndo => Get(nameof(MenuUndo));

    /// <summary>Refazer</summary>
    public static string MenuRedo => Get(nameof(MenuRedo));

    /// <summary>Recortar</summary>
    public static string MenuCut => Get(nameof(MenuCut));

    /// <summary>Copiar</summary>
    public static string MenuCopy => Get(nameof(MenuCopy));

    /// <summary>Colar</summary>
    public static string MenuPaste => Get(nameof(MenuPaste));

    /// <summary>Selecionar tudo</summary>
    public static string MenuSelectAll => Get(nameof(MenuSelectAll));

    /// <summary>Retroceder</summary>
    public static string MenuBack => Get(nameof(MenuBack));

    /// <summary>Avançar</summary>
    public static string MenuForward => Get(nameof(MenuForward));

    /// <summary>Ir para</summary>
    public static string MenuGoTo => Get(nameof(MenuGoTo));

    /// <summary>Executar</summary>
    public static string MenuExecute => Get(nameof(MenuExecute));

    /// <summary>Executar script</summary>
    public static string MenuExecuteScript => Get(nameof(MenuExecuteScript));

    /// <summary>Cancelar execução</summary>
    public static string MenuCancelExecution => Get(nameof(MenuCancelExecution));

    /// <summary>Próxima aba do editor</summary>
    public static string MenuNextTab => Get(nameof(MenuNextTab));

    /// <summary>Aba anterior do editor</summary>
    public static string MenuPreviousTab => Get(nameof(MenuPreviousTab));

    /// <summary>Conectar…</summary>
    public static string MenuConnect => Get(nameof(MenuConnect));

    /// <summary>Desconectar</summary>
    public static string MenuDisconnect => Get(nameof(MenuDisconnect));

    /// <summary>Painel de navegação</summary>
    public static string MenuShowNavigator => Get(nameof(MenuShowNavigator));

    /// <summary>Barras de ferramentas</summary>
    public static string MenuShowToolbar => Get(nameof(MenuShowToolbar));

    /// <summary>Remover todos os filtros</summary>
    public static string FilterRemoveAll => Get(nameof(FilterRemoveAll));

    /// <summary>Personalizar filtros</summary>
    public static string FilterCustomize => Get(nameof(FilterCustomize));

    /// <summary>Ordenação e filtro do resultado</summary>
    public static string FilterTitle => Get(nameof(FilterTitle));

    /// <summary>Buscar coluna por nome</summary>
    public static string FilterSearch => Get(nameof(FilterSearch));

    /// <summary>Nome</summary>
    public static string FilterColName => Get(nameof(FilterColName));

    /// <summary>Visível</summary>
    public static string FilterColVisible => Get(nameof(FilterColVisible));

    /// <summary>Fixada</summary>
    public static string FilterColPinned => Get(nameof(FilterColPinned));

    /// <summary>Ordem</summary>
    public static string FilterColOrder => Get(nameof(FilterColOrder));

    /// <summary>Critério</summary>
    public static string FilterColCriterion => Get(nameof(FilterColCriterion));

    /// <summary>Valor</summary>
    public static string FilterColValue => Get(nameof(FilterColValue));

    /// <summary>Aplicar</summary>
    public static string FilterApply => Get(nameof(FilterApply));

    /// <summary>Crescente</summary>
    public static string FilterOrderAscending => Get(nameof(FilterOrderAscending));

    /// <summary>Decrescente</summary>
    public static string FilterOrderDescending => Get(nameof(FilterOrderDescending));

    /// <summary>O filtro é aplicado pelo banco de dados, à tabela inteira.</summary>
    public static string FilterScopeServer => Get(nameof(FilterScopeServer));

    /// <summary>O filtro vale só para as linhas já carregadas; o comando não é executado de novo.</summary>
    public static string FilterScopeLoaded => Get(nameof(FilterScopeLoaded));

    /// <summary>Atualizar</summary>
    public static string GridRefresh => Get(nameof(GridRefresh));

    /// <summary>Salvar</summary>
    public static string GridSave => Get(nameof(GridSave));

    /// <summary>Cancelar</summary>
    public static string GridCancel => Get(nameof(GridCancel));

    /// <summary>Editar célula</summary>
    public static string GridEditCell => Get(nameof(GridEditCell));

    /// <summary>Adicionar linha</summary>
    public static string GridAddRow => Get(nameof(GridAddRow));

    /// <summary>Duplicar linha</summary>
    public static string GridDuplicateRow => Get(nameof(GridDuplicateRow));

    /// <summary>Excluir linha</summary>
    public static string GridDeleteRow => Get(nameof(GridDeleteRow));

    /// <summary>Primeira linha</summary>
    public static string GridFirstRow => Get(nameof(GridFirstRow));

    /// <summary>Linha anterior</summary>
    public static string GridPreviousRow => Get(nameof(GridPreviousRow));

    /// <summary>Próxima linha</summary>
    public static string GridNextRow => Get(nameof(GridNextRow));

    /// <summary>Última linha</summary>
    public static string GridLastRow => Get(nameof(GridLastRow));

    /// <summary>Exportar dados</summary>
    public static string GridExport => Get(nameof(GridExport));

    /// <summary>Tamanho do conjunto de resultados</summary>
    public static string GridResultSize => Get(nameof(GridResultSize));

    /// <summary>Selecione uma célula para ver/editar o valor</summary>
    public static string ValueHint => Get(nameof(ValueHint));

    /// <summary>Definir NULL</summary>
    public static string ValueSetNull => Get(nameof(ValueSetNull));

    /// <summary>Desfazer</summary>
    public static string ValueRevert => Get(nameof(ValueRevert));

    /// <summary>Editar o valor da célula</summary>
    public static string ShortcutEditCell => Get(nameof(ShortcutEditCell));

    /// <summary>Lendo os dados</summary>
    public static string ProgressLoading => Get(nameof(ProgressLoading));

    /// <summary>Exportando</summary>
    public static string ProgressExporting => Get(nameof(ProgressExporting));

    /// <summary>Texto MetricsSummary.</summary>
    public static string MetricsSummary => Get(nameof(MetricsSummary));

    /// <summary>Texto MetricsHelpConnections.</summary>
    public static string MetricsHelpConnections => Get(nameof(MetricsHelpConnections));

    /// <summary>Texto MetricsHelpActiveSessions.</summary>
    public static string MetricsHelpActiveSessions => Get(nameof(MetricsHelpActiveSessions));

    /// <summary>Texto MetricsHelpTransactions.</summary>
    public static string MetricsHelpTransactions => Get(nameof(MetricsHelpTransactions));

    /// <summary>Texto MetricsHelpCache.</summary>
    public static string MetricsHelpCache => Get(nameof(MetricsHelpCache));

    /// <summary>Texto MetricsHelpSize.</summary>
    public static string MetricsHelpSize => Get(nameof(MetricsHelpSize));

    /// <summary>Texto MenuGenerateUuid.</summary>
    public static string MenuGenerateUuid => Get(nameof(MenuGenerateUuid));

    /// <summary>Texto UuidCopied.</summary>
    public static string UuidCopied => Get(nameof(UuidCopied));

    /// <summary>Texto MessageTitle.</summary>
    public static string MessageTitle => Get(nameof(MessageTitle));

    /// <summary>Texto MessageErrorTitle.</summary>
    public static string MessageErrorTitle => Get(nameof(MessageErrorTitle));

    /// <summary>Texto AiKindDeepSeek.</summary>
    public static string AiKindDeepSeek => Get(nameof(AiKindDeepSeek));

    /// <summary>Texto AiKindGemini.</summary>
    public static string AiKindGemini => Get(nameof(AiKindGemini));

    /// <summary>Texto AiKindMistral.</summary>
    public static string AiKindMistral => Get(nameof(AiKindMistral));

    /// <summary>Texto AiEndpointFixedNote.</summary>
    public static string AiEndpointFixedNote => Get(nameof(AiEndpointFixedNote));

    /// <summary>Texto AiEndpointLocalNote.</summary>
    public static string AiEndpointLocalNote => Get(nameof(AiEndpointLocalNote));

    /// <summary>Barra de status</summary>
    public static string MenuShowStatusBar => Get(nameof(MenuShowStatusBar));

    /// <summary>Tela cheia</summary>
    public static string MenuFullScreen => Get(nameof(MenuFullScreen));

    /// <summary>Manual do usuário</summary>
    public static string MenuUserManual => Get(nameof(MenuUserManual));

    /// <summary>Teclas de atalho</summary>
    public static string MenuShortcuts => Get(nameof(MenuShortcuts));

    /// <summary>Verificar atualizações</summary>
    public static string MenuCheckUpdates => Get(nameof(MenuCheckUpdates));

    /// <summary>UpdateAvailable</summary>
    public static string UpdateAvailable => Get(nameof(UpdateAvailable));

    /// <summary>UpdateCurrentTitle</summary>
    public static string UpdateCurrentTitle => Get(nameof(UpdateCurrentTitle));

    /// <summary>UpdateCurrentText</summary>
    public static string UpdateCurrentText => Get(nameof(UpdateCurrentText));

    /// <summary>UpdateNewTitle</summary>
    public static string UpdateNewTitle => Get(nameof(UpdateNewTitle));

    /// <summary>UpdateNewText</summary>
    public static string UpdateNewText => Get(nameof(UpdateNewText));

    /// <summary>UpdateDownload</summary>
    public static string UpdateDownload => Get(nameof(UpdateDownload));

    /// <summary>UpdateCheckFailed</summary>
    public static string UpdateCheckFailed => Get(nameof(UpdateCheckFailed));

    /// <summary>PrefCheckUpdates</summary>
    public static string PrefCheckUpdates => Get(nameof(PrefCheckUpdates));

    /// <summary>Disponível em uma versão futura.</summary>
    public static string MenuSoon => Get(nameof(MenuSoon));

    /// <summary>Barra de ferramentas principal</summary>
    public static string ToolbarMain => Get(nameof(ToolbarMain));

    /// <summary>Barra de contexto</summary>
    public static string ToolbarContext => Get(nameof(ToolbarContext));

    /// <summary>Barra de status</summary>
    public static string StatusWindow => Get(nameof(StatusWindow));

    /// <summary>Ocultar o painel de conexões</summary>
    public static string NavigatorHide => Get(nameof(NavigatorHide));

    /// <summary>Mostrar o painel de conexões</summary>
    public static string NavigatorShow => Get(nameof(NavigatorShow));

    /// <summary>Sem sessão ativa</summary>
    public static string ContextNoSession => Get(nameof(ContextNoSession));

    /// <summary>Lin {0}, Col {1}</summary>
    public static string StatusPosition => Get(nameof(StatusPosition));

    /// <summary>{0} selecionados</summary>
    public static string StatusSelected => Get(nameof(StatusSelected));

    /// <summary>Pronto</summary>
    public static string StatusReady => Get(nameof(StatusReady));

    /// <summary>Sem editor ativo</summary>
    public static string StatusNoEditor => Get(nameof(StatusNoEditor));

    /// <summary>Fechar aba</summary>
    public static string TabCloseTip => Get(nameof(TabCloseTip));

    /// <summary>Aparência</summary>
    public static string PrefAppearance => Get(nameof(PrefAppearance));

    /// <summary>Tema</summary>
    public static string PrefTheme => Get(nameof(PrefTheme));

    /// <summary>Seguir o sistema</summary>
    public static string PrefThemeSystem => Get(nameof(PrefThemeSystem));

    /// <summary>Claro</summary>
    public static string PrefThemeLight => Get(nameof(PrefThemeLight));

    /// <summary>Escuro</summary>
    public static string PrefThemeDark => Get(nameof(PrefThemeDark));

    /// <summary>Elementos visíveis</summary>
    public static string PrefVisible => Get(nameof(PrefVisible));

    /// <summary>Não foi possível salvar as preferências.</summary>
    public static string PrefSaveFailed => Get(nameof(PrefSaveFailed));

    /// <summary>Preferências</summary>
    public static string NavPreferences => Get(nameof(NavPreferences));

    /// <summary>Sessões</summary>
    public static string NavMonitor => Get(nameof(NavMonitor));

    /// <summary>Quem está conectado ao servidor e quem bloqueia quem, lido das visões do próprio servidor. Encerrar uma sessão sempre pede confirmação e fica na auditoria.</summary>
    public static string MonitorIntro => Get(nameof(MonitorIntro));

    /// <summary>Conexão</summary>
    public static string MonitorConnection => Get(nameof(MonitorConnection));

    /// <summary>Sessões abertas</summary>
    public static string MonitorSessionsTitle => Get(nameof(MonitorSessionsTitle));

    /// <summary>Esperas por bloqueio</summary>
    public static string MonitorLocksTitle => Get(nameof(MonitorLocksTitle));

    /// <summary>Atualizar</summary>
    public static string MonitorRefresh => Get(nameof(MonitorRefresh));

    /// <summary>Encerrar sessão</summary>
    public static string MonitorEnd => Get(nameof(MonitorEnd));

    /// <summary>Encerrar mesmo assim</summary>
    public static string MonitorConfirmEnd => Get(nameof(MonitorConfirmEnd));

    /// <summary>Manter</summary>
    public static string MonitorKeep => Get(nameof(MonitorKeep));

    /// <summary>Encerrar a sessão {0}? O que ela está fazendo será interrompido.</summary>
    public static string MonitorEndPrompt => Get(nameof(MonitorEndPrompt));

    /// <summary>Encerrar a sessão {0} em PRODUÇÃO? O que ela está fazendo será interrompido.</summary>
    public static string MonitorEndPromptProduction => Get(nameof(MonitorEndPromptProduction));

    /// <summary>Sessão {0} encerrada.</summary>
    public static string MonitorEnded => Get(nameof(MonitorEnded));

    /// <summary>Abra uma conexão para ver as sessões do servidor.</summary>
    public static string MonitorNeedConnection => Get(nameof(MonitorNeedConnection));

    /// <summary>Este conector não oferece a visão de sessões.</summary>
    public static string MonitorUnsupported => Get(nameof(MonitorUnsupported));

    /// <summary>Origem: {0} · {1} · lido às {2}</summary>
    public static string MonitorSource => Get(nameof(MonitorSource));

    /// <summary>instantâneo</summary>
    public static string MonitorGranularityInstantaneous => Get(nameof(MonitorGranularityInstantaneous));

    /// <summary>Sessão {0}</summary>
    public static string MonitorLockSession => Get(nameof(MonitorLockSession));

    /// <summary>Transação preparada</summary>
    public static string MonitorLockPrepared => Get(nameof(MonitorLockPrepared));

    /// <summary>Transação distribuída órfã</summary>
    public static string MonitorLockOrphan => Get(nameof(MonitorLockOrphan));

    /// <summary>Transação em recuperação</summary>
    public static string MonitorLockRecovery => Get(nameof(MonitorLockRecovery));

    /// <summary>transação aberta</summary>
    public static string MonitorLockOpenTransaction => Get(nameof(MonitorLockOpenTransaction));

    /// <summary>esperando há {0} s</summary>
    public static string MonitorLockWaiting => Get(nameof(MonitorLockWaiting));

    /// <summary>esperando há cerca de {0} s</summary>
    public static string MonitorLockWaitingAbout => Get(nameof(MonitorLockWaitingAbout));

    /// <summary>bloqueia {0}</summary>
    public static string MonitorLockHolds => Get(nameof(MonitorLockHolds));

    /// <summary>espera circular</summary>
    public static string MonitorLockCycle => Get(nameof(MonitorLockCycle));

    /// <summary>Mostrar como lista</summary>
    public static string MonitorLockAsList => Get(nameof(MonitorLockAsList));

    /// <summary>Atualizar a cada 5 s</summary>
    public static string MonitorAutoRefresh => Get(nameof(MonitorAutoRefresh));

    /// <summary>As travas de metadados não aparecem: o performance_schema está desligado no servidor.</summary>
    public static string MonitorLocksNoMetadata => Get(nameof(MonitorLocksNoMetadata));

    /// <summary>Parte das informações de bloqueio não pôde ser lida (permissão ou versão do servidor).</summary>
    public static string MonitorLocksExtraFailed => Get(nameof(MonitorLocksExtraFailed));

    /// <summary>Há 500 esperas ou mais; a lista foi cortada.</summary>
    public static string MonitorLocksTruncated => Get(nameof(MonitorLocksTruncated));

    /// <summary>Nenhuma sessão está esperando por outra.</summary>
    public static string MonitorNoLocks => Get(nameof(MonitorNoLocks));

    /// <summary>Id</summary>
    public static string MonitorColId => Get(nameof(MonitorColId));

    /// <summary>Usuário</summary>
    public static string MonitorColUser => Get(nameof(MonitorColUser));

    /// <summary>Banco</summary>
    public static string MonitorColDatabase => Get(nameof(MonitorColDatabase));

    /// <summary>Origem</summary>
    public static string MonitorColHost => Get(nameof(MonitorColHost));

    /// <summary>Estado</summary>
    public static string MonitorColState => Get(nameof(MonitorColState));

    /// <summary>Duração (s)</summary>
    public static string MonitorColDuration => Get(nameof(MonitorColDuration));

    /// <summary>Espera</summary>
    public static string MonitorColWait => Get(nameof(MonitorColWait));

    /// <summary>Comando</summary>
    public static string MonitorColQuery => Get(nameof(MonitorColQuery));

    /// <summary>Bloqueada</summary>
    public static string MonitorColBlocked => Get(nameof(MonitorColBlocked));

    /// <summary>Bloqueadora</summary>
    public static string MonitorColBlocking => Get(nameof(MonitorColBlocking));

    /// <summary>Tipo</summary>
    public static string MonitorColLockMode => Get(nameof(MonitorColLockMode));

    /// <summary>Objeto</summary>
    public static string MonitorColObject => Get(nameof(MonitorColObject));

    /// <summary>Monitoramento</summary>
    public static string NavMetrics => Get(nameof(NavMetrics));

    /// <summary>Contadores do servidor ao longo do tempo, coletados a cada 30 segundos enquanto a conexão está aberta e guardados só neste computador por 7 dias.</summary>
    public static string MetricsIntro => Get(nameof(MetricsIntro));

    /// <summary>Período</summary>
    public static string MetricsWindow => Get(nameof(MetricsWindow));

    /// <summary>Últimos 15 minutos</summary>
    public static string MetricsWindow15m => Get(nameof(MetricsWindow15m));

    /// <summary>Última hora</summary>
    public static string MetricsWindow1h => Get(nameof(MetricsWindow1h));

    /// <summary>Últimas 6 horas</summary>
    public static string MetricsWindow6h => Get(nameof(MetricsWindow6h));

    /// <summary>Últimas 24 horas</summary>
    public static string MetricsWindow24h => Get(nameof(MetricsWindow24h));

    /// <summary>Últimos 7 dias</summary>
    public static string MetricsWindow7d => Get(nameof(MetricsWindow7d));

    /// <summary>Coletar agora</summary>
    public static string MetricsCollectNow => Get(nameof(MetricsCollectNow));

    /// <summary>Abra uma conexão para ver as métricas do servidor.</summary>
    public static string MetricsNeedConnection => Get(nameof(MetricsNeedConnection));

    /// <summary>Este conector não oferece métricas do servidor.</summary>
    public static string MetricsUnsupported => Get(nameof(MetricsUnsupported));

    /// <summary>Ainda não há amostras: a primeira coleta acontece em até 30 segundos depois de abrir a conexão (ou use "Coletar agora"). Taxas precisam de duas amostras.</summary>
    public static string MetricsNoSamples => Get(nameof(MetricsNoSamples));

    /// <summary>Conexões abertas</summary>
    public static string MetricsConnections => Get(nameof(MetricsConnections));

    /// <summary>Sessões ativas</summary>
    public static string MetricsActiveSessions => Get(nameof(MetricsActiveSessions));

    /// <summary>Transações por segundo</summary>
    public static string MetricsTransactionsPerSecond => Get(nameof(MetricsTransactionsPerSecond));

    /// <summary>Acerto de cache</summary>
    public static string MetricsCacheHitRatio => Get(nameof(MetricsCacheHitRatio));

    /// <summary>Tamanho dos bancos</summary>
    public static string MetricsDatabaseSize => Get(nameof(MetricsDatabaseSize));

    /// <summary>instantâneo</summary>
    public static string MetricsGranularityInstantaneous => Get(nameof(MetricsGranularityInstantaneous));

    /// <summary>acumulado desde o início do servidor</summary>
    public static string MetricsGranularityCumulative => Get(nameof(MetricsGranularityCumulative));

    /// <summary>taxa entre duas amostras</summary>
    public static string MetricsGranularitySampled => Get(nameof(MetricsGranularitySampled));

    /// <summary>variação {0}</summary>
    public static string MetricsChange => Get(nameof(MetricsChange));

    /// <summary>agora {0}</summary>
    public static string MetricsLatest => Get(nameof(MetricsLatest));

    /// <summary>System information</summary>
    public static string CatalogSystemInfo => Get(nameof(CatalogSystemInfo));

    /// <summary>Administer</summary>
    public static string CatalogAdminister => Get(nameof(CatalogAdminister));

    /// <summary>Tasks</summary>
    public static string CatalogTasks => Get(nameof(CatalogTasks));

    /// <summary>Session manager</summary>
    public static string CatalogSessions => Get(nameof(CatalogSessions));

    /// <summary>Lock manager</summary>
    public static string CatalogLocks => Get(nameof(CatalogLocks));

    /// <summary>Properties</summary>
    public static string CatalogProperties => Get(nameof(CatalogProperties));

    /// <summary>Definition</summary>
    public static string CatalogDefinition => Get(nameof(CatalogDefinition));

    /// <summary>The server gives no definition for this object.</summary>
    public static string CatalogNoDefinition => Get(nameof(CatalogNoDefinition));

    /// <summary>Copy command</summary>
    public static string CatalogCopy => Get(nameof(CatalogCopy));

    /// <summary>The command is only copied</summary>
    public static string CatalogCopyOnly => Get(nameof(CatalogCopyOnly));

    /// <summary>Preview script</summary>
    public static string CatalogPreview => Get(nameof(CatalogPreview));

    /// <summary>Confirm and run</summary>
    public static string CatalogRun => Get(nameof(CatalogRun));

    /// <summary>Close</summary>
    public static string CatalogClose => Get(nameof(CatalogClose));

    /// <summary>Action done.</summary>
    public static string CatalogDone => Get(nameof(CatalogDone));

    /// <summary>The connection is read-only: the action cannot run.</summary>
    public static string CatalogBlocked => Get(nameof(CatalogBlocked));

    /// <summary>Warning: production connection.</summary>
    public static string CatalogProduction => Get(nameof(CatalogProduction));

    /// <summary>This action destroys data or structure.</summary>
    public static string CatalogDestructive => Get(nameof(CatalogDestructive));

    /// <summary>disabled</summary>
    public static string CatalogDisabled => Get(nameof(CatalogDisabled));

    /// <summary>New task...</summary>
    public static string CatalogTaskNew => Get(nameof(CatalogTaskNew));

    /// <summary>Task name</summary>
    public static string CatalogTaskName => Get(nameof(CatalogTaskName));

    /// <summary>Kind</summary>
    public static string CatalogTaskKind => Get(nameof(CatalogTaskKind));

    /// <summary>SQL script</summary>
    public static string CatalogTaskScript => Get(nameof(CatalogTaskScript));

    /// <summary>Backup</summary>
    public static string CatalogTaskBackup => Get(nameof(CatalogTaskBackup));

    /// <summary>Script</summary>
    public static string CatalogTaskText => Get(nameof(CatalogTaskText));

    /// <summary>Backup path</summary>
    public static string CatalogTaskPath => Get(nameof(CatalogTaskPath));

    /// <summary>Open</summary>
    public static string CatalogTaskOpen => Get(nameof(CatalogTaskOpen));

    /// <summary>Delete task</summary>
    public static string CatalogTaskDelete => Get(nameof(CatalogTaskDelete));

    /// <summary>Save task</summary>
    public static string CatalogTaskSave => Get(nameof(CatalogTaskSave));

    /// <summary>Tasks run when you open them. There is no schedule.</summary>
    public static string CatalogTaskHint => Get(nameof(CatalogTaskHint));

    /// <summary>A text of the catalog looked up by name (folder, action, field or column), or the fallback.</summary>
    public static string Catalog(string key, string fallback) => Manager.GetString("Catalog_" + key, Culture) ?? fallback;

    /// <summary>New...</summary>
    public static string CatalogNewMenu => Get(nameof(CatalogNewMenu));

    /// <summary>Group and calculate...</summary>
    public static string AnalysisMenu => Get(nameof(AnalysisMenu));

    /// <summary>Chart...</summary>
    public static string ChartMenu => Get(nameof(ChartMenu));

    /// <summary>Group and calculate the result</summary>
    public static string AnalysisShortcut => Get(nameof(AnalysisShortcut));

    /// <summary>Chart of the result</summary>
    public static string ChartShortcut => Get(nameof(ChartShortcut));

    /// <summary>Group and calculate</summary>
    public static string AnalysisTitle => Get(nameof(AnalysisTitle));

    /// <summary>Calculate over</summary>
    public static string AnalysisScope => Get(nameof(AnalysisScope));

    /// <summary>{0} loaded rows</summary>
    public static string AnalysisScopeLoaded => Get(nameof(AnalysisScopeLoaded));

    /// <summary>{0} selected rows</summary>
    public static string AnalysisScopeSelected => Get(nameof(AnalysisScopeSelected));

    /// <summary>Whole table</summary>
    public static string AnalysisScopeTable => Get(nameof(AnalysisScopeTable));

    /// <summary>Whole query (runs again)</summary>
    public static string AnalysisScopeQuery => Get(nameof(AnalysisScopeQuery));

    /// <summary>Group by ({0})</summary>
    public static string AnalysisGroupLabel => Get(nameof(AnalysisGroupLabel));

    /// <summary>Calculated column</summary>
    public static string AnalysisColumn => Get(nameof(AnalysisColumn));

    /// <summary>Calculations</summary>
    public static string AnalysisFunctions => Get(nameof(AnalysisFunctions));

    /// <summary>Count</summary>
    public static string AggCount => Get(nameof(AggCount));

    /// <summary>Distinct</summary>
    public static string AggDistinct => Get(nameof(AggDistinct));

    /// <summary>Nulls</summary>
    public static string AggNulls => Get(nameof(AggNulls));

    /// <summary>Sum</summary>
    public static string AggSum => Get(nameof(AggSum));

    /// <summary>Average</summary>
    public static string AggAverage => Get(nameof(AggAverage));

    /// <summary>Minimum</summary>
    public static string AggMin => Get(nameof(AggMin));

    /// <summary>Maximum</summary>
    public static string AggMax => Get(nameof(AggMax));

    /// <summary>Rows</summary>
    public static string AggRows => Get(nameof(AggRows));

    /// <summary>{0} of {1}</summary>
    public static string AggColumnTitle => Get(nameof(AggColumnTitle));

    /// <summary>Calculate</summary>
    public static string AnalysisRun => Get(nameof(AnalysisRun));

    /// <summary>Only the rows the grid has. Text groups are case sensitive. The average has up to 6 decimals.</summary>
    public static string AnalysisNoteLoaded => Get(nameof(AnalysisNoteLoaded));

    /// <summary>The server calculates every row, with the filters of the grid. Text groups follow the collation of the database. The average has up to 6 decimals.</summary>
    public static string AnalysisNoteServer => Get(nameof(AnalysisNoteServer));

    /// <summary>The query will run again and be read row by row; the data may have changed since the grid. Text groups are case sensitive. The average has up to 6 decimals.</summary>
    public static string AnalysisNoteQuery => Get(nameof(AnalysisNoteQuery));

    /// <summary>Calculating...</summary>
    public static string AnalysisRunning => Get(nameof(AnalysisRunning));

    /// <summary>{0} rows read</summary>
    public static string AnalysisReading => Get(nameof(AnalysisReading));

    /// <summary>Calculation done: {0} groups.</summary>
    public static string AnalysisDone => Get(nameof(AnalysisDone));

    /// <summary>Could not calculate: {0}</summary>
    public static string AnalysisFailed => Get(nameof(AnalysisFailed));

    /// <summary>Calculation cancelled.</summary>
    public static string AnalysisCancelled => Get(nameof(AnalysisCancelled));

    /// <summary>Calculation {0}</summary>
    public static string AnalysisTabTitle => Get(nameof(AnalysisTabTitle));

    /// <summary>Cut: only the first {0} groups are shown.</summary>
    public static string AnalysisTruncated => Get(nameof(AnalysisTruncated));

    /// <summary>Sums and averages of floating point numbers are approximate.</summary>
    public static string AnalysisApproximate => Get(nameof(AnalysisApproximate));

    /// <summary>Distinct not calculated: too many values for the memory.</summary>
    public static string AnalysisDistinctSkipped => Get(nameof(AnalysisDistinctSkipped));

    /// <summary>Choose at least one grouping or one calculation.</summary>
    public static string AnalysisNothingChosen => Get(nameof(AnalysisNothingChosen));

    /// <summary>A total is too large to be shown exactly.</summary>
    public static string ErrorAggregateOverflow => Get(nameof(ErrorAggregateOverflow));

    /// <summary>Sum and average need a column of numbers.</summary>
    public static string ErrorAggregateNotNumeric => Get(nameof(ErrorAggregateNotNumeric));

    /// <summary>The values of this column cannot be ordered among themselves.</summary>
    public static string ErrorAggregateNotComparable => Get(nameof(ErrorAggregateNotComparable));

    /// <summary>This calculation does not fit the type of the column.</summary>
    public static string ErrorAggregateKind => Get(nameof(ErrorAggregateKind));

    /// <summary>Two columns have the same name.</summary>
    public static string ErrorAggregateAmbiguous => Get(nameof(ErrorAggregateAmbiguous));

    /// <summary>Only a single read statement can be calculated as a whole.</summary>
    public static string ErrorAggregateSingleRead => Get(nameof(ErrorAggregateSingleRead));

    /// <summary>This connection can only calculate over the loaded rows.</summary>
    public static string ErrorAggregateUnsupported => Get(nameof(ErrorAggregateUnsupported));

    /// <summary>Chart</summary>
    public static string ResultViewChart => Get(nameof(ResultViewChart));

    /// <summary>Chart type</summary>
    public static string ChartKindLabel => Get(nameof(ChartKindLabel));

    /// <summary>Bars</summary>
    public static string ChartBar => Get(nameof(ChartBar));

    /// <summary>Lines</summary>
    public static string ChartLine => Get(nameof(ChartLine));

    /// <summary>Scatter</summary>
    public static string ChartScatter => Get(nameof(ChartScatter));

    /// <summary>Pie</summary>
    public static string ChartPie => Get(nameof(ChartPie));

    /// <summary>Categories (X axis)</summary>
    public static string ChartCategory => Get(nameof(ChartCategory));

    /// <summary>Values (series)</summary>
    public static string ChartValues => Get(nameof(ChartValues));

    /// <summary>Save PNG...</summary>
    public static string ChartSavePng => Get(nameof(ChartSavePng));

    /// <summary>Chart saved to {0}.</summary>
    public static string ChartSaved => Get(nameof(ChartSaved));

    /// <summary>Could not save the chart: {0}</summary>
    public static string ChartSaveFailed => Get(nameof(ChartSaveFailed));

    /// <summary>Chart over {0} loaded rows.</summary>
    public static string ChartScopeRows => Get(nameof(ChartScopeRows));

    /// <summary>Cut: only the first {0} points are shown.</summary>
    public static string ChartCutPoints => Get(nameof(ChartCutPoints));

    /// <summary>Cut: only the first {0} series are shown.</summary>
    public static string ChartCutSeries => Get(nameof(ChartCutSeries));

    /// <summary>Column {0} has a value that is not a number; the chart was not drawn.</summary>
    public static string ChartNotNumeric => Get(nameof(ChartNotNumeric));

    /// <summary>Choose at least one value column.</summary>
    public static string ChartNoValues => Get(nameof(ChartNoValues));

    /// <summary>There are no rows to draw.</summary>
    public static string ChartNoRows => Get(nameof(ChartNoRows));

    /// <summary>A pie uses one series: the first one checked.</summary>
    public static string ChartPieOne => Get(nameof(ChartPieOne));

    /// <summary>A pie cannot show negative values.</summary>
    public static string ChartPieNegative => Get(nameof(ChartPieNegative));

    /// <summary>A scatter chart needs numbers on the X axis.</summary>
    public static string ChartScatterX => Get(nameof(ChartScatterX));

    /// <summary>Table of the chart</summary>
    public static string ChartTableTitle => Get(nameof(ChartTableTitle));

    /// <summary>Category</summary>
    public static string ChartColumnCategory => Get(nameof(ChartColumnCategory));

    /// <summary>Series</summary>
    public static string ChartColumnSeries => Get(nameof(ChartColumnSeries));

    /// <summary>Value</summary>
    public static string ChartColumnValue => Get(nameof(ChartColumnValue));

    private static string Get(string key) =>
        Manager.GetString(key, Culture) ?? throw new MissingManifestResourceException($"Missing UI string '{key}'.");

    /// <summary>NavQueries</summary>
    public static string NavQueries => Get(nameof(NavQueries));

    /// <summary>QueriesIntro</summary>
    public static string QueriesIntro => Get(nameof(QueriesIntro));

    /// <summary>QueriesTop</summary>
    public static string QueriesTop => Get(nameof(QueriesTop));

    /// <summary>QueriesPlan</summary>
    public static string QueriesPlan => Get(nameof(QueriesPlan));

    /// <summary>QueriesIndexes</summary>
    public static string QueriesIndexes => Get(nameof(QueriesIndexes));

    /// <summary>QueriesLoad</summary>
    public static string QueriesLoad => Get(nameof(QueriesLoad));

    /// <summary>QueriesExplain</summary>
    public static string QueriesExplain => Get(nameof(QueriesExplain));

    /// <summary>QueriesStatementHint</summary>
    public static string QueriesStatementHint => Get(nameof(QueriesStatementHint));

    /// <summary>QueriesNeedConnection</summary>
    public static string QueriesNeedConnection => Get(nameof(QueriesNeedConnection));

    /// <summary>QueriesCumulative</summary>
    public static string QueriesCumulative => Get(nameof(QueriesCumulative));

    /// <summary>QueriesCalls</summary>
    public static string QueriesCalls => Get(nameof(QueriesCalls));

    /// <summary>QueriesTotalMean</summary>
    public static string QueriesTotalMean => Get(nameof(QueriesTotalMean));

    /// <summary>QueriesNoItems</summary>
    public static string QueriesNoItems => Get(nameof(QueriesNoItems));

    /// <summary>QueriesEvidence</summary>
    public static string QueriesEvidence => Get(nameof(QueriesEvidence));

    /// <summary>NavAlerts</summary>
    public static string NavAlerts => Get(nameof(NavAlerts));

    /// <summary>AlertsIntro</summary>
    public static string AlertsIntro => Get(nameof(AlertsIntro));

    /// <summary>AlertsRules</summary>
    public static string AlertsRules => Get(nameof(AlertsRules));

    /// <summary>AlertsHistory</summary>
    public static string AlertsHistory => Get(nameof(AlertsHistory));

    /// <summary>AlertsMetric</summary>
    public static string AlertsMetric => Get(nameof(AlertsMetric));

    /// <summary>AlertsComparator</summary>
    public static string AlertsComparator => Get(nameof(AlertsComparator));

    /// <summary>AlertsThreshold</summary>
    public static string AlertsThreshold => Get(nameof(AlertsThreshold));

    /// <summary>AlertsWindowMinutes</summary>
    public static string AlertsWindowMinutes => Get(nameof(AlertsWindowMinutes));

    /// <summary>AlertsAdd</summary>
    public static string AlertsAdd => Get(nameof(AlertsAdd));

    /// <summary>AlertsEnable</summary>
    public static string AlertsEnable => Get(nameof(AlertsEnable));

    /// <summary>AlertsDisable</summary>
    public static string AlertsDisable => Get(nameof(AlertsDisable));

    /// <summary>AlertsSilence</summary>
    public static string AlertsSilence => Get(nameof(AlertsSilence));

    /// <summary>AlertsUnsilence</summary>
    public static string AlertsUnsilence => Get(nameof(AlertsUnsilence));

    /// <summary>AlertsDelete</summary>
    public static string AlertsDelete => Get(nameof(AlertsDelete));

    /// <summary>AlertsNone</summary>
    public static string AlertsNone => Get(nameof(AlertsNone));

    /// <summary>AlertsNeedConnection</summary>
    public static string AlertsNeedConnection => Get(nameof(AlertsNeedConnection));

    /// <summary>AlertsInvalidNumber</summary>
    public static string AlertsInvalidNumber => Get(nameof(AlertsInvalidNumber));

    /// <summary>AlertsGreater</summary>
    public static string AlertsGreater => Get(nameof(AlertsGreater));

    /// <summary>AlertsLess</summary>
    public static string AlertsLess => Get(nameof(AlertsLess));

    /// <summary>AlertsStateFiring</summary>
    public static string AlertsStateFiring => Get(nameof(AlertsStateFiring));

    /// <summary>AlertsStateOk</summary>
    public static string AlertsStateOk => Get(nameof(AlertsStateOk));

    /// <summary>AlertsStateOff</summary>
    public static string AlertsStateOff => Get(nameof(AlertsStateOff));

    /// <summary>AlertsSilencedUntil</summary>
    public static string AlertsSilencedUntil => Get(nameof(AlertsSilencedUntil));

    /// <summary>AlertsRuleText</summary>
    public static string AlertsRuleText => Get(nameof(AlertsRuleText));

    /// <summary>AlertsEventFired</summary>
    public static string AlertsEventFired => Get(nameof(AlertsEventFired));

    /// <summary>AlertsEventResolved</summary>
    public static string AlertsEventResolved => Get(nameof(AlertsEventResolved));

    /// <summary>StatusAlerts</summary>
    public static string StatusAlerts => Get(nameof(StatusAlerts));

    /// <summary>NavBackup</summary>
    public static string NavBackup => Get(nameof(NavBackup));

    /// <summary>BackupIntro</summary>
    public static string BackupIntro => Get(nameof(BackupIntro));

    /// <summary>BackupPath</summary>
    public static string BackupPath => Get(nameof(BackupPath));

    /// <summary>BackupPathOnServer</summary>
    public static string BackupPathOnServer => Get(nameof(BackupPathOnServer));

    /// <summary>BackupShowCommands</summary>
    public static string BackupShowCommands => Get(nameof(BackupShowCommands));

    /// <summary>BackupDoBackup</summary>
    public static string BackupDoBackup => Get(nameof(BackupDoBackup));

    /// <summary>BackupDoRestore</summary>
    public static string BackupDoRestore => Get(nameof(BackupDoRestore));

    /// <summary>BackupConfirm</summary>
    public static string BackupConfirm => Get(nameof(BackupConfirm));

    /// <summary>BackupCancel</summary>
    public static string BackupCancel => Get(nameof(BackupCancel));

    /// <summary>BackupConfirmBackup</summary>
    public static string BackupConfirmBackup => Get(nameof(BackupConfirmBackup));

    /// <summary>BackupConfirmRestore</summary>
    public static string BackupConfirmRestore => Get(nameof(BackupConfirmRestore));

    /// <summary>BackupProduction</summary>
    public static string BackupProduction => Get(nameof(BackupProduction));

    /// <summary>BackupDone</summary>
    public static string BackupDone => Get(nameof(BackupDone));

    /// <summary>BackupDoneVerified</summary>
    public static string BackupDoneVerified => Get(nameof(BackupDoneVerified));

    /// <summary>BackupFailed</summary>
    public static string BackupFailed => Get(nameof(BackupFailed));

    /// <summary>BackupHistory</summary>
    public static string BackupHistory => Get(nameof(BackupHistory));

    /// <summary>BackupOutcomeSucceeded</summary>
    public static string BackupOutcomeSucceeded => Get(nameof(BackupOutcomeSucceeded));

    /// <summary>BackupOutcomeFailed</summary>
    public static string BackupOutcomeFailed => Get(nameof(BackupOutcomeFailed));

    /// <summary>BackupOutcomeCancelled</summary>
    public static string BackupOutcomeCancelled => Get(nameof(BackupOutcomeCancelled));

    /// <summary>NavAi</summary>
    public static string NavAi => Get(nameof(NavAi));

    /// <summary>AiIntro</summary>
    public static string AiIntro => Get(nameof(AiIntro));

    /// <summary>AiEnabled</summary>
    public static string AiEnabled => Get(nameof(AiEnabled));

    /// <summary>AiMaskNames</summary>
    public static string AiMaskNames => Get(nameof(AiMaskNames));

    /// <summary>AiMaxCharacters</summary>
    public static string AiMaxCharacters => Get(nameof(AiMaxCharacters));

    /// <summary>AiSaveSettings</summary>
    public static string AiSaveSettings => Get(nameof(AiSaveSettings));

    /// <summary>AiProviders</summary>
    public static string AiProviders => Get(nameof(AiProviders));

    /// <summary>AiKind</summary>
    public static string AiKind => Get(nameof(AiKind));

    /// <summary>AiKindOllama</summary>
    public static string AiKindOllama => Get(nameof(AiKindOllama));

    /// <summary>AiKindOpenAiLocal</summary>
    public static string AiKindOpenAiLocal => Get(nameof(AiKindOpenAiLocal));

    /// <summary>AiName</summary>
    public static string AiName => Get(nameof(AiName));

    /// <summary>AiEndpoint</summary>
    public static string AiEndpoint => Get(nameof(AiEndpoint));

    /// <summary>AiModel</summary>
    public static string AiModel => Get(nameof(AiModel));

    /// <summary>AiServerModels</summary>
    public static string AiServerModels => Get(nameof(AiServerModels));

    /// <summary>AiKey</summary>
    public static string AiKey => Get(nameof(AiKey));

    /// <summary>AiNew</summary>
    public static string AiNew => Get(nameof(AiNew));

    /// <summary>AiSaveProvider</summary>
    public static string AiSaveProvider => Get(nameof(AiSaveProvider));

    /// <summary>AiTest</summary>
    public static string AiTest => Get(nameof(AiTest));

    /// <summary>AiDelete</summary>
    public static string AiDelete => Get(nameof(AiDelete));

    /// <summary>AiSaved</summary>
    public static string AiSaved => Get(nameof(AiSaved));

    /// <summary>AiDeleted</summary>
    public static string AiDeleted => Get(nameof(AiDeleted));

    /// <summary>AiTesting</summary>
    public static string AiTesting => Get(nameof(AiTesting));

    /// <summary>AiConnected</summary>
    public static string AiConnected => Get(nameof(AiConnected));

    /// <summary>AiInvalidLimit</summary>
    public static string AiInvalidLimit => Get(nameof(AiInvalidLimit));

    /// <summary>AiAssistantTitle</summary>
    public static string AiAssistantTitle => Get(nameof(AiAssistantTitle));

    /// <summary>AiTask</summary>
    public static string AiTask => Get(nameof(AiTask));

    /// <summary>AiTaskGenerate</summary>
    public static string AiTaskGenerate => Get(nameof(AiTaskGenerate));

    /// <summary>AiTaskExplain</summary>
    public static string AiTaskExplain => Get(nameof(AiTaskExplain));

    /// <summary>AiTaskFix</summary>
    public static string AiTaskFix => Get(nameof(AiTaskFix));

    /// <summary>AiTaskFormat</summary>
    public static string AiTaskFormat => Get(nameof(AiTaskFormat));

    /// <summary>AiLevel</summary>
    public static string AiLevel => Get(nameof(AiLevel));

    /// <summary>AiLevelNone</summary>
    public static string AiLevelNone => Get(nameof(AiLevelNone));

    /// <summary>AiLevelStructure</summary>
    public static string AiLevelStructure => Get(nameof(AiLevelStructure));

    /// <summary>AiLevelQuery</summary>
    public static string AiLevelQuery => Get(nameof(AiLevelQuery));

    /// <summary>AiLevelPlan</summary>
    public static string AiLevelPlan => Get(nameof(AiLevelPlan));

    /// <summary>AiInstruction</summary>
    public static string AiInstruction => Get(nameof(AiInstruction));

    /// <summary>AiTables</summary>
    public static string AiTables => Get(nameof(AiTables));

    /// <summary>AiPreview</summary>
    public static string AiPreview => Get(nameof(AiPreview));

    /// <summary>AiPreviewInfo</summary>
    public static string AiPreviewInfo => Get(nameof(AiPreviewInfo));

    /// <summary>AiTruncated</summary>
    public static string AiTruncated => Get(nameof(AiTruncated));

    /// <summary>AiAuthorize</summary>
    public static string AiAuthorize => Get(nameof(AiAuthorize));

    /// <summary>AiConsentNeeded</summary>
    public static string AiConsentNeeded => Get(nameof(AiConsentNeeded));

    /// <summary>AiSend</summary>
    public static string AiSend => Get(nameof(AiSend));

    /// <summary>AiDiscard</summary>
    public static string AiDiscard => Get(nameof(AiDiscard));

    /// <summary>AiWaiting</summary>
    public static string AiWaiting => Get(nameof(AiWaiting));

    /// <summary>AiPreparing</summary>
    public static string AiPreparing => Get(nameof(AiPreparing));

    /// <summary>AiCancelled</summary>
    public static string AiCancelled => Get(nameof(AiCancelled));

    /// <summary>AiReviewNote</summary>
    public static string AiReviewNote => Get(nameof(AiReviewNote));

    /// <summary>AiInsert</summary>
    public static string AiInsert => Get(nameof(AiInsert));

    /// <summary>AiInserted</summary>
    public static string AiInserted => Get(nameof(AiInserted));

    /// <summary>AiEditorBusy</summary>
    public static string AiEditorBusy => Get(nameof(AiEditorBusy));

    /// <summary>AiRiskDestructive</summary>
    public static string AiRiskDestructive => Get(nameof(AiRiskDestructive));

    /// <summary>AiRiskChanges</summary>
    public static string AiRiskChanges => Get(nameof(AiRiskChanges));

    /// <summary>AiRiskUnknown</summary>
    public static string AiRiskUnknown => Get(nameof(AiRiskUnknown));

    /// <summary>AiOff</summary>
    public static string AiOff => Get(nameof(AiOff));

    /// <summary>AiNoProvider</summary>
    public static string AiNoProvider => Get(nameof(AiNoProvider));

    /// <summary>AiProvider</summary>
    public static string AiProvider => Get(nameof(AiProvider));

    /// <summary>AiKindAnthropic</summary>
    public static string AiKindAnthropic => Get(nameof(AiKindAnthropic));

    /// <summary>AiKindOpenAi</summary>
    public static string AiKindOpenAi => Get(nameof(AiKindOpenAi));

    /// <summary>AiCost</summary>
    public static string AiCost => Get(nameof(AiCost));

    /// <summary>AiTaskAdvise</summary>
    public static string AiTaskAdvise => Get(nameof(AiTaskAdvise));

    /// <summary>AiTaskSchema</summary>
    public static string AiTaskSchema => Get(nameof(AiTaskSchema));

    /// <summary>AiTaskDiagnose</summary>
    public static string AiTaskDiagnose => Get(nameof(AiTaskDiagnose));

    /// <summary>AiTaskDocument</summary>
    public static string AiTaskDocument => Get(nameof(AiTaskDocument));

    /// <summary>AiTaskConvert</summary>
    public static string AiTaskConvert => Get(nameof(AiTaskConvert));

    /// <summary>AiTarget</summary>
    public static string AiTarget => Get(nameof(AiTarget));

    /// <summary>DictTitle</summary>
    public static string DictTitle => Get(nameof(DictTitle));

    /// <summary>DictColumn</summary>
    public static string DictColumn => Get(nameof(DictColumn));

    /// <summary>DictType</summary>
    public static string DictType => Get(nameof(DictType));

    /// <summary>DictRequired</summary>
    public static string DictRequired => Get(nameof(DictRequired));

    /// <summary>DictDefault</summary>
    public static string DictDefault => Get(nameof(DictDefault));

    /// <summary>DictKeys</summary>
    public static string DictKeys => Get(nameof(DictKeys));

    /// <summary>DictForeignKeys</summary>
    public static string DictForeignKeys => Get(nameof(DictForeignKeys));

    /// <summary>DictIndexes</summary>
    public static string DictIndexes => Get(nameof(DictIndexes));

    /// <summary>DictChecks</summary>
    public static string DictChecks => Get(nameof(DictChecks));

    /// <summary>DictUnique</summary>
    public static string DictUnique => Get(nameof(DictUnique));

    /// <summary>DictPrimaryKey</summary>
    public static string DictPrimaryKey => Get(nameof(DictPrimaryKey));

    /// <summary>DictIdentity</summary>
    public static string DictIdentity => Get(nameof(DictIdentity));

    /// <summary>DictYes</summary>
    public static string DictYes => Get(nameof(DictYes));

    /// <summary>DictNo</summary>
    public static string DictNo => Get(nameof(DictNo));

    /// <summary>DictWarnings</summary>
    public static string DictWarnings => Get(nameof(DictWarnings));

    /// <summary>DictSaved</summary>
    public static string DictSaved => Get(nameof(DictSaved));

    /// <summary>DictExportMarkdown</summary>
    public static string DictExportMarkdown => Get(nameof(DictExportMarkdown));

    /// <summary>DictExportHtml</summary>
    public static string DictExportHtml => Get(nameof(DictExportHtml));

    /// <summary>AiAnsweredBy</summary>
    public static string AiAnsweredBy => Get(nameof(AiAnsweredBy));

    /// <summary>MenuTools</summary>
    public static string MenuTools => Get(nameof(MenuTools));

    /// <summary>NavConnect</summary>
    public static string NavConnect => Get(nameof(NavConnect));

    /// <summary>AboutWindowTitle</summary>
    public static string AboutWindowTitle => Get(nameof(AboutWindowTitle));

    /// <summary>AboutDeveloper</summary>
    public static string AboutDeveloper => Get(nameof(AboutDeveloper));

    /// <summary>AboutLinkedIn</summary>
    public static string AboutLinkedIn => Get(nameof(AboutLinkedIn));

    /// <summary>AboutWebsite</summary>
    public static string AboutWebsite => Get(nameof(AboutWebsite));

    /// <summary>AboutGitHub</summary>
    public static string AboutGitHub => Get(nameof(AboutGitHub));

    /// <summary>AboutLicenseLink</summary>
    public static string AboutLicenseLink => Get(nameof(AboutLicenseLink));

    /// <summary>CloseButton</summary>
    public static string CloseButton => Get(nameof(CloseButton));

    /// <summary>ShortcutsTitle</summary>
    public static string ShortcutsTitle => Get(nameof(ShortcutsTitle));

    /// <summary>ShortcutsIntro</summary>
    public static string ShortcutsIntro => Get(nameof(ShortcutsIntro));

    /// <summary>ShortcutsGroupDiagram</summary>
    public static string ShortcutsGroupDiagram => Get(nameof(ShortcutsGroupDiagram));

    /// <summary>ShortcutsGroupView</summary>
    public static string ShortcutsGroupView => Get(nameof(ShortcutsGroupView));

    /// <summary>ShortcutExecute</summary>
    public static string ShortcutExecute => Get(nameof(ShortcutExecute));

    /// <summary>ShortcutExecuteScript</summary>
    public static string ShortcutExecuteScript => Get(nameof(ShortcutExecuteScript));

    /// <summary>ShortcutComplete</summary>
    public static string ShortcutComplete => Get(nameof(ShortcutComplete));

    /// <summary>ShortcutFind</summary>
    public static string ShortcutFind => Get(nameof(ShortcutFind));

    /// <summary>ShortcutFindNext</summary>
    public static string ShortcutFindNext => Get(nameof(ShortcutFindNext));

    /// <summary>ShortcutFindPrevious</summary>
    public static string ShortcutFindPrevious => Get(nameof(ShortcutFindPrevious));

    /// <summary>ShortcutRegions</summary>
    public static string ShortcutRegions => Get(nameof(ShortcutRegions));

    /// <summary>ShortcutRegionsBack</summary>
    public static string ShortcutRegionsBack => Get(nameof(ShortcutRegionsBack));

    /// <summary>ShortcutZoomIn</summary>
    public static string ShortcutZoomIn => Get(nameof(ShortcutZoomIn));

    /// <summary>ShortcutZoomOut</summary>
    public static string ShortcutZoomOut => Get(nameof(ShortcutZoomOut));

    /// <summary>ShortcutZoomReset</summary>
    public static string ShortcutZoomReset => Get(nameof(ShortcutZoomReset));

    /// <summary>ShortcutPan</summary>
    public static string ShortcutPan => Get(nameof(ShortcutPan));

    /// <summary>WebsiteLanguage</summary>
    public static string WebsiteLanguage => Get(nameof(WebsiteLanguage));

    /// <summary>PrefLanguage</summary>
    public static string PrefLanguage => Get(nameof(PrefLanguage));

    /// <summary>PrefLanguageSystem</summary>
    public static string PrefLanguageSystem => Get(nameof(PrefLanguageSystem));

    /// <summary>PrefLanguagePortuguese</summary>
    public static string PrefLanguagePortuguese => Get(nameof(PrefLanguagePortuguese));

    /// <summary>PrefLanguageEnglish</summary>
    public static string PrefLanguageEnglish => Get(nameof(PrefLanguageEnglish));

    /// <summary>Português (Portugal)</summary>
    public static string PrefLanguagePortuguesePortugal => Get(nameof(PrefLanguagePortuguesePortugal));

    /// <summary>Español</summary>
    public static string PrefLanguageSpanish => Get(nameof(PrefLanguageSpanish));

    /// <summary>Deutsch</summary>
    public static string PrefLanguageGerman => Get(nameof(PrefLanguageGerman));

    /// <summary>Français</summary>
    public static string PrefLanguageFrench => Get(nameof(PrefLanguageFrench));

    /// <summary>Manual do usuário — My Data Administrator</summary>
    public static string ManualWindowTitle => Get(nameof(ManualWindowTitle));

    /// <summary>Sumário</summary>
    public static string ManualContents => Get(nameof(ManualContents));

    /// <summary>Procurar no manual (Ctrl+F)</summary>
    public static string ManualSearchHint => Get(nameof(ManualSearchHint));

    /// <summary>Anterior</summary>
    public static string ManualPrevious => Get(nameof(ManualPrevious));

    /// <summary>Próxima</summary>
    public static string ManualNext => Get(nameof(ManualNext));

    /// <summary>{0} de {1}</summary>
    public static string ManualMatches => Get(nameof(ManualMatches));

    /// <summary>Nada encontrado</summary>
    public static string ManualNoMatches => Get(nameof(ManualNoMatches));

    /// <summary>Captura de tela não incluída nesta instalação.</summary>
    public static string ManualShotMissing => Get(nameof(ManualShotMissing));

    /// <summary>(sem atalho)</summary>
    public static string ManualNoShortcut => Get(nameof(ManualNoShortcut));

    /// <summary>PrefDataFolder</summary>
    public static string PrefDataFolder => Get(nameof(PrefDataFolder));

    /// <summary>PrefDataFolderHint</summary>
    public static string PrefDataFolderHint => Get(nameof(PrefDataFolderHint));

    /// <summary>PrefDataFolderOverridden</summary>
    public static string PrefDataFolderOverridden => Get(nameof(PrefDataFolderOverridden));

    /// <summary>PrefBrowse</summary>
    public static string PrefBrowse => Get(nameof(PrefBrowse));

    /// <summary>PrefSave</summary>
    public static string PrefSave => Get(nameof(PrefSave));

    /// <summary>PrefCancel</summary>
    public static string PrefCancel => Get(nameof(PrefCancel));

    /// <summary>PrefSaved</summary>
    public static string PrefSaved => Get(nameof(PrefSaved));

    /// <summary>PrefRestart</summary>
    public static string PrefRestart => Get(nameof(PrefRestart));

    /// <summary>PrefFolderNotAbsolute</summary>
    public static string PrefFolderNotAbsolute => Get(nameof(PrefFolderNotAbsolute));

    /// <summary>PrefFolderInside</summary>
    public static string PrefFolderInside => Get(nameof(PrefFolderInside));

    /// <summary>PrefFolderNotWritable</summary>
    public static string PrefFolderNotWritable => Get(nameof(PrefFolderNotWritable));

    /// <summary>PrefFolderHasDatabase</summary>
    public static string PrefFolderHasDatabase => Get(nameof(PrefFolderHasDatabase));

    /// <summary>StartupFolderMissing</summary>
    public static string StartupFolderMissing => Get(nameof(StartupFolderMissing));

    /// <summary>StartupCopyFailed</summary>
    public static string StartupCopyFailed => Get(nameof(StartupCopyFailed));

    /// <summary>StartupUseDefaultFolder</summary>
    public static string StartupUseDefaultFolder => Get(nameof(StartupUseDefaultFolder));

    /// <summary>NavEditConnection</summary>
    public static string NavEditConnection => Get(nameof(NavEditConnection));

    /// <summary>ShortcutCloseEditorTab</summary>
    public static string ShortcutCloseEditorTab => Get(nameof(ShortcutCloseEditorTab));
    /// <summary>ShortcutsPress</summary>
    public static string ShortcutsPress => Get(nameof(ShortcutsPress));
    /// <summary>ShortcutsNotAllowed</summary>
    public static string ShortcutsNotAllowed => Get(nameof(ShortcutsNotAllowed));
    /// <summary>ShortcutsConflict</summary>
    public static string ShortcutsConflict => Get(nameof(ShortcutsConflict));
    /// <summary>ShortcutsChange</summary>
    public static string ShortcutsChange => Get(nameof(ShortcutsChange));
    /// <summary>ShortcutsRemove</summary>
    public static string ShortcutsRemove => Get(nameof(ShortcutsRemove));
    /// <summary>ShortcutsFixed</summary>
    public static string ShortcutsFixed => Get(nameof(ShortcutsFixed));
    /// <summary>ShortcutsReplace</summary>
    public static string ShortcutsReplace => Get(nameof(ShortcutsReplace));
    /// <summary>ShortcutsRestore</summary>
    public static string ShortcutsRestore => Get(nameof(ShortcutsRestore));
    /// <summary>ShortcutsChangeName</summary>
    public static string ShortcutsChangeName => Get(nameof(ShortcutsChangeName));
    /// <summary>ShortcutsRemoveName</summary>
    public static string ShortcutsRemoveName => Get(nameof(ShortcutsRemoveName));

    /// <summary>FolderTables</summary>
    public static string FolderTables => Get(nameof(FolderTables));
    /// <summary>FolderViews</summary>
    public static string FolderViews => Get(nameof(FolderViews));
    /// <summary>FolderCollections</summary>
    public static string FolderCollections => Get(nameof(FolderCollections));
    /// <summary>FolderColumns</summary>
    public static string FolderColumns => Get(nameof(FolderColumns));
    /// <summary>FolderKeys</summary>
    public static string FolderKeys => Get(nameof(FolderKeys));
    /// <summary>FolderForeignKeys</summary>
    public static string FolderForeignKeys => Get(nameof(FolderForeignKeys));
    /// <summary>FolderForeignTables</summary>
    public static string FolderForeignTables => Get(nameof(FolderForeignTables));

    /// <summary>FolderDataTypes</summary>
    public static string FolderDataTypes => Get(nameof(FolderDataTypes));

    /// <summary>FolderAggregates</summary>
    public static string FolderAggregates => Get(nameof(FolderAggregates));

    /// <summary>FolderPackages</summary>
    public static string FolderPackages => Get(nameof(FolderPackages));

    /// <summary>FolderSynonyms</summary>
    public static string FolderSynonyms => Get(nameof(FolderSynonyms));

    /// <summary>FolderIndexes</summary>
    public static string FolderIndexes => Get(nameof(FolderIndexes));
    /// <summary>FolderTriggers</summary>
    public static string FolderTriggers => Get(nameof(FolderTriggers));
    /// <summary>FolderSequences</summary>
    public static string FolderSequences => Get(nameof(FolderSequences));
    /// <summary>FolderSchemas</summary>
    public static string FolderSchemas => Get(nameof(FolderSchemas));

    /// <summary>FolderMaterializedViews</summary>
    public static string FolderMaterializedViews => Get(nameof(FolderMaterializedViews));

    /// <summary>FolderFunctions</summary>
    public static string FolderFunctions => Get(nameof(FolderFunctions));

    /// <summary>FolderProcedures</summary>
    public static string FolderProcedures => Get(nameof(FolderProcedures));

    /// <summary>IndexOfTable</summary>
    public static string IndexOfTable => Get(nameof(IndexOfTable));

    /// <summary>FolderEmptyTip</summary>
    public static string FolderEmptyTip => Get(nameof(FolderEmptyTip));

    /// <summary>ExplorerTruncated</summary>
    public static string ExplorerTruncated => Get(nameof(ExplorerTruncated));
    /// <summary>ExplorerFilter</summary>
    public static string ExplorerFilter => Get(nameof(ExplorerFilter));
    /// <summary>ExplorerOpenEditor</summary>
    public static string ExplorerOpenEditor => Get(nameof(ExplorerOpenEditor));
    /// <summary>The connection of a database line was deleted.</summary>
    public static string ExplorerConnectionGone => Get(nameof(ExplorerConnectionGone));

    /// <summary>ExplorerConnected</summary>
    public static string ExplorerConnected => Get(nameof(ExplorerConnected));

    /// <summary>SecurityTreeHelp</summary>
    public static string SecurityTreeHelp => Get(nameof(SecurityTreeHelp));

    /// <summary>SecurityVaultQuestion</summary>
    public static string SecurityVaultQuestion => Get(nameof(SecurityVaultQuestion));

    /// <summary>SecurityVaultUpdate</summary>
    public static string SecurityVaultUpdate => Get(nameof(SecurityVaultUpdate));

    /// <summary>SecurityVaultKeep</summary>
    public static string SecurityVaultKeep => Get(nameof(SecurityVaultKeep));

    /// <summary>SecurityVaultUpdated</summary>
    public static string SecurityVaultUpdated => Get(nameof(SecurityVaultUpdated));

    /// <summary>SecurityVaultFailed</summary>
    public static string SecurityVaultFailed => Get(nameof(SecurityVaultFailed));
    /// <summary>ExplorerOpenData</summary>
    public static string ExplorerOpenData => Get(nameof(ExplorerOpenData));
    /// <summary>StatusWritable</summary>
    public static string StatusWritable => Get(nameof(StatusWritable));
    /// <summary>StatusReadOnly</summary>
    public static string StatusReadOnly => Get(nameof(StatusReadOnly));
    /// <summary>ResultViewGrid</summary>
    public static string ResultViewGrid => Get(nameof(ResultViewGrid));
    /// <summary>ResultViewText</summary>
    public static string ResultViewText => Get(nameof(ResultViewText));
    /// <summary>ResultViewRecord</summary>
    public static string ResultViewRecord => Get(nameof(ResultViewRecord));
    /// <summary>ResultValue</summary>
    public static string ResultValue => Get(nameof(ResultValue));

    /// <summary>WizardFinish</summary>
    public static string WizardFinish => Get(nameof(WizardFinish));
    /// <summary>WizardChooseType</summary>
    public static string WizardChooseType => Get(nameof(WizardChooseType));
    /// <summary>WizardNext</summary>
    public static string WizardNext => Get(nameof(WizardNext));
    /// <summary>WizardBack</summary>
    public static string WizardBack => Get(nameof(WizardBack));
    /// <summary>WizardMain</summary>
    public static string WizardMain => Get(nameof(WizardMain));
    /// <summary>WizardAdvanced</summary>
    public static string WizardAdvanced => Get(nameof(WizardAdvanced));
    /// <summary>WizardDriver</summary>
    public static string WizardDriver => Get(nameof(WizardDriver));
    /// <summary>ConnectionsTestOk</summary>
    public static string ConnectionsTestOk => Get(nameof(ConnectionsTestOk));

    /// <summary>ExportOptions</summary>
    public static string ExportOptions => Get(nameof(ExportOptions));
    /// <summary>ResultRetry</summary>
    public static string ResultRetry => Get(nameof(ResultRetry));

    /// <summary>ErrorSessionNotOpen</summary>
    public static string ErrorSessionNotOpen => Get(nameof(ErrorSessionNotOpen));
    /// <summary>ErrorLostInTransaction</summary>
    public static string ErrorLostInTransaction => Get(nameof(ErrorLostInTransaction));
    /// <summary>ErrorCommitUnknown</summary>
    public static string ErrorCommitUnknown => Get(nameof(ErrorCommitUnknown));
    /// <summary>ErrorUnreachable</summary>
    public static string ErrorUnreachable => Get(nameof(ErrorUnreachable));
    /// <summary>SessionReconnected</summary>
    public static string SessionReconnected => Get(nameof(SessionReconnected));

    /// <summary>Saves the row form at once</summary>
    public static string EditSaveNow => Get(nameof(EditSaveNow));

    /// <summary>Progress of a save</summary>
    public static string ProgressSaving => Get(nameof(ProgressSaving));

    /// <summary>Progress of a delete</summary>
    public static string ProgressDeleting => Get(nameof(ProgressDeleting));

    /// <summary>Title of the delete question</summary>
    public static string DeleteRowTitle => Get(nameof(DeleteRowTitle));

    /// <summary>Delete question</summary>
    public static string DeleteRowQuestion => Get(nameof(DeleteRowQuestion));

    /// <summary>Session in use</summary>
    public static string ContextActiveSession => Get(nameof(ContextActiveSession));

    /// <summary>Heading of the audit list</summary>
    public static string AuditEventsTitle => Get(nameof(AuditEventsTitle));

    /// <summary>Heading of the history list</summary>
    public static string HistoryEntriesTitle => Get(nameof(HistoryEntriesTitle));

    /// <summary>Marks the own session</summary>
    public static string MonitorOwnSession => Get(nameof(MonitorOwnSession));

    /// <summary>No right to read locks</summary>
    public static string MonitorLocksDenied => Get(nameof(MonitorLocksDenied));

    /// <summary>Locks read failed</summary>
    public static string MonitorLocksFailed => Get(nameof(MonitorLocksFailed));

    /// <summary>Column</summary>
    public static string AlertsColWhen => Get(nameof(AlertsColWhen));

    /// <summary>Column</summary>
    public static string AlertsColState => Get(nameof(AlertsColState));

    /// <summary>Column</summary>
    public static string AlertsColValue => Get(nameof(AlertsColValue));

    /// <summary>Empty history</summary>
    public static string AlertsNoHistory => Get(nameof(AlertsNoHistory));

    /// <summary>Previous page button</summary>
    public static string PagerPrevious => Get(nameof(PagerPrevious));

    /// <summary>Next page button</summary>
    public static string PagerNext => Get(nameof(PagerNext));

    /// <summary>Page number</summary>
    public static string PagerPage => Get(nameof(PagerPage));

    /// <summary>Date and time</summary>
    public static string ColWhen => Get(nameof(ColWhen));

    /// <summary>Connection</summary>
    public static string ColConnection => Get(nameof(ColConnection));

    /// <summary>Operation</summary>
    public static string ColOperation => Get(nameof(ColOperation));

    /// <summary>Target</summary>
    public static string ColTarget => Get(nameof(ColTarget));

    /// <summary>Result</summary>
    public static string ColResult => Get(nameof(ColResult));

    /// <summary>Details</summary>
    public static string ColDetails => Get(nameof(ColDetails));

    /// <summary>Command</summary>
    public static string ColCommand => Get(nameof(ColCommand));

    /// <summary>Duration</summary>
    public static string ColDuration => Get(nameof(ColDuration));

    /// <summary>Actions</summary>
    public static string ColActions => Get(nameof(ColActions));

    /// <summary>File or folder</summary>
    public static string ColPath => Get(nameof(ColPath));

    /// <summary>Editor command</summary>
    public static string OpQuery => Get(nameof(OpQuery));

    /// <summary>Data editing</summary>
    public static string OpDataEdit => Get(nameof(OpDataEdit));

    /// <summary>Data import</summary>
    public static string OpDataImport => Get(nameof(OpDataImport));

    /// <summary>Table transfer</summary>
    public static string OpDataTransfer => Get(nameof(OpDataTransfer));

    /// <summary>Schema synchronization</summary>
    public static string OpSchemaSync => Get(nameof(OpSchemaSync));

    /// <summary>Table creation</summary>
    public static string OpTableCreate => Get(nameof(OpTableCreate));

    /// <summary>Table rename</summary>
    public static string OpTableRename => Get(nameof(OpTableRename));

    /// <summary>Table truncate</summary>
    public static string OpTableTruncate => Get(nameof(OpTableTruncate));

    /// <summary>Table drop</summary>
    public static string OpTableDrop => Get(nameof(OpTableDrop));

    /// <summary>Index creation</summary>
    public static string OpIndexCreate => Get(nameof(OpIndexCreate));

    /// <summary>Index drop</summary>
    public static string OpIndexDrop => Get(nameof(OpIndexDrop));

    /// <summary>Session end</summary>
    public static string OpKillSession => Get(nameof(OpKillSession));

    /// <summary>Backup</summary>
    public static string OpBackup => Get(nameof(OpBackup));

    /// <summary>Restore</summary>
    public static string OpRestore => Get(nameof(OpRestore));

    /// <summary>Sent to artificial intelligence</summary>
    public static string OpAiSend => Get(nameof(OpAiSend));

    /// <summary>Read</summary>
    public static string AuditRead => Get(nameof(AuditRead));

    /// <summary>Data write</summary>
    public static string AuditWrite => Get(nameof(AuditWrite));

    /// <summary>Schema change</summary>
    public static string AuditSchema => Get(nameof(AuditSchema));

    /// <summary>Administration</summary>
    public static string AuditAdmin => Get(nameof(AuditAdmin));

    /// <summary>Unrecognized command</summary>
    public static string AuditUnknown => Get(nameof(AuditUnknown));

    /// <summary>Removes or replaces data</summary>
    public static string AuditDestructive => Get(nameof(AuditDestructive));

    /// <summary>Blocked: read-only connection</summary>
    public static string AuditBlockedReadOnly => Get(nameof(AuditBlockedReadOnly));

    /// <summary>Blocked</summary>
    public static string AuditBlocked => Get(nameof(AuditBlocked));

    /// <summary>Confirmed by you</summary>
    public static string AuditConfirmed => Get(nameof(AuditConfirmed));

    /// <summary>Asked for confirmation</summary>
    public static string AuditNeededConfirmation => Get(nameof(AuditNeededConfirmation));

    /// <summary>Allowed without confirmation</summary>
    public static string AuditAllowed => Get(nameof(AuditAllowed));

    /// <summary>Environment: (0)</summary>
    public static string AuditEnvironment => Get(nameof(AuditEnvironment));

    /// <summary>1 command</summary>
    public static string AuditOneStatement => Get(nameof(AuditOneStatement));

    /// <summary>(0) commands</summary>
    public static string AuditStatements => Get(nameof(AuditStatements));

    /// <summary>Error: (0)</summary>
    public static string AuditError => Get(nameof(AuditError));

    /// <summary>(0) ms</summary>
    public static string DurationMilliseconds => Get(nameof(DurationMilliseconds));

    /// <summary>(0) s</summary>
    public static string DurationSeconds => Get(nameof(DurationSeconds));

    /// <summary>(0) min (1) s</summary>
    public static string DurationMinutes => Get(nameof(DurationMinutes));

    /// <summary>No backup or restore yet.</summary>
    public static string BackupNone => Get(nameof(BackupNone));

    /// <summary>Failed: (0)</summary>
    public static string BackupOutcomeFailedWith => Get(nameof(BackupOutcomeFailedWith));

    /// <summary>Done and checked</summary>
    public static string BackupOutcomeVerified => Get(nameof(BackupOutcomeVerified));

    /// <summary>Backup page text.</summary>
    public static string BackupProgramFound => Get(nameof(BackupProgramFound));

    /// <summary>Backup page text.</summary>
    public static string BackupProgramMissing => Get(nameof(BackupProgramMissing));

    /// <summary>Backup page text.</summary>
    public static string BackupPickPrograms => Get(nameof(BackupPickPrograms));

    /// <summary>Backup page text.</summary>
    public static string BackupNoOracle => Get(nameof(BackupNoOracle));

    /// <summary>Backup page text.</summary>
    public static string BackupNoDb2 => Get(nameof(BackupNoDb2));

    /// <summary>Backup page text.</summary>
    public static string BackupNoCluster => Get(nameof(BackupNoCluster));

    /// <summary>Backup page text.</summary>
    public static string BackupNoManaged => Get(nameof(BackupNoManaged));

    /// <summary>Backup page text.</summary>
    public static string BackupNoOther => Get(nameof(BackupNoOther));

    /// <summary>Backup page text.</summary>
    public static string BackupErrorPath => Get(nameof(BackupErrorPath));

    /// <summary>Backup page text.</summary>
    public static string BackupErrorFolder => Get(nameof(BackupErrorFolder));

    /// <summary>Backup page text.</summary>
    public static string BackupErrorFile => Get(nameof(BackupErrorFile));

    /// <summary>Backup page text.</summary>
    public static string BackupErrorName => Get(nameof(BackupErrorName));

    /// <summary>Backup page text.</summary>
    public static string BackupErrorDatabase => Get(nameof(BackupErrorDatabase));

    /// <summary>Backup page text.</summary>
    public static string BackupErrorAuthentication => Get(nameof(BackupErrorAuthentication));

    /// <summary>Backup page text.</summary>
    public static string BackupErrorTls => Get(nameof(BackupErrorTls));

    /// <summary>Backup page text.</summary>
    public static string BackupErrorProgram => Get(nameof(BackupErrorProgram));

    /// <summary>Backup page text.</summary>
    public static string BackupErrorStart => Get(nameof(BackupErrorStart));

    /// <summary>Backup page text.</summary>
    public static string BackupErrorIo => Get(nameof(BackupErrorIo));

    /// <summary>Backup page text.</summary>
    public static string BackupErrorVerify => Get(nameof(BackupErrorVerify));

    /// <summary>Backup page text.</summary>
    public static string BackupErrorReadOnly => Get(nameof(BackupErrorReadOnly));


    /// <summary>Message text.</summary>
    public static string BackupDatabaseType => Get(nameof(BackupDatabaseType));

    /// <summary>Message text.</summary>
    public static string BackupSavedIn => Get(nameof(BackupSavedIn));


    /// <summary>Menu or window text.</summary>
    public static string MenuEditConnection => Get(nameof(MenuEditConnection));

    /// <summary>Menu or window text.</summary>
    public static string MenuConnectionFilter => Get(nameof(MenuConnectionFilter));

    /// <summary>Menu or window text.</summary>
    public static string MenuConnectNow => Get(nameof(MenuConnectNow));

    /// <summary>Menu or window text.</summary>
    public static string ConnectionFilterTitle => Get(nameof(ConnectionFilterTitle));

    /// <summary>Menu or window text.</summary>
    public static string ConnectionFilterHint => Get(nameof(ConnectionFilterHint));

    /// <summary>Menu or window text.</summary>
    public static string ConnectionFilterAll => Get(nameof(ConnectionFilterAll));

    /// <summary>Menu or window text.</summary>
    public static string ConnectionFilterApply => Get(nameof(ConnectionFilterApply));

    /// <summary>Menu or window text.</summary>
    public static string ConnectionFilterCancel => Get(nameof(ConnectionFilterCancel));


    /// <inheritdoc/>
    public static string ExplorerNewTable => Get(nameof(ExplorerNewTable));

    /// <inheritdoc/>
    public static string ExplorerAllTables => Get(nameof(ExplorerAllTables));

    /// <inheritdoc/>
    public static string ExplorerRefreshTables => Get(nameof(ExplorerRefreshTables));

    /// <inheritdoc/>
    public static string TableFilterTitle => Get(nameof(TableFilterTitle));

    /// <inheritdoc/>
    public static string TableFilterHint => Get(nameof(TableFilterHint));

    /// <inheritdoc/>
    public static string BackupErrorUnsafeFile => Get(nameof(BackupErrorUnsafeFile));

    /// <inheritdoc/>
    public static string DesignerTitle => Get(nameof(DesignerTitle));

    /// <inheritdoc/>
    public static string DesignerColumnTitle => Get(nameof(DesignerColumnTitle));

    /// <inheritdoc/>
    public static string DesignerProperties => Get(nameof(DesignerProperties));

    /// <inheritdoc/>
    public static string DesignerName => Get(nameof(DesignerName));

    /// <inheritdoc/>
    public static string DesignerColumnName => Get(nameof(DesignerColumnName));

    /// <inheritdoc/>
    public static string DesignerNumber => Get(nameof(DesignerNumber));

    /// <inheritdoc/>
    public static string DesignerType => Get(nameof(DesignerType));

    /// <inheritdoc/>
    public static string DesignerLength => Get(nameof(DesignerLength));

    /// <inheritdoc/>
    public static string DesignerNotNull => Get(nameof(DesignerNotNull));

    /// <inheritdoc/>
    public static string DesignerAutoIncrement => Get(nameof(DesignerAutoIncrement));

    /// <inheritdoc/>
    public static string DesignerDefault => Get(nameof(DesignerDefault));

    /// <inheritdoc/>
    public static string DesignerDescription => Get(nameof(DesignerDescription));

    /// <inheritdoc/>
    public static string DesignerKeys => Get(nameof(DesignerKeys));

    /// <inheritdoc/>
    public static string DesignerPrimaryKey => Get(nameof(DesignerPrimaryKey));

    /// <inheritdoc/>
    public static string DesignerUnique => Get(nameof(DesignerUnique));

    /// <inheritdoc/>
    public static string DesignerOk => Get(nameof(DesignerOk));

    /// <inheritdoc/>
    public static string DesignerTableName => Get(nameof(DesignerTableName));

    /// <inheritdoc/>
    public static string DesignerTableDescription => Get(nameof(DesignerTableDescription));

    /// <inheritdoc/>
    public static string DesignerNoDescription => Get(nameof(DesignerNoDescription));

    /// <inheritdoc/>
    public static string DesignerStrict => Get(nameof(DesignerStrict));

    /// <inheritdoc/>
    public static string DesignerTableType => Get(nameof(DesignerTableType));

    /// <inheritdoc/>
    public static string DesignerSave => Get(nameof(DesignerSave));

    /// <inheritdoc/>
    public static string DesignerRevert => Get(nameof(DesignerRevert));

    /// <inheritdoc/>
    public static string DesignerAdd => Get(nameof(DesignerAdd));

    /// <inheritdoc/>
    public static string DesignerEdit => Get(nameof(DesignerEdit));

    /// <inheritdoc/>
    public static string DesignerRemove => Get(nameof(DesignerRemove));

    /// <inheritdoc/>
    public static string DesignerConfirm => Get(nameof(DesignerConfirm));

    /// <inheritdoc/>
    public static string DesignerConfirmText => Get(nameof(DesignerConfirmText));

    /// <inheritdoc/>
    public static string DesignerColumns => Get(nameof(DesignerColumns));

    /// <inheritdoc/>
    public static string DesignerForeignKeys => Get(nameof(DesignerForeignKeys));

    /// <inheritdoc/>
    public static string DesignerIndexes => Get(nameof(DesignerIndexes));

    /// <inheritdoc/>
    public static string DesignerReferences => Get(nameof(DesignerReferences));

    /// <inheritdoc/>
    public static string DesignerTriggers => Get(nameof(DesignerTriggers));

    /// <inheritdoc/>
    public static string DesignerDdl => Get(nameof(DesignerDdl));

    /// <inheritdoc/>
    public static string DesignerVirtual => Get(nameof(DesignerVirtual));

    /// <inheritdoc/>
    public static string DesignerKind => Get(nameof(DesignerKind));

    /// <inheritdoc/>
    public static string DesignerColumnList => Get(nameof(DesignerColumnList));

    /// <inheritdoc/>
    public static string DesignerColumnsOrExpression => Get(nameof(DesignerColumnsOrExpression));

    /// <inheritdoc/>
    public static string DesignerKeysHint => Get(nameof(DesignerKeysHint));

    /// <inheritdoc/>
    public static string DesignerReferencedTable => Get(nameof(DesignerReferencedTable));

    /// <inheritdoc/>
    public static string DesignerReferencedColumns => Get(nameof(DesignerReferencedColumns));

    /// <inheritdoc/>
    public static string DesignerOnDelete => Get(nameof(DesignerOnDelete));

    /// <inheritdoc/>
    public static string DesignerOnUpdate => Get(nameof(DesignerOnUpdate));

    /// <inheritdoc/>
    public static string DesignerReferencesHint => Get(nameof(DesignerReferencesHint));

    /// <inheritdoc/>
    public static string DesignerTriggersHint => Get(nameof(DesignerTriggersHint));

    /// <inheritdoc/>
    public static string DesignerTriggerModel => Get(nameof(DesignerTriggerModel));

    /// <inheritdoc/>
    public static string DesignerExpression => Get(nameof(DesignerExpression));

    /// <inheritdoc/>
    public static string DesignerDataSource => Get(nameof(DesignerDataSource));

    /// <inheritdoc/>
    public static string DesignerSourceTable => Get(nameof(DesignerSourceTable));

    /// <inheritdoc/>
    public static string DesignerVirtualColumns => Get(nameof(DesignerVirtualColumns));

    /// <inheritdoc/>
    public static string DesignerVirtualKeys => Get(nameof(DesignerVirtualKeys));

    /// <inheritdoc/>
    public static string DesignerVirtualForeignKeys => Get(nameof(DesignerVirtualForeignKeys));

    /// <inheritdoc/>
    public static string DesignerVirtualReferences => Get(nameof(DesignerVirtualReferences));

    /// <inheritdoc/>
    public static string DesignerVirtualHint => Get(nameof(DesignerVirtualHint));

    /// <inheritdoc/>
    public static string DesignerUnavailable => Get(nameof(DesignerUnavailable));

    /// <inheritdoc/>
    public static string DesignerReadOnly => Get(nameof(DesignerReadOnly));

    /// <inheritdoc/>
    public static string DesignerCreated => Get(nameof(DesignerCreated));

    /// <inheritdoc/>
    public static string DesignerPartial => Get(nameof(DesignerPartial));

    /// <summary>({0} of {1})</summary>
    public static string FilteredCount => Get(nameof(FilteredCount));

    /// <summary>A filter is applied: some items are hidden.</summary>
    public static string FilteredTip => Get(nameof(FilteredTip));

    /// <summary>Choose columns…</summary>
    public static string DesignerChooseColumns => Get(nameof(DesignerChooseColumns));

    /// <summary>No columns to choose from.</summary>
    public static string DesignerNoColumns => Get(nameof(DesignerNoColumns));

    /// <summary>Expression, for example: age &gt;= 0</summary>
    public static string DesignerCheckExample => Get(nameof(DesignerCheckExample));

    /// <summary>Add at least one column on the Columns tab.</summary>
    public static string DesignerNeedColumn => Get(nameof(DesignerNeedColumn));

    /// <summary>Column {0} has no name.</summary>
    public static string DesignerColumnUnnamed => Get(nameof(DesignerColumnUnnamed));

    /// <summary>More than one column is named {0}.</summary>
    public static string DesignerColumnRepeated => Get(nameof(DesignerColumnRepeated));

    /// <summary>Key {0}: choose the columns.</summary>
    public static string DesignerKeyIncomplete => Get(nameof(DesignerKeyIncomplete));

    /// <summary>CHECK constraint {0}: write the expression.</summary>
    public static string DesignerCheckIncomplete => Get(nameof(DesignerCheckIncomplete));

    /// <summary>Foreign key {0}: choose the columns, the target table and as many target columns.</summary>
    public static string DesignerForeignIncomplete => Get(nameof(DesignerForeignIncomplete));

    /// <summary>Index {0}: give it a name and choose the columns.</summary>
    public static string DesignerIndexIncomplete => Get(nameof(DesignerIndexIncomplete));

    /// <summary>The type or length of a column is not valid.</summary>
    public static string DesignerTypeInvalid => Get(nameof(DesignerTypeInvalid));

    /// <summary>The default value or the CHECK expression is not valid.</summary>
    public static string DesignerExpressionInvalid => Get(nameof(DesignerExpressionInvalid));

    /// <summary>A name of the table, a column, a key or an index is not valid or is repeated.</summary>
    public static string DesignerNameInvalid => Get(nameof(DesignerNameInvalid));

    /// <summary>Download the tools</summary>
    public static string BackupDownload => Get(nameof(BackupDownload));

    /// <summary>Download</summary>
    public static string BackupDownloadConfirm => Get(nameof(BackupDownloadConfirm));

    /// <summary>Download {0} {1} from {2} ({3:0} MB, license {4})? The file is checked and stays in the application data folder; nothing is installed in Windows.</summary>
    public static string BackupDownloadQuestion => Get(nameof(BackupDownloadQuestion));

    /// <summary>Downloading the tools…</summary>
    public static string BackupDownloading => Get(nameof(BackupDownloading));

    /// <summary>Tools downloaded and ready to use.</summary>
    public static string BackupDownloaded => Get(nameof(BackupDownloaded));

    /// <summary>The file received is not the expected one and was discarded.</summary>
    public static string BackupDownloadIntegrity => Get(nameof(BackupDownloadIntegrity));

    /// <summary>The download failed. Check the network and try again.</summary>
    public static string BackupDownloadFailed => Get(nameof(BackupDownloadFailed));

    /// <summary>The tools could not be unpacked.</summary>
    public static string BackupDownloadUnpack => Get(nameof(BackupDownloadUnpack));

    /// <summary>There is no download for this program here. Install it from the vendor or your system packages and, if needed, point to its folder.</summary>
    public static string BackupInstallYourself => Get(nameof(BackupInstallYourself));

    /// <summary>the value does not fit the type of the column {0}.</summary>
    public static string EditValueInvalid => Get(nameof(EditValueInvalid));

    /// <summary>Clear Filters</summary>
    public static string MenuClearFilter => Get(nameof(MenuClearFilter));

    /// <summary>The structure of the table could not be read.</summary>
    public static string TableNotRead => Get(nameof(TableNotRead));

    /// <summary>This database has no such command (MERGE also needs a primary key).</summary>
    public static string TemplateUnsupported => Get(nameof(TemplateUnsupported));

    /// <summary>Copy of table {0}. Foreign keys are not copied.</summary>
    public static string PasteTableSource => Get(nameof(PasteTableSource));

    /// <summary>Paste table</summary>
    public static string PasteTableTitle => Get(nameof(PasteTableTitle));

    /// <summary>Name of the new table</summary>
    public static string PasteTableName => Get(nameof(PasteTableName));

    /// <summary>Copy the data too</summary>
    public static string PasteTableData => Get(nameof(PasteTableData));

    /// <summary>Review command</summary>
    public static string PasteTableReview => Get(nameof(PasteTableReview));

    /// <summary>Generate SQL</summary>
    public static string GenerateSql => Get(nameof(GenerateSql));

    /// <summary>Copy</summary>
    public static string TableCopy => Get(nameof(TableCopy));

    /// <summary>Paste</summary>
    public static string TablePaste => Get(nameof(TablePaste));

    /// <summary>Rename</summary>
    public static string TableRename => Get(nameof(TableRename));

    /// <summary>Delete table</summary>
    public static string TableDrop => Get(nameof(TableDrop));

    /// <summary>Create a new column</summary>
    public static string FolderNewColumn => Get(nameof(FolderNewColumn));

    /// <summary>Create a new foreign key</summary>
    public static string FolderNewForeignKey => Get(nameof(FolderNewForeignKey));

    /// <summary>Create a new key</summary>
    public static string FolderNewKey => Get(nameof(FolderNewKey));

    /// <summary>Create a new index</summary>
    public static string FolderNewIndex => Get(nameof(FolderNewIndex));

    /// <summary>Create a new trigger</summary>
    public static string FolderNewTrigger => Get(nameof(FolderNewTrigger));

    /// <summary>Create a new view</summary>
    public static string FolderNewView => Get(nameof(FolderNewView));

    /// <summary>Create a new item</summary>
    public static string FolderNewItem => Get(nameof(FolderNewItem));

    /// <summary>View {0}</summary>
    public static string FolderShowAll => Get(nameof(FolderShowAll));

    /// <summary>Filters...</summary>
    public static string FolderFilter => Get(nameof(FolderFilter));

    /// <summary>Check what the panel must show.</summary>
    public static string FolderFilterHint => Get(nameof(FolderFilterHint));

    /// <summary>Add to {0}</summary>
    public static string DesignerAlterTitle => Get(nameof(DesignerAlterTitle));

    /// <summary>Table {0} changed.</summary>
    public static string DesignerAltered => Get(nameof(DesignerAltered));

    /// <summary>Empty table</summary>
    public static string TableTruncate => Get(nameof(TableTruncate));

    /// <summary>Edit {0}</summary>
    public static string FolderEdit => Get(nameof(FolderEdit));

    /// <summary>Confirm and run</summary>
    public static string DesignerConfirmChanges => Get(nameof(DesignerConfirmChanges));

    /// <summary>Open trigger in the editor</summary>
    public static string DesignerTriggerOpen => Get(nameof(DesignerTriggerOpen));

    /// <summary>Nothing was changed.</summary>
    public static string DesignerNothingChanged => Get(nameof(DesignerNothingChanged));

    /// <summary>The auto increment of an existing column cannot be changed here.</summary>
    public static string DesignerIdentityUnchangeable => Get(nameof(DesignerIdentityUnchangeable));

    /// <summary>Column {0} has a comment, collation or expression that would be lost; change it in the SQL editor.</summary>
    public static string DesignerColumnLocked => Get(nameof(DesignerColumnLocked));

    /// <summary>Index {0} is partial and its condition would be lost; change it in the SQL editor.</summary>
    public static string DesignerIndexLocked => Get(nameof(DesignerIndexLocked));

    /// <summary>The key ({0}) is used by foreign keys of other tables and cannot be dropped here.</summary>
    public static string DesignerKeyReferenced => Get(nameof(DesignerKeyReferenced));

    /// <summary>No columns</summary>
    public static string DesignerEmptyColumns => Get(nameof(DesignerEmptyColumns));

    /// <summary>No keys</summary>
    public static string DesignerEmptyKeys => Get(nameof(DesignerEmptyKeys));

    /// <summary>No foreign keys</summary>
    public static string DesignerEmptyForeignKeys => Get(nameof(DesignerEmptyForeignKeys));

    /// <summary>No indexes</summary>
    public static string DesignerEmptyIndexes => Get(nameof(DesignerEmptyIndexes));

    /// <summary>No references</summary>
    public static string DesignerEmptyReferences => Get(nameof(DesignerEmptyReferences));

    /// <summary>No triggers</summary>
    public static string DesignerEmptyTriggers => Get(nameof(DesignerEmptyTriggers));

    /// <summary>No DDL to show</summary>
    public static string DesignerEmptyDdl => Get(nameof(DesignerEmptyDdl));

    /// <summary>No virtual items</summary>
    public static string DesignerEmptyVirtual => Get(nameof(DesignerEmptyVirtual));

    /// <summary>Create a group</summary>
    public static string GroupCreate => Get(nameof(GroupCreate));

    /// <summary>Rename</summary>
    public static string GroupRename => Get(nameof(GroupRename));

    /// <summary>Delete group</summary>
    public static string GroupDelete => Get(nameof(GroupDelete));

    /// <summary>Group name</summary>
    public static string GroupName => Get(nameof(GroupName));

    /// <summary>Type the name of the group.</summary>
    public static string GroupNameRequired => Get(nameof(GroupNameRequired));

    /// <summary>A group name has at most {0} characters.</summary>
    public static string GroupNameTooLong => Get(nameof(GroupNameTooLong));

    /// <summary>There is a group with this name already.</summary>
    public static string GroupNameTaken => Get(nameof(GroupNameTaken));

    /// <summary>OK</summary>
    public static string PromptOk => Get(nameof(PromptOk));

    /// <summary>Minimize</summary>
    public static string PanelMinimize => Get(nameof(PanelMinimize));

    /// <summary>Maximize</summary>
    public static string PanelMaximize => Get(nameof(PanelMaximize));

    /// <summary>Refresh connection</summary>
    public static string ConnectionRefresh => Get(nameof(ConnectionRefresh));

    /// <summary>Manage groups</summary>
    public static string GroupManage => Get(nameof(GroupManage));

    /// <summary>{0} — {1} connection(s)</summary>
    public static string GroupManageLine => Get(nameof(GroupManageLine));

    /// <summary>Close</summary>
    public static string GroupManageClose => Get(nameof(GroupManageClose));

    /// <summary>Filter groups</summary>
    public static string GroupFilterTitle => Get(nameof(GroupFilterTitle));

    /// <summary>Check the groups the panel shows. A group with an open connection stays visible.</summary>
    public static string GroupFilterHint => Get(nameof(GroupFilterHint));

    /// <summary>No editor is open. Use the + button or Ctrl+E to open one.</summary>
    public static string EditorNoTabs => Get(nameof(EditorNoTabs));

    /// <summary>Full screen</summary>
    public static string DiagramFullScreen => Get(nameof(DiagramFullScreen));

    /// <summary>Leave full screen (Esc)</summary>
    public static string DiagramExitFullScreen => Get(nameof(DiagramExitFullScreen));

    /// <summary>SSL mode</summary>
    public static string SslMode => Get(nameof(SslMode));

    /// <summary>Connector default</summary>
    public static string SslModeDefault => Get(nameof(SslModeDefault));

    /// <summary>CA certificate</summary>
    public static string SslCa => Get(nameof(SslCa));

    /// <summary>Server certificate</summary>
    public static string SslServerCertificate => Get(nameof(SslServerCertificate));

    /// <summary>Client certificate</summary>
    public static string SslClientCertificate => Get(nameof(SslClientCertificate));

    /// <summary>Client private key</summary>
    public static string SslClientKey => Get(nameof(SslClientKey));

    /// <summary>Certificates and keys</summary>
    public static string SslFiles => Get(nameof(SslFiles));

    /// <summary>Warning: this mode does not fully validate the server, and the connection can be intercepted.</summary>
    public static string SslWarning => Get(nameof(SslWarning));

    /// <summary>The files are optional, in PEM format, and the private key cannot have a passphrase. The application stores only the path.</summary>
    public static string SslHint => Get(nameof(SslHint));

    /// <summary>All</summary>
    public static string ModelSchemaAll => Get(nameof(ModelSchemaAll));

    /// <summary>Copy data</summary>
    public static string CompareCopyData => Get(nameof(CompareCopyData));

    /// <summary>Copy {0} row(s) of {1} table(s) from "{2}" to "{3}"? The target tables must be empty; if anything fails, nothing is kept.</summary>
    public static string CompareCopyConfirm => Get(nameof(CompareCopyConfirm));

    /// <summary>Confirm the copy of the data.</summary>
    public static string CompareCopyAsk => Get(nameof(CompareCopyAsk));

    /// <summary>The source tables have no rows to copy.</summary>
    public static string CompareCopyNoRows => Get(nameof(CompareCopyNoRows));

    /// <summary>Copy cancelled: nothing was written to the target.</summary>
    public static string CompareCopyCancelled => Get(nameof(CompareCopyCancelled));

    /// <summary>Copying the data…</summary>
    public static string CompareCopying => Get(nameof(CompareCopying));

    /// <summary>Copying {0}: {1} of {2} row(s)…</summary>
    public static string CompareCopyProgress => Get(nameof(CompareCopyProgress));

    /// <summary>SUCCESS: data copied, {0} row(s) into {1} table(s).</summary>
    public static string CompareCopyDone => Get(nameof(CompareCopyDone));

    /// <summary>{0} zero date(s) (0000-00-00) became null.</summary>
    public static string CompareCopyZeroDates => Get(nameof(CompareCopyZeroDates));

    /// <summary>The databases changed since the confirmation. Ask for the copy again.</summary>
    public static string CompareCopyChanged => Get(nameof(CompareCopyChanged));

    /// <summary>FAILURE: the data was not copied. Error in table {0}; nothing was kept in the target. Reason: {1}</summary>
    public static string CompareCopyFailed => Get(nameof(CompareCopyFailed));

    /// <summary>Analysing the data to copy…</summary>
    public static string CompareCopyAnalysing => Get(nameof(CompareCopyAnalysing));

    /// <summary>Analysing table {0} ({1} of {2})…</summary>
    public static string CompareCopyAnalysingTable => Get(nameof(CompareCopyAnalysingTable));

    /// <summary>The analysis of the copy was stopped. Use "Copy data" to try again.</summary>
    public static string CompareCopyAnalysisStopped => Get(nameof(CompareCopyAnalysisStopped));

    /// <summary>Hostname (FQDN)</summary>
    public static string EditorHostName => Get(nameof(EditorHostName));

    /// <summary>File</summary>
    public static string EditorFile => Get(nameof(EditorFile));

    /// <summary>Enter the hostname.</summary>
    public static string EditorHostRequired => Get(nameof(EditorHostRequired));

    /// <summary>Enter the file.</summary>
    public static string EditorFileRequired => Get(nameof(EditorFileRequired));

    /// <summary>Then the rows of "{0}" are copied into the empty tables; tables that already have rows are not changed.</summary>
    public static string CompareConfirmWithData => Get(nameof(CompareConfirmWithData));

    /// <summary>Tables that already had rows were not changed: {0}.</summary>
    public static string CompareCopySkipped => Get(nameof(CompareCopySkipped));

    /// <summary>Severe</summary>
    public static string CompareSeveritySevere => Get(nameof(CompareSeveritySevere));

    /// <summary>Attention</summary>
    public static string CompareSeverityMedium => Get(nameof(CompareSeverityMedium));

    /// <summary>Notice</summary>
    public static string CompareSeverityNotice => Get(nameof(CompareSeverityNotice));

    /// <summary>Export…</summary>
    public static string CompareExport => Get(nameof(CompareExport));

    /// <summary>Schema comparison</summary>
    public static string CompareExportTitle => Get(nameof(CompareExportTitle));

    /// <summary>comparison</summary>
    public static string CompareExportFileName => Get(nameof(CompareExportFileName));

    /// <summary>Comparison exported to {0}.</summary>
    public static string CompareExported => Get(nameof(CompareExported));

    /// <summary>Replace the data of the target</summary>
    public static string CompareReplaceTarget => Get(nameof(CompareReplaceTarget));

    /// <summary>Table</summary>
    public static string CompareSummaryTable => Get(nameof(CompareSummaryTable));

    /// <summary>Source</summary>
    public static string CompareSummarySource => Get(nameof(CompareSummarySource));

    /// <summary>Target before</summary>
    public static string CompareSummaryTarget => Get(nameof(CompareSummaryTarget));

    /// <summary>Copied</summary>
    public static string CompareSummaryWritten => Get(nameof(CompareSummaryWritten));

    /// <summary>State</summary>
    public static string CompareSummaryState => Get(nameof(CompareSummaryState));

    /// <summary>Skipped: the target already has rows</summary>
    public static string CompareSummarySkipped => Get(nameof(CompareSummarySkipped));

    /// <summary>Copied</summary>
    public static string CompareSummaryCopied => Get(nameof(CompareSummaryCopied));

    /// <summary>Replaced</summary>
    public static string CompareSummaryReplaced => Get(nameof(CompareSummaryReplaced));

    /// <summary>To copy</summary>
    public static string CompareSummaryToCopy => Get(nameof(CompareSummaryToCopy));

    /// <summary>To delete and copy</summary>
    public static string CompareSummaryToReplace => Get(nameof(CompareSummaryToReplace));

    /// <summary>WARNING: these rows of "{0}" will be deleted: {1}.</summary>
    public static string CompareCopyWillDelete => Get(nameof(CompareCopyWillDelete));

    /// <summary>Nothing was copied: every target table already has rows. To replace them, tick "Replace the data of the target".</summary>
    public static string CompareCopyAllHaveRows => Get(nameof(CompareCopyAllHaveRows));

    /// <summary>Not copied</summary>
    public static string CompareSummaryNotCopied => Get(nameof(CompareSummaryNotCopied));

    /// <summary>Failed: nothing was kept</summary>
    public static string CompareSummaryFailed => Get(nameof(CompareSummaryFailed));

    /// <summary>FAILURE: the data was not copied. Reason: {0}</summary>
    public static string CompareCopyNotDone => Get(nameof(CompareCopyNotDone));

    /// <summary>FAILURE: the data was not copied. Reason: the analysis took more than {0} minutes. Use "Copy data" to try again.</summary>
    public static string CompareCopyAnalysisTimeout => Get(nameof(CompareCopyAnalysisTimeout));

    /// <summary>UI text CompareReopening.</summary>
    public static string CompareReopening => Get(nameof(CompareReopening));

    /// <summary>UI text CompareReopenFailed.</summary>
    public static string CompareReopenFailed => Get(nameof(CompareReopenFailed));

    /// <summary>UI text CompareReopenAsk.</summary>
    public static string CompareReopenAsk => Get(nameof(CompareReopenAsk));

    /// <summary>UI text CompareCopyUnknown.</summary>
    public static string CompareCopyUnknown => Get(nameof(CompareCopyUnknown));

    /// <summary>UI text CompareSummaryUnknown.</summary>
    public static string CompareSummaryUnknown => Get(nameof(CompareSummaryUnknown));

    /// <summary>To bring the rows, use "Copy data".</summary>
    public static string CompareCopyHint => Get(nameof(CompareCopyHint));

    /// <summary>Then the data of "{0}" replaces that of the target; before any row is deleted, the list is shown and confirmed.</summary>
    public static string CompareConfirmWithReplace => Get(nameof(CompareConfirmWithReplace));

    /// <summary>Database number (optional)</summary>
    public static string EditorRedisDatabase => Get(nameof(EditorRedisDatabase));

    /// <summary>0 to 255; empty uses 0</summary>
    public static string EditorRedisDatabaseHint => Get(nameof(EditorRedisDatabaseHint));

    /// <summary>Redis numbers its databases. The name typed is ignored and the connection uses database 0.</summary>
    public static string EditorRedisNameIgnored => Get(nameof(EditorRedisNameIgnored));

    /// <summary>For a DuckDB server (host, port, user and password), choose the authentication "User name and password".</summary>
    public static string EditorDuckDbServerHint => Get(nameof(EditorDuckDbServerHint));

    /// <summary>Keep the tables that only the current structure has</summary>
    public static string CompareKeepExtraTables => Get(nameof(CompareKeepExtraTables));

    /// <summary>History shows the commands you ran on each connection. Open a command in the editor to review it or run it again, nothing runs by itself. In the settings you choose what is kept and for how long. Everything stays on this computer only.</summary>
    public static string HistoryIntro => Get(nameof(HistoryIntro));

    /// <summary>Available on this computer</summary>
    public static string AiMarkFound => Get(nameof(AiMarkFound));

    /// <summary>Not found on this computer</summary>
    public static string AiMarkMissing => Get(nameof(AiMarkMissing));

    /// <summary>Remote service</summary>
    public static string AiMarkRemote => Get(nameof(AiMarkRemote));

    /// <summary>Ollama is installed but not running. Open the Ollama app and use "Test and list models".</summary>
    public static string AiOllamaStopped => Get(nameof(AiOllamaStopped));

    /// <summary>Alerts firing now</summary>
    public static string AlertsFiringNow => Get(nameof(AlertsFiringNow));

    /// <summary>Fired at {0}, with the value {1}.</summary>
    public static string AlertsFiringSince => Get(nameof(AlertsFiringSince));

    /// <summary>Dismiss: remove this alert from the status bar</summary>
    public static string AlertsDismiss => Get(nameof(AlertsDismiss));

    /// <summary>Data transfer</summary>
    public static string WizardTitle => Get(nameof(WizardTitle));

    /// <summary>Import source</summary>
    public static string WizardSource => Get(nameof(WizardSource));

    /// <summary>Input file</summary>
    public static string WizardFile => Get(nameof(WizardFile));

    /// <summary>Table mapping</summary>
    public static string WizardMapping => Get(nameof(WizardMapping));

    /// <summary>Data load settings</summary>
    public static string WizardLoad => Get(nameof(WizardLoad));

    /// <summary>Confirmation</summary>
    public static string WizardConfirm => Get(nameof(WizardConfirm));

    /// <summary>Close</summary>
    public static string WizardClose => Get(nameof(WizardClose));

    /// <summary>Destination</summary>
    public static string WizardDestination => Get(nameof(WizardDestination));

    /// <summary>Source format</summary>
    public static string WizardFormat => Get(nameof(WizardFormat));

    /// <summary>Browse...</summary>
    public static string WizardBrowse => Get(nameof(WizardBrowse));

    /// <summary>No file chosen.</summary>
    public static string WizardNoFile => Get(nameof(WizardNoFile));

    /// <summary>Importer settings</summary>
    public static string WizardReading => Get(nameof(WizardReading));

    /// <summary>Column delimiter (empty uses the format default)</summary>
    public static string WizardDelimiter => Get(nameof(WizardDelimiter));

    /// <summary>Destination table</summary>
    public static string WizardTable => Get(nameof(WizardTable));

    /// <summary>Import data...</summary>
    public static string MenuImportData => Get(nameof(MenuImportData));

    /// <summary>Export data...</summary>
    public static string MenuExportData => Get(nameof(MenuExportData));

    /// <summary>Compare/Migrate</summary>
    public static string MenuCompareMigrate => Get(nameof(MenuCompareMigrate));

    /// <summary>Rename</summary>
    public static string MenuRenameConnection => Get(nameof(MenuRenameConnection));

    /// <summary>View model</summary>
    public static string MenuViewModel => Get(nameof(MenuViewModel));

    /// <summary>View column</summary>
    public static string MenuViewColumn => Get(nameof(MenuViewColumn));

    /// <summary>Edit...</summary>
    public static string MenuEditSubmenu => Get(nameof(MenuEditSubmenu));

    /// <summary>Columns</summary>
    public static string SubColumns => Get(nameof(SubColumns));

    /// <summary>Keys</summary>
    public static string SubKeys => Get(nameof(SubKeys));

    /// <summary>Foreign keys</summary>
    public static string SubForeignKeys => Get(nameof(SubForeignKeys));

    /// <summary>References</summary>
    public static string SubReferences => Get(nameof(SubReferences));

    /// <summary>Indexes</summary>
    public static string SubIndexes => Get(nameof(SubIndexes));

    /// <summary>Triggers</summary>
    public static string SubTriggers => Get(nameof(SubTriggers));

    /// <summary>Rename connection</summary>
    public static string RenameConnectionTitle => Get(nameof(RenameConnectionTitle));

    /// <summary>Name</summary>
    public static string RenameConnectionLabel => Get(nameof(RenameConnectionLabel));

    /// <summary>The desired and the current structure are already chosen.</summary>
    public static string CompareBothChosen => Get(nameof(CompareBothChosen));

    /// <summary>Select</summary>
    public static string SelectPlaceholder => Get(nameof(SelectPlaceholder));

    /// <summary>Existing table</summary>
    public static string WizardExistingTable => Get(nameof(WizardExistingTable));

    /// <summary>New table</summary>
    public static string WizardNewTable => Get(nameof(WizardNewTable));

    /// <summary>Name of the new table</summary>
    public static string WizardNewName => Get(nameof(WizardNewName));

    /// <summary>Schema</summary>
    public static string WizardSchema => Get(nameof(WizardSchema));

    /// <summary>Columns (check the ones to include; the type was suggested by the file content)</summary>
    public static string WizardColumns => Get(nameof(WizardColumns));

    /// <summary>Type</summary>
    public static string WizardColumnType => Get(nameof(WizardColumnType));

    /// <summary>Create table</summary>
    public static string WizardCreate => Get(nameof(WizardCreate));

    /// <summary>Table created. Check the summary and confirm to import the data.</summary>
    public static string WizardCreated => Get(nameof(WizardCreated));

    /// <summary>The table was created but is not in the list. Close and import from the table in the explorer.</summary>
    public static string WizardCreatedNotFound => Get(nameof(WizardCreatedNotFound));

    /// <summary>Schema *</summary>
    public static string WizardSchemaRequired => Get(nameof(WizardSchemaRequired));

    /// <summary>Name of the new table *</summary>
    public static string WizardNewNameRequired => Get(nameof(WizardNewNameRequired));

    /// <summary>Destination table *</summary>
    public static string WizardTableRequired => Get(nameof(WizardTableRequired));

    /// <summary>Sheet *</summary>
    public static string WizardSheetRequired => Get(nameof(WizardSheetRequired));

    /// <summary>Map at least one column.</summary>
    public static string WizardMapOne => Get(nameof(WizardMapOne));

    /// <summary>The file has empty values in this column: those rows will not be inserted.</summary>
    public static string WizardNotNullEmpty => Get(nameof(WizardNotNullEmpty));

    /// <summary>Valid rows are inserted and stay in the database even if others fail; importing the same file again may duplicate rows.</summary>
    public static string ImportPartialNotice => Get(nameof(ImportPartialNotice));

    /// <summary>Table: {0} · File: {1}</summary>
    public static string ImportResultTarget => Get(nameof(ImportResultTarget));

    /// <summary>Rows read: {0} · Inserted: {1} · Not inserted: {2}</summary>
    public static string ImportResultCounts => Get(nameof(ImportResultCounts));

    /// <summary>Line {0}: {1}{2}</summary>
    public static string ImportResultRow => Get(nameof(ImportResultRow));

    /// <summary>… and {0} more; save the report to see all.</summary>
    public static string ImportResultMore => Get(nameof(ImportResultMore));

    /// <summary>The import stopped: {0} Rows already inserted: {1}.</summary>
    public static string ImportStopped => Get(nameof(ImportStopped));

    /// <summary>Save report:</summary>
    public static string ImportReportSave => Get(nameof(ImportReportSave));

    /// <summary>Line</summary>
    public static string ImportReportLine => Get(nameof(ImportReportLine));

    /// <summary>Status</summary>
    public static string ImportReportStatus => Get(nameof(ImportReportStatus));

    /// <summary>Reason</summary>
    public static string ImportReportReason => Get(nameof(ImportReportReason));

    /// <summary>Inserted</summary>
    public static string ImportReportInserted => Get(nameof(ImportReportInserted));

    /// <summary>Not inserted</summary>
    public static string ImportReportNotInserted => Get(nameof(ImportReportNotInserted));

    /// <summary>Not processed</summary>
    public static string ImportReportNotProcessed => Get(nameof(ImportReportNotProcessed));

    /// <summary>Report saved to {0}.</summary>
    public static string ImportReportSaved => Get(nameof(ImportReportSaved));

    /// <summary>The report could not be saved: {0}</summary>
    public static string ImportReportFailed => Get(nameof(ImportReportFailed));

    /// <summary>Run</summary>
    public static string EditorMenuRun => Get(nameof(EditorMenuRun));

    /// <summary>File</summary>
    public static string EditorMenuFile => Get(nameof(EditorMenuFile));

    /// <summary>Format</summary>
    public static string EditorMenuFormat => Get(nameof(EditorMenuFormat));

    /// <summary>SQL query</summary>
    public static string EditorRunQuery => Get(nameof(EditorRunQuery));

    /// <summary>SQL script</summary>
    public static string EditorRunScript => Get(nameof(EditorRunScript));

    /// <summary>SQL query in a new tab</summary>
    public static string EditorRunNewResult => Get(nameof(EditorRunNewResult));

    /// <summary>Rename the SQL script</summary>
    public static string EditorRenameScript => Get(nameof(EditorRenameScript));

    /// <summary>Revert</summary>
    public static string EditorRevert => Get(nameof(EditorRevert));

    /// <summary>Import a SQL script</summary>
    public static string EditorImportScript => Get(nameof(EditorImportScript));

    /// <summary>Export the SQL script</summary>
    public static string EditorExportScript => Get(nameof(EditorExportScript));

    /// <summary>Format SQL</summary>
    public static string EditorFormatSql => Get(nameof(EditorFormatSql));

    /// <summary>To upper case</summary>
    public static string EditorUpper => Get(nameof(EditorUpper));

    /// <summary>To lower case</summary>
    public static string EditorLower => Get(nameof(EditorLower));

    /// <summary>Remove spaces</summary>
    public static string EditorRemoveSpaces => Get(nameof(EditorRemoveSpaces));

    /// <summary>Remove leading spaces</summary>
    public static string EditorTrimStart => Get(nameof(EditorTrimStart));

    /// <summary>Remove trailing spaces</summary>
    public static string EditorTrimEnd => Get(nameof(EditorTrimEnd));

    /// <summary>Comment the line</summary>
    public static string EditorComment => Get(nameof(EditorComment));

    /// <summary>Uncomment into SQL</summary>
    public static string EditorUncomment => Get(nameof(EditorUncomment));

    /// <summary>SQL assistant</summary>
    public static string EditorAssist => Get(nameof(EditorAssist));

    /// <summary>Select All</summary>
    public static string EditorSelectAll => Get(nameof(EditorSelectAll));

    /// <summary>Discard the changes to {0} and go back to the saved text?</summary>
    public static string EditorRevertQuestion => Get(nameof(EditorRevertQuestion));

    /// <summary>The name has characters a file cannot have.</summary>
    public static string ScriptNameInvalid => Get(nameof(ScriptNameInvalid));

    /// <summary>Could not rename: {0}</summary>
    public static string ScriptRenameFailed => Get(nameof(ScriptRenameFailed));

    /// <summary>Script exported to {0}.</summary>
    public static string ScriptExported => Get(nameof(ScriptExported));

    /// <summary>Warning: only the first {0} rows of the file were read.</summary>
    public static string ImportResultTruncated => Get(nameof(ImportResultTruncated));

    /// <summary>Import</summary>
    public static string ImportConfirmRun => Get(nameof(ImportConfirmRun));

    /// <summary>Filter</summary>
    public static string GridFilter => Get(nameof(GridFilter));

    /// <summary>Sort</summary>
    public static string GridSort => Get(nameof(GridSort));

    /// <summary>Ascending</summary>
    public static string GridSortAscending => Get(nameof(GridSortAscending));

    /// <summary>Descending</summary>
    public static string GridSortDescending => Get(nameof(GridSortDescending));

    /// <summary>Edit</summary>
    public static string GridEdit => Get(nameof(GridEdit));

    /// <summary>Vacuum table</summary>
    public static string VacuumTable => Get(nameof(VacuumTable));

    /// <summary>Vacuum database</summary>
    public static string VacuumDatabase => Get(nameof(VacuumDatabase));

    /// <summary>In DuckDB, VACUUM only refreshes the statistics; it does not free disk space.</summary>
    public static string VacuumStatisticsOnly => Get(nameof(VacuumStatisticsOnly));

    /// <summary>Vacuum can take a while and block access while it runs.</summary>
    public static string ConfirmVacuum => Get(nameof(ConfirmVacuum));

    /// <summary>template</summary>
    public static string SnippetKind => Get(nameof(SnippetKind));

    /// <summary>First 100 rows of a table</summary>
    public static string SnippetSel => Get(nameof(SnippetSel));

    /// <summary>Query with a condition</summary>
    public static string SnippetSelw => Get(nameof(SnippetSelw));

    /// <summary>Row count</summary>
    public static string SnippetCnt => Get(nameof(SnippetCnt));

    /// <summary>Grouping with count</summary>
    public static string SnippetGrp => Get(nameof(SnippetGrp));

    /// <summary>Join of two tables</summary>
    public static string SnippetJn => Get(nameof(SnippetJn));

    /// <summary>Left join</summary>
    public static string SnippetLj => Get(nameof(SnippetLj));

    /// <summary>Insert a row</summary>
    public static string SnippetIns => Get(nameof(SnippetIns));

    /// <summary>Update rows</summary>
    public static string SnippetUpd => Get(nameof(SnippetUpd));

    /// <summary>Delete rows</summary>
    public static string SnippetDel => Get(nameof(SnippetDel));

    /// <summary>Create a table</summary>
    public static string SnippetCt => Get(nameof(SnippetCt));

    /// <summary>Code templates</summary>
    public static string SnippetTitle => Get(nameof(SnippetTitle));

    /// <summary>Code templates...</summary>
    public static string SnippetMenu => Get(nameof(SnippetMenu));

    /// <summary>All databases</summary>
    public static string SnippetAllDialects => Get(nameof(SnippetAllDialects));

    /// <summary>Built-in templates of</summary>
    public static string SnippetViewDialect => Get(nameof(SnippetViewDialect));

    /// <summary>Built-in</summary>
    public static string SnippetBuiltIn => Get(nameof(SnippetBuiltIn));

    /// <summary>Abbreviation</summary>
    public static string SnippetAbbreviation => Get(nameof(SnippetAbbreviation));

    /// <summary>Description</summary>
    public static string SnippetDescription => Get(nameof(SnippetDescription));

    /// <summary>Database</summary>
    public static string SnippetDialect => Get(nameof(SnippetDialect));

    /// <summary>Command</summary>
    public static string SnippetBody => Get(nameof(SnippetBody));

    /// <summary>Offer in the editor</summary>
    public static string SnippetEnabled => Get(nameof(SnippetEnabled));

    /// <summary>Use ${name} for a field and ${cursor} for where the caret stays. A template only writes text, it never runs. Do not keep passwords or keys: the text is stored unencrypted on this computer.</summary>
    public static string SnippetHint => Get(nameof(SnippetHint));

    /// <summary>New</summary>
    public static string SnippetNew => Get(nameof(SnippetNew));

    /// <summary>Duplicate</summary>
    public static string SnippetDuplicateAction => Get(nameof(SnippetDuplicateAction));

    /// <summary>Save</summary>
    public static string SnippetSave => Get(nameof(SnippetSave));

    /// <summary>Delete</summary>
    public static string SnippetDelete => Get(nameof(SnippetDelete));

    /// <summary>Import...</summary>
    public static string SnippetImport => Get(nameof(SnippetImport));

    /// <summary>Export...</summary>
    public static string SnippetExport => Get(nameof(SnippetExport));

    /// <summary>Close</summary>
    public static string SnippetClose => Get(nameof(SnippetClose));

    /// <summary>Delete the template {0}?</summary>
    public static string SnippetDeleteConfirm => Get(nameof(SnippetDeleteConfirm));

    /// <summary>Template saved.</summary>
    public static string SnippetSaved => Get(nameof(SnippetSaved));

    /// <summary>Template deleted.</summary>
    public static string SnippetDeleted => Get(nameof(SnippetDeleted));

    /// <summary>Templates exported.</summary>
    public static string SnippetExported => Get(nameof(SnippetExported));

    /// <summary>Imported: {0}. Already there: {1}. Refused: {2}.</summary>
    public static string SnippetImported => Get(nameof(SnippetImported));

    /// <summary>There is already a template with this abbreviation for this database.</summary>
    public static string SnippetDuplicate => Get(nameof(SnippetDuplicate));

    /// <summary>The abbreviation has up to 30 letters, digits or underscores.</summary>
    public static string SnippetBadAbbreviation => Get(nameof(SnippetBadAbbreviation));

    /// <summary>The command is empty or too long.</summary>
    public static string SnippetBadBody => Get(nameof(SnippetBadBody));

    /// <summary>A template cannot carry passwords or keys.</summary>
    public static string SnippetCredentials => Get(nameof(SnippetCredentials));

    /// <summary>The file is not a valid file of templates.</summary>
    public static string SnippetBadFile => Get(nameof(SnippetBadFile));

    /// <summary>The file could not be read or written.</summary>
    public static string SnippetFileFailed => Get(nameof(SnippetFileFailed));

    /// <summary>Code templates (JSON)</summary>
    public static string SnippetFiles => Get(nameof(SnippetFiles));

    /// <summary>estimated rows: {0}</summary>
    public static string PlanRows => Get(nameof(PlanRows));

    /// <summary>cost: {0}</summary>
    public static string PlanCost => Get(nameof(PlanCost));

    /// <summary>costliest step</summary>
    public static string PlanCostliest => Get(nameof(PlanCostliest));

    /// <summary>Estimated plan ({0}). The statement was not run.</summary>
    public static string PlanOrigin => Get(nameof(PlanOrigin));

    /// <summary>The plan could not be read as a tree; this is the original text ({0}).</summary>
    public static string PlanNoTree => Get(nameof(PlanNoTree));

    /// <summary>Original text</summary>
    public static string PlanOriginal => Get(nameof(PlanOriginal));

    /// <summary>Copy original plan</summary>
    public static string PlanCopy => Get(nameof(PlanCopy));

    /// <summary>Step details</summary>
    public static string PlanDetails => Get(nameof(PlanDetails));

    /// <summary>Plan {0}</summary>
    public static string PlanTabTitle => Get(nameof(PlanTabTitle));

    /// <summary>Explain plan</summary>
    public static string MenuExplainPlan => Get(nameof(MenuExplainPlan));

    /// <summary>Tooltip of the explain button of the editor side bar.</summary>
    public static string ExplainPlanTip => Get(nameof(ExplainPlanTip));

    /// <summary>Explain the statement plan</summary>
    public static string ShortcutExplainPlan => Get(nameof(ShortcutExplainPlan));

    /// <summary>This database has no execution plan view.</summary>
    public static string PlanUnsupported => Get(nameof(PlanUnsupported));

    /// <summary>Select the next occurrence</summary>
    public static string EditorAddNextOccurrence => Get(nameof(EditorAddNextOccurrence));

    /// <summary>Select all occurrences</summary>
    public static string EditorSelectOccurrences => Get(nameof(EditorSelectOccurrences));

    /// <summary>Add a cursor (Esc goes back to one)</summary>
    public static string EditorAddCursorClick => Get(nameof(EditorAddCursorClick));

    /// <summary>Column selection (or Alt+drag)</summary>
    public static string EditorColumnSelection => Get(nameof(EditorColumnSelection));

    /// <summary>Text</summary>
    public static string ValueTypeText => Get(nameof(ValueTypeText));

    /// <summary>Number</summary>
    public static string ValueTypeNumber => Get(nameof(ValueTypeNumber));

    /// <summary>Date</summary>
    public static string ValueTypeDate => Get(nameof(ValueTypeDate));

    /// <summary>Yes/no</summary>
    public static string ValueTypeBoolean => Get(nameof(ValueTypeBoolean));

    /// <summary>Null</summary>
    public static string ValueTypeNull => Get(nameof(ValueTypeNull));

    /// <summary>Script values</summary>
    public static string ValuesTitle => Get(nameof(ValuesTitle));

    /// <summary>:name is a parameter, sent apart from the SQL. ${{name}} is a piece of text written into the SQL before it runs, with no protection against injection. Values are kept in memory only.</summary>
    public static string ValuesHelp => Get(nameof(ValuesHelp));

    /// <summary>SQL that will run</summary>
    public static string ValuesPreview => Get(nameof(ValuesPreview));

    /// <summary>{0}: the text is not of type {1}.</summary>
    public static string ValuesWrong => Get(nameof(ValuesWrong));

    /// <summary>Cancel</summary>
    public static string ValuesCancel => Get(nameof(ValuesCancel));

    /// <summary>Graph</summary>
    public static string PlanGraph => Get(nameof(PlanGraph));

    /// <summary>Keep for comparison</summary>
    public static string PlanKeep => Get(nameof(PlanKeep));

    /// <summary>Compare with the kept one</summary>
    public static string PlanCompare => Get(nameof(PlanCompare));

    /// <summary>Plan kept. Explain another statement on this connection and compare.</summary>
    public static string PlanKept => Get(nameof(PlanKept));

    /// <summary>Kept → current. + new step, − step gone, ~ other numbers or index. Rows (≈) and cost ($) are the server’s estimates.</summary>
    public static string PlanCompareHelp => Get(nameof(PlanCompareHelp));

    /// <summary>Run and measure</summary>
    public static string MeasureButton => Get(nameof(MeasureButton));

    /// <summary>The statement below will really run to measure the plan. The transaction is rolled back at the end; effects outside it (sequences, external functions) are not. Continue?</summary>
    public static string MeasureQuestion => Get(nameof(MeasureQuestion));

    /// <summary>WARNING: this is a PRODUCTION connection. The query will use server resources and may hold locks.</summary>
    public static string MeasureProduction => Get(nameof(MeasureProduction));

    /// <summary>Run</summary>
    public static string MeasureConfirm => Get(nameof(MeasureConfirm));

    /// <summary>Do not run</summary>
    public static string MeasureDismiss => Get(nameof(MeasureDismiss));

    /// <summary>Running to measure…</summary>
    public static string MeasureRunning => Get(nameof(MeasureRunning));

    /// <summary>Cancel the run</summary>
    public static string MeasureStop => Get(nameof(MeasureStop));

    /// <summary>Measured plan ({0}). The statement ran and the transaction was rolled back.</summary>
    public static string PlanMeasured => Get(nameof(PlanMeasured));

    /// <summary>actual rows {0}</summary>
    public static string PlanActualRows => Get(nameof(PlanActualRows));

    /// <summary>{0} ms</summary>
    public static string PlanActualTime => Get(nameof(PlanActualTime));

    /// <summary>{0} times</summary>
    public static string PlanActualLoops => Get(nameof(PlanActualLoops));

    /// <summary>estimate far from actual</summary>
    public static string PlanMisestimated => Get(nameof(PlanMisestimated));

    /// <summary>Plan {0} (measured)</summary>
    public static string PlanMeasuredTabTitle => Get(nameof(PlanMeasuredTabTitle));

    /// <summary>The user of this connection is not allowed to read these server statistics. The plan of a statement is still available. On MySQL and MariaDB an administrator grants SELECT on performance_schema and sys; shared hosting usually does not offer it.</summary>
    public static string QueriesNoPermission => Get(nameof(QueriesNoPermission));

    /// <summary>Security</summary>
    public static string SecurityFolder => Get(nameof(SecurityFolder));

    /// <summary>Users</summary>
    public static string SecurityUsers => Get(nameof(SecurityUsers));

    /// <summary>Roles</summary>
    public static string SecurityRoles => Get(nameof(SecurityRoles));


    /// <summary>General</summary>
    public static string SecurityGeneral => Get(nameof(SecurityGeneral));

    /// <summary>Member of</summary>
    public static string SecurityMemberOf => Get(nameof(SecurityMemberOf));

    /// <summary>Members</summary>
    public static string SecurityMembers => Get(nameof(SecurityMembers));

    /// <summary>Privileges</summary>
    public static string SecurityPrivileges => Get(nameof(SecurityPrivileges));

    /// <summary>Type</summary>
    public static string SecurityColType => Get(nameof(SecurityColType));

    /// <summary>Object</summary>
    public static string SecurityColObject => Get(nameof(SecurityColObject));

    /// <summary>Privilege</summary>
    public static string SecurityColPrivilege => Get(nameof(SecurityColPrivilege));

    /// <summary>Can grant</summary>
    public static string SecurityColGrantable => Get(nameof(SecurityColGrantable));

    /// <summary>Origin</summary>
    public static string SecurityColOrigin => Get(nameof(SecurityColOrigin));

    /// <summary>Direct</summary>
    public static string SecurityDirect => Get(nameof(SecurityDirect));

    /// <summary>Through {0}</summary>
    public static string SecurityThrough => Get(nameof(SecurityThrough));

    /// <summary>Yes</summary>
    public static string SecurityYes => Get(nameof(SecurityYes));

    /// <summary>No</summary>
    public static string SecurityNo => Get(nameof(SecurityNo));

    /// <summary>None</summary>
    public static string SecurityNone => Get(nameof(SecurityNone));

    /// <summary>No limit</summary>
    public static string SecurityNoLimit => Get(nameof(SecurityNoLimit));

    /// <summary>Can log in</summary>
    public static string SecurityCanLogin => Get(nameof(SecurityCanLogin));

    /// <summary>Superuser</summary>
    public static string SecuritySuperuser => Get(nameof(SecuritySuperuser));

    /// <summary>Creates databases</summary>
    public static string SecurityCreateDatabase => Get(nameof(SecurityCreateDatabase));

    /// <summary>Creates roles</summary>
    public static string SecurityCreateRole => Get(nameof(SecurityCreateRole));

    /// <summary>Replication</summary>
    public static string SecurityReplication => Get(nameof(SecurityReplication));

    /// <summary>Inherits the privileges of its roles</summary>
    public static string SecurityInherit => Get(nameof(SecurityInherit));

    /// <summary>Connection limit</summary>
    public static string SecurityConnectionLimit => Get(nameof(SecurityConnectionLimit));

    /// <summary>Password valid until</summary>
    public static string SecurityValidUntil => Get(nameof(SecurityValidUntil));

    /// <summary>Read at {0}.</summary>
    public static string SecurityReadAt => Get(nameof(SecurityReadAt));

    /// <summary>Showing the first {0} privileges.</summary>
    public static string SecurityTruncated => Get(nameof(SecurityTruncated));

    /// <summary>New user</summary>
    public static string SecurityNewUser => Get(nameof(SecurityNewUser));

    /// <summary>New role</summary>
    public static string SecurityNewRole => Get(nameof(SecurityNewRole));

    /// <summary>New user...</summary>
    public static string SecurityNewUserMenu => Get(nameof(SecurityNewUserMenu));

    /// <summary>New role...</summary>
    public static string SecurityNewRoleMenu => Get(nameof(SecurityNewRoleMenu));

    /// <summary>Drop</summary>
    public static string SecurityDrop => Get(nameof(SecurityDrop));

    /// <summary>Pending changes</summary>
    public static string SecurityPending => Get(nameof(SecurityPending));

    /// <summary>Show SQL</summary>
    public static string SecurityPreview => Get(nameof(SecurityPreview));

    /// <summary>Discard</summary>
    public static string SecurityDiscard => Get(nameof(SecurityDiscard));

    /// <summary>Apply</summary>
    public static string SecurityApply => Get(nameof(SecurityApply));

    /// <summary>Cancel</summary>
    public static string SecurityCancel => Get(nameof(SecurityCancel));


    /// <summary>On the server (login or server role)</summary>
    public static string SecurityServerLevel => Get(nameof(SecurityServerLevel));

    /// <summary>Password valid until (yyyy-mm-dd)</summary>
    public static string SecurityValidUntilHint => Get(nameof(SecurityValidUntilHint));

    /// <summary>Login of the user</summary>
    public static string SecurityLogin => Get(nameof(SecurityLogin));

    /// <summary>New password</summary>
    public static string SecurityPassword => Get(nameof(SecurityPassword));

    /// <summary>Repeat the password</summary>
    public static string SecurityPasswordAgain => Get(nameof(SecurityPasswordAgain));



    /// <summary>Add to the role</summary>
    public static string SecurityAddRole => Get(nameof(SecurityAddRole));

    /// <summary>Remove from the role</summary>
    public static string SecurityRemoveRole => Get(nameof(SecurityRemoveRole));

    /// <summary>Revoke the selected one</summary>
    public static string SecurityRevoke => Get(nameof(SecurityRevoke));

    /// <summary>Grant</summary>
    public static string SecurityGrant => Get(nameof(SecurityGrant));

    /// <summary>Schema or database</summary>
    public static string SecuritySchema => Get(nameof(SecuritySchema));

    /// <summary>The connection limit is a whole number.</summary>
    public static string SecurityBadLimit => Get(nameof(SecurityBadLimit));

    /// <summary>The two passwords differ.</summary>
    public static string SecurityPasswordMismatch => Get(nameof(SecurityPasswordMismatch));

    /// <summary>Type the new password.</summary>
    public static string SecurityPasswordRequired => Get(nameof(SecurityPasswordRequired));

    /// <summary>Type the name.</summary>
    public static string SecurityNameRequired => Get(nameof(SecurityNameRequired));

    /// <summary>Type the object (or the schema, for all of its tables).</summary>
    public static string SecurityObjectRequired => Get(nameof(SecurityObjectRequired));

    /// <summary>Only direct grants that can be edited are revoked here.</summary>
    public static string SecurityNotRevocable => Get(nameof(SecurityNotRevocable));

    /// <summary>There is no pending change.</summary>
    public static string SecurityNothingPending => Get(nameof(SecurityNothingPending));

    /// <summary>{0} pending change(s).</summary>
    public static string SecurityPendingCount => Get(nameof(SecurityPendingCount));

    /// <summary>Create {0}</summary>
    public static string SecurityPendingCreate => Get(nameof(SecurityPendingCreate));

    /// <summary>Change the attributes</summary>
    public static string SecurityPendingAttributes => Get(nameof(SecurityPendingAttributes));

    /// <summary>Change the password</summary>
    public static string SecurityPendingPassword => Get(nameof(SecurityPendingPassword));

    /// <summary>Add to the role {0}</summary>
    public static string SecurityPendingGrantRole => Get(nameof(SecurityPendingGrantRole));

    /// <summary>Remove from the role {0}</summary>
    public static string SecurityPendingRevokeRole => Get(nameof(SecurityPendingRevokeRole));

    /// <summary>Grant {0} on {1}</summary>
    public static string SecurityPendingGrant => Get(nameof(SecurityPendingGrant));

    /// <summary>Revoke {0} on {1}</summary>
    public static string SecurityPendingRevoke => Get(nameof(SecurityPendingRevoke));

    /// <summary>Drop {0}</summary>
    public static string SecurityPendingDrop => Get(nameof(SecurityPendingDrop));

    /// <summary>Changes applied.</summary>
    public static string SecurityApplied => Get(nameof(SecurityApplied));

    /// <summary>Partially applied: {0} of {1} commands stayed. {2}</summary>
    public static string SecurityPartial => Get(nameof(SecurityPartial));

    /// <summary>WARNING: PRODUCTION connection.</summary>
    public static string SecurityProduction => Get(nameof(SecurityProduction));

    /// <summary>WARNING: this changes your own access; you may lose the connection or permissions.</summary>
    public static string SecurityWarnOwn => Get(nameof(SecurityWarnOwn));

    /// <summary>A user can no longer log in.</summary>
    public static string SecurityWarnLogin => Get(nameof(SecurityWarnLogin));

    /// <summary>A user or role will be dropped.</summary>
    public static string SecurityWarnDrop => Get(nameof(SecurityWarnDrop));

    /// <summary>Changes PUBLIC: it applies to everyone.</summary>
    public static string SecurityWarnPublic => Get(nameof(SecurityWarnPublic));

    /// <summary>The server would be left without a superuser.</summary>
    public static string SecurityWarnSuperuser => Get(nameof(SecurityWarnSuperuser));

    /// <summary>The commands are not undone together: a failure leaves the change partial.</summary>
    public static string SecurityWarnPartial => Get(nameof(SecurityWarnPartial));

    /// <summary>server</summary>
    public static string SecurityAtServer => Get(nameof(SecurityAtServer));

    /// <summary>database</summary>
    public static string SecurityAtDatabase => Get(nameof(SecurityAtDatabase));

    /// <summary>A user is an account that accesses the database. Fill in the fields and click Save: the SQL is shown for you to check, and nothing changes on the server before Apply.</summary>
    public static string SecurityIntroUser => Get(nameof(SecurityIntroUser));

    /// <summary>A role is a set of permissions: grant privileges to it and add the users who should receive them. Nothing changes on the server before Apply.</summary>
    public static string SecurityIntroRole => Get(nameof(SecurityIntroRole));

    /// <summary>PUBLIC is the built-in group that stands for every user: what it receives applies to everyone. It does not connect, cannot be dropped and is read-only here.</summary>
    public static string SecurityIntroPublic => Get(nameof(SecurityIntroPublic));

    /// <summary>User name</summary>
    public static string SecurityUserName => Get(nameof(SecurityUserName));

    /// <summary>Role name</summary>
    public static string SecurityRoleName => Get(nameof(SecurityRoleName));

    /// <summary>The name the account signs in with.</summary>
    public static string SecurityUserNameHelp => Get(nameof(SecurityUserNameHelp));

    /// <summary>Write user@host. The host says where the account may connect from: % allows any computer; localhost only the server itself.</summary>
    public static string SecurityHostNameHelp => Get(nameof(SecurityHostNameHelp));

    /// <summary>A name that says what the group may do, for example "reading" or "finance".</summary>
    public static string SecurityRoleNameHelp => Get(nameof(SecurityRoleNameHelp));

    /// <summary>Checked: created for the whole server. Unchecked: created only in this connection's database.</summary>
    public static string SecurityServerLevelHelp => Get(nameof(SecurityServerLevelHelp));

    /// <summary>The server login that enters this database as this user.</summary>
    public static string SecurityLoginHelp => Get(nameof(SecurityLoginHelp));

    /// <summary>Connection</summary>
    public static string SecurityConnection => Get(nameof(SecurityConnection));

    /// <summary>Uncheck to stop the account from signing in.</summary>
    public static string SecurityCanLoginHelp => Get(nameof(SecurityCanLoginHelp));

    /// <summary>How many connections the account may have open at once. Empty: no limit.</summary>
    public static string SecurityConnectionLimitHelp => Get(nameof(SecurityConnectionLimitHelp));

    /// <summary>After this date the password is no longer accepted. Empty: never expires.</summary>
    public static string SecurityValidUntilHelp => Get(nameof(SecurityValidUntilHelp));

    /// <summary>Password</summary>
    public static string SecurityPasswordGroup => Get(nameof(SecurityPasswordGroup));

    /// <summary>The password the account will sign in with. For an existing account, leave empty to keep it.</summary>
    public static string SecurityPasswordHelp => Get(nameof(SecurityPasswordHelp));

    /// <summary>Type the same password, to avoid a typing mistake.</summary>
    public static string SecurityPasswordAgainHelp => Get(nameof(SecurityPasswordAgainHelp));

    /// <summary>Server-wide permissions of the account</summary>
    public static string SecurityAccountPermissions => Get(nameof(SecurityAccountPermissions));

    /// <summary>Full access to the server, without privilege checks. Give it to administrators only.</summary>
    public static string SecuritySuperuserHelp => Get(nameof(SecuritySuperuserHelp));

    /// <summary>May create new databases.</summary>
    public static string SecurityCreateDatabaseHelp => Get(nameof(SecurityCreateDatabaseHelp));

    /// <summary>May create, change and drop users and roles.</summary>
    public static string SecurityCreateRoleHelp => Get(nameof(SecurityCreateRoleHelp));

    /// <summary>May copy the server's data to replicas and backups.</summary>
    public static string SecurityReplicationHelp => Get(nameof(SecurityReplicationHelp));

    /// <summary>Automatically uses the permissions of the roles it belongs to.</summary>
    public static string SecurityInheritHelp => Get(nameof(SecurityInheritHelp));

    /// <summary>Save</summary>
    public static string SecuritySave => Get(nameof(SecuritySave));

    /// <summary>Save shows the SQL at the top of the screen; the change is made only after Apply.</summary>
    public static string SecuritySaveHelp => Get(nameof(SecuritySaveHelp));

    /// <summary>Roles this account belongs to and receives permissions from. To remove one, select it in the list.</summary>
    public static string SecurityMemberOfHelp => Get(nameof(SecurityMemberOfHelp));

    /// <summary>Role to add</summary>
    public static string SecurityRoleToAdd => Get(nameof(SecurityRoleToAdd));

    /// <summary>May add other accounts to this role (ADMIN)</summary>
    public static string SecurityAdminOption => Get(nameof(SecurityAdminOption));

    /// <summary>Accounts that belong to this role.</summary>
    public static string SecurityMembersHelp => Get(nameof(SecurityMembersHelp));

    /// <summary>What can be done and on which objects. "Origin" says whether the permission was given directly or came from a role or PUBLIC.</summary>
    public static string SecurityPrivilegesHelp => Get(nameof(SecurityPrivilegesHelp));

    /// <summary>To take a direct permission away, select the line and click Revoke.</summary>
    public static string SecurityRevokeHelp => Get(nameof(SecurityRevokeHelp));

    /// <summary>Grant a permission</summary>
    public static string SecurityGrantGroup => Get(nameof(SecurityGrantGroup));

    /// <summary>Choose what can be done and where. The grant goes to "Pending changes", at the top of the screen.</summary>
    public static string SecurityGrantHelp => Get(nameof(SecurityGrantHelp));

    /// <summary>The kind of object the permission applies to.</summary>
    public static string SecurityTypeHelp => Get(nameof(SecurityTypeHelp));

    /// <summary>The allowed action, for example SELECT (read) or INSERT (add).</summary>
    public static string SecurityPrivilegeHelp => Get(nameof(SecurityPrivilegeHelp));

    /// <summary>Schema (on MySQL and MariaDB, the database) that holds the object. Not used for database, schema or global.</summary>
    public static string SecuritySchemaHelp => Get(nameof(SecuritySchemaHelp));

    /// <summary>Object name. For tables, leave empty to grant on every table of the schema.</summary>
    public static string SecurityObjectHelp => Get(nameof(SecurityObjectHelp));

    /// <summary>Whoever receives it may pass this permission on</summary>
    public static string SecurityGrantOption => Get(nameof(SecurityGrantOption));

    /// <summary>One table</summary>
    public static string TransferModeSingle => Get(nameof(TransferModeSingle));

    /// <summary>Several tables</summary>
    public static string TransferModeBatch => Get(nameof(TransferModeBatch));

    /// <summary>Transfer tables...</summary>
    public static string MenuTransferTables => Get(nameof(MenuTransferTables));

    /// <summary>Automatic</summary>
    public static string BatchActionAuto => Get(nameof(BatchActionAuto));

    /// <summary>Create</summary>
    public static string BatchActionCreate => Get(nameof(BatchActionCreate));

    /// <summary>Use existing empty</summary>
    public static string BatchActionUse => Get(nameof(BatchActionUse));

    /// <summary>Ignore</summary>
    public static string BatchActionIgnore => Get(nameof(BatchActionIgnore));

    /// <summary>Name in the target</summary>
    public static string BatchTargetName => Get(nameof(BatchTargetName));

    /// <summary>Action</summary>
    public static string BatchAction => Get(nameof(BatchAction));

    /// <summary>Select all</summary>
    public static string BatchSelectAll => Get(nameof(BatchSelectAll));

    /// <summary>Target schema (empty = default)</summary>
    public static string BatchTargetSchema => Get(nameof(BatchTargetSchema));

    /// <summary>Tables of the source</summary>
    public static string BatchTables => Get(nameof(BatchTables));

    /// <summary>Analysis</summary>
    public static string BatchPlanTitle => Get(nameof(BatchPlanTitle));

    /// <summary>Plan of solutions</summary>
    public static string BatchSolutionsTitle => Get(nameof(BatchSolutionsTitle));

    /// <summary>Commands that will run</summary>
    public static string BatchDdlTitle => Get(nameof(BatchDdlTitle));

    /// <summary>Result</summary>
    public static string BatchOutcomeTitle => Get(nameof(BatchOutcomeTitle));

    /// <summary>Check in the target</summary>
    public static string BatchLeftoversTitle => Get(nameof(BatchLeftoversTitle));

    /// <summary>An interrupted transfer in {0} may have left these tables: {1}. Nothing is dropped on its own.</summary>
    public static string BatchLeftover => Get(nameof(BatchLeftover));

    /// <summary>I checked it</summary>
    public static string BatchLeftoverDismiss => Get(nameof(BatchLeftoverDismiss));

    /// <summary>There are interrupted transfers: see the Transfer page.</summary>
    public static string BatchLeftoversNotice => Get(nameof(BatchLeftoversNotice));

    /// <summary>Continue</summary>
    public static string BatchContinue => Get(nameof(BatchContinue));

    /// <summary>Apply solutions and continue</summary>
    public static string BatchApplySuggestions => Get(nameof(BatchApplySuggestions));

    /// <summary>Save TXT report</summary>
    public static string BatchSaveTxt => Get(nameof(BatchSaveTxt));

    /// <summary>Save CSV</summary>
    public static string BatchSaveCsv => Get(nameof(BatchSaveCsv));

    /// <summary>Save XLSX</summary>
    public static string BatchSaveXlsx => Get(nameof(BatchSaveXlsx));

    /// <summary>Table</summary>
    public static string BatchColumnTable => Get(nameof(BatchColumnTable));

    /// <summary>Detail</summary>
    public static string BatchColumnDetail => Get(nameof(BatchColumnDetail));

    /// <summary>Rows</summary>
    public static string BatchColumnRows => Get(nameof(BatchColumnRows));

    /// <summary>State</summary>
    public static string BatchColumnState => Get(nameof(BatchColumnState));

    /// <summary>No table can be transferred. See the reasons in the analysis.</summary>
    public static string BatchNothing => Get(nameof(BatchNothing));

    /// <summary>Creating the structure of</summary>
    public static string BatchStageCreate => Get(nameof(BatchStageCreate));

    /// <summary>Creating indexes and keys of</summary>
    public static string BatchStageIndex => Get(nameof(BatchStageIndex));

    /// <summary>Undoing</summary>
    public static string BatchStageUndo => Get(nameof(BatchStageUndo));

    /// <summary>Adapted</summary>
    public static string BatchStateAdapted => Get(nameof(BatchStateAdapted));

    /// <summary>Not recreated</summary>
    public static string BatchStateNotRecreated => Get(nameof(BatchStateNotRecreated));

    /// <summary>Column not copied</summary>
    public static string BatchStateColumn => Get(nameof(BatchStateColumn));

    /// <summary>Ready</summary>
    public static string BatchStateReady => Get(nameof(BatchStateReady));

    /// <summary>{0} rule(s) not recreated</summary>
    public static string BatchStateRulesLeft => Get(nameof(BatchStateRulesLeft));

    /// <summary>Left out</summary>
    public static string BatchStateLeftOut => Get(nameof(BatchStateLeftOut));

    /// <summary>{0} (included because of {1})</summary>
    public static string BatchIncludedBy => Get(nameof(BatchIncludedBy));

    /// <summary>{0} table(s), {1} row(s).</summary>
    public static string BatchConfirmTables => Get(nameof(BatchConfirmTables));

    /// <summary>{0} rule(s) will not be recreated (see the plan of solutions).</summary>
    public static string BatchConfirmRules => Get(nameof(BatchConfirmRules));

    /// <summary>Left out: {0}.</summary>
    public static string BatchConfirmBlocked => Get(nameof(BatchConfirmBlocked));

    /// <summary>If something fails, these tables, created now, will be dropped: {0}.</summary>
    public static string BatchConfirmDrop => Get(nameof(BatchConfirmDrop));

    /// <summary>If there are rows without a parent, the key will hold for new rows only: {0}.</summary>
    public static string BatchConfirmFallback => Get(nameof(BatchConfirmFallback));

    /// <summary>The source is read in one snapshot.</summary>
    public static string BatchSnapshot => Get(nameof(BatchSnapshot));

    /// <summary>The source has no snapshot: do not change the data while copying.</summary>
    public static string BatchNoSnapshot => Get(nameof(BatchNoSnapshot));

    /// <summary>Completed</summary>
    public static string BatchUnitCompleted => Get(nameof(BatchUnitCompleted));

    /// <summary>Undone</summary>
    public static string BatchUnitFailed => Get(nameof(BatchUnitFailed));

    /// <summary>Not started</summary>
    public static string BatchUnitNotStarted => Get(nameof(BatchUnitNotStarted));

    /// <summary>Incomplete: check</summary>
    public static string BatchUnitIncomplete => Get(nameof(BatchUnitIncomplete));

    /// <summary>To be checked</summary>
    public static string BatchUnitUnknown => Get(nameof(BatchUnitUnknown));

    /// <summary>Depends on {0}.</summary>
    public static string BatchDependsOn => Get(nameof(BatchDependsOn));

    /// <summary>The confirmed second plan was applied.</summary>
    public static string BatchUsedFallback => Get(nameof(BatchUsedFallback));

    /// <summary>Solution ready: transfer without the rule of {0}.</summary>
    public static string BatchSuggestion => Get(nameof(BatchSuggestion));

    /// <summary>Transfer without the column</summary>
    public static string BatchExcludeColumn => Get(nameof(BatchExcludeColumn));

    /// <summary>{0} unit(s) completed, {1} not completed, {2} row(s), {3} table(s) left out.</summary>
    public static string BatchSummary => Get(nameof(BatchSummary));

    /// <summary>Undo transfer</summary>
    public static string OpDataTransferUndo => Get(nameof(OpDataTransferUndo));

    /// <summary>Search the database</summary>
    public static string NavSearch => Get(nameof(NavSearch));

    /// <summary>Search the database...</summary>
    public static string MenuSearchDatabase => Get(nameof(MenuSearchDatabase));

    /// <summary>Finds objects by name, or a text in the rows, across the whole database. The search opens a session of its own in the same database, only reads and does not hold the editor. The term and the snippets found stay in the memory of this page: they never go to history, logs, audit or AI. Case and accents in the data search follow the database.</summary>
    public static string SearchIntro => Get(nameof(SearchIntro));

    /// <summary>Connection</summary>
    public static string SearchConnection => Get(nameof(SearchConnection));

    /// <summary>Text to look for</summary>
    public static string SearchTerm => Get(nameof(SearchTerm));

    /// <summary>Objects</summary>
    public static string SearchObjectsTab => Get(nameof(SearchObjectsTab));

    /// <summary>Data</summary>
    public static string SearchDataTab => Get(nameof(SearchDataTab));

    /// <summary>Search</summary>
    public static string SearchRun => Get(nameof(SearchRun));

    /// <summary>Also search the text of definitions (views, routines and triggers)</summary>
    public static string SearchDefinitions => Get(nameof(SearchDefinitions));

    /// <summary>Table</summary>
    public static string SearchKindTable => Get(nameof(SearchKindTable));

    /// <summary>Column</summary>
    public static string SearchKindColumn => Get(nameof(SearchKindColumn));

    /// <summary>View</summary>
    public static string SearchKindView => Get(nameof(SearchKindView));

    /// <summary>Routine</summary>
    public static string SearchKindRoutine => Get(nameof(SearchKindRoutine));

    /// <summary>Index</summary>
    public static string SearchKindIndex => Get(nameof(SearchKindIndex));

    /// <summary>Trigger</summary>
    public static string SearchKindTrigger => Get(nameof(SearchKindTrigger));

    /// <summary>found in the definition</summary>
    public static string SearchInDefinition => Get(nameof(SearchInDefinition));

    /// <summary>Double-click, or Enter, locates the object in the explorer.</summary>
    public static string SearchHintObjects => Get(nameof(SearchHintObjects));

    /// <summary>The search of objects looks only at names.</summary>
    public static string SearchNamesOnly => Get(nameof(SearchNamesOnly));

    /// <summary>Search in the data</summary>
    public static string SearchInData => Get(nameof(SearchInData));

    /// <summary>Double-click, or Enter, opens the table filtered by the column found.</summary>
    public static string SearchHintData => Get(nameof(SearchHintData));

    /// <summary>In this document database, only the fields seen in a sample of each collection are searched; other fields may be left out.</summary>
    public static string SearchSampleWarning => Get(nameof(SearchSampleWarning));

    /// <summary>Include numbers (compared as text)</summary>
    public static string SearchNumbers => Get(nameof(SearchNumbers));

    /// <summary>Include dates and times (compared as text)</summary>
    public static string SearchDates => Get(nameof(SearchDates));

    /// <summary>Include UUIDs (compared as text)</summary>
    public static string SearchIdentifiers => Get(nameof(SearchIdentifiers));

    /// <summary>See what will be read</summary>
    public static string SearchPrepare => Get(nameof(SearchPrepare));

    /// <summary>Start search</summary>
    public static string SearchStart => Get(nameof(SearchStart));

    /// <summary>Schema</summary>
    public static string SearchSchema => Get(nameof(SearchSchema));

    /// <summary>All</summary>
    public static string SearchAllSchemas => Get(nameof(SearchAllSchemas));

    /// <summary>{0} table(s) will be read, one at a time.</summary>
    public static string SearchPlan => Get(nameof(SearchPlan));

    /// <summary>Estimate of the server catalog: about {0} row(s) in {1} table(s).</summary>
    public static string SearchPlanRows => Get(nameof(SearchPlanRows));

    /// <summary>The catalog has no estimate of rows.</summary>
    public static string SearchPlanNoEstimate => Get(nameof(SearchPlanNoEstimate));

    /// <summary>Production connection: the search reads whole tables and may load the server.</summary>
    public static string SearchProduction => Get(nameof(SearchProduction));

    /// <summary>Looking for objects</summary>
    public static string SearchStageObjects => Get(nameof(SearchStageObjects));

    /// <summary>Reading the list of tables</summary>
    public static string SearchStagePlan => Get(nameof(SearchStagePlan));

    /// <summary>Searching {0}</summary>
    public static string SearchStageData => Get(nameof(SearchStageData));

    /// <summary>Table {0} of {1}</summary>
    public static string SearchProgress => Get(nameof(SearchProgress));

    /// <summary>{0} finding(s).</summary>
    public static string SearchFound => Get(nameof(SearchFound));

    /// <summary>Nothing found.</summary>
    public static string SearchNothing => Get(nameof(SearchNothing));

    /// <summary>Search complete.</summary>
    public static string SearchComplete => Get(nameof(SearchComplete));

    /// <summary>Partial search: some items were not searched.</summary>
    public static string SearchPartial => Get(nameof(SearchPartial));

    /// <summary>Search cancelled: what is shown is partial.</summary>
    public static string SearchCancelled => Get(nameof(SearchCancelled));

    /// <summary>Not searched</summary>
    public static string SearchNotSearched => Get(nameof(SearchNotSearched));

    /// <summary>failed</summary>
    public static string SearchReasonFailed => Get(nameof(SearchReasonFailed));

    /// <summary>time limit</summary>
    public static string SearchReasonTimeout => Get(nameof(SearchReasonTimeout));

    /// <summary>total limit of findings reached</summary>
    public static string SearchReasonTotalLimit => Get(nameof(SearchReasonTotalLimit));

    /// <summary>result cut at the limit</summary>
    public static string SearchReasonCut => Get(nameof(SearchReasonCut));

    /// <summary>too many columns; only part was searched</summary>
    public static string SearchReasonTooManyColumns => Get(nameof(SearchReasonTooManyColumns));

    /// <summary>cancelled</summary>
    public static string SearchReasonCancelled => Get(nameof(SearchReasonCancelled));

    /// <summary>The list of tables was cut at {0}.</summary>
    public static string SearchTableListCut => Get(nameof(SearchTableListCut));

    /// <summary>Open a connection to search.</summary>
    public static string SearchNeedConnection => Get(nameof(SearchNeedConnection));

    /// <summary>Write the text to look for.</summary>
    public static string SearchNeedTerm => Get(nameof(SearchNeedTerm));

    /// <summary>This connector does not have this search.</summary>
    public static string SearchUnsupported => Get(nameof(SearchUnsupported));

    /// <summary>Table</summary>
    public static string SearchColumnTable => Get(nameof(SearchColumnTable));

    /// <summary>Column</summary>
    public static string SearchColumnColumn => Get(nameof(SearchColumnColumn));

    /// <summary>Key</summary>
    public static string SearchColumnKey => Get(nameof(SearchColumnKey));

    /// <summary>Snippet</summary>
    public static string SearchColumnSnippet => Get(nameof(SearchColumnSnippet));

    /// <summary>Name</summary>
    public static string SearchColumnName => Get(nameof(SearchColumnName));

    /// <summary>Kind</summary>
    public static string SearchColumnKind => Get(nameof(SearchColumnKind));

    /// <summary>Where</summary>
    public static string SearchColumnWhere => Get(nameof(SearchColumnWhere));

    /// <summary>Open</summary>
    public static string SearchOpenItem => Get(nameof(SearchOpenItem));

    /// <summary>The object was not found in the explorer.</summary>
    public static string SearchNotLocated => Get(nameof(SearchNotLocated));

    /// <summary>UI text CompareTabStructure.</summary>
    public static string CompareTabStructure => Get(nameof(CompareTabStructure));

    /// <summary>UI text CompareTabData.</summary>
    public static string CompareTabData => Get(nameof(CompareTabData));

    /// <summary>UI text MenuCompareData.</summary>
    public static string MenuCompareData => Get(nameof(MenuCompareData));

    /// <summary>UI text DataCompareSource.</summary>
    public static string DataCompareSource => Get(nameof(DataCompareSource));

    /// <summary>UI text DataCompareTarget.</summary>
    public static string DataCompareTarget => Get(nameof(DataCompareTarget));

    /// <summary>UI text DataCompareSourceTable.</summary>
    public static string DataCompareSourceTable => Get(nameof(DataCompareSourceTable));

    /// <summary>UI text DataCompareTargetTable.</summary>
    public static string DataCompareTargetTable => Get(nameof(DataCompareTargetTable));

    /// <summary>UI text DataCompareRun.</summary>
    public static string DataCompareRun => Get(nameof(DataCompareRun));

    /// <summary>UI text DataCompareColumns.</summary>
    public static string DataCompareColumns => Get(nameof(DataCompareColumns));

    /// <summary>UI text DataCompareKey.</summary>
    public static string DataCompareKey => Get(nameof(DataCompareKey));

    /// <summary>UI text DataCompareKeyChoice.</summary>
    public static string DataCompareKeyChoice => Get(nameof(DataCompareKeyChoice));

    /// <summary>UI text DataCompareNotComparable.</summary>
    public static string DataCompareNotComparable => Get(nameof(DataCompareNotComparable));

    /// <summary>UI text DataCompareIgnore.</summary>
    public static string DataCompareIgnore => Get(nameof(DataCompareIgnore));

    /// <summary>UI text DataCompareColumnName.</summary>
    public static string DataCompareColumnName => Get(nameof(DataCompareColumnName));

    /// <summary>UI text DataCompareTrim.</summary>
    public static string DataCompareTrim => Get(nameof(DataCompareTrim));

    /// <summary>UI text DataCompareEmptyIsNull.</summary>
    public static string DataCompareEmptyIsNull => Get(nameof(DataCompareEmptyIsNull));

    /// <summary>UI text DataComparePrecision.</summary>
    public static string DataComparePrecision => Get(nameof(DataComparePrecision));

    /// <summary>UI text DataComparePrecisionDays.</summary>
    public static string DataComparePrecisionDays => Get(nameof(DataComparePrecisionDays));

    /// <summary>UI text DataComparePrecisionSeconds.</summary>
    public static string DataComparePrecisionSeconds => Get(nameof(DataComparePrecisionSeconds));

    /// <summary>UI text DataComparePrecisionMilliseconds.</summary>
    public static string DataComparePrecisionMilliseconds => Get(nameof(DataComparePrecisionMilliseconds));

    /// <summary>UI text DataComparePrecisionMicroseconds.</summary>
    public static string DataComparePrecisionMicroseconds => Get(nameof(DataComparePrecisionMicroseconds));

    /// <summary>UI text DataCompareDecimals.</summary>
    public static string DataCompareDecimals => Get(nameof(DataCompareDecimals));

    /// <summary>UI text DataCompareDecimalsNote.</summary>
    public static string DataCompareDecimalsNote => Get(nameof(DataCompareDecimalsNote));

    /// <summary>UI text DataCompareDecimalsInvalid.</summary>
    public static string DataCompareDecimalsInvalid => Get(nameof(DataCompareDecimalsInvalid));

    /// <summary>UI text DataCompareSame.</summary>
    public static string DataCompareSame => Get(nameof(DataCompareSame));

    /// <summary>UI text DataCompareDifferent.</summary>
    public static string DataCompareDifferent => Get(nameof(DataCompareDifferent));

    /// <summary>UI text DataCompareOnlySource.</summary>
    public static string DataCompareOnlySource => Get(nameof(DataCompareOnlySource));

    /// <summary>UI text DataCompareOnlyTarget.</summary>
    public static string DataCompareOnlyTarget => Get(nameof(DataCompareOnlyTarget));

    /// <summary>UI text DataCompareKindDifferent.</summary>
    public static string DataCompareKindDifferent => Get(nameof(DataCompareKindDifferent));

    /// <summary>UI text DataCompareKindOnlySource.</summary>
    public static string DataCompareKindOnlySource => Get(nameof(DataCompareKindOnlySource));

    /// <summary>UI text DataCompareKindOnlyTarget.</summary>
    public static string DataCompareKindOnlyTarget => Get(nameof(DataCompareKindOnlyTarget));

    /// <summary>UI text DataCompareStageSource.</summary>
    public static string DataCompareStageSource => Get(nameof(DataCompareStageSource));

    /// <summary>UI text DataCompareStageTarget.</summary>
    public static string DataCompareStageTarget => Get(nameof(DataCompareStageTarget));

    /// <summary>UI text DataCompareStageKeys.</summary>
    public static string DataCompareStageKeys => Get(nameof(DataCompareStageKeys));

    /// <summary>UI text DataCompareStagePreparing.</summary>
    public static string DataCompareStagePreparing => Get(nameof(DataCompareStagePreparing));

    /// <summary>UI text DataCompareStageSync.</summary>
    public static string DataCompareStageSync => Get(nameof(DataCompareStageSync));

    /// <summary>UI text DataCompareRowsProgress.</summary>
    public static string DataCompareRowsProgress => Get(nameof(DataCompareRowsProgress));

    /// <summary>UI text DataCompareChangesProgress.</summary>
    public static string DataCompareChangesProgress => Get(nameof(DataCompareChangesProgress));

    /// <summary>UI text DataCompareDoneEqual.</summary>
    public static string DataCompareDoneEqual => Get(nameof(DataCompareDoneEqual));

    /// <summary>UI text DataCompareDone.</summary>
    public static string DataCompareDone => Get(nameof(DataCompareDone));

    /// <summary>UI text DataCompareNoSnapshot.</summary>
    public static string DataCompareNoSnapshot => Get(nameof(DataCompareNoSnapshot));

    /// <summary>UI text DataCompareSkipped.</summary>
    public static string DataCompareSkipped => Get(nameof(DataCompareSkipped));

    /// <summary>UI text DataCompareShown.</summary>
    public static string DataCompareShown => Get(nameof(DataCompareShown));

    /// <summary>UI text DataComparePrevious.</summary>
    public static string DataComparePrevious => Get(nameof(DataComparePrevious));

    /// <summary>UI text DataCompareNext.</summary>
    public static string DataCompareNext => Get(nameof(DataCompareNext));

    /// <summary>UI text DataCompareNull.</summary>
    public static string DataCompareNull => Get(nameof(DataCompareNull));

    /// <summary>UI text DataCompareCancelled.</summary>
    public static string DataCompareCancelled => Get(nameof(DataCompareCancelled));

    /// <summary>UI text DataCompareSyncTitle.</summary>
    public static string DataCompareSyncTitle => Get(nameof(DataCompareSyncTitle));

    /// <summary>UI text DataCompareInsert.</summary>
    public static string DataCompareInsert => Get(nameof(DataCompareInsert));

    /// <summary>UI text DataCompareUpdate.</summary>
    public static string DataCompareUpdate => Get(nameof(DataCompareUpdate));

    /// <summary>UI text DataCompareDelete.</summary>
    public static string DataCompareDelete => Get(nameof(DataCompareDelete));

    /// <summary>UI text DataCompareSync.</summary>
    public static string DataCompareSync => Get(nameof(DataCompareSync));

    /// <summary>UI text DataCompareConfirm.</summary>
    public static string DataCompareConfirm => Get(nameof(DataCompareConfirm));

    /// <summary>UI text DataCompareConfirmProduction.</summary>
    public static string DataCompareConfirmProduction => Get(nameof(DataCompareConfirmProduction));

    /// <summary>UI text DataCompareConfirmCascade.</summary>
    public static string DataCompareConfirmCascade => Get(nameof(DataCompareConfirmCascade));

    /// <summary>UI text DataCompareConfirmTriggers.</summary>
    public static string DataCompareConfirmTriggers => Get(nameof(DataCompareConfirmTriggers));

    /// <summary>UI text DataCompareConfirmButton.</summary>
    public static string DataCompareConfirmButton => Get(nameof(DataCompareConfirmButton));

    /// <summary>UI text DataCompareSyncCancelled.</summary>
    public static string DataCompareSyncCancelled => Get(nameof(DataCompareSyncCancelled));

    /// <summary>UI text DataCompareSyncDismissed.</summary>
    public static string DataCompareSyncDismissed => Get(nameof(DataCompareSyncDismissed));

    /// <summary>UI text DataCompareSyncDone.</summary>
    public static string DataCompareSyncDone => Get(nameof(DataCompareSyncDone));

    /// <summary>UI text DataCompareSyncConflict.</summary>
    public static string DataCompareSyncConflict => Get(nameof(DataCompareSyncConflict));

    /// <summary>UI text DataCompareSyncFailed.</summary>
    public static string DataCompareSyncFailed => Get(nameof(DataCompareSyncFailed));

    /// <summary>UI text DataCompareSyncUnknown.</summary>
    public static string DataCompareSyncUnknown => Get(nameof(DataCompareSyncUnknown));

    /// <summary>UI text DataCompareNeedSides.</summary>
    public static string DataCompareNeedSides => Get(nameof(DataCompareNeedSides));

    /// <summary>UI text DataCompareReportSave.</summary>
    public static string DataCompareReportSave => Get(nameof(DataCompareReportSave));

    /// <summary>UI text DataCompareReportKind.</summary>
    public static string DataCompareReportKind => Get(nameof(DataCompareReportKind));

    /// <summary>UI text DataCompareReportKey.</summary>
    public static string DataCompareReportKey => Get(nameof(DataCompareReportKey));

    /// <summary>UI text GenerateMenu.</summary>
    public static string GenerateMenu => Get(nameof(GenerateMenu));

    /// <summary>UI text GenerateReadOnly.</summary>
    public static string GenerateReadOnly => Get(nameof(GenerateReadOnly));

    /// <summary>UI text GenerateAdd.</summary>
    public static string GenerateAdd => Get(nameof(GenerateAdd));

    /// <summary>UI text GenerateAddLabel.</summary>
    public static string GenerateAddLabel => Get(nameof(GenerateAddLabel));

    /// <summary>UI text GenerateSeed.</summary>
    public static string GenerateSeed => Get(nameof(GenerateSeed));

    /// <summary>UI text GenerateRows.</summary>
    public static string GenerateRows => Get(nameof(GenerateRows));

    /// <summary>UI text GenerateTableLabel.</summary>
    public static string GenerateTableLabel => Get(nameof(GenerateTableLabel));

    /// <summary>UI text GenerateNullPercent.</summary>
    public static string GenerateNullPercent => Get(nameof(GenerateNullPercent));

    /// <summary>UI text GenerateConfirmButton.</summary>
    public static string GenerateConfirmButton => Get(nameof(GenerateConfirmButton));

    /// <summary>UI text GenerateDismissButton.</summary>
    public static string GenerateDismissButton => Get(nameof(GenerateDismissButton));

    /// <summary>UI text GenerateApplySuggestions.</summary>
    public static string GenerateApplySuggestions => Get(nameof(GenerateApplySuggestions));

    /// <summary>UI text GenerateSaveReport.</summary>
    public static string GenerateSaveReport => Get(nameof(GenerateSaveReport));

    /// <summary>UI text ValueModeText.</summary>
    public static string ValueModeText => Get(nameof(ValueModeText));

    /// <summary>UI text ValueModeJson.</summary>
    public static string ValueModeJson => Get(nameof(ValueModeJson));

    /// <summary>UI text ValueModeXml.</summary>
    public static string ValueModeXml => Get(nameof(ValueModeXml));

    /// <summary>UI text ValueModeHex.</summary>
    public static string ValueModeHex => Get(nameof(ValueModeHex));

    /// <summary>UI text ValueModeImage.</summary>
    public static string ValueModeImage => Get(nameof(ValueModeImage));

    /// <summary>UI text ValueModeDocument.</summary>
    public static string ValueModeDocument => Get(nameof(ValueModeDocument));

    /// <summary>UI text ValueSaveAs.</summary>
    public static string ValueSaveAs => Get(nameof(ValueSaveAs));

    /// <summary>UI text ValueInfo.</summary>
    public static string ValueInfo => Get(nameof(ValueInfo));

    /// <summary>UI text ValueKindBinary.</summary>
    public static string ValueKindBinary => Get(nameof(ValueKindBinary));

    /// <summary>UI text ValueKindText.</summary>
    public static string ValueKindText => Get(nameof(ValueKindText));

    /// <summary>UI text ValueImageTooLarge.</summary>
    public static string ValueImageTooLarge => Get(nameof(ValueImageTooLarge));

    /// <summary>UI text ValueImageInvalid.</summary>
    public static string ValueImageInvalid => Get(nameof(ValueImageInvalid));

    /// <summary>UI text ValueDocumentOnly.</summary>
    public static string ValueDocumentOnly => Get(nameof(ValueDocumentOnly));

    /// <summary>UI text ValueSaving.</summary>
    public static string ValueSaving => Get(nameof(ValueSaving));

    /// <summary>UI text ValueSaved.</summary>
    public static string ValueSaved => Get(nameof(ValueSaved));

    /// <summary>UI text ValueSaveFailed.</summary>
    public static string ValueSaveFailed => Get(nameof(ValueSaveFailed));

    /// <summary>UI text ValuePreparing.</summary>
    public static string ValuePreparing => Get(nameof(ValuePreparing));

    /// <summary>UI text ValueZoomIn.</summary>
    public static string ValueZoomIn => Get(nameof(ValueZoomIn));

    /// <summary>UI text ValueZoomOut.</summary>
    public static string ValueZoomOut => Get(nameof(ValueZoomOut));

    /// <summary>UI text ValueZoomFit.</summary>
    public static string ValueZoomFit => Get(nameof(ValueZoomFit));

    /// <summary>UI text ShortcutSaveValue.</summary>
    public static string ShortcutSaveValue => Get(nameof(ShortcutSaveValue));

    /// <summary>UI text ShortcutMap.</summary>
    public static string ShortcutMap => Get(nameof(ShortcutMap));

    /// <summary>UI text ErrorTransferSpatial.</summary>
    public static string ErrorTransferSpatial => Get(nameof(ErrorTransferSpatial));

    /// <summary>UI text MapViewTitle.</summary>
    public static string MapViewTitle => Get(nameof(MapViewTitle));

    /// <summary>UI text MapLayerLabel.</summary>
    public static string MapLayerLabel => Get(nameof(MapLayerLabel));

    /// <summary>UI text MapLayerGeographic.</summary>
    public static string MapLayerGeographic => Get(nameof(MapLayerGeographic));

    /// <summary>UI text MapLayerPlane.</summary>
    public static string MapLayerPlane => Get(nameof(MapLayerPlane));

    /// <summary>UI text MapColumnLabel.</summary>
    public static string MapColumnLabel => Get(nameof(MapColumnLabel));

    /// <summary>UI text MapLatitude.</summary>
    public static string MapLatitude => Get(nameof(MapLatitude));

    /// <summary>UI text MapLongitude.</summary>
    public static string MapLongitude => Get(nameof(MapLongitude));

    /// <summary>UI text MapTreatAsGeographic.</summary>
    public static string MapTreatAsGeographic => Get(nameof(MapTreatAsGeographic));

    /// <summary>UI text MapSummary.</summary>
    public static string MapSummary => Get(nameof(MapSummary));

    /// <summary>UI text MapOmitted.</summary>
    public static string MapOmitted => Get(nameof(MapOmitted));

    /// <summary>UI text MapSimplified.</summary>
    public static string MapSimplified => Get(nameof(MapSimplified));

    /// <summary>UI text MapReprojected.</summary>
    public static string MapReprojected => Get(nameof(MapReprojected));

    /// <summary>UI text MapLimit.</summary>
    public static string MapLimit => Get(nameof(MapLimit));

    /// <summary>UI text MapLoadedRows.</summary>
    public static string MapLoadedRows => Get(nameof(MapLoadedRows));

    /// <summary>UI text MapExtraDimensions.</summary>
    public static string MapExtraDimensions => Get(nameof(MapExtraDimensions));

    /// <summary>UI text MapApproximate.</summary>
    public static string MapApproximate => Get(nameof(MapApproximate));

    /// <summary>UI text MapNoReprojection.</summary>
    public static string MapNoReprojection => Get(nameof(MapNoReprojection));

    /// <summary>UI text MapUnknownSystem.</summary>
    public static string MapUnknownSystem => Get(nameof(MapUnknownSystem));

    /// <summary>UI text MapPlaneNote.</summary>
    public static string MapPlaneNote => Get(nameof(MapPlaneNote));

    /// <summary>UI text MapNothing.</summary>
    public static string MapNothing => Get(nameof(MapNothing));

    /// <summary>UI text MapReading.</summary>
    public static string MapReading => Get(nameof(MapReading));

    /// <summary>UI text MapReprojecting.</summary>
    public static string MapReprojecting => Get(nameof(MapReprojecting));

    /// <summary>UI text MapCancelled.</summary>
    public static string MapCancelled => Get(nameof(MapCancelled));

    /// <summary>UI text MapCancel.</summary>
    public static string MapCancel => Get(nameof(MapCancel));

    /// <summary>UI text MapSavePng.</summary>
    public static string MapSavePng => Get(nameof(MapSavePng));

    /// <summary>UI text MapSaved.</summary>
    public static string MapSaved => Get(nameof(MapSaved));

    /// <summary>UI text MapSaveFailed.</summary>
    public static string MapSaveFailed => Get(nameof(MapSaveFailed));

    /// <summary>UI text MapCredit.</summary>
    public static string MapCredit => Get(nameof(MapCredit));

    /// <summary>UI text MapDrawingName.</summary>
    public static string MapDrawingName => Get(nameof(MapDrawingName));

    /// <summary>UI text ItemEditDocumentMenu.</summary>
    public static string ItemEditDocumentMenu => Get(nameof(ItemEditDocumentMenu));

    /// <summary>UI text ItemNewDocumentMenu.</summary>
    public static string ItemNewDocumentMenu => Get(nameof(ItemNewDocumentMenu));

    /// <summary>UI text ItemDuplicateDocumentMenu.</summary>
    public static string ItemDuplicateDocumentMenu => Get(nameof(ItemDuplicateDocumentMenu));

    /// <summary>UI text ItemDeleteDocumentMenu.</summary>
    public static string ItemDeleteDocumentMenu => Get(nameof(ItemDeleteDocumentMenu));

    /// <summary>UI text ItemEditKeyMenu.</summary>
    public static string ItemEditKeyMenu => Get(nameof(ItemEditKeyMenu));

    /// <summary>UI text ItemExpiryMenu.</summary>
    public static string ItemExpiryMenu => Get(nameof(ItemExpiryMenu));

    /// <summary>UI text ItemDeleteKeyMenu.</summary>
    public static string ItemDeleteKeyMenu => Get(nameof(ItemDeleteKeyMenu));

    /// <summary>UI text ItemNewKeyMenu.</summary>
    public static string ItemNewKeyMenu => Get(nameof(ItemNewKeyMenu));

    /// <summary>UI text ItemTitleDocument.</summary>
    public static string ItemTitleDocument => Get(nameof(ItemTitleDocument));

    /// <summary>UI text ItemTitleNewDocument.</summary>
    public static string ItemTitleNewDocument => Get(nameof(ItemTitleNewDocument));

    /// <summary>UI text ItemTitleKey.</summary>
    public static string ItemTitleKey => Get(nameof(ItemTitleKey));

    /// <summary>UI text ItemTitleNewKey.</summary>
    public static string ItemTitleNewKey => Get(nameof(ItemTitleNewKey));

    /// <summary>UI text ItemReading.</summary>
    public static string ItemReading => Get(nameof(ItemReading));

    /// <summary>UI text ItemReadCount.</summary>
    public static string ItemReadCount => Get(nameof(ItemReadCount));

    /// <summary>UI text ItemWaitingServer.</summary>
    public static string ItemWaitingServer => Get(nameof(ItemWaitingServer));

    /// <summary>UI text ItemReview.</summary>
    public static string ItemReview => Get(nameof(ItemReview));

    /// <summary>UI text ItemConfirm.</summary>
    public static string ItemConfirm => Get(nameof(ItemConfirm));

    /// <summary>UI text ItemReload.</summary>
    public static string ItemReload => Get(nameof(ItemReload));

    /// <summary>UI text ItemClose.</summary>
    public static string ItemClose => Get(nameof(ItemClose));

    /// <summary>UI text ItemFormat.</summary>
    public static string ItemFormat => Get(nameof(ItemFormat));

    /// <summary>UI text ItemNewCollectionMenu.</summary>
    public static string ItemNewCollectionMenu => Get(nameof(ItemNewCollectionMenu));

    /// <summary>UI text ItemDropCollectionMenu.</summary>
    public static string ItemDropCollectionMenu => Get(nameof(ItemDropCollectionMenu));

    /// <summary>UI text ItemNoUndo.</summary>
    public static string ItemNoUndo => Get(nameof(ItemNoUndo));

    /// <summary>UI text ItemFieldChanged.</summary>
    public static string ItemFieldChanged => Get(nameof(ItemFieldChanged));

    /// <summary>UI text ItemFieldAdded.</summary>
    public static string ItemFieldAdded => Get(nameof(ItemFieldAdded));

    /// <summary>UI text ItemFieldRemoved.</summary>
    public static string ItemFieldRemoved => Get(nameof(ItemFieldRemoved));

    /// <summary>UI text ItemDeleteDocument.</summary>
    public static string ItemDeleteDocument => Get(nameof(ItemDeleteDocument));

    /// <summary>UI text ItemSaved.</summary>
    public static string ItemSaved => Get(nameof(ItemSaved));

    /// <summary>UI text ItemCancelled.</summary>
    public static string ItemCancelled => Get(nameof(ItemCancelled));

    /// <summary>UI text ItemConflict.</summary>
    public static string ItemConflict => Get(nameof(ItemConflict));

    /// <summary>UI text ItemResultUnknown.</summary>
    public static string ItemResultUnknown => Get(nameof(ItemResultUnknown));

    /// <summary>UI text ItemRejected.</summary>
    public static string ItemRejected => Get(nameof(ItemRejected));

    /// <summary>UI text ItemFailed.</summary>
    public static string ItemFailed => Get(nameof(ItemFailed));

    /// <summary>UI text ItemReadOnlyTooLarge.</summary>
    public static string ItemReadOnlyTooLarge => Get(nameof(ItemReadOnlyTooLarge));

    /// <summary>UI text ItemReadOnlyView.</summary>
    public static string ItemReadOnlyView => Get(nameof(ItemReadOnlyView));

    /// <summary>UI text ItemReadOnlyTimeSeries.</summary>
    public static string ItemReadOnlyTimeSeries => Get(nameof(ItemReadOnlyTimeSeries));

    /// <summary>UI text ItemValueReadOnly.</summary>
    public static string ItemValueReadOnly => Get(nameof(ItemValueReadOnly));

    /// <summary>UI text ItemTypeReadOnly.</summary>
    public static string ItemTypeReadOnly => Get(nameof(ItemTypeReadOnly));

    /// <summary>UI text ItemTypeAndLength.</summary>
    public static string ItemTypeAndLength => Get(nameof(ItemTypeAndLength));

    /// <summary>UI text ItemTtl.</summary>
    public static string ItemTtl => Get(nameof(ItemTtl));

    /// <summary>UI text ItemNoTtl.</summary>
    public static string ItemNoTtl => Get(nameof(ItemNoTtl));

    /// <summary>UI text ItemTypeString.</summary>
    public static string ItemTypeString => Get(nameof(ItemTypeString));

    /// <summary>UI text ItemTypeHash.</summary>
    public static string ItemTypeHash => Get(nameof(ItemTypeHash));

    /// <summary>UI text ItemTypeList.</summary>
    public static string ItemTypeList => Get(nameof(ItemTypeList));

    /// <summary>UI text ItemTypeSet.</summary>
    public static string ItemTypeSet => Get(nameof(ItemTypeSet));

    /// <summary>UI text ItemTypeSortedSet.</summary>
    public static string ItemTypeSortedSet => Get(nameof(ItemTypeSortedSet));

    /// <summary>UI text ItemValue.</summary>
    public static string ItemValue => Get(nameof(ItemValue));

    /// <summary>UI text ItemField.</summary>
    public static string ItemField => Get(nameof(ItemField));

    /// <summary>UI text ItemMember.</summary>
    public static string ItemMember => Get(nameof(ItemMember));

    /// <summary>UI text ItemScore.</summary>
    public static string ItemScore => Get(nameof(ItemScore));

    /// <summary>UI text ItemSeconds.</summary>
    public static string ItemSeconds => Get(nameof(ItemSeconds));

    /// <summary>UI text ItemKeyName.</summary>
    public static string ItemKeyName => Get(nameof(ItemKeyName));

    /// <summary>UI text ItemTypeLabel.</summary>
    public static string ItemTypeLabel => Get(nameof(ItemTypeLabel));

    /// <summary>UI text ItemAdd.</summary>
    public static string ItemAdd => Get(nameof(ItemAdd));

    /// <summary>UI text ItemChange.</summary>
    public static string ItemChange => Get(nameof(ItemChange));

    /// <summary>UI text ItemRemove.</summary>
    public static string ItemRemove => Get(nameof(ItemRemove));

    /// <summary>UI text ItemPushHead.</summary>
    public static string ItemPushHead => Get(nameof(ItemPushHead));

    /// <summary>UI text ItemPushTail.</summary>
    public static string ItemPushTail => Get(nameof(ItemPushTail));

    /// <summary>UI text ItemSetExpiry.</summary>
    public static string ItemSetExpiry => Get(nameof(ItemSetExpiry));

    /// <summary>UI text ItemRemoveExpiry.</summary>
    public static string ItemRemoveExpiry => Get(nameof(ItemRemoveExpiry));

    /// <summary>UI text ItemDeleteKey.</summary>
    public static string ItemDeleteKey => Get(nameof(ItemDeleteKey));

    /// <summary>UI text ItemCreate.</summary>
    public static string ItemCreate => Get(nameof(ItemCreate));

    /// <summary>UI text ItemLoadedOf.</summary>
    public static string ItemLoadedOf => Get(nameof(ItemLoadedOf));

    /// <summary>UI text ItemLongList.</summary>
    public static string ItemLongList => Get(nameof(ItemLongList));

    /// <summary>UI text ItemSetMembersNotChanged.</summary>
    public static string ItemSetMembersNotChanged => Get(nameof(ItemSetMembersNotChanged));

    /// <summary>UI text ItemSecondsInvalid.</summary>
    public static string ItemSecondsInvalid => Get(nameof(ItemSecondsInvalid));

    /// <summary>UI text ItemKeyNameRequired.</summary>
    public static string ItemKeyNameRequired => Get(nameof(ItemKeyNameRequired));

    /// <summary>UI text ItemKeyOperation.</summary>
    public static string ItemKeyOperation => Get(nameof(ItemKeyOperation));

    /// <summary>UI text ItemBefore.</summary>
    public static string ItemBefore => Get(nameof(ItemBefore));

    /// <summary>UI text ItemAfter.</summary>
    public static string ItemAfter => Get(nameof(ItemAfter));

    /// <summary>UI text ItemScoreLine.</summary>
    public static string ItemScoreLine => Get(nameof(ItemScoreLine));

    /// <summary>UI text ItemPositionLine.</summary>
    public static string ItemPositionLine => Get(nameof(ItemPositionLine));

    /// <summary>UI text ItemKeyWillDisappear.</summary>
    public static string ItemKeyWillDisappear => Get(nameof(ItemKeyWillDisappear));

    /// <summary>UI text ItemExpiryWarning.</summary>
    public static string ItemExpiryWarning => Get(nameof(ItemExpiryWarning));

    /// <summary>UI text ItemKeepsExpiry.</summary>
    public static string ItemKeepsExpiry => Get(nameof(ItemKeepsExpiry));

    /// <summary>UI text TransferTargetRows.</summary>
    public static string TransferTargetRows => Get(nameof(TransferTargetRows));

    /// <summary>UI text TransferModeSkip.</summary>
    public static string TransferModeSkip => Get(nameof(TransferModeSkip));

    /// <summary>UI text TransferModeReplace.</summary>
    public static string TransferModeReplace => Get(nameof(TransferModeReplace));

    /// <summary>UI text TransferModeAppend.</summary>
    public static string TransferModeAppend => Get(nameof(TransferModeAppend));

    /// <summary>UI text TransferSummarySkip.</summary>
    public static string TransferSummarySkip => Get(nameof(TransferSummarySkip));

    /// <summary>UI text TransferSummaryReplace.</summary>
    public static string TransferSummaryReplace => Get(nameof(TransferSummaryReplace));

    /// <summary>UI text TransferSummaryAppend.</summary>
    public static string TransferSummaryAppend => Get(nameof(TransferSummaryAppend));

    /// <summary>UI text TransferReadingKeys.</summary>
    public static string TransferReadingKeys => Get(nameof(TransferReadingKeys));

    /// <summary>UI text TransferEmptying.</summary>
    public static string TransferEmptying => Get(nameof(TransferEmptying));

    /// <summary>UI text TransferDoneSkipped.</summary>
    public static string TransferDoneSkipped => Get(nameof(TransferDoneSkipped));

    /// <summary>UI text TransferDoneReplaced.</summary>
    public static string TransferDoneReplaced => Get(nameof(TransferDoneReplaced));

    /// <summary>UI text OpDataTransferReplace.</summary>
    public static string OpDataTransferReplace => Get(nameof(OpDataTransferReplace));

    /// <summary>UI text ErrorTransferTargetRejected.</summary>
    public static string ErrorTransferTargetRejected => Get(nameof(ErrorTransferTargetRejected));

    /// <summary>UI text ErrorTransferSkipNeedsKey.</summary>
    public static string ErrorTransferSkipNeedsKey => Get(nameof(ErrorTransferSkipNeedsKey));

    /// <summary>UI text ErrorTransferTargetTooLarge.</summary>
    public static string ErrorTransferTargetTooLarge => Get(nameof(ErrorTransferTargetTooLarge));

    /// <summary>UI text ErrorTransferReplaceNeedsTransaction.</summary>
    public static string ErrorTransferReplaceNeedsTransaction => Get(nameof(ErrorTransferReplaceNeedsTransaction));

    /// <summary>UI text ErrorTransferKeyNotComparable.</summary>
    public static string ErrorTransferKeyNotComparable => Get(nameof(ErrorTransferKeyNotComparable));

    /// <summary>UI text ErrorTransferTargetReferenced.</summary>
    public static string ErrorTransferTargetReferenced => Get(nameof(ErrorTransferTargetReferenced));

    /// <summary>Text of the generator of fictitious data by its code (dots become underscores).</summary>
    public static string GenerationText(string code) => Manager.GetString("Generate_" + code.Replace('.', '_'), Culture) ?? code;

    /// <summary>Connections</summary>
    public static string NavigatorConnections => Get(nameof(NavigatorConnections));

    /// <summary>Project</summary>
    public static string NavigatorProject => Get(nameof(NavigatorProject));

    /// <summary>Project</summary>
    public static string MenuProject => Get(nameof(MenuProject));

    /// <summary>New project</summary>
    public static string ProjectNew => Get(nameof(ProjectNew));

    /// <summary>Open folder as project</summary>
    public static string ProjectOpenFolder => Get(nameof(ProjectOpenFolder));

    /// <summary>Close project</summary>
    public static string ProjectClose => Get(nameof(ProjectClose));

    /// <summary>Remove from the list</summary>
    public static string ProjectForget => Get(nameof(ProjectForget));

    /// <summary>Show the Project panel</summary>
    public static string ProjectShow => Get(nameof(ProjectShow));

    /// <summary>No project is open. Create a project or open a folder.</summary>
    public static string ProjectNone => Get(nameof(ProjectNone));

    /// <summary>Projects</summary>
    public static string ProjectChoose => Get(nameof(ProjectChoose));

    /// <summary>Project name</summary>
    public static string ProjectName => Get(nameof(ProjectName));

    /// <summary>Project folder</summary>
    public static string ProjectFolder => Get(nameof(ProjectFolder));

    /// <summary>Browse...</summary>
    public static string ProjectBrowse => Get(nameof(ProjectBrowse));

    /// <summary>mda-project.json, the folders Scripts, Modelos and Documentos, .gitignore and .gitattributes will be created.</summary>
    public static string ProjectFilesCreated => Get(nameof(ProjectFilesCreated));

    /// <summary>The folder has no mda-project.json. Create the file? Nothing else changes.</summary>
    public static string ProjectCreateFile => Get(nameof(ProjectCreateFile));

    /// <summary>Confirm</summary>
    public static string ProjectConfirm => Get(nameof(ProjectConfirm));

    /// <summary>New script</summary>
    public static string ProjectNewScript => Get(nameof(ProjectNewScript));

    /// <summary>New folder</summary>
    public static string ProjectNewFolder => Get(nameof(ProjectNewFolder));

    /// <summary>Open</summary>
    public static string ProjectOpen => Get(nameof(ProjectOpen));

    /// <summary>Rename</summary>
    public static string ProjectRename => Get(nameof(ProjectRename));

    /// <summary>Duplicate</summary>
    public static string ProjectDuplicate => Get(nameof(ProjectDuplicate));

    /// <summary>Delete</summary>
    public static string ProjectDelete => Get(nameof(ProjectDelete));

    /// <summary>Set connection...</summary>
    public static string ProjectSetConnection => Get(nameof(ProjectSetConnection));

    /// <summary>Add connection...</summary>
    public static string ProjectAddConnection => Get(nameof(ProjectAddConnection));

    /// <summary>Copy relative path</summary>
    public static string ProjectCopyPath => Get(nameof(ProjectCopyPath));

    /// <summary>Script name (in {0})</summary>
    public static string ProjectScriptName => Get(nameof(ProjectScriptName));

    /// <summary>Folder name (in {0})</summary>
    public static string ProjectFolderName => Get(nameof(ProjectFolderName));

    /// <summary>New name of {0}</summary>
    public static string ProjectNewName => Get(nameof(ProjectNewName));

    /// <summary>New alias. It is published with the project: do not use server names.</summary>
    public static string ProjectAliasName => Get(nameof(ProjectAliasName));

    /// <summary>Delete {0} from the disk? If it is not in a commit it cannot be recovered.</summary>
    public static string ProjectDeleteFile => Get(nameof(ProjectDeleteFile));

    /// <summary>Remove the connection {0} from the project? The connection profile stays.</summary>
    public static string ProjectRemoveConnection => Get(nameof(ProjectRemoveConnection));

    /// <summary>Connection of {0}</summary>
    public static string ProjectChooseConnection => Get(nameof(ProjectChooseConnection));

    /// <summary>None</summary>
    public static string ProjectNoConnection => Get(nameof(ProjectNoConnection));

    /// <summary>Project connections</summary>
    public static string ProjectConnections => Get(nameof(ProjectConnections));

    /// <summary>not set</summary>
    public static string ProjectNotLinked => Get(nameof(ProjectNotLinked));

    /// <summary>link, not opened</summary>
    public static string ProjectLinkItem => Get(nameof(ProjectLinkItem));

    /// <summary>the root</summary>
    public static string ProjectRootItem => Get(nameof(ProjectRootItem));

    /// <summary>The list is incomplete: too many files or folders that could not be read.</summary>
    public static string ProjectTruncated => Get(nameof(ProjectTruncated));

    /// <summary>The application does not open this kind of file.</summary>
    public static string ProjectNotOpenable => Get(nameof(ProjectNotOpenable));

    /// <summary>The file mda-project.json is invalid or in conflict: the project is shown without it.</summary>
    public static string ProjectManifestBroken => Get(nameof(ProjectManifestBroken));

    /// <summary>The project was saved by a newer version and will not be changed.</summary>
    public static string ProjectManifestNewer => Get(nameof(ProjectManifestNewer));

    /// <summary>Give the full path of a folder.</summary>
    public static string ProjectFolderInvalid => Get(nameof(ProjectFolderInvalid));

    /// <summary>This folder cannot be a project: choose a folder of its own.</summary>
    public static string ProjectFolderRefused => Get(nameof(ProjectFolderRefused));

    /// <summary>The folder of the project no longer exists.</summary>
    public static string ProjectFolderMissing => Get(nameof(ProjectFolderMissing));

    /// <summary>The folder already is a project: use Open folder.</summary>
    public static string ProjectAlreadyExists => Get(nameof(ProjectAlreadyExists));

    /// <summary>Give a name of up to 100 characters.</summary>
    public static string ProjectNameInvalid => Get(nameof(ProjectNameInvalid));

    /// <summary>There is already a file, folder or connection with this name.</summary>
    public static string ProjectNameTaken => Get(nameof(ProjectNameTaken));

    /// <summary>This name is not accepted inside a project.</summary>
    public static string ProjectPathRefused => Get(nameof(ProjectPathRefused));

    /// <summary>Symbolic links and junctions are not opened.</summary>
    public static string ProjectLinkRefused => Get(nameof(ProjectLinkRefused));

    /// <summary>The project file could not be read or written.</summary>
    public static string ProjectIoFailed => Get(nameof(ProjectIoFailed));

    /// <summary>The file does not exist or is too large.</summary>
    public static string ProjectFileTooLarge => Get(nameof(ProjectFileTooLarge));

    /// <summary>The connection is of another kind of database.</summary>
    public static string ProjectMismatch => Get(nameof(ProjectMismatch));

    /// <summary>The project is no longer in the list.</summary>
    public static string ProjectNotFound => Get(nameof(ProjectNotFound));

    /// <summary>Save</summary>
    public static string TextFileSave => Get(nameof(TextFileSave));

    /// <summary>Choose a connection and open</summary>
    public static string TextFileOpenConnected => Get(nameof(TextFileOpenConnected));

    /// <summary>Close without saving</summary>
    public static string TextFileClose => Get(nameof(TextFileClose));

    /// <summary>Keep editing</summary>
    public static string TextFileKeep => Get(nameof(TextFileKeep));

    /// <summary>{0} has unsaved changes.</summary>
    public static string TextFileUnsaved => Get(nameof(TextFileUnsaved));

    /// <summary>{0} changed outside the application. Save again to keep your version, or reopen the file.</summary>
    public static string ScriptChangedOutside => Get(nameof(ScriptChangedOutside));

    /// <summary>Favorites</summary>
    public static string ProjectFavorites => Get(nameof(ProjectFavorites));

    /// <summary>Bookmarks</summary>
    public static string ProjectBookmarks => Get(nameof(ProjectBookmarks));

    /// <summary>Add to favorites</summary>
    public static string AddFavorite => Get(nameof(AddFavorite));

    /// <summary>Toggle bookmark</summary>
    public static string ToggleBookmark => Get(nameof(ToggleBookmark));

    /// <summary>Next bookmark</summary>
    public static string NextBookmark => Get(nameof(NextBookmark));

    /// <summary>Previous bookmark</summary>
    public static string PreviousBookmark => Get(nameof(PreviousBookmark));

    /// <summary>Name of the favorite</summary>
    public static string FavoriteName => Get(nameof(FavoriteName));

    /// <summary>Folder of the favorite (empty for none)</summary>
    public static string FavoriteFolder => Get(nameof(FavoriteFolder));

    /// <summary>Move to folder</summary>
    public static string FavoriteMove => Get(nameof(FavoriteMove));

    /// <summary>{0} was not found in the database. Remove it from the favorites?</summary>
    public static string FavoriteMissing => Get(nameof(FavoriteMissing));

    /// <summary>Remove the favorite {0}?</summary>
    public static string FavoriteRemove => Get(nameof(FavoriteRemove));

    /// <summary>{0} is in the favorites.</summary>
    public static string FavoriteAdded => Get(nameof(FavoriteAdded));

    /// <summary>Only tables, views and collections can be favorites.</summary>
    public static string FavoriteOnlyData => Get(nameof(FavoriteOnlyData));

    /// <summary>Name of the bookmark</summary>
    public static string BookmarkName => Get(nameof(BookmarkName));

    /// <summary>Bookmarks are for saved files of the open project.</summary>
    public static string BookmarkNeedsProject => Get(nameof(BookmarkNeedsProject));

    /// <summary>This file already has the most bookmarks.</summary>
    public static string BookmarkLimit => Get(nameof(BookmarkLimit));

    /// <summary>Open a project to use Git, or clone a repository.</summary>
    public static string GitNoProject => Get(nameof(GitNoProject));

    /// <summary>Git was not found. Install it or choose its folder in Preferences. The rest of the project works.</summary>
    public static string GitNotInstalled => Get(nameof(GitNotInstalled));

    /// <summary>This Git is too old; install 2.34 or newer.</summary>
    public static string GitOldVersion => Get(nameof(GitOldVersion));

    /// <summary>The folder of the project is not a Git repository.</summary>
    public static string GitNotRepository => Get(nameof(GitNotRepository));

    /// <summary>Git refused the folder because it belongs to another user. If you trust it, add it to safe.directory in a terminal.</summary>
    public static string GitOwnedByOther => Get(nameof(GitOwnedByOther));

    /// <summary>Git is off in this project: its configuration runs programs or redirects traffic. Scripts and favorites still work.\n{0}</summary>
    public static string GitBlocked => Get(nameof(GitBlocked));

    /// <summary>This repository has hooks. The application does not run them.</summary>
    public static string GitHasHooks => Get(nameof(GitHasHooks));

    /// <summary>Branch {0} · remote {1} · {2} to push · {3} to pull</summary>
    public static string GitHeader => Get(nameof(GitHeader));

    /// <summary>An operation ({0}) was started outside the application. Finish it in a terminal.</summary>
    public static string GitOutsideOperation => Get(nameof(GitOutsideOperation));

    /// <summary>… difference cut: the file is too large.</summary>
    public static string GitDiffTruncated => Get(nameof(GitDiffTruncated));

    /// <summary>{0} file(s) of the project have unsaved changes. Save or discard them first.</summary>
    public static string GitUnsaved => Get(nameof(GitUnsaved));

    /// <summary>Git repository started.</summary>
    public static string GitInitialized => Get(nameof(GitInitialized));

    /// <summary>Start a Git repository</summary>
    public static string GitInit => Get(nameof(GitInit));

    /// <summary>Trust the configuration</summary>
    public static string GitTrust => Get(nameof(GitTrust));

    /// <summary>Git will run the commands above. Trust them only if you configured them yourself.</summary>
    public static string GitTrustWarning => Get(nameof(GitTrustWarning));

    /// <summary>Configuration accepted until it changes.</summary>
    public static string GitTrusted => Get(nameof(GitTrusted));

    /// <summary>Added to the stage.</summary>
    public static string GitStaged => Get(nameof(GitStaged));

    /// <summary>Removed from the stage.</summary>
    public static string GitUnstaged => Get(nameof(GitUnstaged));

    /// <summary>Discard</summary>
    public static string GitDiscard => Get(nameof(GitDiscard));

    /// <summary>Discard the changes of {0}? The text returns to what is on the stage and cannot be recovered.</summary>
    public static string GitDiscardQuestion => Get(nameof(GitDiscardQuestion));

    /// <summary>Delete {0} from the disk? Git does not know it and it cannot be recovered.</summary>
    public static string GitDeleteUnknown => Get(nameof(GitDeleteUnknown));

    /// <summary>Changes discarded.</summary>
    public static string GitDiscarded => Get(nameof(GitDiscarded));

    /// <summary>Add files to the stage and write what changed.</summary>
    public static string GitCommitNeeds => Get(nameof(GitCommitNeeds));

    /// <summary>Committed.</summary>
    public static string GitCommitted => Get(nameof(GitCommitted));

    /// <summary>Commit anyway</summary>
    public static string GitCommitAnyway => Get(nameof(GitCommitAnyway));

    /// <summary>Possible secret</summary>
    public static string GitFindingSecret => Get(nameof(GitFindingSecret));

    /// <summary>Possible credential</summary>
    public static string GitFindingCredential => Get(nameof(GitFindingCredential));

    /// <summary>Possible data</summary>
    public static string GitFindingData => Get(nameof(GitFindingData));

    /// <summary>Not checked</summary>
    public static string GitFindingNotRead => Get(nameof(GitFindingNotRead));

    /// <summary>commit message</summary>
    public static string GitFindingMessage => Get(nameof(GitFindingMessage));

    /// <summary>and {0} more findings</summary>
    public static string GitFindingMore => Get(nameof(GitFindingMore));

    /// <summary>The check prevents mistakes and does not guarantee there are no secrets.</summary>
    public static string GitFindingNote => Get(nameof(GitFindingNote));

    /// <summary>Fetch</summary>
    public static string GitFetch => Get(nameof(GitFetch));

    /// <summary>Fetch done.</summary>
    public static string GitFetched => Get(nameof(GitFetched));

    /// <summary>Pull</summary>
    public static string GitPull => Get(nameof(GitPull));

    /// <summary>Changes pulled.</summary>
    public static string GitPulled => Get(nameof(GitPulled));

    /// <summary>Push</summary>
    public static string GitPush => Get(nameof(GitPush));

    /// <summary>Push {0} commit(s) of {1} to {2} ({3}). Whoever can read the repository will see the files and the history. Deleting later does not guarantee removal.</summary>
    public static string GitPushQuestion => Get(nameof(GitPushQuestion));

    /// <summary>Push done.</summary>
    public static string GitPushed => Get(nameof(GitPushed));

    /// <summary>Remote added.</summary>
    public static string GitRemoteAdded => Get(nameof(GitRemoteAdded));

    /// <summary>Remote address (https or SSH, no password)</summary>
    public static string GitRemoteAddress => Get(nameof(GitRemoteAddress));

    /// <summary>Add remote</summary>
    public static string GitAddRemote => Get(nameof(GitAddRemote));

    /// <summary>Restore this version</summary>
    public static string GitRestore => Get(nameof(GitRestore));

    /// <summary>Write the version of commit {1} over {0}? Its current changes will be lost.</summary>
    public static string GitRestoreQuestion => Get(nameof(GitRestoreQuestion));

    /// <summary>Version restored.</summary>
    public static string GitRestored => Get(nameof(GitRestored));

    /// <summary>Now on branch {0}.</summary>
    public static string GitSwitched => Get(nameof(GitSwitched));

    /// <summary>Switch</summary>
    public static string GitSwitch => Get(nameof(GitSwitch));

    /// <summary>Name of the new branch</summary>
    public static string GitNewBranch => Get(nameof(GitNewBranch));

    /// <summary>Create branch</summary>
    public static string GitCreateBranch => Get(nameof(GitCreateBranch));

    /// <summary>Merge into current</summary>
    public static string GitMerge => Get(nameof(GitMerge));

    /// <summary>Merge done.</summary>
    public static string GitMerged => Get(nameof(GitMerged));

    /// <summary>Delete branch</summary>
    public static string GitDeleteBranch => Get(nameof(GitDeleteBranch));

    /// <summary>Delete the local branch {0}? Only merged branches are deleted.</summary>
    public static string GitDeleteBranchQuestion => Get(nameof(GitDeleteBranchQuestion));

    /// <summary>Branch deleted.</summary>
    public static string GitBranchDeleted => Get(nameof(GitBranchDeleted));

    /// <summary>Conflict resolved.</summary>
    public static string GitResolved => Get(nameof(GitResolved));

    /// <summary>Use my version</summary>
    public static string GitTakeMine => Get(nameof(GitTakeMine));

    /// <summary>Use the received version</summary>
    public static string GitTakeTheirs => Get(nameof(GitTakeTheirs));

    /// <summary>Mark as resolved</summary>
    public static string GitMarkResolved => Get(nameof(GitMarkResolved));

    /// <summary>Conclude the merge</summary>
    public static string GitConclude => Get(nameof(GitConclude));

    /// <summary>Abort the merge</summary>
    public static string GitAbort => Get(nameof(GitAbort));

    /// <summary>Abort the merge? The resolutions made will be lost.</summary>
    public static string GitAbortQuestion => Get(nameof(GitAbortQuestion));

    /// <summary>Merge aborted.</summary>
    public static string GitAborted => Get(nameof(GitAborted));

    /// <summary>{0} files, {1} KiB. Write to {2}?</summary>
    public static string GitCloneSummary => Get(nameof(GitCloneSummary));

    /// <summary>{0} symbolic link(s) will be written as text files.</summary>
    public static string GitCloneLinks => Get(nameof(GitCloneLinks));

    /// <summary>{0} submodule(s) will not be fetched.</summary>
    public static string GitCloneSubmodules => Get(nameof(GitCloneSubmodules));

    /// <summary>Names this system does not accept: {0}</summary>
    public static string GitCloneInvalid => Get(nameof(GitCloneInvalid));

    /// <summary>Write files</summary>
    public static string GitCloneWrite => Get(nameof(GitCloneWrite));

    /// <summary>Repository cloned and opened as a project.</summary>
    public static string GitCloned => Get(nameof(GitCloned));

    /// <summary>Clone</summary>
    public static string GitClone => Get(nameof(GitClone));

    /// <summary>Repository address (https or SSH, no password)</summary>
    public static string GitCloneAddress => Get(nameof(GitCloneAddress));

    /// <summary>Destination folder, new or empty</summary>
    public static string GitCloneFolder => Get(nameof(GitCloneFolder));

    /// <summary>Choose folder</summary>
    public static string GitBrowse => Get(nameof(GitBrowse));

    /// <summary>Refresh</summary>
    public static string GitRefresh => Get(nameof(GitRefresh));

    /// <summary>Changes</summary>
    public static string GitChanges => Get(nameof(GitChanges));

    /// <summary>History</summary>
    public static string GitHistory => Get(nameof(GitHistory));

    /// <summary>Branches</summary>
    public static string GitBranches => Get(nameof(GitBranches));

    /// <summary>Staged</summary>
    public static string GitStage => Get(nameof(GitStage));

    /// <summary>Not staged</summary>
    public static string GitOutside => Get(nameof(GitOutside));

    /// <summary>Unstage</summary>
    public static string GitUnstage => Get(nameof(GitUnstage));

    /// <summary>Unstage all</summary>
    public static string GitUnstageAll => Get(nameof(GitUnstageAll));

    /// <summary>Stage</summary>
    public static string GitAdd => Get(nameof(GitAdd));

    /// <summary>Stage all</summary>
    public static string GitAddAll => Get(nameof(GitAddAll));

    /// <summary>What changed</summary>
    public static string GitCommitMessage => Get(nameof(GitCommitMessage));

    /// <summary>Commit and push</summary>
    public static string GitCommitAndPush => Get(nameof(GitCommitAndPush));

    /// <summary>Whole branch</summary>
    public static string GitWholeBranch => Get(nameof(GitWholeBranch));

    /// <summary>Load more</summary>
    public static string GitLoadMore => Get(nameof(GitLoadMore));

    /// <summary>Differences</summary>
    public static string GitDiff => Get(nameof(GitDiff));

    /// <summary>Clone repository</summary>
    public static string MenuGitClone => Get(nameof(MenuGitClone));

    /// <summary>Show changes</summary>
    public static string MenuGitFileChanges => Get(nameof(MenuGitFileChanges));

    /// <summary>File history</summary>
    public static string MenuGitFileHistory => Get(nameof(MenuGitFileHistory));

    /// <summary>The server refused access. Sign in once with Git Credential Manager or load the key into the SSH agent and try again.</summary>
    public static string ErrorGitAuth => Get(nameof(ErrorGitAuth));

    /// <summary>The identity of the SSH server is not known yet. Connect once in a terminal and check the fingerprint.</summary>
    public static string ErrorGitHost => Get(nameof(ErrorGitHost));

    /// <summary>The remote has commits you do not have. Pull before pushing.</summary>
    public static string ErrorGitRejected => Get(nameof(ErrorGitRejected));

    /// <summary>Another program is using the repository (index.lock). Try again.</summary>
    public static string ErrorGitLocked => Get(nameof(ErrorGitLocked));

    /// <summary>There are conflicts. Resolve each file and conclude the merge, or abort it.</summary>
    public static string ErrorGitConflicts => Get(nameof(ErrorGitConflicts));

    /// <summary>Cannot fast-forward: both sides have commits.</summary>
    public static string ErrorGitForward => Get(nameof(ErrorGitForward));

    /// <summary>The branch has unmerged commits and was not deleted.</summary>
    public static string ErrorGitNotMerged => Get(nameof(ErrorGitNotMerged));

    /// <summary>The operation would overwrite local changes. Commit or discard first.</summary>
    public static string ErrorGitOverwrite => Get(nameof(ErrorGitOverwrite));

    /// <summary>Set your name and e-mail in Git (git config --global user.name and user.email).</summary>
    public static string ErrorGitIdentity => Get(nameof(ErrorGitIdentity));

    /// <summary>There is nothing to commit.</summary>
    public static string ErrorGitNothing => Get(nameof(ErrorGitNothing));

    /// <summary>Use an https or SSH address without password.</summary>
    public static string ErrorGitAddress => Get(nameof(ErrorGitAddress));

    /// <summary>Push repositories with Git LFS from a terminal.</summary>
    public static string ErrorGitLfs => Get(nameof(ErrorGitLfs));

    /// <summary>This name is not accepted.</summary>
    public static string ErrorGitName => Get(nameof(ErrorGitName));

    /// <summary>The file still has conflict marks.</summary>
    public static string ErrorGitMarks => Get(nameof(ErrorGitMarks));

    /// <summary>The repository or the file is above the size limit.</summary>
    public static string ErrorGitTooLarge => Get(nameof(ErrorGitTooLarge));

    /// <summary>Add a remote first.</summary>
    public static string ErrorGitNoRemote => Get(nameof(ErrorGitNoRemote));

    /// <summary>There is no branch with commits.</summary>
    public static string ErrorGitNoBranch => Get(nameof(ErrorGitNoBranch));

    /// <summary>What would be published changed: check again.</summary>
    public static string ErrorGitChanged => Get(nameof(ErrorGitChanged));

    /// <summary>Git failed: {0}</summary>
    public static string ErrorGitFailed => Get(nameof(ErrorGitFailed));

    /// <summary>Folder of the Git program</summary>
    public static string GitProgramFolder => Get(nameof(GitProgramFolder));

    /// <summary>Use this folder</summary>
    public static string GitUseFolder => Get(nameof(GitUseFolder));

    /// <summary>Save to project</summary>
    public static string TaskToProject => Get(nameof(TaskToProject));

    /// <summary>Name a script task.</summary>
    public static string TaskToProjectNeeds => Get(nameof(TaskToProjectNeeds));

    /// <summary>Saved to the project as {0}.</summary>
    public static string TaskSavedToProject => Get(nameof(TaskSavedToProject));

    /// <summary>A push needs a single https or SSH address without password. Check url and pushurl of the remote.</summary>
    public static string ErrorGitDestination => Get(nameof(ErrorGitDestination));

    /// <summary>There is an open transaction in this connection. End it with COMMIT or ROLLBACK in the editor and try again.</summary>
    public static string ErrorTransactionOpen => Get(nameof(ErrorTransactionOpen));

    /// <summary>Click to add or remove a bookmark</summary>
    public static string BookmarkClickHint => Get(nameof(BookmarkClickHint));

    /// <summary>GitHub personal access token</summary>
    public static string GitHubToken => Get(nameof(GitHubToken));

    /// <summary>The token is kept in the secret store of the system and is used only for the GitHub API. Cloning and pushing keep using your Git or SSH credentials.</summary>
    public static string GitHubTokenHint => Get(nameof(GitHubTokenHint));

    /// <summary>Connect</summary>
    public static string GitHubConnect => Get(nameof(GitHubConnect));

    /// <summary>Remove account</summary>
    public static string GitHubRemove => Get(nameof(GitHubRemove));

    /// <summary>Filter repositories</summary>
    public static string GitHubFilter => Get(nameof(GitHubFilter));

    /// <summary>Private</summary>
    public static string GitHubPrivate => Get(nameof(GitHubPrivate));

    /// <summary>Public</summary>
    public static string GitHubPublic => Get(nameof(GitHubPublic));

    /// <summary>Archived</summary>
    public static string GitHubArchived => Get(nameof(GitHubArchived));

    /// <summary>Repository name</summary>
    public static string GitHubName => Get(nameof(GitHubName));

    /// <summary>Description</summary>
    public static string GitHubDescription => Get(nameof(GitHubDescription));

    /// <summary>Default branch</summary>
    public static string GitHubDefaultBranch => Get(nameof(GitHubDefaultBranch));

    /// <summary>Organization (empty: your account)</summary>
    public static string GitHubOrganization => Get(nameof(GitHubOrganization));

    /// <summary>Rename</summary>
    public static string GitHubRename => Get(nameof(GitHubRename));

    /// <summary>Save description</summary>
    public static string GitHubSaveDescription => Get(nameof(GitHubSaveDescription));

    /// <summary>Change branch</summary>
    public static string GitHubSaveBranch => Get(nameof(GitHubSaveBranch));

    /// <summary>Make private</summary>
    public static string GitHubMakePrivate => Get(nameof(GitHubMakePrivate));

    /// <summary>Make public</summary>
    public static string GitHubMakePublic => Get(nameof(GitHubMakePublic));

    /// <summary>Archive</summary>
    public static string GitHubArchive => Get(nameof(GitHubArchive));

    /// <summary>Unarchive</summary>
    public static string GitHubUnarchive => Get(nameof(GitHubUnarchive));

    /// <summary>Delete repository</summary>
    public static string GitHubDelete => Get(nameof(GitHubDelete));

    /// <summary>Link to the open project</summary>
    public static string GitHubLink => Get(nameof(GitHubLink));

    /// <summary>New repository</summary>
    public static string GitHubNew => Get(nameof(GitHubNew));

    /// <summary>Create repository</summary>
    public static string GitHubCreate => Get(nameof(GitHubCreate));

    /// <summary>Type the full name to delete</summary>
    public static string GitHubTypeName => Get(nameof(GitHubTypeName));

    /// <summary>Account {0} connected.</summary>
    public static string GitHubConnected => Get(nameof(GitHubConnected));

    /// <summary>Account removed. Revoke the token on the GitHub site too.</summary>
    public static string GitHubRemoved => Get(nameof(GitHubRemoved));

    /// <summary>There are more repositories than the application lists.</summary>
    public static string GitHubTruncated => Get(nameof(GitHubTruncated));

    /// <summary>Repository linked to the project {0}. Push from the Git page.</summary>
    public static string GitHubLinked => Get(nameof(GitHubLinked));

    /// <summary>Open a project to link the repository.</summary>
    public static string GitHubNoProject => Get(nameof(GitHubNoProject));

    /// <summary>Done.</summary>
    public static string GitHubDone => Get(nameof(GitHubDone));

    /// <summary>Create the private repository {0}?</summary>
    public static string GitHubAskCreatePrivate => Get(nameof(GitHubAskCreatePrivate));

    /// <summary>Create the PUBLIC repository {0}? Anyone will be able to see what is pushed.</summary>
    public static string GitHubAskCreatePublic => Get(nameof(GitHubAskCreatePublic));

    /// <summary>Rename {0} to {1}? Old addresses may stop working.</summary>
    public static string GitHubAskRename => Get(nameof(GitHubAskRename));

    /// <summary>Change the description of {0}?</summary>
    public static string GitHubAskDescription => Get(nameof(GitHubAskDescription));

    /// <summary>Change the default branch of {0} to {1}?</summary>
    public static string GitHubAskBranch => Get(nameof(GitHubAskBranch));

    /// <summary>Make {0} private?</summary>
    public static string GitHubAskPrivate => Get(nameof(GitHubAskPrivate));

    /// <summary>Make {0} PUBLIC? The whole history will be visible to anyone.</summary>
    public static string GitHubAskPublic => Get(nameof(GitHubAskPublic));

    /// <summary>Archive {0}? It becomes read-only.</summary>
    public static string GitHubAskArchive => Get(nameof(GitHubAskArchive));

    /// <summary>Unarchive {0}?</summary>
    public static string GitHubAskUnarchive => Get(nameof(GitHubAskUnarchive));

    /// <summary>Delete {0} from GitHub? This cannot be undone.</summary>
    public static string GitHubAskDelete => Get(nameof(GitHubAskDelete));

    /// <summary>The token is not valid or GitHub refused it.</summary>
    public static string ErrorGitHubToken => Get(nameof(ErrorGitHubToken));

    /// <summary>The token does not allow this.</summary>
    public static string ErrorGitHubForbidden => Get(nameof(ErrorGitHubForbidden));

    /// <summary>GitHub did not find it, or the token does not reach it.</summary>
    public static string ErrorGitHubNotFound => Get(nameof(ErrorGitHubNotFound));

    /// <summary>GitHub refused the values, for example a name already in use.</summary>
    public static string ErrorGitHubRejected => Get(nameof(ErrorGitHubRejected));

    /// <summary>GitHub limits requests. Try again later.</summary>
    public static string ErrorGitHubLimited => Get(nameof(ErrorGitHubLimited));

    /// <summary>GitHub could not be reached. The change may or may not have been made: refresh the list.</summary>
    public static string ErrorGitHubUnreachable => Get(nameof(ErrorGitHubUnreachable));

    /// <summary>The repository name is not valid.</summary>
    public static string ErrorGitHubName => Get(nameof(ErrorGitHubName));

    /// <summary>The typed name is not the repository's.</summary>
    public static string ErrorGitHubNameMismatch => Get(nameof(ErrorGitHubNameMismatch));

    /// <summary>The confirmation expired. Ask again.</summary>
    public static string ErrorGitHubExpired => Get(nameof(ErrorGitHubExpired));

    /// <summary>Linked to the project</summary>
    public static string GitHubLinkedBadge => Get(nameof(GitHubLinkedBadge));

    /// <summary>Project {0}: linked to {1}.</summary>
    public static string GitHubProjectLinked => Get(nameof(GitHubProjectLinked));

    /// <summary>The project {0} already pushes to {1}. Push to {2} instead?</summary>
    public static string GitHubAskReplace => Get(nameof(GitHubAskReplace));

    /// <summary>Branch {0} · remote {1} · not pushed yet: use Push</summary>
    public static string GitHeaderNeverSent => Get(nameof(GitHeaderNeverSent));

    /// <summary>Auto-commit</summary>
    public static string TransactionAutoCommit => Get(nameof(TransactionAutoCommit));

    /// <summary>Commit</summary>
    public static string TransactionCommit => Get(nameof(TransactionCommit));

    /// <summary>Rollback</summary>
    public static string TransactionRollback => Get(nameof(TransactionRollback));

    /// <summary>Commit and close</summary>
    public static string TransactionCommitAndClose => Get(nameof(TransactionCommitAndClose));

    /// <summary>Roll back and close</summary>
    public static string TransactionRollbackAndClose => Get(nameof(TransactionRollbackAndClose));

    /// <summary>Isolation level</summary>
    public static string TransactionIsolation => Get(nameof(TransactionIsolation));

    /// <summary>Server default</summary>
    public static string TransactionDefaultIsolation => Get(nameof(TransactionDefaultIsolation));

    /// <summary>Open transaction: {0} change(s), {1} min.</summary>
    public static string TransactionOpenNotice => Get(nameof(TransactionOpenNotice));

    /// <summary>It may be holding locks on the server.</summary>
    public static string TransactionLongWarning => Get(nameof(TransactionLongWarning));

    /// <summary>Transaction committed.</summary>
    public static string TransactionCommitted => Get(nameof(TransactionCommitted));

    /// <summary>Transaction rolled back.</summary>
    public static string TransactionRolledBack => Get(nameof(TransactionRolledBack));

    /// <summary>A transaction is open. Commit or roll it back before closing.</summary>
    public static string TransactionCloseQuestion => Get(nameof(TransactionCloseQuestion));

    /// <summary>Toggle auto-commit</summary>
    public static string MenuToggleAutoCommit => Get(nameof(MenuToggleAutoCommit));

    /// <summary>Commit transaction</summary>
    public static string MenuCommitTransaction => Get(nameof(MenuCommitTransaction));

    /// <summary>Roll back transaction</summary>
    public static string MenuRollbackTransaction => Get(nameof(MenuRollbackTransaction));

    /// <summary>The server ended the transaction on its own. Check the data before going on.</summary>
    public static string ErrorTransactionLost => Get(nameof(ErrorTransactionLost));

    /// <summary>With auto-commit off, use the Commit and Rollback buttons.</summary>
    public static string ErrorTransactionControl => Get(nameof(ErrorTransactionControl));

    /// <summary>There is no open transaction.</summary>
    public static string ErrorNoTransaction => Get(nameof(ErrorNoTransaction));

    /// <summary>This server commits the open transaction when it runs this command: what is pending will be saved.</summary>
    public static string ConfirmImplicitCommit => Get(nameof(ConfirmImplicitCommit));

    /// <summary>New SQLite database…</summary>
    public static string MenuNewSqlite => Get(nameof(MenuNewSqlite));

    /// <summary>New DuckDB database…</summary>
    public static string MenuNewDuckDb => Get(nameof(MenuNewDuckDb));

    /// <summary>Database created at {0}. Save the connection to use it.</summary>
    public static string NewDatabaseCreated => Get(nameof(NewDatabaseCreated));

    /// <summary>The database could not be created: {0}</summary>
    public static string NewDatabaseFailed => Get(nameof(NewDatabaseFailed));

    /// <summary>There is already a file with this name; nothing was changed.</summary>
    public static string ErrorDatabaseFileExists => Get(nameof(ErrorDatabaseFileExists));

    /// <summary>Someone else changed or removed the row after it was read. Nothing was saved: refresh and redo the change.</summary>
    public static string ErrorEditConflict => Get(nameof(ErrorEditConflict));

    /// <summary>New schema</summary>
    public static string AdminCreateSchema => Get(nameof(AdminCreateSchema));

    /// <summary>Drop schema</summary>
    public static string AdminDropSchema => Get(nameof(AdminDropSchema));

    /// <summary>Drop view</summary>
    public static string AdminDropView => Get(nameof(AdminDropView));

    /// <summary>The routine is overloaded</summary>
    public static string ErrorAdminAmbiguous => Get(nameof(ErrorAdminAmbiguous));

    /// <summary>New sequence</summary>
    public static string AdminCreateSequence => Get(nameof(AdminCreateSequence));

    /// <summary>Alter sequence</summary>
    public static string AdminAlterSequence => Get(nameof(AdminAlterSequence));

    /// <summary>Start value</summary>
    public static string AdminSequenceStart => Get(nameof(AdminSequenceStart));

    /// <summary>Increment</summary>
    public static string AdminSequenceIncrement => Get(nameof(AdminSequenceIncrement));

    /// <summary>Minimum</summary>
    public static string AdminSequenceMinimum => Get(nameof(AdminSequenceMinimum));

    /// <summary>Maximum</summary>
    public static string AdminSequenceMaximum => Get(nameof(AdminSequenceMaximum));

    /// <summary>Cache</summary>
    public static string AdminSequenceCache => Get(nameof(AdminSequenceCache));

    /// <summary>Next value</summary>
    public static string AdminSequenceRestart => Get(nameof(AdminSequenceRestart));

    /// <summary>Start again after the last value (cycle)</summary>
    public static string AdminSequenceCycle => Get(nameof(AdminSequenceCycle));

    /// <summary>Use only whole numbers in the values of the sequence.</summary>
    public static string AdminSequenceNumbers => Get(nameof(AdminSequenceNumbers));

    /// <summary>The first value handed out depends on the Firebird version.</summary>
    public static string AdminNoteSequenceFirstValue => Get(nameof(AdminNoteSequenceFirstValue));

    /// <summary>New sequence</summary>
    public static string FolderNewSequence => Get(nameof(FolderNewSequence));

    /// <summary>New function</summary>
    public static string FolderNewFunction => Get(nameof(FolderNewFunction));

    /// <summary>New procedure</summary>
    public static string FolderNewProcedure => Get(nameof(FolderNewProcedure));

    /// <summary>Key column: changing it may change related rows of other tables</summary>
    public static string EditKeyWarning => Get(nameof(EditKeyWarning));

    /// <summary>A key column will change</summary>
    public static string ConfirmKeyChange => Get(nameof(ConfirmKeyChange));

    /// <summary>A key column cannot be left without a value</summary>
    public static string ErrorEditKeyNull => Get(nameof(ErrorEditKeyNull));

    /// <summary>ValueLoadFull</summary>
    public static string ValueLoadFull => Get(nameof(ValueLoadFull));

    /// <summary>ValueFromFile</summary>
    public static string ValueFromFile => Get(nameof(ValueFromFile));

    /// <summary>ValueReadFailed</summary>
    public static string ValueReadFailed => Get(nameof(ValueReadFailed));

    /// <summary>ProgressReadingValue</summary>
    public static string ProgressReadingValue => Get(nameof(ProgressReadingValue));

    /// <summary>ErrorValueTooLarge</summary>
    public static string ErrorValueTooLarge => Get(nameof(ErrorValueTooLarge));

    /// <summary>Drop object</summary>
    public static string AdminDropObject => Get(nameof(AdminDropObject));

    /// <summary>Refresh view data</summary>
    public static string AdminRefreshView => Get(nameof(AdminRefreshView));

    /// <summary>Edit definition</summary>
    public static string AdminEditDefinition => Get(nameof(AdminEditDefinition));

    /// <summary>Readers wait during the refresh</summary>
    public static string AdminNoteRefreshLocks => Get(nameof(AdminNoteRefreshLocks));

    /// <summary>SSH/Proxy</summary>
    public static string RouteTab => Get(nameof(RouteTab));

    /// <summary>Connection</summary>
    public static string RouteKind => Get(nameof(RouteKind));

    /// <summary>Direct</summary>
    public static string RouteDirect => Get(nameof(RouteDirect));

    /// <summary>SSH tunnel</summary>
    public static string RouteSsh => Get(nameof(RouteSsh));

    /// <summary>SOCKS5 proxy</summary>
    public static string RouteSocks => Get(nameof(RouteSocks));

    /// <summary>SSH server</summary>
    public static string RouteSshHost => Get(nameof(RouteSshHost));

    /// <summary>Proxy server</summary>
    public static string RouteProxyHost => Get(nameof(RouteProxyHost));

    /// <summary>Port</summary>
    public static string RoutePort => Get(nameof(RoutePort));

    /// <summary>User</summary>
    public static string RouteUser => Get(nameof(RouteUser));

    /// <summary>SSH authentication</summary>
    public static string RouteAuth => Get(nameof(RouteAuth));

    /// <summary>Password</summary>
    public static string RouteAuthPassword => Get(nameof(RouteAuthPassword));

    /// <summary>Private key</summary>
    public static string RouteAuthKey => Get(nameof(RouteAuthKey));

    /// <summary>Key file</summary>
    public static string RouteKeyFile => Get(nameof(RouteKeyFile));

    /// <summary>Password</summary>
    public static string RoutePassword => Get(nameof(RoutePassword));

    /// <summary>Key passphrase</summary>
    public static string RoutePassphrase => Get(nameof(RoutePassphrase));

    /// <summary>Proxy to reach SSH</summary>
    public static string RouteProxyKind => Get(nameof(RouteProxyKind));

    /// <summary>None</summary>
    public static string RouteNoProxy => Get(nameof(RouteNoProxy));

    /// <summary>Proxy user</summary>
    public static string RouteProxyUser => Get(nameof(RouteProxyUser));

    /// <summary>Proxy password</summary>
    public static string RouteProxyPassword => Get(nameof(RouteProxyPassword));

    /// <summary>Delete the stored password</summary>
    public static string RouteClearSecret => Get(nameof(RouteClearSecret));

    /// <summary>Delete the proxy password</summary>
    public static string RouteClearProxySecret => Get(nameof(RouteClearProxySecret));

    /// <summary>Leave blank to keep the stored password.</summary>
    public static string RouteKeepHint => Get(nameof(RouteKeepHint));

    /// <summary>An HTTP proxy receives its user and password without encryption.</summary>
    public static string RouteHttpProxyWarning => Get(nameof(RouteHttpProxyWarning));

    /// <summary>While the connection is open, other programs on this computer can use the local port of the tunnel.</summary>
    public static string RouteLocalPortHint => Get(nameof(RouteLocalPortHint));

    /// <summary>Enter the server of the SSH/Proxy tab.</summary>
    public static string RouteHostRequired => Get(nameof(RouteHostRequired));

    /// <summary>The port of the SSH/Proxy tab is not valid.</summary>
    public static string RoutePortInvalid => Get(nameof(RoutePortInvalid));

    /// <summary>First connection to the SSH server {0}:{1}.</summary>
    public static string HostKeyQuestion => Get(nameof(HostKeyQuestion));

    /// <summary>Key {0}: SHA256:{1}</summary>
    public static string HostKeyFingerprint => Get(nameof(HostKeyFingerprint));

    /// <summary>Check the fingerprint with the server administrator before trusting it.</summary>
    public static string HostKeyCheck => Get(nameof(HostKeyCheck));

    /// <summary>Trust the key</summary>
    public static string HostKeyTrust => Get(nameof(HostKeyTrust));

    /// <summary>The key of the SSH server {0}:{1} changed. The connection was refused. If the change is expected, remove the old key in Preferences.</summary>
    public static string HostKeyChanged => Get(nameof(HostKeyChanged));

    /// <summary>The key of the SSH server was not confirmed yet: edit the connection and use Test.</summary>
    public static string HostKeyUnconfirmed => Get(nameof(HostKeyUnconfirmed));

    /// <summary>Trusted SSH server keys</summary>
    public static string HostKeysTitle => Get(nameof(HostKeysTitle));

    /// <summary>No trusted keys.</summary>
    public static string HostKeysEmpty => Get(nameof(HostKeysEmpty));

    /// <summary>Remove key</summary>
    public static string HostKeysRemove => Get(nameof(HostKeysRemove));

    /// <summary>The SSH server could not be reached.</summary>
    public static string ErrorSshConnect => Get(nameof(ErrorSshConnect));

    /// <summary>The SSH server refused the user, password or key.</summary>
    public static string ErrorSshAuth => Get(nameof(ErrorSshAuth));

    /// <summary>The key of the SSH server changed: the connection was refused. If the change is expected, remove the old key in Preferences.</summary>
    public static string ErrorSshHostKey => Get(nameof(ErrorSshHostKey));

    /// <summary>The private key file could not be read.</summary>
    public static string ErrorSshKeyFile => Get(nameof(ErrorSshKeyFile));

    /// <summary>Other users of this computer can read the private key: restrict the file permissions.</summary>
    public static string ErrorSshKeyExposed => Get(nameof(ErrorSshKeyExposed));

    /// <summary>The passphrase does not open the private key.</summary>
    public static string ErrorSshPassphrase => Get(nameof(ErrorSshPassphrase));

    /// <summary>The SSH server only offers algorithms considered weak.</summary>
    public static string ErrorSshAlgorithm => Get(nameof(ErrorSshAlgorithm));

    /// <summary>Enter the SSH password.</summary>
    public static string ErrorSshPassword => Get(nameof(ErrorSshPassword));

    /// <summary>This database does not support this kind of tunnel or proxy.</summary>
    public static string ErrorRouteUnsupported => Get(nameof(ErrorRouteUnsupported));

    /// <summary>This driver cannot check the server name through a tunnel: turn off full TLS verification or connect directly.</summary>
    public static string ErrorVerifyFullTunnel => Get(nameof(ErrorVerifyFullTunnel));

    /// <summary>The backup program cannot use the tunnel or proxy of this connection.</summary>
    public static string ErrorBackupRoute => Get(nameof(ErrorBackupRoute));

    /// <summary>Sources and drivers found</summary>
    public static string EditorSources => Get(nameof(EditorSources));

    /// <summary>Use DSN=name or DRIVER=name. Passwords stored in the DSN itself stay outside the application's vault.</summary>
    public static string EditorSourcesHint => Get(nameof(EditorSourcesHint));

    /// <summary>Data source</summary>
    public static string EditorDataSource => Get(nameof(EditorDataSource));

    /// <summary>SQL dialect of the server</summary>
    public static string EditorDialect => Get(nameof(EditorDialect));

    /// <summary>This connection does not accept named parameters (:name).</summary>
    public static string ErrorParametersUnsupported => Get(nameof(ErrorParametersUnsupported));

    /// <summary>Choose a data source, written as DSN=name or DRIVER=name.</summary>
    public static string ErrorOdbcSource => Get(nameof(ErrorOdbcSource));

    /// <summary>Passwords go in the password field, never in the attributes.</summary>
    public static string ErrorOdbcSensitive => Get(nameof(ErrorOdbcSensitive));

    /// <summary>The ODBC driver manager was not found. On Linux, install unixODBC and the database driver.</summary>
    public static string ErrorOdbcMissing => Get(nameof(ErrorOdbcMissing));

    /// <summary>The data source or ODBC driver was not found on this computer.</summary>
    public static string ErrorOdbcNotFound => Get(nameof(ErrorOdbcNotFound));

    /// <summary>Debugger</summary>
    public static string NavDebug => Get(nameof(NavDebug));

    /// <summary>Debug...</summary>
    public static string ExplorerDebug => Get(nameof(ExplorerDebug));

    /// <summary>Runs a PL/pgSQL function or procedure step by step. Everything runs in a transaction that is undone at the end unless you keep the changes; while it is stopped, its locks stay held.</summary>
    public static string DebugIntro => Get(nameof(DebugIntro));

    /// <summary>Choose Debug in the menu of a function or procedure in the explorer.</summary>
    public static string DebugNothing => Get(nameof(DebugNothing));

    /// <summary>Reading the routine</summary>
    public static string DebugReading => Get(nameof(DebugReading));

    /// <summary>Preparing the debugging</summary>
    public static string DebugPreparing => Get(nameof(DebugPreparing));

    /// <summary>Running</summary>
    public static string DebugRunning => Get(nameof(DebugRunning));

    /// <summary>Start stepping</summary>
    public static string DebugStartStep => Get(nameof(DebugStartStep));

    /// <summary>Start to breakpoint</summary>
    public static string DebugStartRun => Get(nameof(DebugStartRun));

    /// <summary>Step</summary>
    public static string DebugStep => Get(nameof(DebugStep));

    /// <summary>Continue</summary>
    public static string DebugContinue => Get(nameof(DebugContinue));

    /// <summary>Pause</summary>
    public static string DebugPause => Get(nameof(DebugPause));

    /// <summary>Stop and undo</summary>
    public static string DebugStop => Get(nameof(DebugStop));

    /// <summary>Keep changes</summary>
    public static string DebugKeep => Get(nameof(DebugKeep));

    /// <summary>Save to the database the changes made by {0}? This cannot be undone.</summary>
    public static string DebugKeepQuestion => Get(nameof(DebugKeepQuestion));

    /// <summary>Use default</summary>
    public static string DebugUseDefault => Get(nameof(DebugUseDefault));

    /// <summary>Variables</summary>
    public static string DebugVariables => Get(nameof(DebugVariables));

    /// <summary>Result</summary>
    public static string DebugOutput => Get(nameof(DebugOutput));

    /// <summary>Breakpoint at line {0}</summary>
    public static string DebugBreakpointAt => Get(nameof(DebugBreakpointAt));

    /// <summary>Stopped before line {0}.</summary>
    public static string DebugStoppedAt => Get(nameof(DebugStoppedAt));

    /// <summary>The routine finished. The changes are not saved yet: stop to undo or keep them.</summary>
    public static string DebugFinished => Get(nameof(DebugFinished));

    /// <summary>Debugging ended; the changes were undone.</summary>
    public static string DebugUndone => Get(nameof(DebugUndone));

    /// <summary>Changes saved.</summary>
    public static string DebugKept => Get(nameof(DebugKept));

    /// <summary>A debugging is in progress. End it before opening another routine.</summary>
    public static string DebugStillRunning => Get(nameof(DebugStillRunning));

    /// <summary>The server would write the values to its log (log_min_messages), so the variables are not read.</summary>
    public static string DebugValuesHidden => Get(nameof(DebugValuesHidden));

    /// <summary>Note: what the routine does with {0} may not be undone.</summary>
    public static string DebugNotUndone => Get(nameof(DebugNotUndone));

    /// <summary>This database has no debugger.</summary>
    public static string ErrorDebugUnsupported => Get(nameof(ErrorDebugUnsupported));

    /// <summary>Only PL/pgSQL routines can be debugged.</summary>
    public static string ErrorDebugLanguage => Get(nameof(ErrorDebugLanguage));

    /// <summary>SECURITY DEFINER routines cannot be debugged: the copy would run with other privileges.</summary>
    public static string ErrorDebugSecurityDefiner => Get(nameof(ErrorDebugSecurityDefiner));

    /// <summary>Trigger functions cannot be called directly.</summary>
    public static string ErrorDebugTrigger => Get(nameof(ErrorDebugTrigger));

    /// <summary>A replica cannot debug.</summary>
    public static string ErrorDebugReplica => Get(nameof(ErrorDebugReplica));

    /// <summary>The TEMP privilege on this database is needed.</summary>
    public static string ErrorDebugTemp => Get(nameof(ErrorDebugTemp));

    /// <summary>The routine uses COMMIT or ROLLBACK and cannot be debugged.</summary>
    public static string ErrorDebugTransaction => Get(nameof(ErrorDebugTransaction));

    /// <summary>The body of the routine could not be read with certainty.</summary>
    public static string ErrorDebugBody => Get(nameof(ErrorDebugBody));

    /// <summary>The routine already uses the name mda_probe__.</summary>
    public static string ErrorDebugName => Get(nameof(ErrorDebugName));

    /// <summary>The routine changed since it was read. Open it again.</summary>
    public static string ErrorDebugChanged => Get(nameof(ErrorDebugChanged));

    /// <summary>The debugging already ended.</summary>
    public static string ErrorDebugEnded => Get(nameof(ErrorDebugEnded));

    /// <summary>The routine was not found.</summary>
    public static string ErrorDebugNotFound => Get(nameof(ErrorDebugNotFound));

    /// <summary>Instrumentation mode: a temporary copy runs, without entering called routines.</summary>
    public static string DebugModeInstrumented => Get(nameof(DebugModeInstrumented));

    /// <summary>pldebugger mode: the routine itself runs, without entering called routines.</summary>
    public static string DebugModeExtension => Get(nameof(DebugModeExtension));

    /// <summary>UI text ContainerNewDatabaseMenu.</summary>
    public static string ContainerNewDatabaseMenu => Get(nameof(ContainerNewDatabaseMenu));

    /// <summary>UI text ContainerDropDatabaseMenu.</summary>
    public static string ContainerDropDatabaseMenu => Get(nameof(ContainerDropDatabaseMenu));

    /// <summary>UI text ContainerRenameMenu.</summary>
    public static string ContainerRenameMenu => Get(nameof(ContainerRenameMenu));

    /// <summary>UI text ContainerNewIndexMenu.</summary>
    public static string ContainerNewIndexMenu => Get(nameof(ContainerNewIndexMenu));

    /// <summary>UI text ContainerDropIndexMenu.</summary>
    public static string ContainerDropIndexMenu => Get(nameof(ContainerDropIndexMenu));

    /// <summary>UI text ContainerNewViewMenu.</summary>
    public static string ContainerNewViewMenu => Get(nameof(ContainerNewViewMenu));

    /// <summary>UI text ContainerEditViewMenu.</summary>
    public static string ContainerEditViewMenu => Get(nameof(ContainerEditViewMenu));

    /// <summary>UI text ContainerValidatorMenu.</summary>
    public static string ContainerValidatorMenu => Get(nameof(ContainerValidatorMenu));

    /// <summary>UI text ContainerEmptyMenu.</summary>
    public static string ContainerEmptyMenu => Get(nameof(ContainerEmptyMenu));

    /// <summary>UI text ContainerNameLabel.</summary>
    public static string ContainerNameLabel => Get(nameof(ContainerNameLabel));

    /// <summary>UI text ContainerFirstCollectionLabel.</summary>
    public static string ContainerFirstCollectionLabel => Get(nameof(ContainerFirstCollectionLabel));

    /// <summary>UI text ContainerDefinitionLabel.</summary>
    public static string ContainerDefinitionLabel => Get(nameof(ContainerDefinitionLabel));

    /// <summary>UI text ContainerNoteServerSide.</summary>
    public static string ContainerNoteServerSide => Get(nameof(ContainerNoteServerSide));

    /// <summary>UI text ContainerNoteSlow.</summary>
    public static string ContainerNoteSlow => Get(nameof(ContainerNoteSlow));

    /// <summary>UI text ContainerNotePaid.</summary>
    public static string ContainerNotePaid => Get(nameof(ContainerNotePaid));

    /// <summary>UI text ItemHex.</summary>
    public static string ItemHex => Get(nameof(ItemHex));

    /// <summary>UI text ItemHexInvalid.</summary>
    public static string ItemHexInvalid => Get(nameof(ItemHexInvalid));

    /// <summary>UI text ItemRename.</summary>
    public static string ItemRename => Get(nameof(ItemRename));

    /// <summary>UI text ItemNewName.</summary>
    public static string ItemNewName => Get(nameof(ItemNewName));

    /// <summary>UI text ItemTrim.</summary>
    public static string ItemTrim => Get(nameof(ItemTrim));

    /// <summary>UI text ItemKeep.</summary>
    public static string ItemKeep => Get(nameof(ItemKeep));

    /// <summary>UI text ItemKeepInvalid.</summary>
    public static string ItemKeepInvalid => Get(nameof(ItemKeepInvalid));

    /// <summary>UI text ItemTrimLine.</summary>
    public static string ItemTrimLine => Get(nameof(ItemTrimLine));

    /// <summary>UI text ItemGroup.</summary>
    public static string ItemGroup => Get(nameof(ItemGroup));

    /// <summary>UI text ItemGroups.</summary>
    public static string ItemGroups => Get(nameof(ItemGroups));

    /// <summary>UI text ItemCreateGroup.</summary>
    public static string ItemCreateGroup => Get(nameof(ItemCreateGroup));

    /// <summary>UI text ItemRemoveGroup.</summary>
    public static string ItemRemoveGroup => Get(nameof(ItemRemoveGroup));

    /// <summary>UI text ItemGroupRequired.</summary>
    public static string ItemGroupRequired => Get(nameof(ItemGroupRequired));

    /// <summary>UI text ItemStreamFields.</summary>
    public static string ItemStreamFields => Get(nameof(ItemStreamFields));

    /// <summary>UI text ItemStreamEntriesNotChanged.</summary>
    public static string ItemStreamEntriesNotChanged => Get(nameof(ItemStreamEntriesNotChanged));

    /// <summary>Text of <c>ContainerNewScopeMenu</c>.</summary>
    public static string ContainerNewScopeMenu => Get(nameof(ContainerNewScopeMenu));

    /// <summary>Text of <c>ContainerDropScopeMenu</c>.</summary>
    public static string ContainerDropScopeMenu => Get(nameof(ContainerDropScopeMenu));

    /// <summary>Text of <c>ItemReadOnlyContent</c>.</summary>
    public static string ItemReadOnlyContent => Get(nameof(ItemReadOnlyContent));

    /// <summary>Text of <c>ContainerNewKeyspaceMenu</c>.</summary>
    public static string ContainerNewKeyspaceMenu => Get(nameof(ContainerNewKeyspaceMenu));

    /// <summary>Text of <c>ContainerDropKeyspaceMenu</c>.</summary>
    public static string ContainerDropKeyspaceMenu => Get(nameof(ContainerDropKeyspaceMenu));

    /// <summary>Text of <c>ContainerNewTableMenu</c>.</summary>
    public static string ContainerNewTableMenu => Get(nameof(ContainerNewTableMenu));

    /// <summary>Text of <c>ContainerDropTableMenu</c>.</summary>
    public static string ContainerDropTableMenu => Get(nameof(ContainerDropTableMenu));

    /// <summary>Text of <c>ContainerAlterMenu</c>.</summary>
    public static string ContainerAlterMenu => Get(nameof(ContainerAlterMenu));

    /// <summary>Text of <c>ContainerNewContainerMenu</c>.</summary>
    public static string ContainerNewContainerMenu => Get(nameof(ContainerNewContainerMenu));

    /// <summary>Text of <c>ContainerDropContainerMenu</c>.</summary>
    public static string ContainerDropContainerMenu => Get(nameof(ContainerDropContainerMenu));

    /// <summary>Text of <c>SecurityWarnNotSaved</c>.</summary>
    public static string SecurityWarnNotSaved => Get(nameof(SecurityWarnNotSaved));
}

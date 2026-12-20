# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

# Situação atual (19/12/2026)

Projeto **My Data Administrator**: plataforma desktop open source (Apache 2.0) para administração, desenvolvimento SQL, exploração e análise de bancos de dados, em Windows 11 e Linux (Debian, MX Linux, Ubuntu, Linux Mint, Pop!_OS, Zorin OS, Fedora).

Fase 1 (Sprints 0 a 4 do DADS §22) feita. A Fase 2 (conectores prioritários) segue `docs/plano/Fase-2-conectores-prioritarios.md` (Sprints 5 a 10); Sprints 5 (base ADO.NET e PostgreSQL), 6 (SQL Server), 7 (MySQL e MariaDB), 8 (DuckDB), 9 (gestão de conexões e explorador) e 10 (encerramento: matriz de capacidades e `docs/connectors/`) feitas; a Fase 2 está concluída. Projetos de produção: `BuildingBlocks.Primitives`, `Domain`, `Security.Abstractions` (em `src/Security/Abstractions`), `Application.Abstractions`, `Application`, `Infrastructure/{Persistence.Sqlite, Logging, Security.Windows, Security.Linux}`, `Engines/Connectivity`, `Connectors/Relational/{Common, Sqlite, PostgreSql, SqlServer, MySql, DuckDb}`, `Presentation/{Presentation.Resources, Presentation.ViewModels, Presentation.Controls}` e `Desktop/Desktop` (executável `MyDataAdministrator`). Testes em `tests/Unit/*`, `tests/Integration/*`, `tests/Contracts/*`, `tests/UI/*` e `tests/Architecture`. Próximo passo: a Fase 3 (editor SQL profissional, EFT §25), segue `docs/plano/Fase-3-editor-sql.md` (Sprints 11 a 15; ainda nenhuma implementada; a Sprint 11 abre com o gate do AutomationPeer e o histórico de SQL). Seus dois ADRs estão aprovados: ADR-MDA-001 adota o **AvaloniaEdit 12 + TextMate** como editor (a EFT 1.2 trocou a baseline "Monaco ou CodeMirror 6"; contingência: CodeMirror 6 no `Avalonia.Controls.WebView`, por novo ADR) e ADR-MDA-006 define o histórico de SQL (modo `Full` por padrão, 90 dias e 10.000 entradas, instruções com credenciais gravadas sem texto, tabela `preferences`). O ADR-001 foi aprovado sem a PoC no Linux: AutomationPeer e leitores de tela (Orca/NVDA), IME, múltiplos cursores, arquivos grandes e X11/Wayland são critérios de aceite da Fase 3, e a primeira entrega deve começar pelo protótipo do AutomationPeer (RNF-MDA-009). A PoC está em `poc/POC-01-editor/`, fora da solution. Não presuma decisões que os documentos marcam como pendentes de PoC/ADR.

Documentos (os .docx e versões antigas ficam em `Apoio/`, que não é versionado):

| Arquivo | Conteúdo | Autoridade |
|---|---|---|
| `docs/EFT/My_Data_Administrator_EFT_v1.2.md` | Especificação Funcional e Técnica: requisitos (`RF-MDA-*`, `RNF-MDA-*`), critérios de aceite (`CA-MDA-*`), catálogo de bancos, prioridades P1–P3, roadmap em 10 estágios | 1ª |
| `docs/EAS/My_Data_Administrator_EAS_v1.0.md` | Especificação de Arquitetura: camadas, engines, conectores, sessões, segurança, PoCs obrigatórias | 2ª |
| `docs/DADS/My_Data_Administrator_DADS_v1.0.md` | Arquitetura Detalhada: árvore da solution, csproj, contratos C#, DDL do SQLite, DI, testes, CI, plano da Fase 1 | 3ª |

Em conflito, vale a ordem EFT > EAS > DADS; ADRs aprovados (`docs/ADR/`, modelo em `docs/ADR/template.md`, índice dos 8 obrigatórios no README da pasta) detalham ou substituem decisões pendentes; não implemente o que um ADR pendente bloqueia. Ao implementar, cite o requisito da EFT relacionado.

# Modelos e subagentes

O desenvolvimento roda no Sonnet 5.5 com esforço médio (`.claude/settings.json`). Dois subagentes de projeto (`.claude/agents/`) dividem o trabalho:
- `consultor` (Opus 5.5, esforço médio, só leitura): consulte antes de implementar algo não trivial e em toda tomada de decisão (desenho, escolha entre abordagens, impacto em camadas, conectores, segurança, ADRs, desvios do DADS). Ele devolve uma recomendação; a sessão principal decide e implementa.
- `executor` (Haiku 4.5): delegue tarefas mecânicas já decididas, com arquivos e resultado esperado explícitos (aplicar mudança especificada, escrever testes descritos, rodar build/format/testes, atualizar textos e docs). Ele não decide desenho nem faz commit; confira o relatório e o diff antes de seguir.

# Stack

.NET 10 / C# · Avalonia UI 12 + Fluent Theme · MVVM (CommunityToolkit.Mvvm) · Generic Host (Microsoft.Extensions.Hosting) · SQLite local com EF Core (Dapper só com justificativa medida) · Serilog com sanitização · xUnit + NetArchTest · Central Package Management (`Directory.Packages.props`) com `packages.lock.json` · GitHub Actions em matriz Windows + Ubuntu.

As versões de pacotes do DADS §5.3 são propostas, não validadas; não adicione pacote para componente ainda sem ADR (diagramas, drivers etc.). O editor SQL já tem ADR (AvaloniaEdit), mas os pacotes só entram com a Fase 3.

# Comandos

```powershell
dotnet restore MyDataAdministrator.sln --locked-mode
dotnet build MyDataAdministrator.sln -c Release --no-restore
dotnet format MyDataAdministrator.sln --verify-no-changes
dotnet test --solution MyDataAdministrator.sln -c Release
dotnet test --project tests/Unit/Unit.Domain/Unit.Domain.csproj --filter-method "*NomeDoTeste*"   # um teste
dotnet test --project tests/Architecture/Architecture.Tests.csproj --filter-class "*TypeRuleTests"   # uma classe
```

Os testes usam xunit.v3 sobre o Microsoft.Testing.Platform (ligado em `global.json`): `dotnet test` exige `--solution`/`--project`, e os filtros são `--filter-method`, `--filter-class` e `--filter-namespace` (o `--filter` do VSTest não existe).

`global.json` fixa o SDK 10.0.x (`rollForward: latestFeature`); um SDK 11 sozinho não serve. Lock files (`packages.lock.json`) são gerados no restore e devem ser commitados; no CI (`CI=true`) o restore é travado. Ao adicionar um projeto, inclua-o na solution (`dotnet sln add`) e não repita propriedades que já vêm de `Directory.Build.props`. Novo pacote: versão em `Directory.Packages.props`, `PackageReference` sem versão no csproj e linha em `THIRD-PARTY-NOTICES.md`.

`Directory.Build.props` liga `TreatWarningsAsErrors`, `Nullable`, `EnforceCodeStyleInBuild` e `GenerateDocumentationFile`: warnings quebram o build, e tipos públicos precisam de documentação XML. O CI roda restore travado, format, build e testes; testes de integração usam instâncias descartáveis (containers), nunca bancos compartilhados ou de produção.

# Arquitetura

Monólito modular desktop (Clean Architecture + Ports and Adapters), sem backend central e sem microserviços. Processos auxiliares só para isolar componentes nativos, quando justificado.

Camadas em `src/`: `BuildingBlocks` (Result, Error, IDs) → `Domain` (C# puro) → `Application` + `Application.Abstractions` (casos de uso e portas) → `Infrastructure` (Persistence.Sqlite, Security.Windows/Linux, Git, Logging), `Engines` (Connectivity, Sql, Data, ImportExport, Modeling, Migration, Monitoring, Backup, Security, Ai…) e `Connectors` (por família: Relational, Document, KeyValue, Distributed, Cloud) → `Presentation` (ViewModels, Controls) → `Desktop` (composition root).

Regras de dependência (verificadas por testes NetArchTest em `tests/Architecture`):
- `Domain` não referencia Application, Infrastructure, Presentation, Desktop nem conectores.
- `Application` não referencia Avalonia, drivers nem Desktop; tipos de driver nunca aparecem em Domain, Application ou Presentation.
- `Presentation` não acessa banco diretamente; projetos `*.Abstractions` não dependem de implementações; sem referências circulares.
- Engines conversam por contratos/casos de uso, não diretamente.
- `Desktop` é o único composition root: um só Host, serviços registrados por extensões `AddMdaXyz()`; `IDatabaseSession` nunca singleton; sem service locator em lógica de negócio.

Conectores: são oficiais, referenciados explicitamente e registrados no `ConnectorRegistry` estático (que rejeita IDs duplicados). Não há carregamento de plugins nem marketplace. Cada conector encapsula um driver oficial/maduro, declara suas capacidades (suportado, parcial, não suportado) por operação e versão, e herda a suíte comum `ConnectorContractTests`. SQLite é o conector de referência da Fase 1; DuckDB é prioritário.

Não implementar: Redshift, Athena, BigQuery, Firestore, NetSuite, Snowflake, nem SDK público de plugins (EFT §2.2).

Crie só os projetos que a sprint usa: os do DADS §3.2 na Fase 1 e os do plano da Fase 2 depois.

Detalhes que exigem ler vários arquivos:
- `Application.Abstractions` fica aninhado em `src/Application/Abstractions`; o `Application.csproj` o exclui com `DefaultItemExcludes`. Ele contém as portas (conectores, `ISessionManager`, `IConnectionProfileRepository`, `IStatementClassifier`), as interfaces dos casos de uso e os DTOs (namespace `MyDataAdministrator.Application.Contracts.*`).
- Casos de uso são `internal sealed` (verificado em `tests/Architecture`), registrados por `AddMdaApplication()` e testados via `InternalsVisibleTo` com fakes em `tests/Unit/Unit.Application/Fakes`.
- Ao criar um projeto de produção, inclua-o em `tests/Architecture/ProductionAssemblies.cs` e nas referências permitidas de `LayerDependencyTests`.
- Os testes usam o namespace `MyDataAdministrator.UnitTests.*`, e não `...Unit.*`, que colide com o tipo `Unit` dos building blocks.
- Desvios conscientes do DADS: `ConnectionProfile.Create` retorna `Result` em vez de lançar exceção (entrada inválida é falha esperada); `QueryExecutionRequest` e `IListMetadataUseCase` recebem o `SessionId`, e não o `ConnectionId`, pois uma conexão pode ter várias sessões; `SessionHandle` também expõe o `Connector`; o resumo da execução traz a primeira página limitada de cada result set.
- Desktop: `Program.Main` configura o Serilog, monta o host (`DesktopHost`, único composition root), aplica as migrations antes da UI (`LocalDatabaseInitializer`: backup `.bak` antes de migrar, nunca recria o banco; falha abre `StartupErrorWindow`) e entrega `IServiceProvider` ao `App` pelo construtor. `ValidateOnBuild` está ligado: toda porta precisa de implementação registrada.
- View models usam `IUseCaseRunner`, que cria um escopo de DI por ação; não injete casos de uso (scoped) direto em view models (singletons). Views ficam em `Presentation.Controls` com bindings compilados e `DataTemplate` explícito por página em `MainWindow.axaml`.
- Textos da interface: `Presentation.Resources/Strings.resx` (pt-BR, neutro) e `Strings.en.resx`, com propriedades em `Strings.cs`; um teste falha se uma chave faltar em algum idioma.
- Logs: `MdaLogging.Configure` grava em `<dados>/logs`, passa toda propriedade string pelo `SensitiveDataRedactor` e deixa o EF Core em Warning (o SQL do banco local não vai para o log).
- Migrations: `dotnet tool restore` e depois `dotnet ef migrations add <Nome> --project src/Infrastructure/Persistence.Sqlite --output-dir Migrations`. A pasta `Migrations` é código gerado (excluída das regras de estilo no `.editorconfig`). Existem `connection_profiles` (com a coluna `group_name`, desvio do DADS §14.3: o grupo é texto livre no perfil, sem tabela própria), `query_history` e `preferences` (Sprint 11B, ADR-MDA-006); as demais tabelas do DADS §14.3 entram com suas funcionalidades.
- Dados locais em `%LOCALAPPDATA%\MyDataAdministrator` ou `~/.local/share/MyDataAdministrator`; `MDA_DATA_DIR` sobrescreve (use-o ao rodar o app em teste).
- Cofre de segredos (ADR-MDA-003, aprovado): `Security.Windows` usa a API Win32 do Credential Manager por `LibraryImport`; `Security.Linux` chama o `secret-tool` sem shell, com o segredo no stdin. O Desktop escolhe o adaptador pelo sistema; sem cofre, erro `Dependency`, nunca fallback para arquivo. Chaves são GUIDs (`SecretKeys`), validadas antes de qualquer chamada.
- Sessões: `SessionManager` (singleton, em `Engines/Connectivity`) resolve o repositório por escopo próprio, limita sessões por conexão, e ao fechar cancela `SessionHandle.Lifetime.Closing`, espera as operações e só então descarta a sessão. Casos de uso que usam uma sessão chamam `Lifetime.TryBeginOperation` e ligam o token `Closing`.
- Conectores: implementam `IDatabaseConnector`, são registrados por `AddMdaXyzConnector()` no Desktop e ganham uma classe em `tests/Contracts/Contracts.Connectors` que herda `ConnectorContractTests` (banco descartável com a tabela `contract_items`). O SQLite (ADR-MDA-009, aprovado) nunca cria arquivo, abre perfis somente leitura com `Mode=ReadOnly`, cancela por progress handler e materializa até 10.001 linhas por result set. Os conectores de servidor herdam de `Connectors.Relational.Common` (biblioteca, não conector): `AdoNetProvider` (mapeamento de erros e valores), `AdoNetSession` (uma operação por vez, cancelamento pelo token do driver), `AdoNetQueryExecutor`, `RelationalMetadataProvider` (filtro, busca e paginação sobre `LoadChildrenAsync`) e `RelationalObjectId` (`kind/parte/...`). Cada driver novo entra com ADR proposto no mesmo PR. O SQL Server não tem sessão somente leitura: o `SqlServerQueryExecutor` roda cada comando de sessão somente leitura numa transação (ou savepoint) e a desfaz, com erro se o comando alterou dados (ADR-MDA-011). O DuckDB (ADR-MDA-013) é embutido: arquivo existente ou `:memory:` (consulta CSV, Parquet e JSON), nunca cria arquivo, não baixa extensões, e como o driver bloqueia a sessão declara `BlockingDriver` (trabalho no thread pool) e o executor cancela por `DbCommand.Cancel`; seus testes rodam sem servidor. MySQL e MariaDB são dois conectores (`mysql`, `mariadb`) no mesmo projeto `Connectors/Relational/MySql` (ADR-MDA-012); a classe é `MySqlServerConnector` para não colidir com o namespace do driver `MySqlConnector`. `AdoNetProvider.CancelAbortsTransaction` diz se o truncamento pode cancelar o resto do comando dentro de transação (não no PostgreSQL).
- Testes de servidores (PostgreSQL e próximos): contrato e integração leem a string de conexão de administração de `MDA_TEST_POSTGRES`, `MDA_TEST_SQLSERVER`, `MDA_TEST_MYSQL` e `MDA_TEST_MARIADB` por `TestServers.ConnectionString` (`tests/Shared`, incluído por `Compile Link`), criam um banco próprio e o removem; sem a variável, `Assert.Skip` no `InitializeAsync`, ou falha com `MDA_REQUIRE_TEST_SERVERS=true` (ligado no job Ubuntu do CI). No CI, `.github/scripts/start-test-databases.sh` sobe os containers só no Ubuntu. No Windows, o SQL Server LocalDB serve para rodar os testes do SQL Server localmente: `MDA_TEST_SQLSERVER=Server=(localdb)\MSSQLLocalDB;Integrated Security=true;TrustServerCertificate=True`.
- Interface do fluxo vertical: `ConnectionsViewModel` abre o `ConnectionEditorViewModel` (formulário) e cria `SessionWorkspaceViewModel` ao abrir sessão; o `WorkspaceHost` (singleton) avisa o `ShellViewModel`, que mostra o workspace em `NavigationItems`. Diálogos de arquivo passam por `IFileDialogService` (implementado em `Presentation.Controls/Services`). O editor SQL é o `SqlEditorHost` (Sprint 12, ADR-MDA-001): AvaloniaEdit com realce TextMate (gramática `sql` genérica), Ctrl+Enter (seleção ou instrução sob o cursor, `CurrentStatementLocator`) e F5 (seleção ou script), Ctrl+F (`SearchPanel`, textos pelo `EditorLocalization`, que troca o `ResourceManager` interno do pacote por `Strings`: as chaves `Search*` têm os nomes das do AvaloniaEdit), F6/Shift+F6 entre explorador, editor e resultados, e degradação em dois níveis (sem realce; `TextBox`). Os view models só conhecem `IEditorDocument` (`Presentation.ViewModels/Editor`; adaptador `AvaloniaEditDocument`, fábrica registrada no Desktop), sem `string` ligada por tecla; só `Presentation.Controls` e o Desktop referenciam `AvaloniaEdit*`/`TextMateSharp*` (teste de arquitetura). Subclasses de controles do AvaloniaEdit precisam de `StyleKeyOverride` e o `App.axaml` inclui o tema do AvaloniaEdit. A grade de resultados é um controle simples de largura fixa até escolher um componente de grade.
- Smoke tests (`tests/UI/UI.Smoke`) usam `Avalonia.Headless` + Skia direto, sem `Avalonia.Headless.XUnit` (incompatível com xunit.v3 4.x), sobre o host real. Ao despachar para a thread de UI, passe `Func<Task<T>>`: um lambda `async` vira `Action` e o teste termina antes do fluxo. `MDA_SMOKE_SCREENSHOTS=<pasta>` salva um PNG por etapa (o CI publica junto dos resultados).
- Gestão de conexões (Sprint 9): o conector de um perfil não muda ao editar; `UpdateConnectionRequest.Secret` (`SecretUpdate` Keep/Replace/Clear) diz o que fazer com a senha, e o caso de uso grava o segredo novo antes do perfil e só apaga o antigo depois de salvar. Duplicar copia a senha para uma nova chave do cofre; excluir é recusado (`connection.in_use`) enquanto houver sessão aberta. O filtro do explorador age só nos nós já carregados (`MetadataNodeViewModel.ApplyFilter`), e o DDL vem de `IGetCreateScriptUseCase`, que respeita a capacidade `MetadataCreateScript`.
- Capacidades: `CapabilityMatrixTests` (Contracts.Connectors) exige que todo conector declare toda chave de `CapabilityKeys`, com explicação no que não for `Complete`, e compara a matriz de `docs/connectors/README.md` com os manifestos; ao mudar um manifesto ou criar conector, rode-o com `MDA_UPDATE_DOCS=true` e acrescente o conector na lista do teste e um documento em `docs/connectors/`.
- SQL Engine (Sprint 13, `Engines/Sql`, registrado por `AddMdaSql()`): um só lexer (`SqlLexer`, perfil por dialeto em `SqlLexerProfile`) alimenta o divisor (`IStatementSplitter`: `GO` no T-SQL, `DELIMITER` no MySQL/MariaDB, `$tag$` e comentários aninhados no PostgreSQL/DuckDB, bloco de trigger no SQLite), o `ConservativeStatementClassifier` (padrão de `IStatementClassifier`; na dúvida `Unknown`, que o modo somente leitura bloqueia; MySQL/MariaDB leem o backslash das duas formas e divergência vira `Unknown`; T-SQL eleva a intenção por palavras de escrita dentro da instrução, pois o `;` é opcional) e o `CredentialStatementDetector` (`ISqlCredentialDetector`). `ISqlDialectRegistry` mapeia conector→dialeto por string (fallback `ansi`); um teste em `Integration.Desktop` exige dialeto explícito para todo conector registrado. Sem parser/AST (ADR-MDA-008 pendente). Autocomplete (RF-MDA-021): `ISqlCompletionService` (`Analyze` lê uma janela de 8 KiB antes do cursor e recusa dentro de string, comentário ou identificador entre aspas; `Complete` ordena palavras-chave do dialeto e objetos já carregados, com colunas depois de `tabela.`); Ctrl+Espaço no `SqlEditorHost` chama `IEditorCompletionSource` (implementado pelo `SessionWorkspaceViewModel`, que carrega as colunas da tabela sob demanda) e abre o `CompletionWindow`. `ExecuteQueryUseCase` divide o texto e roda as instruções uma a uma na mesma sessão (timeout por instrução, para na primeira falha, sem transação implícita; `QueryExecutionSummaryDto.Statements` traz um `StatementResultDto` por instrução e `ResultPages` o conjunto achatado, limitado por `MaxResultSets` global); a classificação somente leitura vale para o texto inteiro antes de rodar qualquer instrução, e `GO n>1` é recusado (`query.batch_repeat_unsupported`).
- Histórico de SQL (Sprint 11B, ADR-MDA-006): `ExecuteQueryUseCase` grava cada execução (`Succeeded`, `Failed`, `Cancelled`, `Blocked`) por `QueryHistoryRecorder` (`Application/History`), que nunca falha a consulta. O modo (`Full`/`MetadataOnly`/`Off`) e a retenção ficam em `preferences` (`QueryHistorySettingsStore`; padrão 90 dias e 10.000 entradas); `CredentialStatementDetector` (`Application/Sql`) tira o texto de comandos que possam ter credenciais, inclusive no modo `Full`; texto acima de 256 KiB é truncado, e o hash SHA-256 é do texto completo. A retenção roda a cada 50 inserções e na inicialização, em segundo plano (`Program.PurgeQueryHistoryInBackground`). A interface do histórico é da Sprint 14 (`IQueryHistoryUseCases` já existe).
- Pendente em `ExecuteQueryUseCase`: confirmação de comandos de alto risco (Security Engine) e auditoria local (Fase 4). Projetos de outros engines e conectores nascem junto com a fase funcional deles.

# Convenções

- Namespace raiz `MyDataAdministrator`; projetos `MyDataAdministrator.<Area>[.<SubArea>]`.
- Falhas esperadas retornam `Result<T>`, distinguindo sucesso, falha, cancelamento e capacidade não suportada. Exceções ficam para falhas excepcionais; nunca `null` como sinal de falha.
- Métodos assíncronos com sufixo `Async`; todo I/O recebe `CancellationToken`; sem `async void` fora de handlers de UI.
- IDs tipados (`ConnectionId`, `SessionId`, `ConnectorId`); datas persistidas em UTC (`DateTimeOffset`).
- Rede, consultas e transferências nunca bloqueiam a UI; grandes volumes usam streaming e paginação.

# Segurança

- Segredos ficam no Windows Credential Manager ou no Secret Service (`ISecretStore`, `SecretLease` de escopo e vida curtos), nunca em texto claro no SQLite nem em logs.
- Logs sanitizados: sem credenciais, connection strings com senha ou dados sensíveis.
- TLS validado por padrão. Operações destrutivas passam pelo Security Engine (ambiente, modo somente leitura, risco), que só previne acidentes: a autorização final é do SGBD.
- A IA não recebe objetos de conexão nem executa comandos: o Context Broker envia o contexto mínimo, mascarado e com prévia ao usuário, e o SQL sugerido volta para revisão e passa pelo fluxo normal do SQL Engine.
- Git é chamado pelo executável do sistema, sem shell.

# Idioma e repositório

Documentação inicial em Português do Brasil, preparada para inglês. A interface é localizável e começa em pt-BR e inglês (RNF-MDA-015). Repositório sugerido: `My-Data-Administrator`, trunk-based simplificado (branches curtas `feature/<id>-<nome>` e `fix/<id>-<nome>` a partir de `main`, PR obrigatório, tags SemVer).

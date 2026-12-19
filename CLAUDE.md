# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

# Situação atual (19/12/2026)

Projeto **My Data Administrator**: plataforma desktop open source (Apache 2.0) para administração, desenvolvimento SQL, exploração e análise de bancos de dados, em Windows 11 e Linux (Debian, MX Linux, Ubuntu, Linux Mint, Pop!_OS, Zorin OS, Fedora).

Sprint 0 do DADS §22 concluída localmente: repositório git, arquivos de build na raiz, solution vazia `MyDataAdministrator.sln`, CI, licença, avisos, modelos do GitHub e `docs/ADR/`. Ainda não há projetos C#; o próximo passo é a Sprint 1 (BuildingBlocks, Domain, Application.Abstractions, Application, testes unitários e de arquitetura). Não presuma decisões que os documentos marcam como pendentes de PoC/ADR.

Documentos (os .docx e versões antigas ficam em `Apoio/`, que não é versionado):

| Arquivo | Conteúdo | Autoridade |
|---|---|---|
| `docs/EFT/My_Data_Administrator_EFT_v1.1.md` | Especificação Funcional e Técnica: requisitos (`RF-MDA-*`, `RNF-MDA-*`), critérios de aceite (`CA-MDA-*`), catálogo de bancos, prioridades P1–P3, roadmap em 10 estágios | 1ª |
| `docs/EAS/My_Data_Administrator_EAS_v1.0.md` | Especificação de Arquitetura: camadas, engines, conectores, sessões, segurança, PoCs obrigatórias | 2ª |
| `docs/DADS/My_Data_Administrator_DADS_v1.0.md` | Arquitetura Detalhada: árvore da solution, csproj, contratos C#, DDL do SQLite, DI, testes, CI, plano da Fase 1 | 3ª |

Em conflito, vale a ordem EFT > EAS > DADS; ADRs aprovados (`docs/ADR/`, modelo em `docs/ADR/template.md`, índice dos 8 obrigatórios no README da pasta) detalham ou substituem decisões pendentes; não implemente o que um ADR pendente bloqueia. Ao implementar, cite o requisito da EFT relacionado.

# Stack

.NET 10 / C# · Avalonia UI 12 + Fluent Theme · MVVM (CommunityToolkit.Mvvm) · Generic Host (Microsoft.Extensions.Hosting) · SQLite local com EF Core (Dapper só com justificativa medida) · Serilog com sanitização · xUnit + NetArchTest · Central Package Management (`Directory.Packages.props`) com `packages.lock.json` · GitHub Actions em matriz Windows + Ubuntu.

As versões de pacotes do DADS §5.3 são propostas, não validadas; não adicione pacote para componente ainda sem ADR (editor SQL, diagramas, drivers etc.).

# Comandos

```powershell
dotnet restore MyDataAdministrator.sln --locked-mode
dotnet build MyDataAdministrator.sln -c Release --no-restore
dotnet format MyDataAdministrator.sln --verify-no-changes
dotnet test MyDataAdministrator.sln -c Release
dotnet test tests/Architecture --filter "FullyQualifiedName~NomeDoTeste"   # um teste
```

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

Fase 1: crie apenas os projetos listados no DADS §3.2. Projetos de outros engines e conectores nascem junto com a fase funcional deles.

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

---
title: My Data Administrator — Documento de Arquitetura Detalhada da Solução
version: 1.0
date: 19 de dezembro de 2026
baseline: EFT 1.1 / EAS 1.0
status: Especificação técnica implementável — baseline inicial
---

# MY DATA ADMINISTRATOR
## Documento de Arquitetura Detalhada da Solução (DADS)

**Arquitetura de implementação para a plataforma desktop open source de administração, desenvolvimento, exploração e análise de bancos de dados.**

| Controle | Valor |
|---|---|
| Identificador | DADS-MDA |
| Versão | 1.0 |
| Data | 19/12/2026 |
| Baselines | EFT oficial v1.1 e EAS v1.0 |
| Runtime | .NET 10 |
| Linguagem | C# |
| UI | Avalonia UI 12 + Fluent Theme |
| Padrão | MVVM |
| Persistência local | SQLite |
| Testes | xUnit + NetArchTest |
| Distribuição | Windows 11 e distribuições Linux aprovadas |

> Este documento detalha a implementação de referência. Os exemplos de código representam contratos e padrões normativos para a primeira baseline; decisões dependentes de PoC continuam identificadas como pendentes e não devem ser presumidas.

---

# 1. Objetivo e autoridade

O DADS transforma a EAS em especificações concretas para criação da solução .NET, projetos, contratos, modelos, persistência, composição de dependências, testes, automação e repositório.

A ordem de autoridade é:
1. EFT v1.1 — requisitos e regras do produto.
2. EAS v1.0 — arquitetura e limites de componentes.
3. DADS v1.0 — organização e contratos de implementação.
4. ADRs aprovados — decisões específicas que detalham ou substituem decisões pendentes.

Nenhum exemplo deste documento autoriza desrespeitar segurança, permissões do SGBD, licenças ou limitações do conector.

# 2. Decisões de implementação desta baseline

| Tema | Decisão de implementação |
|---|---|
| Solução | Uma solution .NET, modular, com projetos separados por responsabilidade |
| Distribuição | Aplicação desktop única; sem microserviços |
| UI | Avalonia 12; MVVM Toolkit |
| Host | Generic Host / Microsoft.Extensions.Hosting |
| Domínio | C# puro, sem dependências de UI ou driver |
| Contratos compartilhados | Projeto `Abstractions` por área, evitando um Core monolítico |
| Persistência | SQLite; EF Core para dados relacionais locais; Dapper apenas quando houver justificativa de consulta |
| Segredos | Windows Credential Manager / Secret Service; nunca SQLite em texto puro |
| Conectores | Assemblies oficiais referenciados explicitamente; sem descoberta de plugins arbitrários |
| Drivers | Driver oficial/maduro encapsulado em cada conector |
| Git | Executável do sistema operacional, chamado sem shell |
| Logs | Serilog com sanitização |
| Testes | xUnit, testes de contrato, integração, arquitetura e UI |
| Versões NuGet | Central Package Management e lock files |
| Editor SQL | Interface de abstração `IEditorDocument`; AvaloniaEdit com TextMate (ADR-MDA-001, aprovado); CodeMirror 6 como contingência por novo ADR |
| DuckDB | Conector prioritário com fluxo de arquivos analíticos |

## 2.1. Convenções

- Namespace raiz: `MyDataAdministrator`.
- Projetos: `MyDataAdministrator.<Area>[.<SubArea>]`.
- Tipos públicos: documentação XML.
- APIs assíncronas: sufixo `Async`.
- Métodos I/O: recebem `CancellationToken`.
- Identificadores: tipos próprios (`ConnectionId`, `SessionId`, `ConnectorId`).
- Datas persistidas: UTC (`DateTimeOffset`).
- Valores monetários ou medidas: tipos explícitos, sem `double` para valores exatos.
- Erros esperados: `Result<T>`; exceções ficam para falhas excepcionais e fronteiras técnicas.
- Não utilizar `async void`, salvo handlers obrigatórios de UI.
- Não expor tipos de driver em Application, Domain ou Presentation.

# 3. Estrutura definitiva da Solution

## 3.1. Árvore de diretórios

```text
MyDataAdministrator/
├── MyDataAdministrator.sln
├── global.json
├── Directory.Build.props
├── Directory.Build.targets
├── Directory.Packages.props
├── NuGet.config
├── .editorconfig
├── .gitattributes
├── .gitignore
├── README.md
├── LICENSE
├── NOTICE
├── THIRD-PARTY-NOTICES.md
├── SECURITY.md
├── CODE_OF_CONDUCT.md
├── CONTRIBUTING.md
├── docs/
│   ├── EFT/
│   ├── EAS/
│   ├── DADS/
│   ├── ADR/
│   ├── connectors/
│   ├── security/
│   ├── development/
│   └── releases/
├── eng/
│   ├── scripts/
│   ├── packaging/
│   └── ci/
├── src/
│   ├── BuildingBlocks/
│   │   ├── Primitives/
│   │   ├── Diagnostics/
│   │   └── Serialization/
│   ├── Domain/
│   │   ├── Common/
│   │   ├── Connections/
│   │   ├── Databases/
│   │   ├── Queries/
│   │   ├── DataTransfer/
│   │   └── Security/
│   ├── Application/
│   │   ├── Abstractions/
│   │   ├── Connections/
│   │   ├── Metadata/
│   │   ├── QueryExecution/
│   │   ├── Data/
│   │   └── Workspaces/
│   ├── Infrastructure/
│   │   ├── Persistence.Sqlite/
│   │   ├── Security.Windows/
│   │   ├── Security.Linux/
│   │   ├── Process/
│   │   ├── Git/
│   │   └── Logging/
│   ├── Engines/
│   │   ├── Connectivity/
│   │   ├── Database/
│   │   ├── Sql/
│   │   ├── Data/
│   │   ├── ImportExport/
│   │   ├── Modeling/
│   │   ├── Migration/
│   │   ├── Monitoring/
│   │   ├── Backup/
│   │   ├── Security/
│   │   ├── Automation/
│   │   ├── Git/
│   │   ├── Ai/
│   │   └── Documentation/
│   ├── Connectors/
│   │   ├── Relational/
│   │   │   ├── SqlServer/
│   │   │   ├── PostgreSql/
│   │   │   ├── MySql/
│   │   │   ├── MariaDb/
│   │   │   ├── Sqlite/
│   │   │   └── DuckDb/
│   │   ├── Document/
│   │   ├── KeyValue/
│   │   ├── Distributed/
│   │   └── Cloud/
│   ├── Presentation/
│   │   ├── Presentation.Abstractions/
│   │   ├── Presentation.ViewModels/
│   │   ├── Presentation.Controls/
│   │   └── Presentation.Resources/
│   └── Desktop/
│       ├── Desktop/
│       └── Desktop.Bootstrap/
├── tests/
│   ├── Unit/
│   ├── Architecture/
│   ├── Contracts/
│   ├── Integration/
│   ├── UI/
│   ├── Performance/
│   └── TestSupport/
└── .github/
    ├── ISSUE_TEMPLATE/
    ├── workflows/
    ├── PULL_REQUEST_TEMPLATE.md
    ├── dependabot.yml
    └── CODEOWNERS
```

## 3.2. Projetos da primeira entrega

Não criar dezenas de projetos vazios. A árvore acima é o destino lógico; a Fase 1 deverá criar somente projetos usados pela fundação:

| Projeto | Tipo | Responsabilidade |
|---|---|---|
| BuildingBlocks.Primitives | Class Library | Result, Error, IDs e tipos comuns |
| Domain | Class Library | Entidades e regras de domínio |
| Application.Abstractions | Class Library | Portas de entrada/saída |
| Application | Class Library | Casos de uso |
| Persistence.Sqlite | Class Library | DbContext, entidades persistidas e migrations |
| Security.Abstractions | Class Library | Contrato do cofre |
| Security.Windows | Class Library | Adaptador Windows |
| Security.Linux | Class Library | Adaptador Secret Service |
| Connectivity | Class Library | Registry e sessão |
| Connector.Sqlite | Class Library | Primeiro conector de referência |
| Presentation.ViewModels | Class Library | ViewModels |
| Presentation.Controls | Class Library | Controles Avalonia |
| Desktop | Avalonia App | Executável e composição |

Projetos de engines adicionais e conectores devem ser criados junto com a fase funcional correspondente.

# 4. Grafo de dependências

```mermaid
flowchart TD
    Desktop --> ViewModels
    Desktop --> Controls
    Desktop --> Application
    Desktop --> Persistence
    Desktop --> SecurityOS
    Desktop --> Connectivity
    Desktop --> ConnectorSqlite

    ViewModels --> Application
    Controls --> ViewModels
    Application --> AppAbs
    Application --> Domain
    Application --> Primitives
    Connectivity --> AppAbs
    Connectivity --> Domain
    ConnectorSqlite --> AppAbs
    ConnectorSqlite --> Domain
    Persistence --> AppAbs
    Persistence --> Domain
    Persistence --> Primitives
    SecurityOS --> SecurityAbs
    AppAbs --> Domain
    Domain --> Primitives
```

Regras:
- `Domain` não referencia `Application`, `Infrastructure`, `Presentation`, `Desktop` ou conectores.
- `Application` não referencia Avalonia, drivers ou Desktop.
- `Presentation` não acessa banco diretamente.
- Conectores implementam contratos definidos em abstrações.
- Desktop é o composition root.
- Não criar referências circulares.
- Projetos `*.Abstractions` não devem depender de implementações.

# 5. Configuração dos projetos

## 5.1. global.json

```json
{
  "sdk": {
    "version": "10.0.100",
    "rollForward": "latestFeature"
  }
}
```

A versão exata do SDK deve ser atualizada para o patch suportado adotado pelo CI. Não fixar um SDK que já esteja fora de suporte.

## 5.2. Directory.Build.props

```xml
<Project>
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <LangVersion>latest</LangVersion>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
    <AnalysisLevel>latest</AnalysisLevel>
    <EnforceCodeStyleInBuild>true</EnforceCodeStyleInBuild>
    <GenerateDocumentationFile>true</GenerateDocumentationFile>
    <Deterministic>true</Deterministic>
    <ContinuousIntegrationBuild Condition="'$(CI)' == 'true'">true</ContinuousIntegrationBuild>
  </PropertyGroup>
</Project>
```

Warnings de terceiros podem ser tratados por regras explícitas e justificadas; não desabilitar globalmente a análise.

## 5.3. Directory.Packages.props

```xml
<Project>
  <PropertyGroup>
    <ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>
    <CentralPackageTransitivePinningEnabled>true</CentralPackageTransitivePinningEnabled>
  </PropertyGroup>

  <ItemGroup>
    <!-- Preencher com versões estáveis aprovadas após restore e PoC. -->
    <PackageVersion Include="Microsoft.Extensions.Hosting" Version="10.0.0" />
    <PackageVersion Include="Microsoft.EntityFrameworkCore.Sqlite" Version="10.0.0" />
    <PackageVersion Include="CommunityToolkit.Mvvm" Version="8.4.0" />
    <PackageVersion Include="Serilog.Extensions.Hosting" Version="9.0.0" />
    <PackageVersion Include="Serilog.Sinks.File" Version="6.0.0" />
    <PackageVersion Include="Avalonia" Version="12.0.0" />
    <PackageVersion Include="Avalonia.Desktop" Version="12.0.0" />
    <PackageVersion Include="Avalonia.Themes.Fluent" Version="12.0.0" />
    <PackageVersion Include="Microsoft.NET.Test.Sdk" Version="17.14.0" />
    <PackageVersion Include="xunit" Version="2.9.3" />
    <PackageVersion Include="xunit.runner.visualstudio" Version="3.1.4" />
  </ItemGroup>
</Project>
```

**Nota de implementação:** os números acima são uma proposta inicial de baseline de dependências, não uma declaração de que todos os pacotes e versões estão validados para a data de build. Antes do primeiro merge, o CI deve executar restore, validar disponibilidade/compatibilidade, atualizar versões para patches estáveis suportados e gerar `packages.lock.json`. Para componentes ainda não escolhidos, não adicionar pacote até ADR aprovado.

## 5.4. Exemplo de csproj — Domain

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <AssemblyName>MyDataAdministrator.Domain</AssemblyName>
    <RootNamespace>MyDataAdministrator.Domain</RootNamespace>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="..\BuildingBlocks\Primitives\BuildingBlocks.Primitives.csproj" />
  </ItemGroup>
</Project>
```

## 5.5. Exemplo de csproj — Application

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <AssemblyName>MyDataAdministrator.Application</AssemblyName>
    <RootNamespace>MyDataAdministrator.Application</RootNamespace>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="..\BuildingBlocks\Primitives\BuildingBlocks.Primitives.csproj" />
    <ProjectReference Include="..\Domain\Domain.csproj" />
    <ProjectReference Include="Abstractions\Application.Abstractions.csproj" />
  </ItemGroup>
  <ItemGroup>
    <PackageReference Include="Microsoft.Extensions.DependencyInjection.Abstractions" />
    <PackageReference Include="Microsoft.Extensions.Logging.Abstractions" />
  </ItemGroup>
</Project>
```

## 5.6. Exemplo de csproj — Connector.Sqlite

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <AssemblyName>MyDataAdministrator.Connector.Sqlite</AssemblyName>
    <RootNamespace>MyDataAdministrator.Connectors.Sqlite</RootNamespace>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="..\..\..\Application\Abstractions\Application.Abstractions.csproj" />
    <ProjectReference Include="..\..\..\Domain\Domain.csproj" />
  </ItemGroup>
  <ItemGroup>
    <!-- Adicionar provider ADO.NET aprovado no ADR do conector. -->
  </ItemGroup>
</Project>
```

## 5.7. Exemplo de csproj — Desktop

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>WinExe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <AssemblyName>MyDataAdministrator</AssemblyName>
    <RootNamespace>MyDataAdministrator.Desktop</RootNamespace>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Avalonia" />
    <PackageReference Include="Avalonia.Desktop" />
    <PackageReference Include="Avalonia.Themes.Fluent" />
    <PackageReference Include="Microsoft.Extensions.Hosting" />
    <PackageReference Include="Serilog.Extensions.Hosting" />
    <ProjectReference Include="..\..\Presentation\Presentation.ViewModels\Presentation.ViewModels.csproj" />
    <ProjectReference Include="..\..\Infrastructure\Persistence.Sqlite\Persistence.Sqlite.csproj" />
    <ProjectReference Include="..\..\Engines\Connectivity\Connectivity.csproj" />
    <ProjectReference Include="..\..\Connectors\Relational\Sqlite\Connector.Sqlite.csproj" />
  </ItemGroup>
</Project>
```

Os caminhos e nomes devem ser ajustados à árvore real criada no primeiro commit. Não duplicar `TargetFramework` em projetos sem necessidade; a propriedade comum vem de `Directory.Build.props`.

# 6. Building blocks e contratos comuns

## 6.1. Result e Error

```csharp
namespace MyDataAdministrator.BuildingBlocks;

public sealed record Error(
    string Code,
    string Message,
    string? Detail = null,
    bool IsTransient = false);

public readonly record struct Unit
{
    public static Unit Value => new();
}

public sealed class Result<T>
{
    private Result(T? value, Error? error, bool isSuccess)
    {
        Value = value;
        Error = error;
        IsSuccess = isSuccess;
    }

    public bool IsSuccess { get; }
    public T? Value { get; }
    public Error? Error { get; }

    public static Result<T> Success(T value) =>
        new(value, null, true);

    public static Result<T> Failure(Error error) =>
        new(default, error, false);
}
```

Não usar `Result<T>` para mascarar falhas inesperadas de programação. Exceções não esperadas devem chegar ao boundary handler, ser registradas com correlação e convertidas em mensagem segura para o usuário.

## 6.2. Identificadores

```csharp
namespace MyDataAdministrator.Domain.Common;

public readonly record struct ConnectionId(Guid Value)
{
    public static ConnectionId New() => new(Guid.NewGuid());
}

public readonly record struct SessionId(Guid Value)
{
    public static SessionId New() => new(Guid.NewGuid());
}

public readonly record struct ConnectorId(string Value)
{
    public override string ToString() => Value;
}

public readonly record struct OperationId(Guid Value)
{
    public static OperationId New() => new(Guid.NewGuid());
}
```

# 7. Modelos de domínio

## 7.1. ConnectionProfile

```csharp
namespace MyDataAdministrator.Domain.Connections;

public enum EnvironmentKind
{
    Local,
    Development,
    Test,
    Staging,
    Production,
    Cloud,
    Other
}

public enum AuthenticationKind
{
    None,
    UsernamePassword,
    Integrated,
    Certificate,
    Token,
    ExternalIdentity
}

public sealed record SecretReference(string Provider, string Key);

public sealed class ConnectionProfile
{
    public ConnectionId Id { get; private set; }
    public string Name { get; private set; }
    public ConnectorId ConnectorId { get; private set; }
    public EnvironmentKind Environment { get; private set; }
    public AuthenticationKind Authentication { get; private set; }
    public string Endpoint { get; private set; }
    public string? DatabaseOrCatalog { get; private set; }
    public string? UserName { get; private set; }
    public SecretReference? Secret { get; private set; }
    public bool ReadOnly { get; private set; }
    public bool RequireTls { get; private set; }
    public int ConnectTimeoutSeconds { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    private ConnectionProfile() { }

    public static ConnectionProfile Create(
        string name,
        ConnectorId connectorId,
        EnvironmentKind environment,
        AuthenticationKind authentication,
        string endpoint,
        string? databaseOrCatalog,
        string? userName,
        SecretReference? secret,
        bool readOnly,
        bool requireTls,
        int connectTimeoutSeconds,
        DateTimeOffset nowUtc)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Connection name is required.", nameof(name));
        if (string.IsNullOrWhiteSpace(endpoint))
            throw new ArgumentException("Endpoint is required.", nameof(endpoint));
        if (connectTimeoutSeconds is < 1 or > 600)
            throw new ArgumentOutOfRangeException(nameof(connectTimeoutSeconds));

        return new ConnectionProfile
        {
            Id = ConnectionId.New(),
            Name = name.Trim(),
            ConnectorId = connectorId,
            Environment = environment,
            Authentication = authentication,
            Endpoint = endpoint.Trim(),
            DatabaseOrCatalog = databaseOrCatalog,
            UserName = userName,
            Secret = secret,
            ReadOnly = readOnly,
            RequireTls = requireTls,
            ConnectTimeoutSeconds = connectTimeoutSeconds,
            CreatedAtUtc = nowUtc,
            UpdatedAtUtc = nowUtc
        };
    }
}
```

Não persistir senha/token nessa entidade. O campo `Secret` contém apenas referência opaca ao cofre.

## 7.2. ConnectionContext e SessionDescriptor

```csharp
namespace MyDataAdministrator.Domain.Connections;

public sealed record ConnectionContext(
    ConnectionId ConnectionId,
    ConnectorId ConnectorId,
    EnvironmentKind Environment,
    bool ReadOnly,
    string? DatabaseOrCatalog);

public enum SessionState
{
    Opening,
    Open,
    Closing,
    Closed,
    Faulted
}

public sealed record SessionDescriptor(
    SessionId SessionId,
    ConnectionId ConnectionId,
    ConnectorId ConnectorId,
    string ServerIdentity,
    string? ServerVersion,
    DateTimeOffset OpenedAtUtc,
    SessionState State);
```

## 7.3. Capabilities

```csharp
namespace MyDataAdministrator.Domain.Capabilities;

public enum CapabilityState
{
    Complete,
    Partial,
    ReadOnly,
    Unsupported,
    Unavailable
}

public sealed record CapabilityDescriptor(
    string Key,
    CapabilityState State,
    string? Explanation = null,
    IReadOnlyList<string>? Conditions = null);

public sealed record CapabilityManifest(
    string ConnectorId,
    string ConnectorVersion,
    string? ServerVersion,
    IReadOnlyList<CapabilityDescriptor> Capabilities)
{
    public CapabilityDescriptor? Find(string key) =>
        Capabilities.FirstOrDefault(
            x => string.Equals(x.Key, key, StringComparison.OrdinalIgnoreCase));
}
```

## 7.4. DatabaseObject

```csharp
namespace MyDataAdministrator.Domain.Databases;

public enum DatabaseObjectKind
{
    Server,
    Catalog,
    Schema,
    Table,
    View,
    MaterializedView,
    Column,
    Index,
    Constraint,
    Procedure,
    Function,
    Trigger,
    Sequence,
    Collection,
    Unknown
}

public sealed record DatabaseObject(
    string Id,
    string Name,
    DatabaseObjectKind Kind,
    string? ParentId,
    string? Schema,
    string? DataType,
    bool? IsNullable,
    bool? IsPrimaryKey,
    string? NativeType,
    IReadOnlyDictionary<string, string?> Properties);
```

# 8. DTOs e contratos de Application

DTOs não devem carregar entidades EF Core, objetos de driver ou referências de UI.

## 8.1. Connection DTOs

```csharp
namespace MyDataAdministrator.Application.Contracts.Connections;

public sealed record ConnectionProfileDto(
    Guid Id,
    string Name,
    string ConnectorId,
    string Environment,
    string Endpoint,
    string? DatabaseOrCatalog,
    string? UserName,
    bool ReadOnly,
    bool RequireTls,
    bool HasStoredSecret);

public sealed record CreateConnectionRequest(
    string Name,
    string ConnectorId,
    string Environment,
    string Authentication,
    string Endpoint,
    string? DatabaseOrCatalog,
    string? UserName,
    string? SecretValue,
    bool ReadOnly,
    bool RequireTls,
    int ConnectTimeoutSeconds);

public sealed record ConnectionTestDto(
    bool Succeeded,
    string? ServerIdentity,
    string? ServerVersion,
    long? LatencyMilliseconds,
    string? ErrorCode,
    string? ErrorMessage);
```

`SecretValue` existe apenas no request transitório da UI e deve ser consumido imediatamente pelo caso de uso, enviado ao cofre e descartado. Não armazenar request em logs, telemetry, histórico ou estado persistente.

## 8.2. Query DTOs

```csharp
namespace MyDataAdministrator.Application.Contracts.Queries;

public sealed record QueryExecutionRequest(
    Guid ConnectionId,
    string Sql,
    QueryExecutionMode Mode,
    int? CommandTimeoutSeconds,
    IReadOnlyDictionary<string, object?> Parameters);

public enum QueryExecutionMode
{
    SelectedText,
    CurrentStatement,
    Script
}

public sealed record QueryColumnDto(
    string Name,
    string DataType,
    bool? IsNullable);

public sealed record QueryExecutionSummaryDto(
    Guid OperationId,
    bool Succeeded,
    long DurationMilliseconds,
    long? RowsAffected,
    string? ErrorCode,
    string? ErrorMessage);

public sealed record QueryResultPageDto(
    IReadOnlyList<QueryColumnDto> Columns,
    IReadOnlyList<IReadOnlyList<object?>> Rows,
    string? ContinuationToken,
    bool HasMoreRows);
```

Resultados devem ser limitados por tamanho configurado. O contrato real de execução deve permitir múltiplos result sets e resultados sem grade, sem forçar toda resposta a caber em `QueryResultPageDto`.

# 9. Contratos de conectores

## 9.1. Descriptor e factory

```csharp
namespace MyDataAdministrator.Application.Abstractions.Connectors;

public sealed record ConnectorDescriptor(
    string Id,
    string DisplayName,
    string Family,
    string Version,
    IReadOnlyList<string> SupportedPlatforms,
    IReadOnlyList<string> SupportedAuthenticationKinds);

public interface IDatabaseConnector
{
    ConnectorDescriptor Descriptor { get; }
    IConnectionFactory ConnectionFactory { get; }
    IMetadataProvider MetadataProvider { get; }
    IQueryExecutor QueryExecutor { get; }
    ICapabilityProvider CapabilityProvider { get; }
    ITypeMapper TypeMapper { get; }
}

public interface IConnectionFactory
{
    Task<Result<ConnectionTestInfo>> TestAsync(
        ConnectionOptions options,
        CancellationToken cancellationToken);

    Task<Result<IDatabaseSession>> OpenAsync(
        ConnectionOptions options,
        CancellationToken cancellationToken);
}

public sealed record ConnectionTestInfo(
    string ServerIdentity,
    string? ServerVersion,
    TimeSpan Latency);

public sealed record ConnectionOptions(
    string Endpoint,
    string? DatabaseOrCatalog,
    string? UserName,
    SecretLease? Secret,
    bool ReadOnly,
    bool RequireTls,
    TimeSpan ConnectTimeout,
    IReadOnlyDictionary<string, string> ProviderOptions);
```

## 9.2. Sessão e execução

```csharp
public interface IDatabaseSession : IAsyncDisposable
{
    SessionDescriptor Descriptor { get; }
    bool IsOpen { get; }

    Task<Result<Unit>> BeginTransactionAsync(
        TransactionOptions options,
        CancellationToken cancellationToken);

    Task<Result<Unit>> CommitAsync(CancellationToken cancellationToken);
    Task<Result<Unit>> RollbackAsync(CancellationToken cancellationToken);
}

public sealed record TransactionOptions(
    string? IsolationLevel,
    bool ReadOnly);

public interface IQueryExecutor
{
    Task<Result<QueryExecutionResult>> ExecuteAsync(
        IDatabaseSession session,
        DatabaseCommand command,
        IProgress<OperationProgress>? progress,
        CancellationToken cancellationToken);
}

public sealed record DatabaseCommand(
    string Text,
    IReadOnlyDictionary<string, object?> Parameters,
    int? TimeoutSeconds,
    bool IsReadOnlyIntent);

public sealed record OperationProgress(
    string Stage,
    long? Completed,
    long? Total,
    string? Message);

public sealed record QueryExecutionResult(
    IReadOnlyList<QueryResultSet> ResultSets,
    long? RowsAffected,
    TimeSpan Duration,
    string? ProviderMessage);

public sealed record QueryResultSet(
    IReadOnlyList<ColumnDefinition> Columns,
    IAsyncEnumerable<IReadOnlyList<object?>> Rows);

public sealed record ColumnDefinition(
    string Name,
    string ProviderType,
    Type ClrType,
    bool? IsNullable);
```

`IAsyncEnumerable` deve ser consumido enquanto a sessão e o reader estiverem válidos. A camada de apresentação nunca deve manter reader/connection do driver. O Engine materializa páginas limitadas ou transfere o stream para um pipeline que controla o ciclo de vida.

## 9.3. Metadados e tipos

```csharp
public interface IMetadataProvider
{
    Task<Result<IReadOnlyList<DatabaseObject>>> GetChildrenAsync(
        IDatabaseSession session,
        MetadataQuery query,
        CancellationToken cancellationToken);

    Task<Result<string>> GetCreateScriptAsync(
        IDatabaseSession session,
        string objectId,
        CancellationToken cancellationToken);
}

public sealed record MetadataQuery(
    string? ParentId,
    DatabaseObjectKind? Kind,
    string? SearchText,
    int PageSize,
    string? ContinuationToken);

public interface ITypeMapper
{
    string GetDisplayType(Type providerType, string? nativeType);
    bool TryConvertFromProvider(
        object? value,
        Type targetType,
        out object? converted);
}

public interface ICapabilityProvider
{
    CapabilityManifest GetManifest(ConnectionContext context);
}
```

# 10. Connector Registry e ciclo de vida

## 10.1. Registro estático oficial

```csharp
public interface IConnectorRegistry
{
    IReadOnlyCollection<ConnectorDescriptor> GetAll();
    bool TryGet(ConnectorId id, out IDatabaseConnector? connector);
    IDatabaseConnector GetRequired(ConnectorId id);
}

public sealed class ConnectorRegistry : IConnectorRegistry
{
    private readonly IReadOnlyDictionary<ConnectorId, IDatabaseConnector> _connectors;

    public ConnectorRegistry(IEnumerable<IDatabaseConnector> connectors)
    {
        var items = connectors.ToArray();
        var duplicate = items.GroupBy(
                x => new ConnectorId(x.Descriptor.Id),
                StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(x => x.Count() > 1);

        if (duplicate is not null)
            throw new InvalidOperationException(
                $"Duplicate connector id: {duplicate.Key}");

        _connectors = items.ToDictionary(
            x => new ConnectorId(x.Descriptor.Id));
    }

    public IReadOnlyCollection<ConnectorDescriptor> GetAll() =>
        _connectors.Values.Select(x => x.Descriptor).ToArray();

    public bool TryGet(ConnectorId id, out IDatabaseConnector? connector) =>
        _connectors.TryGetValue(id, out connector);

    public IDatabaseConnector GetRequired(ConnectorId id) =>
        _connectors.TryGetValue(id, out var connector)
            ? connector
            : throw new KeyNotFoundException($"Connector '{id}' is not registered.");
}
```

O exemplo pode ser refinado para comparador de chaves próprio; o comportamento obrigatório é detectar IDs duplicados e falhar no startup, não escolher silenciosamente um conector.

## 10.2. Ciclo de vida

1. Startup registra conectores oficiais.
2. Registry valida IDs, versões e dependências.
3. Usuário escolhe perfil.
4. Application resolve `ConnectorId`.
5. Secret Store adquire lease temporária.
6. Factory abre sessão.
7. Session Manager registra sessão e capacidades efetivas.
8. Operações usam a sessão dentro de escopo controlado.
9. Fechamento cancela operações em andamento.
10. Sessão e lease são descartadas.

Conectores devem ser `Singleton` se forem stateless e thread-safe. Factories podem ser `Singleton`; sessões são criadas por operação/conexão e nunca registradas como singleton. Serviços com estado por sessão devem ser scoped ou gerenciados explicitamente pelo Session Manager.

# 11. Gerenciador de sessões

```csharp
public interface ISessionManager
{
    Task<Result<SessionHandle>> OpenAsync(
        ConnectionId connectionId,
        CancellationToken cancellationToken);

    Task<Result<Unit>> CloseAsync(
        SessionId sessionId,
        CancellationToken cancellationToken);

    bool TryGet(SessionId sessionId, out SessionHandle? handle);

    IReadOnlyCollection<SessionDescriptor> GetActiveSessions();
}

public sealed class SessionHandle : IAsyncDisposable
{
    public required IDatabaseSession Session { get; init; }
    public required ConnectionContext Context { get; init; }
    public required CapabilityManifest Capabilities { get; init; }

    public ValueTask DisposeAsync() => Session.DisposeAsync();
}
```

A implementação concreta deve:
- proteger dicionário de sessões com sincronização;
- impedir fechamento concorrente duplicado;
- rastrear operações ativas;
- cancelar operações antes de descartar a sessão;
- não compartilhar transação entre abas sem ação explícita;
- aplicar limites de sessão por conexão;
- remover handles após fechamento ou falha terminal.

# 12. Casos de uso e serviços de aplicação

## 12.1. Contratos de entrada

```csharp
public interface ICreateConnectionUseCase
{
    Task<Result<ConnectionProfileDto>> ExecuteAsync(
        CreateConnectionRequest request,
        CancellationToken cancellationToken);
}

public interface ITestConnectionUseCase
{
    Task<Result<ConnectionTestDto>> ExecuteAsync(
        Guid connectionId,
        CancellationToken cancellationToken);
}

public interface IOpenSessionUseCase
{
    Task<Result<SessionDescriptor>> ExecuteAsync(
        Guid connectionId,
        CancellationToken cancellationToken);
}

public interface IExecuteQueryUseCase
{
    Task<Result<QueryExecutionSummaryDto>> ExecuteAsync(
        QueryExecutionRequest request,
        IProgress<OperationProgress>? progress,
        CancellationToken cancellationToken);
}

public interface IListMetadataUseCase
{
    Task<Result<IReadOnlyList<DatabaseObject>>> ExecuteAsync(
        Guid connectionId,
        MetadataQuery query,
        CancellationToken cancellationToken);
}
```

## 12.2. Orquestração de execução SQL

O caso de uso `ExecuteQueryUseCase` deve executar esta sequência:
1. validar request e limites de tamanho;
2. resolver perfil e sessão;
3. verificar modo somente leitura;
4. classificar intenção/risco;
5. verificar capacidade do conector;
6. exigir confirmação para alto/crítico na camada de interação antes de invocar o caso de uso final;
7. criar `OperationId`;
8. iniciar executor com timeout e cancelamento;
9. encaminhar progresso;
10. persistir histórico conforme configuração;
11. registrar auditoria sanitizada;
12. retornar resumo e referências aos result sets paginados.

A confirmação de alto risco deve ser representada por autorização efêmera associada ao `OperationId`, ao hash do comando e à conexão, para evitar reutilização em outro comando. A confirmação da UI não deve ser um simples booleano global.

# 13. Injeção de dependências

## 13.1. Princípios

- Registrar serviços por módulos `AddXyz`.
- Não realizar resolução manual de `IServiceProvider` em lógica de negócio.
- `Singleton`: serviços stateless/thread-safe e registry.
- `Scoped`: unidade de trabalho, contexto de operação e repositórios quando aplicável.
- `Transient`: handlers leves e objetos sem estado.
- Não registrar `IDatabaseSession` como singleton.
- Validar escopos e dependências no startup e em testes.

## 13.2. Métodos de registro

```csharp
public static class ApplicationServiceCollectionExtensions
{
    public static IServiceCollection AddMdaApplication(
        this IServiceCollection services)
    {
        services.AddScoped<ICreateConnectionUseCase, CreateConnectionUseCase>();
        services.AddScoped<ITestConnectionUseCase, TestConnectionUseCase>();
        services.AddScoped<IOpenSessionUseCase, OpenSessionUseCase>();
        services.AddScoped<IExecuteQueryUseCase, ExecuteQueryUseCase>();
        services.AddScoped<IListMetadataUseCase, ListMetadataUseCase>();
        return services;
    }
}

public static class ConnectivityServiceCollectionExtensions
{
    public static IServiceCollection AddMdaConnectivity(
        this IServiceCollection services)
    {
        services.AddSingleton<IConnectorRegistry, ConnectorRegistry>();
        services.AddSingleton<ISessionManager, SessionManager>();
        return services;
    }
}
```

## 13.3. Composition root

```csharp
var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddMdaApplication();
builder.Services.AddMdaConnectivity();
builder.Services.AddMdaPersistence(builder.Configuration);
builder.Services.AddMdaSecurity(builder.Configuration);
builder.Services.AddMdaSqliteConnector();

builder.Services.AddSingleton<IDatabaseConnector, SqliteConnector>();

builder.Services.AddLogging(logging =>
{
    logging.ClearProviders();
    logging.AddSerilog();
});

using var host = builder.Build();
await host.StartAsync();

try
{
    // Inicializar Avalonia e conectar o ciclo de vida da janela ao host.
    await RunDesktopApplicationAsync(host);
}
finally
{
    await host.StopAsync();
}
```

O código acima é um esqueleto de composição. A inicialização efetiva deve respeitar o ciclo de vida Avalonia e não criar um segundo host independente.

# 14. Persistência SQLite

## 14.1. Estratégia

EF Core SQLite será usado para perfis, histórico, workspaces, tarefas, preferências e auditoria local. Dapper pode ser introduzido em consultas de leitura específicas após medição; não manter duas estratégias concorrentes sem necessidade.

## 14.2. Esquema lógico

```mermaid
erDiagram
    CONNECTION_PROFILES ||--o{ QUERY_HISTORY : has
    CONNECTION_PROFILES ||--o{ TASK_DEFINITIONS : targets
    WORKSPACES ||--o{ WORKSPACE_ITEMS : contains
    CONNECTION_PROFILES ||--o{ AUDIT_EVENTS : produces
    TASK_DEFINITIONS ||--o{ TASK_EXECUTIONS : runs

    CONNECTION_PROFILES {
      text id PK
      text name
      text connector_id
      text environment
      text endpoint
      text catalog
      text username
      text secret_provider
      text secret_key
      integer readonly
      integer require_tls
      integer timeout_seconds
      text created_utc
      text updated_utc
    }
    QUERY_HISTORY {
      text id PK
      text connection_id FK
      text sql_text
      text executed_utc
      integer duration_ms
      text outcome
      integer rows_affected
    }
    WORKSPACES {
      text id PK
      text name
      text created_utc
      text updated_utc
    }
    WORKSPACE_ITEMS {
      text id PK
      text workspace_id FK
      text item_type
      text payload_json
      integer sort_order
    }
    TASK_DEFINITIONS {
      text id PK
      text connection_id FK
      text name
      text schedule_json
      text operation_json
      integer enabled
    }
    TASK_EXECUTIONS {
      text id PK
      text task_id FK
      text started_utc
      text finished_utc
      text status
      text error_code
    }
    AUDIT_EVENTS {
      text id PK
      text connection_id FK
      text operation
      text target
      text outcome
      text occurred_utc
      text correlation_id
    }
```

## 14.3. DDL inicial

```sql
PRAGMA foreign_keys = ON;

CREATE TABLE IF NOT EXISTS connection_profiles (
    id TEXT PRIMARY KEY NOT NULL,
    name TEXT NOT NULL,
    connector_id TEXT NOT NULL,
    environment TEXT NOT NULL,
    authentication_kind TEXT NOT NULL,
    endpoint TEXT NOT NULL,
    database_or_catalog TEXT NULL,
    user_name TEXT NULL,
    secret_provider TEXT NULL,
    secret_key TEXT NULL,
    is_read_only INTEGER NOT NULL DEFAULT 0 CHECK (is_read_only IN (0,1)),
    require_tls INTEGER NOT NULL DEFAULT 1 CHECK (require_tls IN (0,1)),
    connect_timeout_seconds INTEGER NOT NULL DEFAULT 15,
    created_at_utc TEXT NOT NULL,
    updated_at_utc TEXT NOT NULL
);

CREATE INDEX IF NOT EXISTS ix_connection_profiles_name
ON connection_profiles(name);

CREATE TABLE IF NOT EXISTS query_history (
    id TEXT PRIMARY KEY NOT NULL,
    connection_id TEXT NULL,
    sql_text TEXT NOT NULL,
    executed_at_utc TEXT NOT NULL,
    duration_ms INTEGER NULL,
    outcome TEXT NOT NULL,
    rows_affected INTEGER NULL,
    error_code TEXT NULL,
    FOREIGN KEY(connection_id) REFERENCES connection_profiles(id)
        ON DELETE SET NULL
);

CREATE INDEX IF NOT EXISTS ix_query_history_executed
ON query_history(executed_at_utc DESC);

CREATE TABLE IF NOT EXISTS workspaces (
    id TEXT PRIMARY KEY NOT NULL,
    name TEXT NOT NULL,
    created_at_utc TEXT NOT NULL,
    updated_at_utc TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS workspace_items (
    id TEXT PRIMARY KEY NOT NULL,
    workspace_id TEXT NOT NULL,
    item_type TEXT NOT NULL,
    payload_json TEXT NOT NULL,
    sort_order INTEGER NOT NULL DEFAULT 0,
    FOREIGN KEY(workspace_id) REFERENCES workspaces(id)
        ON DELETE CASCADE
);

CREATE TABLE IF NOT EXISTS task_definitions (
    id TEXT PRIMARY KEY NOT NULL,
    connection_id TEXT NULL,
    name TEXT NOT NULL,
    schedule_json TEXT NOT NULL,
    operation_json TEXT NOT NULL,
    enabled INTEGER NOT NULL DEFAULT 0 CHECK (enabled IN (0,1)),
    created_at_utc TEXT NOT NULL,
    updated_at_utc TEXT NOT NULL,
    FOREIGN KEY(connection_id) REFERENCES connection_profiles(id)
        ON DELETE SET NULL
);

CREATE TABLE IF NOT EXISTS task_executions (
    id TEXT PRIMARY KEY NOT NULL,
    task_id TEXT NOT NULL,
    started_at_utc TEXT NOT NULL,
    finished_at_utc TEXT NULL,
    status TEXT NOT NULL,
    error_code TEXT NULL,
    summary TEXT NULL,
    FOREIGN KEY(task_id) REFERENCES task_definitions(id)
        ON DELETE CASCADE
);

CREATE TABLE IF NOT EXISTS audit_events (
    id TEXT PRIMARY KEY NOT NULL,
    connection_id TEXT NULL,
    operation TEXT NOT NULL,
    target TEXT NULL,
    outcome TEXT NOT NULL,
    occurred_at_utc TEXT NOT NULL,
    correlation_id TEXT NOT NULL,
    details_json TEXT NULL,
    FOREIGN KEY(connection_id) REFERENCES connection_profiles(id)
        ON DELETE SET NULL
);
```

Não persistir senha, token, conteúdo de result sets ou parâmetros sensíveis. `sql_text` no histórico é configurável e deve permitir exclusão/limpeza. Em modo de privacidade reforçada, histórico pode armazenar somente hash, nome de documento e metadados de execução.

## 14.4. Migrações

- Migrations EF Core versionadas no projeto `Persistence.Sqlite`.
- Aplicar migrações no startup antes de abrir telas que dependem do schema.
- Criar cópia de segurança do arquivo local antes de migrações que alterem dados.
- Não executar `EnsureDeleted` em produção.
- Testar upgrade de cada versão suportada do banco local.
- Falha de migração deve interromper inicialização segura e oferecer recuperação; não recriar o banco automaticamente.
- Política de downgrade: não suportada automaticamente; restauração de backup ou migração corretiva.

# 15. Fluxos operacionais detalhados

## 15.1. Criar perfil de conexão

```mermaid
sequenceDiagram
    actor U as Usuário
    participant VM as ViewModel
    participant UC as CreateConnectionUseCase
    participant Vault as SecretStore
    participant Repo as ConnectionProfileRepository
    U->>VM: Preenche formulário
    VM->>UC: CreateConnectionRequest
    UC->>UC: Validar campos e connectorId
    UC->>Vault: StoreAsync(secret)
    Vault-->>UC: SecretReference
    UC->>Repo: SaveAsync(profile)
    Repo-->>UC: Persistido
    UC-->>VM: ConnectionProfileDto
    VM-->>U: Confirmação sem exibir segredo
```

Se a persistência falhar após armazenar o segredo, o caso de uso deve tentar remover a referência recém-criada. Se a compensação falhar, registrar evento sanitizado para limpeza posterior.

## 15.2. Abrir conexão

1. carregar perfil;
2. validar conector registrado;
3. adquirir lease do segredo;
4. construir opções específicas;
5. testar ou abrir sessão;
6. obter manifesto efetivo;
7. registrar sessão;
8. descartar lease quando a conexão não precisar mais dela;
9. devolver estado e identidade do servidor.

O driver pode precisar manter material de autenticação durante a sessão. Nesse caso, o conector deve documentar o ciclo de vida e manter o segredo no menor escopo viável.

## 15.3. Executar consulta

1. usuário seleciona conexão e SQL;
2. ViewModel solicita pré-validação;
3. Application valida sessão e limite;
4. Security Engine classifica risco;
5. UI obtém confirmação contextual quando necessário;
6. caso de uso recebe autorização efêmera vinculada ao comando;
7. executor executa com timeout e token;
8. Data Engine converte resultado em páginas limitadas;
9. UI exibe resultados e mensagens;
10. histórico/auditoria são persistidos conforme preferências.

## 15.4. Encerrar aplicação

- bloquear novas operações;
- solicitar cancelamento das operações ativas;
- aguardar período configurado;
- encerrar sessões;
- flush de logs e persistência;
- liberar recursos nativos;
- encerrar host.

# 16. Segurança e gestão de segredos

## 16.1. Secret Store

Contrato:

```csharp
public interface ISecretStore
{
    Task<Result<SecretReference>> StoreAsync(
        string secret,
        CancellationToken cancellationToken);

    Task<Result<SecretLease>> AcquireAsync(
        SecretReference reference,
        CancellationToken cancellationToken);

    Task<Result<Unit>> DeleteAsync(
        SecretReference reference,
        CancellationToken cancellationToken);
}

public sealed class SecretLease : IDisposable
{
    private char[]? _buffer;

    public SecretLease(char[] buffer) => _buffer = buffer;

    public ReadOnlyMemory<char> Value =>
        _buffer ?? throw new ObjectDisposedException(nameof(SecretLease));

    public void Dispose()
    {
        if (_buffer is null) return;
        Array.Clear(_buffer);
        _buffer = null;
    }
}
```

A implementação real deve evitar cópias desnecessárias e adaptar-se às APIs do SO. Strings .NET são imutáveis; quando APIs exigirem string, minimizar duração e referências.

## 16.2. Sanitização

Implementar `ISensitiveDataRedactor` para:
- connection strings;
- Authorization headers;
- senhas e tokens;
- parâmetros sensíveis;
- payloads de IA;
- SQL e valores de dados quando logging detalhado estiver desabilitado.

# 17. Git Engine

O Git Engine deve usar `ProcessStartInfo` com `UseShellExecute = false`, argumentos separados (`ArgumentList`) e diretório validado. Nunca concatenar entrada do usuário em comando shell.

Interface:

```csharp
public interface IGitClient
{
    Task<Result<GitStatusDto>> GetStatusAsync(
        string repositoryPath, CancellationToken cancellationToken);

    Task<Result<string>> GetDiffAsync(
        string repositoryPath, string? path,
        CancellationToken cancellationToken);

    Task<Result<Unit>> CommitAsync(
        string repositoryPath, string message,
        CancellationToken cancellationToken);
}

public sealed record GitStatusDto(
    string Branch,
    bool IsDetached,
    IReadOnlyList<GitFileChangeDto> Changes);

public sealed record GitFileChangeDto(
    string Path,
    string IndexStatus,
    string WorktreeStatus);
```

O executável deve ser descoberto por configuração/`PATH`, validado por `git --version` e reportado ao usuário. Autenticação fica a cargo do Git Credential Manager/helper.

# 18. Testes

## 18.1. Projetos de teste

| Projeto | Objetivo |
|---|---|
| Unit.Domain | Regras e invariantes |
| Unit.Application | Casos de uso com portas simuladas |
| Architecture | Dependências e limites |
| Contracts.Connectors | Contrato comum de conectores |
| Integration.Sqlite | Integração real SQLite |
| Integration.SqlServer | Testes de integração SQL Server |
| Integration.PostgreSql | Testes de integração PostgreSQL |
| UI | ViewModels, navegação e fluxos Avalonia |
| Performance | Paginação, streaming, autocomplete e inicialização |

## 18.2. Estratégia

- Unitários rápidos em todo PR.
- Testes de arquitetura em todo PR.
- Contrato de conector quando o conector for alterado.
- Integração com containers/instâncias descartáveis quando apropriado.
- UI smoke tests em runners compatíveis.
- Performance em execução agendada ou antes de release.
- Testes de migração local com bancos de versões anteriores.
- Cobertura é indicador, não critério único; priorizar caminhos críticos e regras de segurança.

## 18.3. Exemplo de teste de contrato

```csharp
public abstract class ConnectorContractTests
{
    protected abstract IDatabaseConnector CreateConnector();
    protected abstract ConnectionOptions CreateTestOptions();

    [Fact]
    public async Task TestConnection_ReturnsIdentity()
    {
        var connector = CreateConnector();
        var result = await connector.ConnectionFactory.TestAsync(
            CreateTestOptions(), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.False(string.IsNullOrWhiteSpace(result.Value!.ServerIdentity));
    }
}
```

Cada conector concreto herda os testes e fornece infraestrutura isolada. Não executar testes de escrita contra instâncias compartilhadas ou produção.

# 19. CI/CD e GitHub Actions

## 19.1. Pipeline de Pull Request

Etapas:
1. checkout;
2. setup .NET SDK;
3. restore com lock file;
4. build Release;
5. format check;
6. análise estática;
7. unit tests;
8. architecture tests;
9. contract tests aplicáveis;
10. upload de resultados e cobertura.

Exemplo inicial:

```yaml
name: CI

on:
  pull_request:
  push:
    branches: [ main ]

permissions:
  contents: read

jobs:
  build-test:
    strategy:
      fail-fast: false
      matrix:
        os: [ubuntu-latest, windows-latest]
    runs-on: ${{ matrix.os }}

    steps:
      - uses: actions/checkout@v4

      - uses: actions/setup-dotnet@v4
        with:
          dotnet-version: '10.0.x'

      - name: Restore
        run: dotnet restore MyDataAdministrator.sln --locked-mode

      - name: Format
        run: dotnet format MyDataAdministrator.sln --verify-no-changes

      - name: Build
        run: dotnet build MyDataAdministrator.sln -c Release --no-restore

      - name: Test
        run: dotnet test MyDataAdministrator.sln -c Release --no-build --logger "trx"

      - name: Upload test results
        if: always()
        uses: actions/upload-artifact@v4
        with:
          name: test-results-${{ matrix.os }}
          path: '**/TestResults/*.trx'
```

As versões das actions devem ser fixadas por SHA em configuração de produção. Os exemplos `@vN` são legíveis, mas a branch principal deve adotar pinagem por SHA e Dependabot para atualizações controladas.

## 19.2. Release

Workflow de release:
- validar tag SemVer;
- executar matriz de testes;
- publicar builds Windows e Linux;
- gerar DEB/RPM/AppImage conforme maturidade;
- gerar SBOM;
- produzir checksums;
- assinar artefatos;
- publicar GitHub Release com notas e matriz de compatibilidade.

Não publicar release se falharem testes, verificação de licenças, assinatura ou geração de SBOM.

## 19.3. Segurança de CI

- `permissions` mínimos;
- secrets apenas em jobs que precisam;
- PRs de forks não recebem secrets;
- dependências auditadas;
- actions pinadas por SHA;
- artefatos não confiáveis não executados no job privilegiado;
- logs sem credenciais;
- ambiente protegido para publicação.

# 20. Organização do GitHub

## 20.1. Repositório

Nome sugerido: `My-Data-Administrator`.

Descrição:
> Open-source desktop database administration, SQL development and data exploration for Windows and Linux.

Idioma principal da documentação: Português do Brasil inicialmente, com preparação para documentação em inglês.

## 20.2. Branches

- `main`: código estável e protegido.
- `develop`: integração contínua, se a equipe adotar Git Flow.
- `feature/<id>-<short-name>`: funcionalidades.
- `fix/<id>-<short-name>`: correções.
- `release/<version>`: estabilização de release.
- `hotfix/<id>-<short-name>`: correções urgentes.

Para equipe pequena, recomenda-se trunk-based simplificado: branches curtas a partir de `main`, PR obrigatório e tags de release. Manter `develop` somente se o fluxo real justificar.

## 20.3. Proteções

- exigir Pull Request;
- exigir CI verde;
- exigir revisão de pelo menos um mantenedor quando houver equipe;
- impedir force push e exclusão de `main`;
- exigir resolução de conversas;
- exigir status checks;
- releases apenas por tag protegida.

## 20.4. Labels

- `type: feature`, `type: bug`, `type: docs`, `type: security`, `type: refactor`;
- `area: domain`, `area: application`, `area: ui`, `area: connector`, `area: sql`, `area: data`, `area: security`, `area: build`;
- `priority: P1`, `priority: P2`, `priority: P3`;
- `status: triage`, `status: ready`, `status: blocked`;
- `connector: sqlserver`, `connector: postgres`, `connector: duckdb`, etc.

## 20.5. Milestones

Mapear milestones aos dez estágios da EFT:
1. Foundation;
2. Priority Connectors;
3. SQL Editor;
4. Administration & Data;
5. Modeling & Data Engineering;
6. Additional Connectors;
7. Cloud Connectivity;
8. Monitoring & DBA;
9. AI;
10. Stabilization & Release.

## 20.6. Templates

Issue de bug deve solicitar versão, sistema operacional, conector, driver, passos de reprodução, comportamento esperado/obtido e logs sanitizados.

Feature request deve solicitar problema, usuário-alvo, resultado esperado, impacto, requisitos EFT relacionados e riscos.

PR deve conter resumo, requisitos relacionados, alterações, testes, screenshots quando aplicável, impacto de segurança, migrações e documentação.

# 21. ADRs obrigatórios antes de implementação correspondente

| ADR | Tema | Bloqueia |
|---|---|---|
| ADR-MDA-001 | Editor SQL: AvaloniaEdit (aprovado; contingência CodeMirror 6) e integração Avalonia | Aceite de acessibilidade do editor (Fase 3) |
| ADR-MDA-002 | Distribuição/atualização de drivers | Empacotamento dos conectores |
| ADR-MDA-003 | Secret Service e Windows Credential Manager | Armazenamento de credenciais |
| ADR-MDA-004 | Isolamento de conectores nativos | Conectores que exigem isolamento |
| ADR-MDA-005 | Biblioteca de diagramas | Modelagem visual |
| ADR-MDA-006 | Retenção do histórico SQL | Política final de histórico |
| ADR-MDA-007 | Assinatura e atualização | Release pública |
| ADR-MDA-008 | Parsing e LSP por dialeto | Diagnósticos avançados |

# 22. Plano de implementação da Fase 1

## Sprint 0 — Repositório e build
- criar repositório;
- adicionar arquivos de configuração;
- criar solution;
- configurar CI;
- aprovar licença e avisos;
- configurar documentação e templates.

## Sprint 1 — Núcleo
- BuildingBlocks;
- Domain;
- Application.Abstractions;
- Application;
- testes unitários;
- testes arquiteturais.

## Sprint 2 — Desktop e persistência
- Avalonia Desktop;
- Host e DI;
- logging;
- SQLite e migrations;
- primeira navegação;
- ViewModels iniciais.

## Sprint 3 — Segurança e conectividade
- Secret Store abstractions;
- adaptadores Windows/Linux;
- Connector Registry;
- sessão e ciclo de vida;
- conector SQLite;
- testes de contrato.

## Sprint 4 — Primeiro fluxo vertical
- cadastrar conexão;
- testar conexão;
- abrir sessão;
- explorar metadados;
- executar consulta simples;
- exibir resultado;
- fechar sessão;
- smoke tests Windows/Linux.

# 23. Critérios de aceite do DADS

A implementação inicial estará aderente quando:
- solution e projetos compilarem com SDK .NET 10 fixado;
- dependências estiverem centralizadas e lockadas;
- regras arquiteturais forem verificadas automaticamente;
- Desktop Host compuser os módulos por DI;
- Connector Registry validar IDs duplicados;
- sessões possuírem ciclo de vida e cancelamento definidos;
- credenciais nunca forem persistidas em texto puro;
- SQLite local possuir migrations versionadas;
- um conector de referência passar testes de contrato;
- fluxo de conexão e consulta for validado;
- CI executar build, format e testes em Windows e Linux;
- documentação e ADRs estiverem versionados.

# 24. Itens que exigem validação antes de congelamento

1. Compatibilidade efetiva das versões NuGet sugeridas com o SDK e Avalonia 12 escolhidos.
2. Validação de acessibilidade do AvaloniaEdit (a seleção Monaco/CodeMirror foi substituída pelo ADR-MDA-001); o runtime WebView só entra se a contingência for acionada.
3. Driver SQLite e estratégia de provider para DuckDB.
4. APIs concretas de Credential Manager e Secret Service.
5. EF Core versus Dapper em cada caso de persistência local.
6. Estratégia de containers de integração para cada SGBD.
7. Matriz de empacotamento Linux e dependências nativas.
8. Processo de assinatura e atualização de releases.

Os itens acima não impedem a criação da fundação, mas não devem ser tratados como decisões irreversíveis sem PoC e ADR.

# 25. Encerramento

O DADS v1.0 fornece a especificação de implementação para iniciar a Fase 1 do My Data Administrator. A solução deve ser construída por caminhos verticais pequenos, mantendo os contratos simples, testáveis e orientados a capacidades reais dos bancos. A arquitetura deve permitir evolução sem marketplace de plugins, sem dependência de backend central e sem comprometer segurança ou integridade dos dados.

**Fim do Documento de Arquitetura Detalhada da Solução — DADS v1.0.**

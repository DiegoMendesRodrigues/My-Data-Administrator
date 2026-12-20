---
title: My Data Administrator — Especificação de Arquitetura de Software
version: 1.0
date: 19 de dezembro de 2026
status: Documento de arquitetura de referência
---

# MY DATA ADMINISTRATOR
## Especificação de Arquitetura de Software (EAS)

**Plataforma desktop open source para administração, desenvolvimento, exploração e análise de bancos de dados**

- Documento: EAS-MDA
- Versão: 1.0
- Data: 19/12/2026
- Baseline funcional: EFT oficial v1.1
- Plataformas-alvo: Windows 11 e Debian, MX Linux, Ubuntu, Linux Mint, Pop!_OS, Zorin OS e Fedora
- Stack-base: C# / .NET 10 / Avalonia UI 12
- Licença do produto: Apache License 2.0 proposta, sujeita à revisão de dependências

> Documento técnico de referência para implementação, decisões de arquitetura, organização do repositório e validação da solução.

---

# 1. Controle do documento

| Campo | Valor |
|---|---|
| Produto | My Data Administrator |
| Documento | Especificação de Arquitetura de Software (EAS) |
| Identificador | EAS-MDA |
| Versão | 1.0 |
| Status | Arquitetura de referência proposta para implementação |
| Baseline funcional | EFT oficial v1.1 |
| Responsável | Projeto My Data Administrator |
| Distribuição | Pública, junto ao projeto open source |

## 1.1. Histórico

| Versão | Data | Descrição |
|---|---|---|
| 1.0 | 19/12/2026 | Primeira arquitetura de referência, componentes, contratos, estrutura de solução, segurança e implantação. |

## 1.2. Relação com a EFT

A EFT v1.1 define o que o produto deve fazer e os critérios de qualidade. Esta EAS define como organizar tecnicamente a solução para cumprir aquela baseline. Em caso de divergência funcional, prevalece a EFT; decisões de implementação que alterem requisitos ou princípios aprovados devem ser registradas em ADR e, quando necessário, refletidas em nova versão da EFT.

# 2. Objetivo e escopo arquitetural

Esta EAS define:
- visão arquitetural e princípios;
- decomposição em camadas, módulos, engines e conectores;
- limites de responsabilidade e regras de dependência;
- contratos internos e fluxo de execução;
- arquitetura de persistência local e gestão de segredos;
- integração de drivers e bibliotecas de terceiros;
- arquitetura do editor SQL e análise de linguagem;
- segurança, observabilidade, testes e distribuição;
- estrutura inicial da solução .NET;
- decisões pendentes e provas de conceito obrigatórias.

Não define ainda todos os detalhes de implementação de cada conector, a versão mínima de cada servidor, a seleção final do editor de código, nem as APIs específicas de cada provedor cloud. Esses itens serão tratados em ADRs e especificações técnicas por conector.

# 3. Contexto e visão arquitetural

## 3.1. Contexto do sistema

O My Data Administrator é uma aplicação desktop local que conecta-se a bancos de dados, serviços gerenciados, mecanismos embutidos e arquivos analíticos. A aplicação coordena sessões, consulta metadados, executa operações autorizadas e apresenta resultados ao usuário.

O sistema não é um servidor central obrigatório. A execução normal ocorre na estação de trabalho do usuário. Serviços externos só são acessados quando necessários à conexão escolhida, à atualização configurada ou a um provedor de IA explicitamente habilitado.

## 3.2. Atores e sistemas externos

| Ator/sistema | Interação |
|---|---|
| Desenvolvedor | Escreve, executa, depura e versiona consultas e scripts. |
| DBA | Administra objetos, usuários, permissões, desempenho, backup e recuperação. |
| Analista de dados | Explora dados e arquivos, executa consultas analíticas e transfere resultados. |
| Arquiteto de dados | Modela, compara estruturas e documenta bancos. |
| Sistema operacional | Fornece cofre de credenciais, arquivos, processos, rede e integração desktop. |
| SGBD/serviço | Fornece conexão, metadados, execução, administração e métricas. |
| Git | Versiona scripts, modelos e artefatos no repositório local. |
| Provedor de IA | Recebe apenas contexto explicitamente autorizado pelo usuário. |

## 3.3. Diagrama de contexto

```mermaid
flowchart LR
    U[Usuário técnico] --> UI[My Data Administrator]
    UI --> OS[Sistema operacional]
    OS --> VAULT[Cofre de credenciais]
    UI --> DB[(Bancos e serviços)]
    UI --> FILES[Arquivos CSV / Parquet / JSON]
    UI --> GIT[Git local]
    UI -. contexto autorizado .-> AI[Provedor de IA opcional]
```

# 4. Princípios e decisões arquiteturais

1. **Desktop-first:** a aplicação é executada localmente; não depende de backend proprietário central.
2. **Modularidade explícita:** cada engine tem responsabilidade delimitada e contratos estáveis.
3. **Ports and Adapters:** domínio e aplicação não dependem de drivers concretos.
4. **Conectores oficiais:** conectores são desenvolvidos, testados e distribuídos pelo próprio projeto.
5. **Sem marketplace de plugins:** não haverá SDK público, carregamento arbitrário de plugins ou marketplace de terceiros.
6. **Capacidades declarativas:** cada conector declara suporte por operação, versão e contexto.
7. **Falha isolada:** falhas de conexão e de conector não devem derrubar o processo principal.
8. **Segurança por padrão:** segredos no cofre nativo; TLS validado; ações destrutivas protegidas.
9. **Operações assíncronas:** rede, consultas e transferências não bloqueiam a interface.
10. **Streaming e paginação:** grandes volumes não devem ser carregados integralmente em memória sem necessidade.
11. **Observabilidade sem vazamento:** logs estruturados, com sanitização de credenciais e dados sensíveis.
12. **Evolução por ADR:** decisões relevantes são documentadas e rastreáveis.

## 4.1. Estilo arquitetural

Adota-se uma arquitetura modular em camadas, combinando:
- Clean Architecture para dependências internas;
- Ports and Adapters para integrações externas;
- modular monolith para distribuição e ciclo de vida inicial;
- processos auxiliares opcionais para isolar componentes nativos quando justificado.

Não se recomenda iniciar com microserviços: o produto é desktop, local e distribuído como aplicação única. Separação em processos será aplicada apenas a necessidades concretas de isolamento, compatibilidade ou estabilidade.

# 5. Visão lógica em camadas

```mermaid
flowchart TB
    DESK[Desktop Host / Avalonia]
    PRES[Presentation: Views, ViewModels, Navigation]
    APP[Application: Use Cases, Orchestration]
    CORE[Core: Contracts, Results, Capabilities]
    DOM[Domain: Entities, Rules, Value Objects]
    ENG[Engines: SQL, Data, Modeling, Backup, AI...]
    CON[Connectors: SQL Server, PostgreSQL, DuckDB...]
    INF[Infrastructure: SQLite, OS Vault, Logging, Git]
    EXT[(Databases / Files / External Providers)]

    DESK --> PRES
    PRES --> APP
    APP --> ENG
    APP --> CORE
    ENG --> CORE
    ENG --> DOM
    CON --> CORE
    CON --> DOM
    INF --> CORE
    CON --> EXT
    INF --> EXT
```

## 5.1. Domain

Responsável por:
- entidades e objetos de valor;
- invariantes de negócio independentes de tecnologia;
- classificação de risco de operações;
- modelos de conexão lógica, ambiente e capacidade;
- contratos de domínio que não dependem de Avalonia, ADO.NET ou SDKs.

Não deve conter:
- código de UI;
- acesso direto a banco local;
- referências a drivers concretos;
- chamadas HTTP ou sistema operacional.

## 5.2. Core

Biblioteca transversal com contratos e tipos compartilhados:
- `Result` e `Error`;
- `OperationId` e correlação;
- `CapabilityDescriptor`;
- `ConnectorDescriptor`;
- `ConnectionContext`;
- abstrações de clock, filesystem e logging quando necessárias;
- tipos comuns de paginação, cancelamento e progresso.

O Core não deve tornar-se um repositório indiscriminado de utilitários. Tipos devem ser colocados no módulo que os possui, salvo quando houver uso transversal real.

## 5.3. Application

Implementa casos de uso e orquestração:
- validar solicitação;
- verificar autorização e modo somente leitura;
- resolver conexão e conector;
- iniciar operação;
- acompanhar progresso e cancelamento;
- normalizar resultado e erro;
- registrar evento de auditoria;
- devolver resultado à Presentation.

A camada Application não deve conhecer Views, controles Avalonia ou classes concretas de drivers.

## 5.4. Infrastructure

Implementa detalhes técnicos:
- SQLite local;
- cofre de credenciais do sistema operacional;
- logging e sinks;
- acesso a arquivos;
- integração com Git;
- processos auxiliares;
- rede e componentes comuns de transporte.

## 5.5. Presentation

Contém:
- Views Avalonia;
- ViewModels;
- navegação;
- estado visual;
- comandos;
- diálogos de confirmação;
- apresentação de erros, progresso e resultados.

ViewModels chamam casos de uso por interfaces de Application. Não devem executar SQL ou acessar drivers diretamente.

## 5.6. Desktop Host

Responsável por:
- bootstrap e composição de dependências;
- configuração do host;
- ciclo de vida;
- inicialização e encerramento;
- integração com sistema operacional;
- carregamento de recursos visuais;
- empacotamento e atualização.

# 6. Módulos e engines

## 6.1. Decomposição proposta

| Engine/módulo | Responsabilidade | Dependências principais |
|---|---|---|
| Connectivity | Perfis, sessões, autenticação, TLS, SSH e ciclo de conexão | Core, Connectors, Security |
| Database | Catálogo, metadados, objetos e administração | Core, Connectors |
| SQL | Dialetos, parsing, análise, autocomplete, execução e histórico | Core, Connectors |
| Data | Grade, paginação, filtros e edição de registros | Core, Connectors |
| ImportExport | Leitura, escrita, conversão e transferência | Data, Connectors |
| Modeling | Engenharia reversa, diagramas e geração de DDL | Database, SQL |
| Migration | Comparação, plano de diferenças e aplicação controlada | Database, SQL |
| Monitoring | Métricas, sessões, locks e diagnósticos | Connectivity, Connectors |
| Backup | Orquestração de backup e restauração | Connectivity, Connectors |
| Security | Segredos, políticas, autorização e classificação de risco | Core, OS adapters |
| Automation | Agendamento local e execução de tarefas | Application, Engines |
| Git | Operações Git e versionamento de artefatos | Infrastructure |
| AI | Provedores, contexto consentido e sugestões | Security, SQL, Database |
| Documentation | Dicionário de dados e documentação de objetos | Database, Modeling |

Cada engine é uma biblioteca .NET independente. A composição final é feita pelo Desktop Host.

## 6.2. Regra de dependência

- Domain não referencia Application, Infrastructure, Presentation ou Connectors.
- Core não referencia componentes de UI nem drivers concretos.
- Application pode referenciar Domain e contratos do Core.
- Engines dependem de contratos e casos de uso, não de Views.
- Connectors implementam contratos definidos pelo Core/Application.
- Presentation depende de Application e modelos de apresentação.
- Desktop é o composition root e pode referenciar os módulos necessários.
- Testes podem referenciar os componentes sob teste, mas o código de produção não referencia projetos de teste.

Dependências entre engines devem ser preferencialmente mediadas por contratos de Application/Core ou por casos de uso explícitos. Referências circulares são proibidas.

# 7. Arquitetura de conectores

## 7.1. Estratégia

Cada tecnologia é implementada por um conector oficial. O conector encapsula driver, autenticação, descoberta de metadados, execução, conversões, erros e capacidades específicas.

A camada comum não tentará converter todas as operações em um denominador mínimo artificial. Ela define operações comuns e permite extensões específicas tipadas para recursos exclusivos.

## 7.2. Contratos centrais

Contratos conceituais propostos:

```csharp
public interface IDatabaseConnector
{
    ConnectorDescriptor Descriptor { get; }
    IConnectionFactory ConnectionFactory { get; }
    IMetadataProvider Metadata { get; }
    IQueryExecutor QueryExecutor { get; }
    ICapabilityProvider Capabilities { get; }
    ITypeMapper TypeMapper { get; }
}

public interface IConnectionFactory
{
    Task<ConnectionTestResult> TestAsync(
        ConnectionProfile profile,
        CancellationToken cancellationToken);

    Task<IDatabaseSession> OpenAsync(
        ConnectionProfile profile,
        CancellationToken cancellationToken);
}

public interface IDatabaseSession : IAsyncDisposable
{
    SessionDescriptor Descriptor { get; }
    Task<OperationResult> ExecuteAsync(
        DatabaseCommand command,
        CancellationToken cancellationToken);
}

public interface IMetadataProvider
{
    Task<IReadOnlyList<DatabaseObject>> GetObjectsAsync(
        MetadataRequest request,
        CancellationToken cancellationToken);
}

public interface ICapabilityProvider
{
    CapabilityManifest GetCapabilities(ConnectionContext context);
}
```

Os contratos são ilustrativos e deverão ser refinados por ADR e protótipos. Não se deve forçar todos os bancos a implementar operações que não fazem sentido em seu modelo.

## 7.3. Famílias de conectores

| Família | Exemplos | Estratégia |
|---|---|---|
| Relacional | SQL Server, PostgreSQL, MySQL, MariaDB, Oracle, Firebird, Db2 | ADO.NET ou driver oficial/maduro específico |
| Embutido/analítico | SQLite, DuckDB, H2 | Biblioteca/driver local e acesso controlado a arquivos |
| Documentos | MongoDB, Couchbase, CouchDB | SDK oficial e abstrações próprias da família |
| Chave-valor/distribuído | Redis, Valkey, Cassandra | Cliente oficial/maduro e operações específicas |
| Cloud gerenciado | Aurora, Cloud SQL, AlloyDB, Azure SQL, Cosmos DB | Driver/SDK e autenticação oficial do provedor |

A lista de tecnologias e prioridades é a definida na EFT v1.1. A implementação será faseada; constar no catálogo não significa suporte já entregue.

## 7.4. Drivers e redistribuição

Para cada driver deverá existir registro contendo:
- pacote e versão;
- fornecedor e URL oficial;
- licença;
- dependências transitivas;
- plataformas e arquiteturas suportadas;
- política de atualização;
- forma de distribuição;
- CVEs e processo de atualização;
- limitações conhecidas.

Não implementar protocolos proprietários do zero. Priorizar drivers oficiais e bibliotecas maduras, verificando compatibilidade com .NET 10, Avalonia e sistemas-alvo.

## 7.5. Registro de conectores

O Desktop Host compõe uma lista explícita de conectores internos por injeção de dependência. Não haverá descoberta automática de assemblies arbitrários em diretórios de plugins.

Um catálogo interno associa `ConnectorId` a implementação, descriptor, versão e capacidades. A adição de um conector exige alteração controlada do código, testes, documentação e release oficial.

# 8. Arquitetura de conectividade e sessões

## 8.1. Fluxo de conexão

```mermaid
sequenceDiagram
    actor User as Usuário
    participant UI as Presentation
    participant App as Application
    participant Sec as Security Engine
    participant Reg as Connector Registry
    participant Con as Connector
    participant DB as Database

    User->>UI: Solicita conexão
    UI->>App: OpenConnection(profileId)
    App->>Sec: Resolve secret reference
    Sec-->>App: Credencial em escopo controlado
    App->>Reg: Resolve connectorId
    Reg-->>App: Connector
    App->>Con: OpenAsync(profile, token)
    Con->>DB: Driver / protocolo
    DB-->>Con: Sessão
    Con-->>App: Session
    App-->>UI: Estado conectado + capabilities
```

## 8.2. Gerenciamento de sessão

O `Connectivity Engine` mantém:
- identificador de sessão;
- perfil e ambiente;
- conector e versão;
- estado de conexão;
- timestamp de abertura;
- capacidades efetivas;
- timeout e política de reconexão;
- cancelamento;
- informações de diagnóstico sanitizadas.

Pooling deve ser delegado ao driver quando apropriado. Não criar pooling genérico sem conhecer a semântica do provedor. Sessões interativas não devem ser compartilhadas inadvertidamente entre operações que dependam de estado transacional.

## 8.3. Ambientes críticos

A identificação de produção/homologação/desenvolvimento é metadado local e política de UX; não substitui autorização do servidor. O modo somente leitura deve ser aplicado na camada de aplicação e, sempre que possível, reforçado por credenciais do banco sem privilégios de escrita.

# 9. SQL Engine e editor

## 9.1. Componentes

- Editor Surface: componente visual de edição.
- Dialect Registry: catálogo de dialetos e versões.
- Parser/AST: análise sintática quando disponível.
- Metadata Context: objetos e colunas visíveis à conexão.
- Completion Provider: sugestões contextuais.
- Diagnostics Provider: erros, avisos e inspeções.
- Formatter: formatação por dialeto.
- Refactoring Services: renomeação e transformações seguras.
- Execution Coordinator: execução, cancelamento e resultados.
- Query History: histórico e recuperação.

## 9.2. Estratégia de dialetos

Cada dialeto deve declarar:
- palavras-chave;
- regras lexicais;
- gramática/parsing disponível;
- funções e tipos;
- regras de quoting;
- parâmetros;
- instruções procedurais;
- suporte a formatação e análise;
- limitações conhecidas.

Não presumir que um parser genérico compreenda PL/SQL, T-SQL, PL/pgSQL, SQL/PSM e extensões proprietárias com a mesma precisão.

## 9.3. Editor SQL: AvaloniaEdit (ADR-MDA-001)

**Decisão (ADR-MDA-001, aprovado):** o editor é o AvaloniaEdit 12 com realce TextMate, controle nativo do Avalonia, sem WebView. A EFT 1.2 trocou a baseline anterior ("Monaco ou CodeMirror 6"); a contingência é o CodeMirror 6 em `Avalonia.Controls.WebView`, por novo ADR, caso a acessibilidade (RNF-MDA-009) não seja atendida: o leitor de tela e o IME no Linux são critérios de aceite da Fase 3, ainda em validação ([evidências](../plano/Fase-3-aceite-editor.md)). O produto fala com o editor só pela interface `IEditorDocument`; apenas `Presentation.Controls` e o Desktop referenciam o AvaloniaEdit. O editor degrada em dois níveis (sem realce; `TextBox`) e abre documentos acima de 5 Mi caracteres sem realce.

Critérios da seleção (mantidos como referência):
1. integração sustentável com Avalonia e WebView;
2. edição de documentos grandes;
3. autocomplete e diagnósticos customizados;
4. acessibilidade e navegação por teclado;
5. consumo de memória e inicialização;
6. suporte a múltiplos cursores, minimap e temas;
7. licença e cadeia de dependências;
8. manutenção e integração com LSP, se aplicável.

A decisão está registrada em `ADR-MDA-001`. O editor não deve impor que o restante do produto seja implementado em JavaScript.

## 9.4. Execução de consultas

O fluxo de execução deve:
1. validar conexão, sessão e política;
2. identificar seleção/instrução/script;
3. resolver parâmetros e contexto;
4. classificar risco quando aplicável;
5. solicitar confirmação conforme política;
6. executar em operação assíncrona;
7. reportar progresso e permitir cancelamento quando suportado;
8. apresentar resultados e mensagens;
9. registrar histórico conforme preferência;
10. sanitizar logs.

A execução de múltiplas instruções deve respeitar as regras do dialeto e do driver. Não assumir que todos os bancos aceitam múltiplas instruções por comando.

# 10. Data Engine e processamento de grandes volumes

## 10.1. Grade de dados

A grade deve trabalhar com abstrações de:
- página;
- cursor ou stream;
- coluna e tipo;
- valor nulo;
- edição pendente;
- chave/identificador de linha;
- estado de transação;
- erro de conversão.

A edição deve exigir estratégia confiável para identificar a linha. Se não houver chave primária ou identificador seguro, o conector pode restringir a edição ou oferecer somente leitura.

## 10.2. Paginação

Preferir paginação nativa ou cursor do provedor. Quando for necessário gerar SQL de paginação, a implementação deve considerar dialeto, ordenação determinística e consistência. Não usar `OFFSET` indiscriminadamente em grandes tabelas.

## 10.3. Importação e exportação

Arquitetura em pipeline:

```mermaid
flowchart LR
    SRC[Source Reader] --> PARSE[Parser]
    PARSE --> MAP[Schema / Type Mapping]
    MAP --> VAL[Validation]
    VAL --> BATCH[Batch / Stream]
    BATCH --> WRITER[Target Writer]
    WRITER --> REP[Execution Report]
```

O pipeline deve suportar:
- leitura incremental;
- buffers limitados;
- conversão de tipos;
- tratamento de nulos e encoding;
- política de erros por linha;
- cancelamento;
- progresso;
- checkpoints quando aplicáveis;
- relatório final.

CSV, JSON e Parquet terão adaptadores próprios. DuckDB recebe prioridade elevada para exploração analítica e consultas sobre arquivos, evitando duplicar funcionalidades já oferecidas pelo motor.

# 11. Modelagem, comparação e migração

O `Modeling Engine` representa entidades, atributos, chaves, relacionamentos e metadados visuais em modelo independente da UI. O `Migration Engine` compara snapshots ou metadados de origem/destino e produz um plano de mudanças.

Regras:
- comparar estrutura antes de gerar script;
- distinguir diferença, incompatibilidade e ausência de permissão;
- exibir script proposto;
- identificar operações destrutivas;
- nunca executar sincronização destrutiva sem confirmação;
- não prometer reversibilidade quando o SGBD não a oferece;
- registrar resultado e versão de origem/destino.

A geração de DDL é responsabilidade de estratégias específicas por dialeto.

# 12. Persistência local

## 12.1. SQLite local

SQLite será usado para preferências, perfis não secretos, histórico, workspaces, tarefas e metadados locais. Não será usado como substituto do banco remoto nem como cofre de credenciais.

## 12.2. Repositórios e migrações

A camada Infrastructure implementa repositórios e migrações versionadas do banco local. Alterações de esquema local devem:
- possuir versão;
- executar em transação quando possível;
- manter backup/recuperação antes de migrações de risco;
- ser testadas com bancos locais de versões anteriores;
- nunca apagar dados do usuário silenciosamente.

## 12.3. Dados locais

| Categoria | Persistência | Sensibilidade |
|---|---|---|
| Perfil de conexão | SQLite | Média |
| Senha/token | Cofre nativo do SO | Alta |
| Histórico SQL | SQLite, configurável | Potencialmente alta |
| Preferências | SQLite/arquivo de configuração | Baixa |
| Cache de metadados | SQLite/cache | Pode ser alta |
| Resultados exportados | Arquivo escolhido pelo usuário | Variável |
| Logs | Arquivos locais sanitizados | Variável |
| Contexto de IA | Memória temporária, salvo opção explícita | Alta |

# 13. Segurança arquitetural

## 13.1. Cofre de segredos

Abstração proposta:

```csharp
public interface ISecretStore
{
    Task<SecretReference> StoreAsync(
        Secret secret, CancellationToken cancellationToken);

    Task<SecretLease> AcquireAsync(
        SecretReference reference, CancellationToken cancellationToken);

    Task DeleteAsync(
        SecretReference reference, CancellationToken cancellationToken);
}
```

Implementações:
- Windows Credential Manager / APIs protegidas do Windows;
- Linux Secret Service por implementação compatível com o ambiente desktop.

`SecretLease` deve limitar escopo e tempo de vida. Evitar converter segredos em strings imutáveis quando a biblioteca permitir buffers seguros. Nunca registrar valores secretos.

## 13.2. Autorização de operações

O `Security Engine` avalia:
- perfil de conexão;
- ambiente;
- modo somente leitura;
- tipo de comando;
- alvo;
- privilégio conhecido;
- capacidade do conector;
- risco estimado.

A aplicação não substitui permissões do SGBD. A decisão final de autorização é do servidor. A checagem local serve para UX e prevenção de acidentes.

## 13.3. IA

O `AI Engine` deve usar uma interface de provider e um `Context Broker`. O broker monta o contexto mínimo autorizado, aplica mascaramento e apresenta ao usuário a prévia dos dados enviados.

A IA não recebe objetos de conexão nem executa comandos diretamente. Sugestões SQL retornam como conteúdo para revisão. Uma ação de execução exige fluxo normal do SQL Engine e confirmação conforme risco.

## 13.4. Threat modeling

A análise de ameaças deve considerar:
- roubo de credenciais locais;
- logs contendo SQL ou dados sensíveis;
- driver comprometido ou vulnerável;
- conexão a endpoint malicioso;
- certificado inválido;
- injeção em comandos gerados;
- arquivo de projeto malicioso;
- dependência comprometida;
- prompt injection em comentários/metadados enviados à IA;
- operação destrutiva no ambiente errado.

# 14. Observabilidade e tratamento de erros

## 14.1. Logging

Serilog com eventos estruturados. Campos comuns:
- timestamp;
- severity;
- operationId;
- connectorId;
- sessionId pseudonimizado;
- operation category;
- duration;
- result code;
- exception category.

Não registrar senha, token, connection string completa, conteúdo de linhas ou parâmetros sensíveis. SQL integral no histórico é uma preferência local distinta de logging operacional.

## 14.2. Taxonomia de erros

Categorias comuns:
- Validation;
- Authentication;
- Authorization;
- Network;
- Timeout;
- Provider;
- Syntax;
- Constraint;
- Cancellation;
- Conversion;
- LocalStorage;
- Dependency;
- UnsupportedCapability;
- Internal.

O conector preserva código e mensagem originais quando seguro, e fornece classificação comum sem perder detalhes técnicos úteis.

# 15. Concorrência, cancelamento e ciclo de vida

- Operações I/O devem ser async/await.
- Todo caso de uso de longa duração deve aceitar `CancellationToken`.
- O cancelamento deve propagar-se até o driver quando suportado.
- A interface deve exibir estado e progresso.
- Encerramento da aplicação deve cancelar tarefas não críticas e fechar sessões de forma ordenada.
- Operações de backup/restauração e migração devem possuir estado persistente suficiente para diagnóstico.
- Não executar trabalho pesado na thread de UI.
- Limitar concorrência por conexão, conector e tarefa, respeitando limites do servidor.

# 16. Integração com Git

O Git Engine atua sobre repositórios locais usando o executável Git instalado no sistema operacional, invocado com APIs de processo seguras. Não embutir um segundo runtime Git.

Requisitos:
- localizar e validar Git;
- executar comandos sem shell injection;
- controlar diretório de trabalho;
- capturar stdout/stderr com limites;
- cancelar processos;
- não expor tokens em argumentos ou logs;
- apresentar status, diff, commit, branch e histórico;
- manter credenciais Git sob gestão do próprio Git/credential helper.

# 17. Automação e agendamento

A automação é local à estação de trabalho. O scheduler interno registra definições e execuções no SQLite, mas deve esclarecer que tarefas só serão executadas quando o aplicativo/serviço auxiliar estiver ativo, salvo integração futura com agendador nativo do sistema operacional.

Tarefas devem possuir:
- identidade;
- operação permitida;
- conexão referenciada;
- política de segredo;
- agenda;
- timeout;
- política de repetição;
- condição de cancelamento;
- histórico e logs sanitizados.

Não armazenar credenciais diretamente na definição da tarefa.

# 18. Distribuição e empacotamento

## 18.1. Windows

Formatos previstos: EXE e/ou MSIX, conforme avaliação de assinatura, atualização, permissões, dependências nativas e experiência de instalação.

## 18.2. Linux

Formatos previstos:
- DEB;
- RPM;
- AppImage.

A compatibilidade deverá ser validada nas distribuições da EFT. Dependências nativas, WebView, bibliotecas gráficas e integração com Secret Service devem ser verificadas em cada ambiente.

## 18.3. Build e release

Pipeline deverá:
1. restaurar dependências travadas;
2. compilar Release;
3. executar testes unitários e arquiteturais;
4. executar análise estática e verificações de vulnerabilidade;
5. produzir SBOM;
6. empacotar por plataforma;
7. gerar checksums;
8. assinar artefatos quando aplicável;
9. publicar notas de versão e matriz de compatibilidade.

# 19. Estrutura inicial do repositório

Estrutura recomendada:

```text
MyDataAdministrator/
├── MyDataAdministrator.sln
├── global.json
├── Directory.Build.props
├── Directory.Packages.props
├── NuGet.config
├── README.md
├── LICENSE
├── THIRD-PARTY-NOTICES.md
├── docs/
│   ├── EFT/
│   ├── EAS/
│   ├── ADR/
│   ├── connectors/
│   ├── security/
│   └── user-guide/
├── src/
│   ├── MyDataAdministrator.Domain/
│   ├── MyDataAdministrator.Core/
│   ├── MyDataAdministrator.Application/
│   ├── MyDataAdministrator.Infrastructure/
│   ├── MyDataAdministrator.Presentation/
│   ├── MyDataAdministrator.Desktop/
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
│   └── Connectors/
│       ├── Relational/
│       │   ├── SqlServer/
│       │   ├── PostgreSql/
│       │   ├── MySql/
│       │   ├── MariaDb/
│       │   ├── Sqlite/
│       │   └── DuckDb/
│       ├── Document/
│       ├── KeyValue/
│       ├── Distributed/
│       └── Cloud/
└── tests/
    ├── Unit/
    ├── Architecture/
    ├── Contracts/
    ├── Integration/
    ├── UI/
    ├── Performance/
    └── TestSupport/
```

A estrutura é lógica e pode ser ajustada quando o número de projetos e o custo de compilação forem conhecidos. Não criar projetos vazios para todas as tecnologias no primeiro commit. Iniciar pelos módulos da Fase 1 e adicionar engines/conectores conforme o roadmap.

# 20. Convenções de implementação

- Namespaces e assemblies seguem `MyDataAdministrator.<Area>`.
- Interfaces descrevem capacidades, não detalhes de implementação.
- Tipos públicos devem possuir documentação XML.
- Métodos assíncronos terminam em `Async`.
- Cancelamento é propagado via `CancellationToken`.
- Não usar `async void`, exceto handlers exigidos pela UI.
- Não capturar exceções genéricas sem contexto ou sem tratamento.
- Não retornar `null` como sinal ambíguo de falha.
- Resultados devem distinguir sucesso, falha, cancelamento e capacidade não suportada.
- Dependências NuGet devem ser centralizadas em `Directory.Packages.props`.
- Versões do SDK e ferramentas devem ser fixadas.
- Análises de arquitetura devem impedir dependências proibidas.
- Código de conector deve possuir testes de contrato.

# 21. Estratégia de testes arquiteturais

## 21.1. Testes de camadas

Validar automaticamente:
- Domain não referencia UI, Infrastructure ou Connectors;
- Application não referencia Presentation nem Desktop;
- Engines não referenciam Views;
- Connectors implementam contratos e não dependem de Presentation;
- ausência de ciclos entre assemblies;
- composição de DI é validada no startup/teste de host.

## 21.2. Testes de contrato de conectores

Uma suíte comum executa apenas capacidades declaradas pelo conector. Testes condicionais devem validar:
- conexão e encerramento;
- consulta simples;
- metadados;
- mapeamento de tipos;
- timeout/cancelamento;
- erros;
- transações quando aplicáveis;
- manifesto de capacidades;
- operações de leitura/escrita conforme ambiente isolado.

## 21.3. Ambientes de integração

Usar instâncias descartáveis ou ambientes de teste dedicados. Nunca executar testes destrutivos em bancos reais de usuários. Segredos de CI devem ser protegidos e não impressos em logs.

# 22. Decisões de arquitetura (ADRs) iniciais

| ADR | Decisão | Estado |
|---|---|---|
| ADR-MDA-001 | Editor SQL: AvaloniaEdit (substitui a seleção Monaco vs CodeMirror 6) | Aprovado; validação de acessibilidade na Fase 3 |
| ADR-MDA-002 | Estratégia de distribuição e atualização de drivers | Pendente |
| ADR-MDA-003 | Implementação do cofre de credenciais no Windows e Linux | A validar em PoC |
| ADR-MDA-004 | Estratégia de isolamento de conectores com dependências nativas | Condicional |
| ADR-MDA-005 | Framework de diagramas e modelagem visual | Pendente |
| ADR-MDA-006 | Persistência e retenção do histórico SQL | Pendente |
| ADR-MDA-007 | Empacotamento, assinatura e atualização por plataforma | Pendente |
| ADR-MDA-008 | Estratégia de parsing, LSP e análise por dialeto | Pendente |

## 22.1. Formato de ADR

Cada ADR deve conter:
- identificador e título;
- status (proposto, aprovado, rejeitado, substituído);
- contexto e problema;
- requisitos afetados;
- alternativas avaliadas;
- decisão;
- consequências positivas e negativas;
- riscos e plano de validação;
- data e responsáveis.

# 23. Provas de conceito obrigatórias

Antes de congelar decisões de alto impacto, executar PoCs:

| PoC | Escopo | Evidência de saída |
|---|---|---|
| POC-01 | Avalonia 12 + editor (AvaloniaEdit; CodeMirror 6 como contingência), em `poc/POC-01-editor/` | edição, autocomplete, tema, teclado, memória e integração desktop |
| POC-02 | SQL Server e PostgreSQL | conexão, metadados, execução, cancelamento e tipos |
| POC-03 | DuckDB + CSV/Parquet/JSON | consulta analítica de arquivos e medição de memória |
| POC-04 | Secret Service e Windows Credential Manager | gravar, recuperar, remover e falhar com segurança |
| POC-05 | Grade de dados com paginação | volume alto, ordenação, edição e responsividade |
| POC-06 | Importação/exportação streaming | memória limitada, cancelamento, conversões e relatório |
| POC-07 | WebView e distribuição Linux | dependências, instalação e comportamento em distros-alvo |
| POC-08 | Git local | status, diff, commit e execução segura de processos |

Cada PoC deve produzir código reproduzível, relatório de resultados, limitações e recomendação. Resultados que alterem a baseline devem gerar ADR.

# 24. Sequência de implementação arquitetural

## Fase A — Fundação

1. Criar solução .NET e convenções de build.
2. Criar Domain, Core, Application e testes.
3. Criar Desktop Host Avalonia.
4. Configurar DI e logging.
5. Criar persistência SQLite e migrações.
6. Criar interfaces de cofre de segredos.
7. Configurar pipeline CI.
8. Implementar testes arquiteturais.

## Fase B — Primeiro caminho vertical

1. Implementar Connector Registry.
2. Criar contratos de conexão e sessão.
3. Implementar conector SQLite.
4. Implementar conexão e teste de conectividade.
5. Implementar exploração de metadados básica.
6. Criar editor/execução inicial.
7. Exibir resultados em grade.
8. Cobrir o fluxo com testes de integração.

## Fase C — Conectores prioritários e SQL

1. SQL Server;
2. PostgreSQL;
3. MySQL;
4. MariaDB;
5. SQLite;
6. DuckDB com prioridade elevada;
7. dialetos, autocomplete e diagnósticos progressivos.

A sequência exata poderá ser ajustada por dependências, mas deve preservar a prioridade definida na EFT.

# 25. Critérios de aceite arquitetural

A arquitetura será considerada implementada na sua fundação quando:
- a solução compilar em pipeline limpo;
- a composição DI funcionar sem dependências circulares;
- testes arquiteturais validarem limites de camadas;
- o Desktop Host iniciar e encerrar corretamente;
- logs estruturados estiverem ativos e sanitizados;
- persistência local possuir migrações;
- o cofre nativo estiver integrado ou formalmente isolado por interface;
- Connector Registry resolver conectores sem plugins dinâmicos;
- um conector de referência passar nos testes de contrato;
- execução assíncrona e cancelamento estiverem demonstrados;
- CI produzir artefatos de build e relatórios de teste.

# 26. Riscos arquiteturais

| Risco | Mitigação |
|---|---|
| Abstração comum excessiva | Capacidades e extensões específicas por família. |
| Complexidade do editor web em desktop | PoC antecipada e decisão ADR. |
| Dependências nativas Linux | Matriz por distribuição e empacotamento validado. |
| Vazamento de segredos | Cofre nativo, sanitização e testes de segurança. |
| Crescimento do Core | Revisão de propriedade e contratos mínimos. |
| Engines acopladas | Regras de dependência e testes arquiteturais. |
| Drivers com licenças restritivas | Revisão de licença antes da distribuição. |
| Grandes volumes | Streaming, paginação e testes de carga. |
| IA com contexto excessivo | Context Broker, consentimento e minimização. |
| Falha de conector | Isolamento de sessão e, quando necessário, de processo. |

# 27. Itens não decididos

Permanecem explicitamente em aberto:
- confirmação final do editor após a validação de acessibilidade da Fase 3 (ADR-MDA-001 aprovado com AvaloniaEdit; contingência CodeMirror 6);
- biblioteca e abordagem de diagramas;
- distribuição exata de drivers;
- política de atualização automática;
- implementação concreta de Secret Service para diferentes ambientes Linux;
- limites quantitativos finais de desempenho;
- necessidade de processo auxiliar para conectores específicos;
- telemetria (desabilitada por padrão caso venha a existir);
- estratégia final de LSP por dialeto.

Nenhum desses itens deve ser resolvido por suposição silenciosa. A decisão deve ser registrada em ADR após PoC ou análise documentada.

# 28. Aprovação e manutenção

Esta EAS v1.0 é a arquitetura de referência inicial para implementação do My Data Administrator, alinhada à EFT oficial v1.1. A implementação deve evoluir por incrementos verticais, com testes e documentação. Mudanças arquiteturais relevantes exigem ADR; mudanças de escopo funcional exigem atualização da EFT.

---

# Anexo A — Mapa de rastreabilidade

| Tema da EFT v1.1 | Seção desta EAS |
|---|---|
| Conexões e sessões | 7 e 8 |
| Exploração e administração | 6 e 7 |
| Editor SQL e dialetos | 9 |
| Dados e transferência | 10 |
| Modelagem e migração | 11 |
| Persistência local | 12 |
| Segurança e privacidade | 13 |
| Monitoramento e erros | 14 |
| Concorrência e cancelamento | 15 |
| Git | 16 |
| Automação | 17 |
| Distribuição | 18 |
| Arquitetura e contratos | 4 a 7 |
| Testes e aceite | 21 e 25 |
| ADRs e riscos | 22, 26 e 27 |

# Anexo B — Glossário

| Termo | Definição |
|---|---|
| ADR | Architecture Decision Record; registro de decisão arquitetural. |
| AST | Abstract Syntax Tree; representação estrutural de código SQL. |
| Connector | Adaptador oficial para uma tecnologia de dados. |
| Engine | Módulo especializado de lógica de aplicação. |
| Manifesto de capacidades | Declaração de operações suportadas e suas condições. |
| Port | Contrato de entrada ou saída da arquitetura. |
| Adapter | Implementação concreta de um contrato. |
| Composition Root | Ponto onde dependências são registradas e compostas. |
| Streaming | Processamento incremental sem carregar todo o conjunto em memória. |
| PoC | Proof of Concept; prova de conceito técnica. |

**Fim da Especificação de Arquitetura de Software — versão 1.0.**

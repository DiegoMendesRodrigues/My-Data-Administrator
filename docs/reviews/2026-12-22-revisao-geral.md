# Revisão geral do código (22/12/2026)

Revisão de todo o código do projeto em oito áreas, feitas uma depois da outra com o Claude Opus 5.6, com um commit por área. Cada seção diz o que foi analisado (e o que não foi), o que foi encontrado, como foi resolvido e o que ficou em aberto.

## Resumo

| # | Área | Resultado principal |
|---|---|---|
| 1 | Código não usado | 839 linhas, textos, ícones e referências sem uso removidos |
| 2 | Otimização | Exportação JSON Lines, classificação MySQL e mascaramento muito mais rápidos |
| 3 | Dependências e APIs | Nenhum pacote inventado ou vulnerável; 15 usos errados de APIs e catálogos corrigidos |
| 4 | Segurança | 19 falhas corrigidas, duas altas (plano que executava o comando; escritas classificadas como leitura) |
| 5 | Testes | Casos de borda e concorrência; defeitos de datas, transações e agendamento corrigidos |
| 6 | Desempenho | Trabalho fora da thread da janela, vazamento de sessões, perda de métricas |
| 7 | Consistência | Código duplicado unificado (`Connectors.Common`); dois defeitos de JSON corrigidos |
| 8 | Dados e licenças | Nenhum segredo; textos de licença passam a ir no pacote |

## Decisões posteriores (22/12/2026)

Aprovados os termos do SNI e reconfirmada a licença Oracle; o logo é de autoria do responsável; CodeQL e varredura de segredos entram no CI; o banco cifrado está no ADR-MDA-053 (não implementado); a assinatura fica para a Fase 9.

## Limites desta revisão

- É uma revisão feita por IA. Não substitui revisão humana nem auditoria de segurança independente.
- PostgreSQL, MySQL, MariaDB, Firebird e os demais servidores só são exercitados pelo CI; Oracle, Db2, nuvem e provedores de IA reais não foram testados.
- O aplicativo não foi usado manualmente: os aceites manuais das fases continuam pendentes.
- O conjunto de mudanças é grande; para revisar, siga os commits `Revisão geral 1` a `8`.

## O que depende do responsável

- Aprovar os termos do `Microsoft.Data.SqlClient.SNI` e confirmar a aprovação da licença Oracle (o registro anterior citava a licença errada).
- Confirmar autoria e direitos do logo.
- Decidir: cifrar o banco local; registrar o desligamento da auditoria; assinar o host auxiliar; CodeQL e varredura de segredos no CI; fixar imagens de teste por digest.
- Levar para a Fase 9: `dotnet publish` não copia `connector-host/`.

## 1. Áreas criadas e não mais utilizadas

### O que foi analisado
- **Código C# de `src/`**: um analisador semântico temporário (Roslyn do SDK, fora do repositório) carregou `src/`, `tests/` e o código gerado numa só compilação e contou as referências de cada tipo, método, propriedade, campo, evento e membro de enum, separando "nenhum uso", "só em testes" e "só escrito, nunca lido". Também listou parâmetros não usados. Rodou de novo depois das remoções, para achar código morto em cascata.
- **Falsos positivos** conferidos por busca: `.axaml` (bindings, comandos, manipuladores), propriedades e comandos do CommunityToolkit, P/Invoke, `DesignTimeDbContextFactory`, `Program.BuildAvaloniaApp` e chaves `Search*` lidas pelo `EditorLocalization`.
- **Recursos**: as 776 chaves `.resx` (pt-BR e en), propriedades de `Strings.cs`, ícones, classes de estilo, `x:Name` e `x:Key`.
- **Projetos**: `ProjectReference`, `PackageReference`, `InternalsVisibleTo` e `Directory.Packages.props`.
- **Documentos e scripts**: arquivos sem referência em `docs/`, `.github/` e `.claude/`, e textos de situação no `README.md` e no `CLAUDE.md`.

**Não foi olhado:** `poc/` e migrations (fora do escopo), código morto dentro dos próprios testes e a atualidade do conteúdo de cada documento de `docs/`. A checagem de bindings é por nome no arquivo `.axaml`, não pelo tipo exato em todos os casos.

### O que foi encontrado e como foi resolvido
As linhas são as de antes da remoção.

| Achado (arquivo:linha) | Gravidade | Solução |
|---|---|---|
| `ITypeMapper` (`IMetadataProvider.cs:38`), `IDatabaseConnector.TypeMapper` (`IDatabaseConnector.cs:49`) e 9 implementações: nenhum código de produção chamava | Média | Removidos a porta, 8 arquivos `*TypeMapper.cs`, `NativeTypeMapper` e os 2 testes que só os testavam. O DADS e a EAS ainda citam a porta; desvio anotado no `CLAUDE.md` |
| Membros de portas sem uso em produção: `IConnectorRegistry.GetRequired`, `IErDiagramService.KeyOf`, `IAiProviderRegistry.Kinds`, `IEditorDocument.CreateSnapshot` + `IEditorSnapshot`, `IAuditRepository.ListAsync(skip, take)` | Baixa | Removidos das portas, implementações e fakes; os testes usam o membro que ficou (`TryGet`, `ListAsync` com filtro) |
| Métodos e membros sem uso: `MongoDbObjectId.KindOf` (:40), `Wire.Invariant` (:64), `RedisQueryExecutor.Invariant` (:264), `CredentialSource.AcceptsCloudIdentity` (:28), `SessionLifetime.IsClosing` (:28), `CouchDbErrors.DatabaseRequired` (:15), `AiRoles.Assistant` (:65), `SqlLexer.Text` (:49), `ErDiagramControl.Zoom` (:53), `Result.Bind` (:70, só em teste) | Baixa | Removidos |
| Valor guardado e nunca lido: `DelimitedImportReader._hasHeader` (:12), `FieldEditViewModel.IsKey` (:38), `ConnectionEditorViewModel.IsSaving` (:121), `AdminActionViewModel.IsDestructive` (:148); parâmetro `summary` de `ImportDataUseCase.ApplyAsync` (:181) | Baixa | Removidos |
| Rótulo e comandos sem botão: `ImportViewModel.ChooseText` (:139), `ReloadCommand` (Auditoria e Histórico), `AiViewModel.LoadCommand`, `PrepareCancelCommand` do assistente | Baixa | Rótulo e comandos gerados removidos; os métodos ficam, pois são chamados pelo código |
| 8 textos sem uso: `AboutTitle`, `AdminActionsTitle`, `AlertsNoEvents`, `BackupNeedConnection`, `BackupNoHistory`, `ConnectionsTitle`, `StatusDialect`, `ImportChooseFile` | Baixa | Removidos dos dois `.resx` e de `Strings.cs` |
| 6 ícones sem uso em `Icons.axaml`: Plus, Check, Undo, Import, Home, Info | Baixa | Removidos |
| `InternalsVisibleTo` sem efeito: Isolation (2), Redis, Relational.Common, Persistence.Sqlite, Security.Windows e Db2 (este para um projeto que não existe) | Baixa | 7 entradas removidas |
| Pacotes referenciados e não usados: `Microsoft.Extensions.Logging.Abstractions` em `Presentation.ViewModels`; `Microsoft.Extensions.DependencyInjection` em `UI.Tests` e `Unit.Security` | Baixa | Referências removidas e lock files atualizados |
| `README.md:7` parava na Fase 3; o `CLAUDE.md` dizia "Próximo passo: a Fase 4" e que os pacotes do editor "só entram com a Fase 3" | Baixa | Textos atualizados |

### Em aberto
1. **Erro sem destaque visual.** `StatusIsError` (Auditoria, Exportação, Importação, grade) e `EditStatusIsError` são preenchidos, mas nenhuma tela os usa. Parece ligação que falta na interface, não sobra; por isso ficaram.
2. **Origem e hora não exibidas.** `Origin` de `TopQueriesDto`, `PlanDto`, `IndexFindingsDto`, `LocksSnapshotDto` e `MetricsReportDto` nunca é lido, nem `Granularity` e `CollectedAtUtc` de `LocksSnapshotDto`. O `CLAUDE.md` descreve esses dados como parte do resultado do monitoramento (ADR-MDA-042): decidir entre exibir e remover.
3. **Outros campos de DTO não lidos em produção**, como `BackupRunDto.Verified`, `QueryHistoryEntryDto.TextTruncated`, `MigrationRunDto.ErrorCode`, `StatementResultDto.DurationMilliseconds`, `ConnectionTestDto.LatencyMilliseconds` e `AiPreviewDto.ProviderName`. Removê-los muda muitos construtores, e alguns são úteis na tela.
4. **Contratos do DADS preenchidos e não lidos:** `DatabaseCommand.IsReadOnlyIntent` (nenhum conector o consulta), `TransactionOptions.ReadOnly`, `QueryExecutionResult.ProviderMessage`, `Error.IsTransient`, `CapabilityDescriptor.Conditions` e estados de `SessionState`. Exigem decisão de desenho.
5. **Usados só por testes, mantidos de propósito:** `ISqlDialectRegistry.IsMapped` e `Dialects`, `SqlLexerProfile.DialectId`, `EditorLocalization.IsApplied`, `SqlEditorHost.IsLongLine`, `RemoteDbConnection.HostProcessId`.
6. **Pastas só com `.gitkeep`** (`eng/ci`, `eng/packaging`, `eng/scripts`, `docs/development`, `docs/releases`, `docs/security`) e `Directory.Build.targets` vazio: estrutura do DADS que a Fase 9 pode usar.

### Verificação
- `dotnet build MyDataAdministrator.sln -c Release`: 0 erros; 3 avisos `AVLN5001` (`TextBox.Watermark` obsoleto), que já existiam antes da mudança.
- `dotnet test --solution MyDataAdministrator.sln -c Release --no-build`: 2.065 testes, 1.601 aprovados, 0 falhas, 464 ignorados. Os conectores de servidor não foram exercitados contra servidores reais.
- `dotnet format --verify-no-changes` e `dotnet restore --locked-mode`: sem pendências.
- O aplicativo não foi aberto à mão; os smoke tests da interface fazem parte da suíte acima.

## 2. Áreas que podem ser otimizadas com código mais eficiente

### O que foi analisado
- **Leitura do código** dos caminhos que rodam por linha, por caractere, por página ou por temporizador: exportação e importação, SQL Engine (lexer, divisor, classificador, mascaramento), consultas, transferência, monitoramento e alertas, histórico e auditoria, repositórios SQLite, base relacional comum, leitores de metadados e de esquema, Redis, host auxiliar do Db2, comparação de esquemas, diagrama ER, logs, sessões, barra de status e editor.
- **Medição antes e depois** com um programa temporário fora do repositório: 200.000 linhas × 6 colunas para exportar e importar, e um script SQL de 40.000 instruções. Os arquivos exportados (exceto XLSX, que não foi comparado) e o texto mascarado saíram com o mesmo hash nas duas versões.

**Não foi olhado a fundo:** `Engines/Ai`, o restante dos view models, `Application/Schema` e `Application/DataEditing`. Nos provedores de metadados de Oracle, Firebird, Db2 e dos conectores não relacionais só foi feita busca por consultas repetidas dentro de laços; não apareceu consulta por tabela ou por linha. Nada foi medido contra servidores reais.

### Resultado das medições

| Cenário | Tempo antes → depois | Memória alocada antes → depois |
|---|---|---|
| Exportar JSON Lines | 3.005 ms → 144 ms | 122 MB → 46 MB |
| Exportar CSV | 122 ms → 98 ms | 174 MB → 70 MB |
| Exportar INSERT | 158 ms → 138 ms | 296 MB → 139 MB |
| Exportar XLSX | 171 ms → 156 ms | 84 MB → 0,2 MB |
| Ler CSV na importação | 84 ms → 70 ms | 126 MB → 79 MB |
| Ler JSON Lines na importação | 242 ms → 195 ms | 425 MB → 311 MB |
| Classificar script MySQL | 574 ms → 64 ms | 333 MB → 60 MB |
| Classificar script PostgreSQL | 112 ms → 63 ms | 83 MB → 60 MB |
| Dividir script PostgreSQL | 33 ms → 26 ms | 43 MB → 20 MB |
| Mascarar 200 KB de SQL (IA) | 107 ms → 2,9 ms | 5,9 MB → 5,5 MB |

São o melhor de 5 execuções em uma máquina; diferenças pequenas de tempo podem ser ruído. A exportação de JSON em array não mudou (133 → 136 ms).

### O que foi encontrado e como foi resolvido
As linhas são as de antes da mudança.

| Achado (arquivo:linha) | Gravidade | Solução |
|---|---|---|
| `JsonExportWriter.cs:48`: JSON Lines descarregava o arquivo a cada linha, uma escrita no disco por linha | Alta | As linhas se acumulam na memória e vão ao arquivo em blocos de 64 KiB |
| `ConservativeStatementClassifier.cs:56-72`: MySQL e MariaDB liam o texto inteiro 4 vezes por classificação | Média | Uma leitura quando não há barra invertida no texto, em que as duas interpretações são iguais; duas quando há. A regra de segurança não mudou |
| `ImportDataUseCase.cs:90`: com a confirmação dada, o arquivo era analisado inteiro de novo antes de importar | Média | Com token válido e transação, vai direto à importação, que repete todas as checagens e desfaz tudo em caso de erro. Sem transação, a análise continua |
| `ImportDataUseCase.cs:367-393`: lista intermediária por linha, montada também na análise | Baixa | Valores vão direto para o vetor do `INSERT`; a análise não monta nada |
| `RedisQueryExecutor.cs:129`: sem filtro de tipo, enviava um `TYPE` para cada chave pulada (50.000 comandos na posição 50.000) | Média | Pergunta o tipo só das chaves da página |
| `SqlLiteralMasker.cs:67`: busca linear em todos os marcadores a cada trecho, custo quadrático | Média | Índice por texto; a numeração dos marcadores é a mesma |
| `AlertUseCases.cs:147`: lia as amostras do banco local uma vez por regra a cada 30 s | Baixa | Uma leitura por janela de tempo |
| `ListTablesUseCase.cs:57`: páginas de 500, e cada página faz o servidor listar o catálogo de novo; continuava paginando depois do limite de 5.000 tabelas | Baixa | Páginas de 1.000 (máximo dos conectores relacionais) e parada no limite |
| `ShellViewModel.cs:282`: a barra de status copiava todo o texto antes do cursor a cada 300 ms, mesmo parado | Média | Só relê quando muda o documento, o texto ou o cursor |
| `SqlEditorHost.cs:514`: reposicionava a dica do editor vazio a cada passada de layout, mesmo escondida | Baixa | Sai logo se a dica não está visível |
| `StatementScanner.cs:104`, `SqlLexer.cs:156`: textos criados sem uso, duas cópias por palavra e comparação completa do delimitador a cada caractere | Baixa | Textos só quando pedidos, uma cópia por palavra, primeiro caractere comparado antes |
| `XlsxExportWriter.cs:47,131`: um vetor de células por linha e 3 textos por decimal só para contar dígitos | Baixa | Vetor reaproveitado e comparação numérica |
| `DelimitedWriter.cs:49`, `InsertScriptWriter.cs:29`: um `StringBuilder` por linha | Baixa | Um só, reaproveitado |
| `DelimitedImportReader.cs:108`: lista nova e cópia por registro, e checagem de cancelamento por caractere | Baixa | Preenche a lista final; checa por registro e por linha em branco |
| `JsonImportReader.cs:103`: um conjunto novo por linha para achar chave repetida | Baixa | Vetor de marcas reaproveitado |
| `HostServer.cs:316` (host do Db2): cópia extra de cada lote de linhas | Baixa | Escreve direto do buffer |

**Mudanças de comportamento a conhecer:** na importação confirmada com transação, o progresso não mostra mais a etapa "analyze" e um cancelamento durante a leitura passa a ser auditado como importação cancelada. O token também passa a ser consumido antes da leitura, então não expira mais durante a reanálise de um arquivo grande.

**Testes novos (11 casos):** escrita em blocos do JSON, importação confirmada com e sem transação, tipos pedidos na paginação do Redis (com cliente simulado), leitura única por janela nos alertas, marcadores repetidos do mascaramento e barra de status. O teste de integração do Redis agora confere quais chaves vêm na página, e não só a quantidade.

### Em aberto
1. **Consulta lê até 10.001 linhas e usa 500.** `AdoNetQueryExecutor` e `SqliteQueryExecutor` guardam até 10.001 linhas por conjunto, mas `ExecuteQueryUseCase` só aproveita as 500 da primeira página. Reduzir muda quando o comando é cancelado e a contagem de linhas afetadas, e o limite é decisão do ADR-MDA-009. Depende do responsável pelo produto.
2. **Para a área 6, possível erro:** `MetricSampleRepository.ListAsync` ordena do mais antigo para o mais novo e corta em 100.000. Sete dias com 5 métricas dão cerca de 100.800 amostras, então as mais novas podem sumir. Não foi reproduzido.
3. **Para a área 6, possível erro:** `ListTablesUseCase` pagina por posição, mas os conectores não relacionais ignoram a paginação. Um nível com exatamente 1.000 itens (antes, 500) seria lido repetido; a parada em 5.000 tabelas só encerra o laço se os itens forem tabelas. Não foi reproduzido; esses conectores declaram a transferência como não suportada.
4. **Para a área 6:** a exportação de MongoDB, CouchDB, Couchbase e Redis monta o resultado inteiro na memória antes de gravar.
5. **Para a área 6:** `ErPainter.cs:54-72` recria o texto de cada linha visível a cada quadro ao arrastar o diagrama. Vale medir com um modelo grande antes de criar cache.
6. **Deixados como estão, por ganho desprezível:** as 3 leituras de preferências por registro de histórico e auditoria, e o texto do `INSERT` multilinha refeito a cada lote.

### Verificação
- `dotnet build MyDataAdministrator.sln -c Release`: 0 erros. Os 3 avisos `AVLN5001` já existentes continuam (área 3).
- `dotnet test --solution MyDataAdministrator.sln -c Release --no-build`: 2.076 testes, 1.612 aprovados, 0 falhas, 464 ignorados. Os testes que dependem de servidores (inclusive o do Redis alterado) foram pulados.
- `dotnet format MyDataAdministrator.sln --verify-no-changes`: sem pendências.
- O aplicativo não foi aberto à mão. O programa de medição foi apagado; nenhum pacote foi adicionado e nenhum texto de `CLAUDE.md` ou `docs/` precisou mudar.

## 3. Dependências e APIs (alucinações)

### O que foi analisado
- **Pacotes:** os 44 de `Directory.Packages.props` e o `dotnet-ef` 10.0.16, consultados no nuget.org (existência da versão, listagem, descontinuação e vulnerabilidades), mais as dependências transitivas pelo `dotnet list package`. **Todos existem na versão fixada, listados e sem vulnerabilidade conhecida.**
- **CI:** as 3 ações do GitHub fixadas por SHA conferem com as tags (`checkout` v7.0.1, `setup-dotnet` v6.1.0, `upload-artifact` v7.0.2). As 14 imagens de container existem.
- **IA:** nomes e preços dos modelos da Anthropic, cabeçalhos, endpoints, limite de saída e motivos de parada, conferidos na documentação oficial; Ollama conferido na documentação do projeto; OpenAI conferida na especificação OpenAPI publicada (motivos de parada) e em resultados de busca (`stream_options`).
- **SQL e catálogos dos conectores relacionais**, códigos de erro dos drivers, strings de conexão, HTTP do CouchDB e do Couchbase, `LibraryImport` do Credential Manager e uso do `secret-tool`.

**O que não foi confirmado, ou só em parte:**
- A documentação foi consultada só onde havia dúvida. O restante do SQL de catálogo foi conferido por leitura e conhecimento, não linha a linha contra a documentação. Compilar prova que os membros dos pacotes existem, não que o servidor aceita os comandos.
- Cassandra, DynamoDB e Cosmos foram lidos só em parte, e a execução do MongoDB não foi relida.
- Nada rodou contra PostgreSQL, MySQL, MariaDB, Oracle, Firebird, Db2, serviços de nuvem ou provedores de IA reais. Só o SQL Server LocalDB foi usado.
- A documentação do Ollama não lista todos os valores de `done_reason`, então não se sabe por ela se uma resposta cortada chega como `length`.

### O que foi encontrado e como foi resolvido
Nenhum pacote, versão ou import inventado. Os problemas estavam em códigos de erro, sintaxe por dialeto e recursos que o serviço não tem.

| Achado (arquivo:linha) | Gravidade | Solução |
|---|---|---|
| `FirebirdProvider.cs:34-40`: códigos trocados. Conflito de atualização (335544451) e o código genérico 335544450 viravam "cancelado"; erro de sintaxe (335544634) virava falha de login; falta de permissão (335544352, SQLSTATE 28000) virava falha de login | Alta | Códigos corrigidos conforme `jrd.h` do Firebird 5.0.4 |
| `ManagedSqlServerConnectors.cs`: Azure SQL Database e SQL Managed Instance ofereciam backup e restauração em caminho do servidor, que o serviço não aceita | Média | Os dois não têm mais a porta de backup |
| `RelationalMonitoringProvider.cs:112`: `sys.master_files` não existe no Azure SQL Database, e a coleta inteira de métricas falharia | Média | Usa `sys.database_files` nesse conector |
| `RelationalMonitoringProvider.cs:101`: `pg_database_size` exige `CONNECT` ou `pg_read_all_stats`; um só banco sem acesso derrubava a coleta | Média | Soma só os bancos que o usuário pode medir |
| `RelationalSchemaDdl.cs:426`: o script de chave estrangeira usava `RESTRICT` no SQL Server, `SET DEFAULT` no MySQL/MariaDB e `ON UPDATE` no Oracle, que esses bancos recusam | Média | Vira `NO ACTION`, com a nota que já existia na prévia |
| `OpenAiChatProvider.cs`: resposta cortada (`length`) ou filtrada (`content_filter`) era aceita como completa | Média | Agora é erro de resposta cortada |
| `OpenAiChatProvider.cs`: a OpenAI só informa os tokens de um stream quando se pede | Baixa | Envia `stream_options.include_usage`, só para a OpenAI, não para servidores locais |
| `AnthropicProvider.cs`: `model_context_window_exceeded` era aceito como resposta completa | Média | Tratado como corte, igual a `max_tokens` |
| `AiModelCatalog.cs`: acima de 100.000 tokens de entrada o Haiku 5.5 custa 5 vezes mais, e a estimativa usava o preço menor | Baixa | Usa o preço da faixa |
| `CouchbaseHttp.cs`: tempo esgotado (código 1080) aparecia como erro de sintaxe | Baixa | Mapeado para tempo limite |
| `Db2ConnectionFactory.cs:86`: `ConnectTimeout` não consta na documentação da IBM | Média | Trocado por `Connect Timeout`, a grafia documentada |
| `Db2Provider.cs:82`: `-4302` (rotina Java que falhou) virava falha de login | Baixa | Código retirado da lista |
| `PostgreSqlMetadataProvider.cs`: coluna gerada virtual do PostgreSQL 18 saía como `DEFAULT` no script | Baixa | Gera `GENERATED ALWAYS AS (...) VIRTUAL` |
| `ConnectionEditorView.axaml:33`, `SessionWorkspaceView.axaml:100,102`: `TextBox.Watermark` obsoleto (3 avisos AVLN5001) | Baixa | Trocado por `PlaceholderText`; o build ficou sem avisos |
| `docs/connectors/README.md`, `sqlserver.md`, `postgresql.md`: citavam Query Store, `sys.dm_tran_locks` e `pg_locks` no monitoramento, que o código não usa | Baixa | Textos corrigidos, inclusive sobre backup no Azure |

**Mudança visível:** Azure SQL Database e SQL Managed Instance deixam de oferecer backup. Tarefas de backup já agendadas nessas conexões passam a falhar como recurso não suportado; antes falhariam no servidor.

**Testes novos:** erros do Firebird, ações de chave estrangeira por dialeto, erros do Couchbase, respostas cortadas e contagem de tokens da OpenAI, corte da Anthropic, faixa de preço do Haiku, e portas de backup e métricas do Azure. Sem teste: a coluna virtual e o filtro de tamanho no PostgreSQL, e as duas mudanças do Db2.

### Em aberto
1. **PostgreSQL, coluna gerada no modelo:** `PostgreSqlSchemaReader.cs:31` não lê `attgenerated`, então uma coluna gerada entra no modelo como valor padrão e o script de criação sai errado. Corrigir pede campo novo no `SchemaSnapshot` ou um aviso de completude.
2. **MySQL:** `information_schema.PROCESSLIST` está obsoleta e pode ser removida em versão futura. A substituta é `performance_schema.processlist`, mas a troca precisa de teste em servidor.
3. **Cloud SQL para SQL Server** ainda oferece `BACKUP`/`RESTORE`; não foi confirmado se o serviço aceita.
4. **Versões principais mais novas, não atualizadas por regra da revisão:** Microsoft.Extensions, EF Core, Microsoft.Data.Sqlite e `dotnet-ef` 11.0.1; Npgsql 11.0.0; SqlClient 8.0.0; MySqlConnector 3.0.0; Serilog.Extensions.Hosting 11.0.1; TimeProvider.Testing 11.1.0. Também há MongoDB.Driver 3.14.2 (usamos 3.5.0), SharpCompress 0.50.12 e Snappier 1.3.3.
5. **Pacotes a acompanhar:** `NetArchTest.Rules` 1.3.2 não tem versão nova desde 2021. `CassandraCSharpDriver` pede `Microsoft.Extensions.Logging` 1.0.0, marcada como legada, sem vulnerabilidade conhecida.
6. **Imagens de teste com tag móvel** (`amazon/dynamodb-local:latest` e outras): o CI pode mudar sem commit. Fixar por digest é decisão do responsável.
7. **API obsoleta mantida:** `DesktopSmokeTests.cs:488` suprime o aviso CS0618 ao salvar PNG, com justificativa no código. Só afeta testes.

### Verificação
- `dotnet restore --locked-mode`: sem erros. `dotnet list package --vulnerable --include-transitive`: nenhum. `--deprecated`: só `Microsoft.Extensions.Logging` 1.0.0, transitivo.
- `dotnet build MyDataAdministrator.sln -c Release`: 0 erros e 0 avisos.
- `dotnet test --solution MyDataAdministrator.sln -c Release --no-build`, com `MDA_TEST_SQLSERVER` no LocalDB: 2.099 testes, 1.717 aprovados, 0 falhas, 382 ignorados (dependem de servidores ausentes).
- `dotnet format MyDataAdministrator.sln --verify-no-changes`: sem pendências.
- O aplicativo não foi aberto à mão. Nenhum pacote foi adicionado ou atualizado.

## 4. Segurança e permissões

### O que foi analisado

Leitura do código (sem ferramenta automática de análise estática), seguindo os caminhos que um texto, um arquivo ou uma resposta de servidor percorre:

- **SQL Engine** inteiro: lexer, divisor, classificador, analisador de risco, detector de credenciais, mascarador.
- **Security Engine e fluxos com confirmação**: execução, edição, importação, transferência, administração, sincronização, monitoramento, backup, agendamento; tokens, hashes, bloqueio de somente leitura e auditoria.
- **Conectores**: fábricas (TLS, credenciais, opções do endereço), executores e geradores de SQL. Nos provedores de metadados, a busca foi por SQL concatenado e pelas funções de citação de identificadores.
- **Host auxiliar**: pipe, token, limites, integridade.
- **Cofres** Windows e Linux, tokens de nuvem, sessões, logs e redator.
- **IA**: contexto, máscara, consentimento, prévia, provedores.
- **Arquivos**: leitores CSV/JSON/XLSX, escritores, modelo `*.mdamodel.json`, SVG, PDF, dicionário Markdown/HTML.
- **CI**: workflows, scripts, `nuget.config`, `.gitignore`.

**Não foi olhado, ou só por busca:** views XAML; `AlertUseCases`, `AiSettingsStore`, `MetricsUseCases` e a leitura/gravação de scripts `.sql`; repositórios EF (só busca por SQL cru, sem ocorrências); `Migrations`; `poc/`. Vulnerabilidades de pacotes e segredos no histórico do Git ficam para as áreas de dependências e dados sensíveis. Não houve teste contra PostgreSQL, MySQL, Oracle, Db2 ou serviço de nuvem reais.

### O que foi encontrado e como foi resolvido

Prova: "antes/depois" = o teste novo falha com o código anterior e passa com o corrigido. "só depois" = o teste cobre a correção, mas não foi executado contra o código anterior.

| Achado (arquivo) | Gravidade | Solução | Prova |
|---|---|---|---|
| **O plano podia executar o comando.** `EXPLAIN ` era colado na frente do texto: `ANALYZE DELETE FROM t` ou `(ANALYZE) DELETE FROM t` viravam `EXPLAIN ANALYZE DELETE`, sem confirmação, auditoria nem bloqueio de somente leitura no aplicativo. Alcançável também pelo nível "plano" da IA (`RelationalMonitoringProvider.BuildPlanScript`) | Alta | O texto precisa começar por SELECT, WITH, VALUES, TABLE, INSERT, UPDATE, DELETE, REPLACE ou MERGE | antes/depois |
| **Comandos vistos como leitura** em perfil somente leitura (`ConservativeStatementClassifier`): T-SQL `BEGIN EXEC p END`, `COMMIT EXEC p`, `SELECT 1 DENY…`/`DBCC…`; `BEGIN READ WRITE` e `set_config(...)`, que desfazem o modo somente leitura da sessão; `pg_terminate_backend` e semelhantes; `PRAGMA user_version(5)`; `EXPLAIN ("analyze") DELETE` | Alta | Agora são administrativos ou desconhecidos. Lista curta de funções com efeito no PostgreSQL; parênteses só nos pragmas de consulta | antes/depois |
| **Textos que o lexer e o servidor leem de forma diferente**, escondendo um `DROP` (`SqlLexer`): CR isolado em comentário `--`, `/*!99999 ' */`, `--` seguido de espaço não separável no MySQL, `€$$` no PostgreSQL | Média | Regras por dialeto; onde não há certeza, o texto conta como incompleto (`Unknown`) | antes/depois |
| **DELETE/UPDATE sem WHERE não detectado** (`StatementRiskAnalyzer`): bastava um WHERE em subconsulta ou em outra instrução do texto; também depois de `WITH`, `EXPLAIN ANALYZE` e em bloco PL/SQL | Média | O WHERE precisa ser da própria instrução. De quebra, `ON DELETE CASCADE` e `MERGE … THEN DELETE` deixam de ser falsos positivos | antes/depois |
| **Senha em log por exceção**: o modelo de saída gravava `{Exception}` sem passar pelo redator (`MdaLogging`) | Média | O enriquecedor grava o texto redigido da exceção | antes/depois |
| **Redator incompleto** (`SensitiveDataRedactor`): `"password":"x"` em JSON, `DB_PASSWORD=`, aspas dobradas ou escapadas, `redis://:senha@host` | Média | Expressões corrigidas | antes/depois |
| **Vazamento para a IA** (`AiContextText`): literal com quebra de linha ou `\'` no plano escapava da máscara; valores de `enum('a','b')` iam em claro | Média | O plano é mascarado como um só texto; tipos com literal passam pelo mascarador | antes/depois |
| **Pasta de dados legível por outros usuários no Linux** (umask comum): histórico SQL, perfis, `.bak` e logs (`AppPaths`, `Program`) | Média | Pasta criada com 0700, e a padrão já existente é fechada. Pasta escolhida por `MDA_DATA_DIR` que já existia não é alterada | O teste só roda no Linux: **ignorado aqui, a confirmar no CI** |
| **`secret-tool` procurado na pasta atual** antes do `PATH`: um programa plantado receberia a senha (`SecretToolRunner`) | Média | Caminho resolvido só nas pastas absolutas do `PATH` | só depois |
| **TLS do MongoDB enfraquecido pelo endereço**: `tlsInsecure=true` valia mesmo com "Exigir TLS"; sem a opção, um `tls=true` do endereço era desligado | Média | O endereço pode pedir TLS, nunca enfraquecer o do perfil | antes/depois |
| **DynamoDB em `host:porta` ignorava "Exigir TLS"** e usava HTTP | Média | HTTPS, exceto em endereço da própria máquina | só depois |
| **Modelo vindo de arquivo injetava instruções na sincronização**: tipo, padrão e CHECK do mesmo dialeto entram no script como estão (`SyncSupport`) | Média | Cada passo precisa ser uma só instrução completa. O script continua visível e com confirmação obrigatória | só depois |
| **Tarefa agendada gravava credencial em claro** no SQLite local (`ScheduleUseCases`) | Média | Recusada com `schedule.query_has_credentials` | só depois |
| Detector de credenciais não via chaves de acesso, tokens de sessão, passphrase nem usuário em URL (`CredentialStatementDetector`) | Média | Novos marcadores | antes/depois |
| Confirmação de edição: chaves binárias diferentes, ou horários que diferem na fração, geravam o mesmo hash (`ApplyDataChangesUseCase.HashOf`) | Baixa | Texto exato da chave no hash | antes/depois |
| CSV: cabeçalho nunca protegido contra fórmula; `char` e tipos desconhecidos também não (`DelimitedWriter`) | Baixa | Protegidos, inclusive texto iniciado por LF | antes/depois |
| JSON Lines: a linha era lida inteira antes do limite, esgotando a memória (`JsonImportReader`) | Baixa | Leitura para no limite de 4 Mi caracteres | antes/depois |
| Db2: senha iniciada por `'` ou com espaço nas pontas ia sem aspas | Baixa | Citada | antes/depois |
| Host auxiliar comparava o token com `!=` | Baixa | Comparação em tempo constante | sem teste próprio |

**Verificado e sem problema:**

- Valores vão por parâmetro e identificadores são citados em todos os geradores de SQL lidos.
- Tokens de confirmação são aleatórios, de uso único, curtos e ligados à sessão e ao hash.
- Tokens de nuvem exigem TLS.
- O segredo do perfil só existe no cofre e em concessões curtas; o host recebe o token pelo stdin.
- SVG, HTML e PDF escapam os nomes.
- Os limites do XLSX valem mesmo quando o pacote mente sobre o tamanho (teste novo).
- A IA não tem caminho até a execução.
- Workflows usam `contents: read`, ações fixadas por SHA e não interpolam dados do PR em scripts.

### OWASP Top 10 (2021)

| Item | Aplica-se? | Conclusão |
|---|---|---|
| A01 Controle de acesso | Sim (somente leitura, confirmações) | Desvios corrigidos: plano, classificador, risco. A autorização final é do SGBD |
| A02 Falhas criptográficas | Sim (TLS, cofre) | MongoDB e DynamoDB corrigidos. O banco local não é cifrado (em aberto) |
| A03 Injeção | Sim (SQL, CQL, comandos, fórmulas) | Geradores corretos; corrigidos o script vindo de modelo, o CSV e o `secret-tool` |
| A04 Projeto inseguro | Sim | Desenho adequado: na dúvida bloqueia, confirma e audita |
| A05 Configuração insegura | Sim | Permissões da pasta no Linux corrigidas; `insecure_tls` do Cosmos só vale em localhost |
| A06 Componentes vulneráveis | Sim | O CI bloqueia Alta e Crítica; a análise dos pacotes é de outra área |
| A07 Autenticação | Parcial (credenciais de bancos; sem login próprio) | Sem achado além do TLS |
| A08 Integridade de software e dados | Sim | Lock files e SHA no CI; o manifesto do host detecta corrupção, não um atacante local (em aberto) |
| A09 Log e monitoramento | Sim | Exceções e redator corrigidos; desligar a auditoria não deixa registro (em aberto) |
| A10 SSRF | Parcial (o usuário escolhe o endereço) | IA local restrita a loopback, sem redirecionamento, e nuvem em endereço fixo |

### OWASP LLM Top 10 (2025)

| Item | Conclusão |
|---|---|
| LLM01 Injeção de prompt | Dados vão em blocos que o conteúdo não fecha. Uma resposta manipulada continua sendo só texto |
| LLM02 Vazamento de dados | Plano e `enum` corrigidos. Prévia exata, consentimento e recusa de credenciais já existiam |
| LLM03/04 Cadeia de suprimentos e envenenamento | Modelos são do provedor ou do usuário; fora do controle do produto |
| LLM05 Tratamento da saída | Texto, nunca executado; o SQL passa pelo fluxo normal |
| LLM06 Agência excessiva | Sem ferramentas nem sessão; garantido por `AiRuleTests` |
| LLM07 Vazamento do prompt de sistema | Não há segredo no prompt |
| LLM08 Vetores e embeddings | Não se aplica |
| LLM09 Desinformação | Risco inerente; há revisão humana antes de executar |
| LLM10 Consumo sem limite | Limites de tamanho e de frequência existentes |

### Em aberto

- **Rotinas com efeito colateral** (função chamada em `SELECT`, SQL dinâmico) não são visíveis sem parser (ADR-MDA-008 pendente). A lista do PostgreSQL é parcial, e um nome de função entre aspas escapa dela.
- **PostgreSQL com `standard_conforming_strings=off`** lê a contrabarra de outra forma. Configuração rara; tratar exigiria consultar o servidor.
- **Comentário MySQL com versão futura** (`DELETE FROM t /*!99999 WHERE id=1 */`) conta como tendo WHERE, embora o servidor o ignore. Só ocorre com texto feito para enganar.
- **Desligar ou limpar a auditoria não gera evento**; hashes SHA-256 sem sal de comandos com credencial ficam no histórico e na auditoria. São decisões dos ADRs 006 e 016.
- **Banco local sem cifra**: textos de SQL ficam legíveis para quem acessa a conta do usuário. Pede ADR.
- **`host.sha256` fica ao lado do binário**, então só assinatura de código protegeria contra troca por outro programa do usuário. Sugestão para a Fase 9.
- **JSON em array** não limita o tamanho de um elemento (só o arquivo, 2 GiB); exige trocar o leitor.
- **Originais mascarados pela IA** ficam em memória até a prévia ser descartada (no máximo 32).
- **CI**: imagens de contêiner por tag, uma delas `latest`, e sem CodeQL nem varredura de segredos. Pede decisão do responsável.
- **Tarefas antigas com sinal de credencial** passam a falhar na execução, mas o texto continua no banco até serem excluídas.

### Verificação

- `dotnet build MyDataAdministrator.sln -c Release`: 0 avisos, 0 erros.
- `dotnet test --solution MyDataAdministrator.sln -c Release --no-build`, com SQL Server LocalDB: 2.187 testes, 1.804 aprovados, 0 falhas, 383 ignorados (servidores sem variável `MDA_TEST_*` e o teste de permissões, que só roda no Linux).
- `dotnet format MyDataAdministrator.sln --verify-no-changes`: sem diferenças.
- Testes novos contra o código anterior: 42 falhas no SQL Engine e 22 nos demais projetos; todos passam com as correções.
- Documentos atualizados: `CLAUDE.md`, ADR-MDA-047, `docs/connectors/dynamodb.md` e `docs/connectors/mongodb.md`.

## 5. Testes e casos de borda

### O que foi analisado

- **Lido com atenção (produção e testes):** tokens de confirmação e Security Engine, `SessionManager`/`SessionLifetime`, execução de scripts, edição, importação, exportação, transferência, sincronização, administração, backup, agendamento, `AdoNetSession` e `ConnectorContractTests`, os fakes de `Unit.Application` e `Unit.Connectivity`, as regras de arquitetura de IA e de confirmação.
- **Varredura por script em toda a suíte:** testes sem assert ou com um só assert fraco, `Task.Delay`/`Thread.Sleep`, limites de relógio e testes ignorados.
- **Prova dos testes:** os testes novos de `Unit.Application` rodaram contra a produção antiga (15 casos falharam) e depois contra a corrigida. Além disso, 15 alterações propositais, uma por vez, em linhas críticas (inclusive as cinco correções da área 4) para ver se a suíte falha.
- **Não lido linha a linha:** a maior parte de `Unit.Sql`, `Unit.Connectors`, `Unit.Migration`, `Unit.Modeling`, `Unit.Ai`, `Unit.Domain`, `Unit.Infrastructure`, UI e as integrações por servidor (só a varredura). Não houve medição de cobertura (sem ferramenta instalada).

### O que foi encontrado e como foi resolvido

Defeitos do produto (o teste falhava antes da correção e passa depois):

| Achado (arquivo:linha) | Gravidade | Solução |
|---|---|---|
| `src/Application/DataEditing/EditValueParser.cs` (DateTime): data com deslocamento escrita com espaço (`2026-12-20 08:30:00+02`, formato do PostgreSQL) virava hora local da máquina, em silêncio, na edição, na importação e na transferência. O filtro da grade e da exportação (`BrowseTableDataUseCase.Convert`) fazia o mesmo com qualquer deslocamento | Alta | Todo texto com deslocamento vira `DateTimeOffset`; o filtro usa o mesmo analisador |
| `ApplyDataChangesUseCase`, `ImportDataUseCase`, `TransferTableUseCase`, `ExecuteSyncUseCase`: uma exceção do driver que não fosse cancelamento deixava a transação aberta na sessão, e os comandos seguintes do usuário entrariam nela | Alta | Desfaz a transação em qualquer exceção e a repassa |
| `ExecuteQueryUseCase.RunStatementsAsync`: no tempo limite, os conectores devolvem `Cancelled` (só o fake lançava exceção), e o resumo perdia as instruções do script que já tinham rodado, com as linhas afetadas | Média | O tempo limite segue o caminho normal de falha e mantém o que já rodou |
| `ScheduleUseCases.ExecuteAsync`: desativar uma tarefa durante a execução era desfeito no fim | Média | A tarefa é relida antes de gravar a próxima execução |
| `ScheduleUseCases.RunDueAsync`: tarefa excluída, desativada ou já executada enquanto outra rodava ainda era executada | Média | Relida antes de cada execução |
| `ScheduleUseCases.ExecuteAsync`: uma sessão caída escondia outra aberta da mesma conexão, e a execução saía `skipped` | Média | Usa a primeira sessão que responde |
| `ScheduleLoop.TickAsync`: um cancelamento que não fosse o fechamento do aplicativo encerraria o laço de tarefas, sem aviso (só reproduzido com exceção simulada) | Média | Conta como falha da rodada e o laço continua |
| `XlsxImportReader`: planilha com XML danificado no meio lançava `XmlException` em vez de devolver erro | Média | Devolve `import.file_invalid`, na abertura e em cada linha |
| `DelimitedWriter`: em tabela de uma só coluna, valor nulo ou vazio gerava linha em branco, que a importação pula: a linha se perdia | Média | Escreve `""` |
| `TransferTableUseCase`: destino sem transação e origem que falha no meio não informavam as linhas já gravadas | Baixa | O relatório traz as linhas gravadas e o erro |
| `RiskEvaluator`: comentário ainda falava em digitar o alvo | Baixa | Comentário corrigido |

Problemas da própria suíte:

| Achado | Gravidade | Solução |
|---|---|---|
| `HundredThousandEntries_InsertAndPurgeStayFast` media relógio (2 s e 20 s) e falhava sob carga | Média | Agora confere as contagens e o plano dos comandos que o EF envia (exclusões pelo índice, sem subconsulta em lista ou correlacionada). Passou a se chamar `..._ArePurgedAndListed_InOnePassPerCommand` |
| Limites de 300 ms, 2 s e 3 s em `SqlCompletionServiceTests`, `ErDiagramTests` e `StatementSplitterTests` | Baixa | Folga maior (3 s, 15 s e 20 s): ainda pegam custo quadrático |
| Pausas fixas de 50 e 100 ms em três testes de UI | Baixa | Espera pela condição (`tests/UI/UI.Tests/Wait.cs`) |
| `FakeSession` aceitava qualquer Begin/Commit/Rollback, e `FakeSessionManager` entregava sessão caída: escondiam os defeitos acima | Média | Fake com estado de transação, falhas configuráveis e ciclo de vida que se pode fechar |
| `ARowThatIsNotExactlyOne_UndoesTheWholeSet` só testava 0 linhas: trocar `!= 1` por `== 0` passava | Alta | Testa também 2 linhas e contagem desconhecida |
| `TransferTableTests.TheTokenIsTiedToTheRequest_AndIsUsedOnce` não testava o uso único | Média | Renomeado, e o uso único ganhou teste |
| `AiRuleTests` tinha caso duplicado e passaria com namespace renomeado; `ConfirmationRuleTests` não cobria cinco casos de uso | Média | Exige tipos encontrados; inclui transferência, consulta, backup, monitoramento e agendamento |
| Contrato de metadados aceitava lista vazia para um id inválido | Baixa | Exige erro |

Testes novos, por risco: token consumido por 8 tarefas ao mesmo tempo e limite exato de 2 minutos; 16 aberturas simultâneas contra o limite de sessões; abertura cancelada ou com exceção; encerramento durante a abertura; falha no commit; cancelamento e fechamento da sessão no meio de consulta, edição, transferência, exportação e restauração (a limpeza do backup sempre vai); disco cheio na exportação; tarefa que não se sobrepõe, tempo limite, limite de 50 tarefas e horário de verão; limites de inteiros, decimais e datas; no contrato de todos os relacionais, segundo `Begin`, comandos simultâneos na mesma sessão e fechamento com comando rodando; handshake do host auxiliar com token ou versão errados.

**Correções da área 4 sem prova:** desfiz cada uma por vez, e a suíte falhou nas cinco (sincronização, credencial em tarefa, `secret-tool`, TLS do DynamoDB e token do host). A do token prova que ele é exigido, não que a comparação é em tempo constante.

### Em aberto

- **Servidores reais:** 407 testes foram ignorados aqui, quase todos por falta de servidor (sem Docker). Os três testes novos do contrato e a regra de metadados mais rígida passaram em SQLite, DuckDB e SQL Server; em PostgreSQL, MySQL, MariaDB e Firebird só o CI confirma. Oracle e Db2 dependem de ambiente próprio.
- **Histórico de SQL:** a listagem e a busca do limite da limpeza percorrem e ordenam a tabela inteira, porque o índice só tem a data e a ordem usa data e id. Com a retenção padrão (10.000) é aceitável; resolver pede migration nova.
- **Laço de agendamento sequencial:** uma tarefa com nova tentativa espera até 1 hora e atrasa as outras, que podem sair como `missed`. Mudar é decisão do ADR-MDA-047.
- **Decimais com mais de 28 dígitos** são arredondados em silêncio por `decimal`; recusar ou preservar é decisão de produto.
- **Texto só com hora** (`10:30`) em coluna de data e hora vira a data de hoje.

### Verificação

- `dotnet build MyDataAdministrator.sln -c Release`: 0 erros, 0 avisos.
- `dotnet test --solution MyDataAdministrator.sln -c Release --no-build`, com `MDA_TEST_SQLSERVER` no LocalDB: 2316 testes, 1909 aprovados, 0 falhas, 407 ignorados.
- `dotnet format MyDataAdministrator.sln --verify-no-changes`: sem mudanças.
- Sete suítes com concorrência ou espera, três repetições; parte delas com todos os núcleos ocupados: nenhuma falha.
- Alterações propositais: as 15 são detectadas. Na primeira rodada, uma passou (linhas afetadas na edição, que ganhou teste) e outra fez um teste novo travar em vez de falhar (limite de sessões, teste corrigido).
- Nada foi commitado.

## 6. Desempenho e complexidade

### O que foi analisado
- **Lidos por inteiro**: os view models de página, workspace, abas, grade, importação, exportação e IA; `ShellViewModel`, `MainWindow`, `SqlEditorHost`, `ErPainter`; `IUseCaseRunner`; laços de métricas, alertas e agendamento; `SessionManager`, `SessionLifetime`, `AdoNetSession`; a maioria dos repositórios locais; `ExecuteQueryUseCase`, exportação, transferência e comparação; o host auxiliar (`Connectors/Isolation`); fábricas e sessões dos conectores não relacionais; os executores de MongoDB, CouchDB, Couchbase e Redis; `AiHttp`.
- **Procurado em todo o `src/`**: espera síncrona de tarefas, `async void`, `HttpClient` criados e eventos assinados sem saída.
- **Como**: leitura do código, medição com testes temporários (removidos), planos de consulta do SQLite e um teste de vazamento com `WeakReference` sobre as janelas reais em modo headless.
- **Não olhado ou só de passagem**: `AdoNetQueryExecutor`, leitores de esquema e de metadados relacionais, executores de Cassandra, DynamoDB e Cosmos DB, `AdminActionViewModel`, `ConnectionEditorViewModel`, `BackupUseCases` e casos de uso da IA. Nada foi medido no aplicativo aberto em máquina real, nem contra servidores remotos.

### O que foi encontrado e como foi resolvido
| Achado (arquivo:linha) | Gravidade | Solução |
|---|---|---|
| `Presentation.ViewModels/Infrastructure/IUseCaseRunner.cs`: os casos de uso rodavam na thread da UI. O provedor do SQLite completa as chamadas "assíncronas" de forma síncrona, então a janela travava. Medido: a leitura de 7 dias de métricas (100 mil amostras) bloqueava de 290 a 575 ms, e a tela a repete a cada 30 s. Contrariava a regra do `CLAUDE.md` | Alta | O runner usa `Task.Run`. Todas as chamadas foram conferidas: os lambdas só levam valores já lidos (`AiViewModel` lia propriedades dentro do lambda e foi ajustado) |
| `MonitorViewModel.RefreshAsync`: resposta atrasada da conexão anterior aparecia na nova; "Encerrar" agiria sobre o servidor errado | Alta | Lista limpa ao trocar de conexão; resposta de outra conexão é descartada |
| `ShellViewModel` (evento `Closed` e `CloseTab`): só a primeira ocorrência saía do histórico, e antes da troca de página, que a incluía de novo. "Voltar" levava a uma sessão fechada, que ficava na memória | Média | `ForgetInHistory` remove todas as ocorrências depois da troca |
| Monitor, Métricas, Consultas, Alertas, Backup, Tarefas, Modelo, Transferência e Comparar guardavam o workspace fechado, com documentos e resultados, e a página não passava para outra conexão aberta | Média | `PageViewModel.OnWorkspaceClosed`, chamado pelo shell em todas as páginas |
| `MetricSampleRepository.ListAsync`: ordem crescente com limite de 100.000. Em 7 dias cabem 100.800 amostras, e as mais novas eram cortadas | Média | Lê da mais nova para a mais antiga e devolve em ordem de tempo |
| `MetricsCollectionLoop` e `ScheduleLoop`: a retenção só rodava após 1 h de aplicativo aberto; em uso curto, nunca | Média | As duas podas rodam também no início |
| `MetricsCollectionLoop.TickAsync`: duas sessões da mesma conexão dobravam as amostras e geravam taxas entre leituras quase simultâneas; o alerta era avaliado duas vezes | Média | Uma coleta por conexão; a segunda sessão só serve se a primeira falhar. ADR-043, ADR-045 e `CLAUDE.md` atualizados |
| `ListTablesUseCase.WalkAsync`: conector que ignora paginação, com exatos 1.000 itens num nível, repetia a leitura até 5.000 tabelas duplicadas | Média | Para quando a página se repete |
| `AlertsViewModel`, `TasksViewModel`, `BackupViewModel`: duas atualizações simultâneas duplicavam as linhas | Média | Busca primeiro, preenche depois; só a mais recente vale |
| `TransferViewModel.LoadTablesAsync`: trocar de conexão depressa misturava as tabelas das duas | Média | Resposta de conexão que não é mais a escolhida é descartada |
| `QueryHistoryViewModel`, `AuditViewModel`, `MetricsViewModel`: filtro antigo podia sobrescrever o novo | Baixa | Mesma proteção |
| `SessionWorkspaceViewModel.SaveDraftsAsync` e `PreferencesViewModel.SaveAsync`: gravações simultâneas podiam terminar fora de ordem | Baixa | Uma gravação por vez, com o estado lido na sua vez |
| `SaveDraftsAsync`: copiava textos acima de 1 MiB que o caso de uso descarta | Baixa | Não copia; o limite passou a `EditorDraftDto.MaxTextLength` |
| `ErPainter.Text`: refazia o layout de cada texto a cada quadro. Medido com 400 tabelas de 20 colunas: de 80 a 200 ms por quadro | Média | Layouts guardados por diagrama no controle: de 20 a 46 ms. O primeiro quadro continua em cerca de 0,5 s |
| `query_history`: lista e retenção ordenam por data e id, mas o índice só tinha a data (pendência da área 5) | Baixa | Migration nova `OrderQueryHistoryIndexes`, também para o filtro por conexão. O plano não tem mais ordenação temporária; o ganho em tempo não foi medido |
| `HostProcess.SendAsync/ReceiveAsync`: um temporizador pendente por quadro, até vencer o tempo de inatividade | Baixa | Temporizador cancelado junto com o quadro |
| `RedisConnectionFactory.ConnectAsync`: cancelar durante a conexão deixava o multiplexador aberto e reconectando | Baixa | Descartado quando a conexão termina |

**Itens herdados que não eram defeito**
- **Exportação de MongoDB, CouchDB, Couchbase e Redis em memória**: não ocorre. `data.export` é `Não suportado` nesses conectores e cada comando lê no máximo 10.001 itens.

### Em aberto
- **Leitura de 7 dias de métricas**: já não trava a janela, mas ainda lê até 100 mil linhas a cada 30 s com a tela aberta. Agregar por hora muda o ADR-043.
- **Primeiro quadro de um diagrama ER muito grande**: cerca de 0,5 s na thread da UI. Só melhora desenhando menos texto com zoom afastado, o que muda a aparência.
- **Editor focado por último**: o AvaloniaEdit guarda numa variável estática o último controle com foco. Uma sessão fechada só sai da memória quando o foco vai para outro controle. É do pacote e se limita a um editor.
- **Correções sem teste próprio**: `HostProcess` (a suíte de isolamento passa), `RedisConnectionFactory` (não houve servidor Redis), a ordem das gravações de rascunhos e preferências, e o descarte de respostas atrasadas em Monitor, Métricas, Histórico e Auditoria.
- **Trechos longos** (`TableBrowserViewModel`, `SessionWorkspaceViewModel`): não divididos. Seria uma refatoração grande, sem defeito que a justifique nesta revisão.

### Verificação
- `dotnet build MyDataAdministrator.sln -c Release`: 0 avisos, 0 erros.
- `dotnet format MyDataAdministrator.sln --verify-no-changes`: sem diferenças.
- `dotnet test --solution MyDataAdministrator.sln -c Release --no-build`, com SQL Server LocalDB: 2.325 testes, 1.918 aprovados, 0 falhas, 407 ignorados (servidores ausentes e medições explícitas).
- 9 testes novos e 2 ampliados. Os 9 novos e o de amostras de métricas falham com o código antigo. O do histórico passou a exigir plano sem ordenação temporária e não foi rodado contra o índice antigo.

## 7. Consistência com o codebase

### O que foi analisado
- **Procura automática em todo o `src/`** (547 arquivos, cerca de 1.500 métodos) com dois scripts temporários fora do repositório: um compara métodos inteiros (iguais e quase iguais), o outro compara janelas de linhas repetidas. Cada repetição relevante foi lida no código antes de ser unificada.
- **Convenções do `CLAUDE.md`** por busca no `src/`: sufixo `Async`, `async void`, casos de uso `internal sealed`. As referências entre camadas são verificadas pelos testes de arquitetura, que foram atualizados e passam.
- **Testes**: o mesmo comparador rodou em `tests/`, só para levantar repetições. Nada foi unificado lá.
- **Não olhado**: os scripts só acham código com forma parecida; duas implementações da mesma ideia escritas de modo diferente podem ter passado. XAML, `Strings.resx`, scripts do CI, `poc/` e migrations não entraram na busca.

### O que foi encontrado e como foi resolvido
As linhas são as do código antes da mudança.

| Achado (arquivo:linha) | Gravidade | Solução |
|---|---|---|
| **Defeito**, em três cópias (`CosmosDbRows.cs:71`, `CouchbaseRows.cs:71`, `CouchDbQueryExecutor.cs:207`): `TryGetInt64(out l) ? l : GetDouble()` tem tipo `double`, então todo inteiro JSON virava `double`. Acima de 2^53 o valor mostrado e exportado perdia dígitos | Média | Uma implementação (`JsonTable`): coluna só de inteiros fica `long`, exata; com alguma fração, a coluna inteira é `double`, como antes. Teste novo |
| **Defeito**, nas quatro tabulações de documentos (as três acima e `MongoDbQueryExecutor.Tabulate`): `List.Sort` não é estável, então com mais de 16 campos a ordem das colunas podia embaralhar, ao contrário do que o comentário promete | Baixa | `DocumentTable` move o identificador para o início sem ordenar. Teste com 40 campos |
| Sete `*UnsupportedProviders.cs` iguais (MongoDB, CouchDB, Couchbase, Cosmos DB, Redis, Cassandra, DynamoDB) | Média | `UnsupportedWriteProviders`; os sete arquivos foram removidos |
| 14 capacidades "não suportada" repetidas nos sete manifestos | Média | `ReadOnlyCapabilities.Unsupported(nota)`. A matriz não muda; em `docs/connectors/README.md`, só a linha `transactions` de nove conectores mudou de posição nas observações |
| Sete `*Session.cs` com a mesma recusa de transação e o mesmo descarte único | Média | Classe base `ReadOnlyDatabaseSession` |
| Tabulação de documentos JSON em três cópias e a de BSON em outra | Média | `DocumentTable` e `JsonTable` |
| `CouchDbBrowseProvider` e `MongoDbBrowseProvider`: mesmo gerador de filtro e mesmo escape de expressão regular | Média | `DocumentFilterWriter`; cada conector informa só como escreve datas, `_id` e a expressão regular |
| Leitura de `host:porta` em seis fábricas de conexão | Média | `HostAddress.TryParse`. **Mudança pequena de comportamento**: Redis e Valkey passam a recusar endereço com `/` ou nome de host inválido já no formulário |
| Execução e streaming repetidos em Cassandra e DynamoDB, e o streaming a partir do resultado em CouchDB, MongoDB e Redis | Média | `RowPipeline` |
| Filtro de metadados por tipo e texto em sete provedores; limite do texto de erro em cinco classes `*Errors` | Baixa | `MetadataFilter` e `ErrorText` |
| `EnumerateAsync`/`ToAsync` em nove executores, dois deles com `#pragma` para calar um aviso | Baixa | `QueryResultSet.FromRows` |
| `TestAsync` e `OpenAsync` idênticos em oito fábricas relacionais, e o mesmo mapeamento de falha em sete | Média | Classe base `AdoNetConnectionFactory`; cada conector só abre a conexão e cria a sessão |
| `CleanDefault` igual em `Db2Types.cs:26` e `OracleTypes.cs:37`; `Command` igual em `SqliteMetadataProvider.cs:295` e `SqliteSchemaReader.cs:223` | Baixa | Uma cópia de cada |
| 12 repositórios do SQLite com o mesmo formato de data e o mesmo tratamento de falha ao gravar | Média | `UtcText` e `TrySaveAsync` (`DbContextSaving`). Mensagens e códigos de erro iguais aos de antes |
| SHA-256 de texto escrito em oito pontos de `src/Application` | Baixa | `TextHash.Sha256`; o hash gerado é o mesmo |
| `AdminSupport.KindOf` e `AdminActionViewModel.AdminKind`: mesma tabela de erros nas duas camadas | Baixa | `AdminErrorKind.Of`, junto do `AdminResultDto` |
| `AuditViewModel` e `QueryHistoryViewModel`: mesmo filtro por conexão e mesmo rótulo de resultado | Baixa | `ConnectionChoices` e `OutcomeText` |
| `AvaloniaModelFileService` e `AvaloniaScriptFileService`: diálogos de arquivo repetidos, e a gravação por arquivo temporário duas vezes no primeiro | Baixa | `FilePickers`; `WriteAsync` chama `WriteBytesAsync`. A mensagem de falha ao salvar o modelo passa a dizer "The file" em vez de "The model file" |
| `TableBrowserViewModel.Editing.cs:172`: método que devolve `Task` sem o sufixo `Async` | Baixa | Renomeado |

**Projeto novo**: `src/Connectors/Common` (`Connector.Common`), biblioteca usada pelos sete projetos não relacionais, no mesmo papel que `Relational.Common` tem para os relacionais. Não tem pacote externo e só referencia `Application.Abstractions`. Entrou na solution, nos testes de arquitetura, nos lock files e no `CLAUDE.md`.

### Em aberto
Vistos e não alterados:
- **Tamanho da mudança**: são cerca de 140 arquivos, 20 deles lock files. Foi mantida porque quase tudo é remoção de cópias, mas não é um PR pequeno. Para revisar, o caminho mais curto é ler `src/Connectors/Common` e depois um conector.
- **`TestAsync`/`OpenAsync` dos conectores não relacionais**: parecidos, mas cada um descarta o cliente de um jeito. Uma base comum esconderia essa diferença.
- **Manifestos e `LoadChildrenAsync` dos relacionais**: a forma é parecida, o conteúdo é próprio de cada banco.
- **`ServerEndpoint` (relacionais) e `HostAddress` (demais)**: os dois leem `host:porta`, com regras diferentes para IPv6 e caracteres recusados. Unificar mudaria quais endereços são aceitos.
- **Início dos casos de uso de prévia e execução** (sessão, operação em curso, somente leitura, token): repetido com pequenas diferenças. É código de segurança, que merece mudança própria.
- **Seleção de conexão** repetida em Alertas, Backup, Monitoramento, Sessões, Consultas e Tarefas: os atributos e reações diferem por página; exigiria uma classe base de página.
- **Retenção por idade e quantidade** nos repositórios, contadores de inserção e preferências de auditoria e histórico: trechos curtos sobre tabelas diferentes.
- **`ConnectorUnknown`** em `ApplicationErrors` e `ConnectivityErrors`: as camadas não podem se referenciar.
- **Nome do aplicativo enviado ao servidor**: "My Data Administrator" em alguns conectores e "MyDataAdministrator" em outros. Mudar altera o que o DBA vê nas sessões.
- **Testes**: preparação repetida em `Integration.Persistence` (6 classes) e nos testes de integração dos conectores.

### Verificação
- `dotnet build MyDataAdministrator.sln -c Release`: 0 erros.
- `dotnet format MyDataAdministrator.sln --verify-no-changes`: sem diferenças.
- `dotnet restore --locked-mode`: sem erros.
- `dotnet test --solution MyDataAdministrator.sln -c Release --no-build`, com SQL Server LocalDB: 2.349 testes, 1.942 aprovados, 0 falhas, 407 ignorados por falta de servidor. São 24 testes a mais, em `ConnectorCommonTests`.
- **Não verificado**: nenhum conector alterado, fora SQLite, DuckDB e SQL Server, rodou contra um servidor real nesta máquina. PostgreSQL, MySQL, MariaDB, MongoDB, Redis e outros dependem do job Ubuntu do CI; Cosmos DB e Db2 não têm servidor de teste. Os diálogos de arquivo não foram abertos no aplicativo.

## 8. Dados sensíveis e licenças

### O que foi analisado
- **Segredos e dados pessoais na árvore**: busca por padrões (chaves AWS, Google, OpenAI/Anthropic, GitHub, Slack, GitLab, npm, chave privada, JWT, `AccountKey`), `password=`/`pwd=`/`senha=`, URL com usuário e senha, e-mails, CPF, cartão, telefone, caminhos de perfil de usuário e endereços IP, em código, testes, docs, workflows e scripts.
- **Histórico do git**: os mesmos padrões (menos IP) sobre os 226 commits alcançáveis por qualquer ref (3.205 blobs e commits, sem os trees; os `packages.lock.json` ficaram fora) e a lista de todo arquivo que já existiu (nenhum `.env`, certificado, banco, log ou `.docx`).
- **Imagens**: os 5 PNG do logo não têm metadados (só IHDR, IDAT e IEND).
- **Licenças**: os pacotes dos `packages.lock.json` do Desktop e do host auxiliar, diretos e transitivos, pelo `.nuspec` e pelos arquivos de licença em `%USERPROFILE%\.nuget\packages`; lidos os termos próprios (Oracle, SNI, Firebird, ANGLE, Cassandra, Sylvan); K4os.LZ4, Inter, Npgsql, Snappier, TextMateSharp e AvaloniaEdit conferidos no repositório de origem. Também as licenças das gramáticas embutidas no TextMateSharp, os ícones, a fonte e o logo.
- **Não foi olhado**: licenças dos pacotes só de teste e da pasta `poc/` (não distribuídos), o conteúdo de cada biblioteca C embutida nos binários nativos além dos avisos que os pacotes trazem, issues e PRs no GitHub. A busca é por padrões: um segredo sem formato reconhecível passaria. Isto não é parecer jurídico.

### O que foi encontrado e como foi resolvido
Nenhum segredo real nem dado pessoal, na árvore ou no histórico. O que os padrões acharam são valores fictícios de teste (`RedactionTests`, `DynamoDbTests` e outros) e a senha do contêiner descartável do workflow `oracle.yml`, que só existe em `localhost` durante o job. O autor dos commits usa o e-mail `noreply` do GitHub.

Nenhum pacote é GPL, LGPL ou AGPL; há dois com termos não OSI, ambos redistribuíveis (Oracle e SNI). Os avisos do SkiaSharp citam a libmicrohttpd (LGPL ou eCos), mas não há sinal dela nas bibliotecas nativas x64 de Windows e Linux.

| Achado (arquivo:linha) | Gravidade | Solução |
|---|---|---|
| `src/Desktop/Desktop/Desktop.csproj`: o build e o publish não levavam `LICENSE`, `NOTICE`, `THIRD-PARTY-NOTICES.md` nem as licenças dos pacotes. MIT, BSD e Apache pedem o texto junto do binário, e a Oracle condiciona a redistribuição à cópia da licença | Alta (para distribuir) | Os três arquivos vão para a saída, e o alvo `AddPackageLicenses` copia os arquivos de licença e avisos de cada pacote para `licenses/<pacote>/` (69 pacotes, 4,6 MB). Conferido no build e no `dotnet publish` |
| `THIRD-PARTY-NOTICES.md`: a biblioteca nativa SNI do SqlClient constava como MIT; ela tem termos próprios da Microsoft, não OSI. O ADR-MDA-011 repetia o erro | Média | Linha própria com as condições e ADR corrigido |
| `THIRD-PARTY-NOTICES.md` e ADR-MDA-032: a licença da Oracle estava com o nome errado. O `LICENSE.txt` do pacote é o *Oracle Free Distribution, Hosting, and Use Terms and Conditions* 1.0, não o "Free Use Terms" | Média | Nome e condições corrigidos nos avisos; nota de correção no ADR |
| `THIRD-PARTY-NOTICES.md`: a maioria dos pacotes transitivos não aparecia (ex.: ANGLE, Apache.Arrow, DnsClient, MSAL, Tmds.DBus, ZstdSharp) | Média | Seção "Dependências transitivas" com todos eles |
| `THIRD-PARTY-NOTICES.md`: faltavam os textos de licença de pacotes que não trazem o arquivo, inclusive a OFL da fonte Inter, que a exige junto da fonte | Média | Seção "Textos das licenças" (MIT com os titulares, PostgreSQL, BSD-3-Clause, OFL 1.1) |
| `src/Presentation/Presentation.Controls/Assets/Icons.axaml:3`: ícones Material Design (Apache 2.0) fora dos avisos | Baixa | Linha acrescentada |
| Nada impedia um pacote novo de entrar sem aviso | Baixa | Teste `ThirdPartyNoticesTests` (`tests/Architecture`), pelos lock files do Desktop e do host; ADR-MDA-002 e CLAUDE.md atualizados |

### Em aberto
- **SNI (não OSI)**: o ADR-MDA-002 exige aprovação explícita do responsável para licença não OSI, e só a da Oracle foi aprovada. Os termos pedem que o usuário final aceite condições que protejam a biblioteca ao menos tanto quanto o contrato, o que a Apache 2.0 sozinha não faz: decidir como tratar isso no instalador (Fase 9).
- **Oracle**: a aprovação de 21/12/2026 citou a FUTC; convém confirmá-la para os termos que de fato vêm no pacote (eles permitem a redistribuição).
- **Logo** (`Assets/Logo/logotipo_proposta_4_*.png`): o repositório não registra autoria nem direitos; só o responsável pode confirmar.
- **Cosmos**: o pacote leva DLLs nativas (ServiceInterop e o runtime do Visual C++) que o ADR-MDA-038 diz não serem usadas no modo Gateway. Excluí-las reduziria o que se redistribui, mas pede teste contra uma conta real; não mudei.
- **Fora da área, para a Fase 9**: `dotnet publish` do Desktop não leva a pasta `connector-host/` (o alvo `CopyConnectorHost` só copia para a saída do build), então o conector Db2 não funcionaria num pacote gerado por publish.

### Verificação
- `dotnet build MyDataAdministrator.sln -c Release`: sem erros nem avisos.
- `dotnet test --solution MyDataAdministrator.sln -c Release --no-build`: 2.351 testes, 1.856 aprovados, 0 falhas, 495 ignorados. São 88 a mais que na área 7 porque desta vez rodei sem `MDA_TEST_SQLSERVER` (LocalDB); a mudança não toca em conectores.
- `dotnet format --verify-no-changes`: limpo. `dotnet restore --locked-mode`: ok.
- `dotnet publish` do Desktop numa pasta temporária: os avisos e `licenses/` estão lá. Não testado no Linux.

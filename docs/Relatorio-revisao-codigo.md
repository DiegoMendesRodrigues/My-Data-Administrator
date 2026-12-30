# Relatório da revisão geral do código (30/12/2026)

Revisão feita pelo Claude Opus 5.6 na branch `fix/revisao-geral-codigo` (base `5a6d6c4`). O responsável aprovou aplicar as correções sem perguntar. Cada seção diz o que foi analisado, o que foi encontrado, como foi resolvido e o que ficou em aberto.

## 1. Código não utilizado

### O que foi analisado e como

- **Código C# (87 projetos de `src/` e `tests/`, cerca de 23 mil declarações).** Um programa temporário, fora do repositório, compilou os projetos com o Roslyn e seguiu as referências a partir do `Main` e dos testes. O que não foi alcançado virou candidato. Ele considera interfaces, herança, código gerado e as ligações das telas (lidas do XAML já compilado). Cada item removido foi conferido por busca no repositório, e o build confirmou.
- **O que só os testes usam.** A mesma análise foi repetida sem os testes, para achar funções que nenhuma tela ou serviço chama.
- **Interfaces e serviços registrados.** Procura por interfaces de `src/` cujos membros ninguém chama.
- **Parâmetros e variáveis sem uso.** Regras IDE0051, IDE0052, IDE0059 e IDE0060 do `dotnet format`.
- **Textos.** 2.571 chaves de `Strings.resx`, inclusive as montadas em tempo de execução (`Batch_*`, `Catalog_*`, `Generate_*`). As 1.110 mensagens de `Messages.resx` já são conferidas nos dois sentidos pelo `MessageCatalogTests`.
- **Ícones, estilos, logotipos, pacotes, referências entre projetos, `using`, scripts, workflows, variáveis `MDA_*` e documentos** (nestes, só se algum outro arquivo os cita).
- **Agendamento de tarefas (ADR-MDA-047).** Busca por restos em código, textos, CI e documentos.

Não foram analisados: `Apoio/`, o conteúdo dos documentos linha a linha e o código das provas de conceito em `poc/` (só se confirmou que são citadas).

### O que foi encontrado e removido

| Área | O que saiu |
|---|---|
| Barra de filtro antiga da tabela aberta | Coluna, operador, valor e os comandos Aplicar e Limpar do `TableBrowserViewModel`. Nenhuma tela os mostrava: a janela de filtros tomou o lugar |
| Comandos sem botão | "Editar linha" e "Marcar para excluir" do `TableBrowserViewModel` e "Calcular agora" do `AnalysisViewModel` |
| Portas e casos de uso | `ICatalogUseCases.Folders`, `IGitHostingClient.GetAsync`; `IAdminActionProvider.SupportsSchemas` e `IRowGenerator.CombinationOf` saíram da interface e ficaram privados na classe |
| Campos nunca lidos | 24 campos de registros, com os cálculos que só serviam a eles (por exemplo, a duração da importação e o hash dos pais no `git log`) |
| Outros membros | `RedisKeyEditor.Editable`, mensagens Ping e Pong do host auxiliar, `SshTunnel.Abort`, `ContainerNote.Paid`, `SqlStatementSpan.End`, duas constantes do `BatchTransferPlanner` e três propriedades de tela |
| Parâmetros e variáveis | 6 (3 em `src/`, 3 em `tests/`) |
| Textos | `EditSummaryDelete`, `ExportButton`, `ContextEnvironment` e `PropertyName`, nos seis idiomas |
| Arquivos | 4 tamanhos do logotipo que nada usava (32, 64, 128 e 512) |

Os 24 campos: `AccessTokenRequest.Kind`, `AiProviderDto.IsRemote`, `BatchDroppedRule.Count`, `CatalogPreviewDto.Target`, `CatalogResultDto.ErrorKind`, `ComparedColumn.SourceType` e `TargetType`, `DataSearchDto.TablesSearched`, `DocumentPreviewDto.Destructive`, `DocumentSnapshot.PartitionKey`, `ExportReportDto.DurationMilliseconds`, `ExportWarningDto.FirstRow`, `GitCommitDto.IsMerge`, `GitCommitPreview.Files`, `ImportAnalysisDto.Target`, `ImportReportDto.DurationMs`, `KeySnapshot.Database` e `Key`, `MaskedSql.Originals`, `MetricsReportDto.SampleIntervalSeconds`, `MigrationRunDto.Id` e `ConnectionId`, `ProjectEntry.Size` e `WkbShape.Srid`.

**Testes ajustados.** Os que usavam a barra de filtro e os comandos removidos passaram a usar o caminho que a tela usa. Saiu um teste, o de `RedisKeyEditor.Editable`. O teste de edição deixou de cobrir a exclusão guardada como pendente, que nenhuma tela oferecia; a exclusão imediata continua coberta.

**Sem nada a remover:** pacotes, referências entre projetos, `using` (só os gerados nas migrations), ícones, estilos, scripts, workflows e serviços registrados. Nenhum lock file mudou. As interfaces procuradas têm todas algum uso.

### O que não foi removido e a solução possível

| Item | Por que ficou | Solução possível |
|---|---|---|
| Tabelas `scheduled_tasks` e `scheduled_runs` no banco local | O código do agendamento já saiu. A migration `RemoveScheduledTasks` manteve as tabelas de propósito, para não apagar o que o usuário cadastrou | Se o responsável aceitar perder esses dados, criar uma migration que as exclua |
| `Origin`, `Granularity` e `CollectedAtUtc` do monitoramento | Preenchidos e não mostrados em parte das telas, mas o ADR-MDA-042 os pede | Mostrar na tela |
| `AccessPreviewDto.Atomic`, `ImportAnalysisDto.Transactional`, `QueryHistoryEntryDto.TextTruncated`, `MigrationRunDto.ErrorCode` e `Destructive`, `GitCommitFileDto.OldPath`, `AiPreviewDto.ProviderName` e `NamesMasked` | Dados úteis que nenhuma tela mostra: parece ligação que falta, não sobra | Mostrar na tela ou remover, por decisão do responsável |
| `TransactionOptions.ReadOnly`, `QueryExecutionResult.Duration` e `ProviderMessage`, `Error.IsTransient`, `CapabilityDescriptor.Conditions`, `CapabilityManifest.ServerVersion`, `SessionDescriptor.OpenedAtUtc`, quatro estados de `SessionState`, `ErrorCategory.Internal`, `QueryColumnDto.IsNullable`, `QueryResultPageDto.ContinuationToken` e três campos de `StatementResultDto` | Contratos previstos no DADS ou ligados a eles, sem leitura hoje | Decidir por ADR se passam a ser usados ou saem do DADS e do código |
| Identificadores e datas de alguns registros (`AuditEventDto.Id`, `AlertEvent.Id`, `BackupRun.Id`, `GitHostAccountDto.CreatedAtUtc` e semelhantes) e `ConfirmationRequestDto.ExpiresAtUtc` | Identificam ou datam o que foi gravado; o ganho de remover é pequeno | Remover quando o contrato for revisto |
| Itens usados só por testes (`ISqlDialectRegistry.IsMapped`, `FlushDraftsAsync`, `EditorLocalization.IsApplied`, `RemoteDbConnection.HostProcessId` e campos de resultado que os testes conferem) | Permitem verificar o comportamento | Manter |
| Pastas só com `.gitkeep` (`eng/*`, `docs/development`, `docs/releases`, `docs/security`) e `Directory.Build.targets` vazio | Estrutura do DADS que a Fase 9, ainda não iniciada, pode usar | Rever no fim da Fase 9 |
| `poc/` | Evidência dos ADR-MDA-001 e 004; a POC-02 tem workflow próprio | Manter |

### Verificação

- `dotnet build MyDataAdministrator.sln -c Release`: 0 avisos e 0 erros.
- `dotnet format MyDataAdministrator.sln --verify-no-changes`: sem pendências.
- `dotnet restore --locked-mode`: sem pendências.
- `dotnet test --solution MyDataAdministrator.sln -c Release`: 3.617 testes, 2.856 aprovados, 0 falhas e 761 pulados. Antes eram 3.618; a diferença é o teste removido.
- Os testes pulados dependem, na maioria, de servidores de banco: as mudanças no Redis e na autenticação da nuvem não foram exercitadas contra servidores reais.
- A captura das telas do manual, que é pulada na suíte, foi rodada à parte em pt-BR e gerou as 27 imagens. Os outros idiomas não foram rodados.

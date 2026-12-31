# Relatório da revisão geral do código (30/12/2026)

Revisão pedida pelo responsável, que aprovou aplicar as correções sem perguntar. Os oito itens foram executados um após o outro por agentes com o modelo Claude Opus, na branch `fix/revisao-geral-codigo` (base `5a6d6c4`). Cada seção diz o que foi analisado, o que foi encontrado, como foi resolvido e o que ficou em aberto.

## Resumo geral

| Item | O que foi analisado | O que foi encontrado | O que foi solucionado |
|---|---|---|---|
| 1. Código não utilizado | 87 projetos, 2.571 textos, ícones, pacotes e scripts | Uma barra de filtro antiga, comandos sem botão, 24 campos nunca lidos, textos e arquivos sem uso | Tudo isso foi removido |
| 2. Otimizações | `src/`, com os analisadores do .NET, buscas e leitura dos trechos mais executados | Cópias, conversões e buscas repetidas por linha ou caractere | Mais de 10 pontos. Nos cinco casos medidos, o tempo caiu de 24% a 64% |
| 3. Dependências e APIs | Pacotes, ações, imagens, downloads e APIs por HTTP | Nada inventado. Falha com zlib no MongoDB, respostas de IA cortadas mostradas como completas, pacotes e APIs desatualizados | Quatro pacotes atualizados, um fixado, duas APIs atualizadas e os dois defeitos corrigidos |
| 4. Segurança e permissões | Injeção, autorização, segredos, rede, arquivos e workflows | Valores enviados à IA sem máscara, escritas vistas como leitura e senha salva enviada a outro endereço, entre outros | 20 correções |
| 5. Testes e casos de borda | Os testes comparados com o código, começando pelo que grava dados | Números arredondados sem aviso, linhas copiadas duas vezes e mudanças destrutivas sem aviso, entre outros | 13 correções e 206 testes novos |
| 6. Desempenho e complexidade | Vazamentos, laços, consultas e classes longas | 2 vazamentos de memória e 11 gargalos | Vazamentos e gargalos corrigidos; 2 classes e 1 método longos divididos |
| 7. Consistência e duplicação | `src/`, auxiliares de teste e convenções do projeto | 235 pares de trechos repetidos e alguns desvios de convenção | Pares reduzidos a 164; desvios corrigidos |
| 8. Dados sensíveis e licenças | Todo o histórico do Git, imagens, 214 versões de pacotes e recursos gráficos | Nenhum segredo real nem pacote com licença incompatível. Uma senha fixa de container descartável no CI e um aviso de licença que não era distribuído | Senha sorteada a cada execução; aviso incluído, com teste; documentos do Oracle corrigidos |

**Resultado final:** build e formatação sem pendências; 3.963 testes, 3.200 aprovados, 0 falhas e 763 pulados, a maioria por depender de um servidor de banco. Antes da revisão eram 3.618.

**Principais pendências:** conferir as mudanças em servidores reais, pelo CI; decidir sobre os logotipos dos bancos antes da versão pública; e planejar a migração para o .NET 11. A lista completa está em [O que não foi solucionado e possíveis soluções](#o-que-não-foi-solucionado-e-possíveis-soluções).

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

## 2. Otimizações

### O que foi analisado e como

Melhorias locais, sem mudança de comportamento. Gargalos e complexidade (item 6) e duplicação (item 7) têm etapas próprias.

- **Todo o código de `src/`, com os analisadores do .NET** nas categorias Performance, Reliability e Usage, ligados só na linha de comando. Deram 682 avisos distintos. Foram avaliados por regra; os das regras mais numerosas (como a CA1822), por amostra e não um a um.
- **997 arquivos de `src/`, sem as migrations, com buscas por padrões:** LINQ repetido, cópias de listas, `Substring`, espera síncrona de tarefas, `Task.Run`, busca dupla em dicionário, concatenação em laço, expressões regulares e leitura de arquivos inteiros.
- **Leitura manual dos caminhos executados por linha, célula ou caractere:** SQL Engine, agregação, comparação, transferência, importação, exportação, busca, gerador de dados, leitores ADO.NET, host auxiliar, mapa, painel Valor e parte da grade. Alguns desses arquivos foram lidos só em parte.

O restante passou só pelos analisadores e pelas buscas. Não foram analisados: AXAML, testes, `poc/`, scripts e workflows.

O código já estava, em geral, bem escrito: as buscas não acharam `.Wait()`, `Thread.Sleep` nem `Where().First()`.

### O que foi encontrado e otimizado

| Área | Antes | Depois |
|---|---|---|
| `SqlLexer` | Strings, identificadores citados e `q'[...]'` lidos caractere a caractere, com dois métodos quase iguais | Busca vetorizada (`IndexOf`, `IndexOfAny`) e um método só |
| `RowComparer` | Todo número virava texto e voltava a `decimal`; todo `Guid` era relido do texto | Inteiros, `decimal` e `Guid` usados direto |
| `RowAggregator` | LINQ com closure a cada linha | Laço simples |
| `SqlLiteralFormatter` | Texto montado caractere a caractere | `string.Replace`, que não aloca quando não há o que escapar |
| `EditValueParser` (edição e importação) | Um objeto de erro criado a cada célula, mesmo válida, e até três `Trim` | Erro único e um `Trim` sem alocação |
| `SearchDataUseCase` | Posição das colunas procurada a cada linha | Resolvida uma vez por tabela |
| `RowGenerator` | Lista de valores separada de novo a cada linha | Separada uma vez por coluna |
| `RemoteDbDataReader` (host auxiliar) | Registro de cancelamento e máquina de estados a cada linha | Só ao pedir um novo lote; linha já recebida volta direto |
| `HostLaunchOptions` | Cada binário carregado inteiro na memória para o SHA-256 | Lido em blocos; mesma verificação |
| Envelopes JSON de CouchDB, MongoDB, Redis e Couchbase e JSON do painel Valor | Cópia extra do conteúdo (no Couchbase, o texto ainda era recodificado) | `ArrayBufferWriter<byte>`, sem a cópia |
| Pontos menores | Busca dupla no dicionário (`BatchTransferPlanner`), cópias do vetor de teclas (`ShortcutRegistry`), ordenação redundante (`SqlLineBreaker`), iteradores aninhados (`MapViewModel`), um texto por byte no hexadecimal (`TextFormats`) | Corrigidos |

Medição do código antigo e do novo, lado a lado, na mesma máquina (melhor de 7 execuções, dados sintéticos; indica a ordem de grandeza, não o ganho na aplicação inteira):

| Caso | Tempo | Memória alocada |
|---|---|---|
| Lexer, script de 8,3 milhões de caracteres | 15,2 → 11,5 ms | Sem alocação nos dois |
| 1 milhão de literais de texto | 80,4 → 38,0 ms | 297,5 → 122,1 MB |
| 1 milhão de inteiros convertidos do texto | 41,1 → 14,7 ms | 99,2 → 53,4 MB |
| 1 milhão de linhas na comparação de dados | 1.111 → 687 ms | 137,3 → 68,7 MB |
| 1 milhão de linhas na agregação | 117,6 → 86,3 ms | 190,7 → 61,0 MB |

As demais mudanças não foram medidas.

### O que não foi alterado e a solução possível

| Item | Por que ficou | Solução possível |
|---|---|---|
| Membros que poderiam ser `static` (CA1822, cerca de 312) | Boa parte são propriedades ligadas no XAML, que precisam ser de instância; ganho desprezível | Avaliar um a um, se a regra for ligada |
| Avisos de descarte (CA2000, CA2213 e CA2025) | Nos casos vistos, a posse passa a outro objeto; nenhum vazamento foi confirmado, mas nem todos foram conferidos | Conferir um a um |
| Chamadas síncronas em métodos assíncronos (CA1849) | Nos casos vistos, o dado já está na memória e a versão síncrona é mais barata | Manter |
| `CompositeFormat`, tipos concretos, `FirstOrDefault` e vetores constantes (CA1863, CA1859, CA1826, CA1861) | Código executado poucas vezes; a troca só pioraria a leitura | Manter |
| `RowPipeline` copia cada linha | O contrato permite reaproveitar o vetor da linha | Rever o contrato, se uma medição justificar |
| `RowGenerator` cria um `Lorem` por valor | Reaproveitar poderia mudar os dados gerados com a mesma semente | Aceitar a mudança e versionar a semente |
| Comentários de bloco no `SqlLexer` | Curtos e com aninhamento em parte dos dialetos; ganho pequeno em código sensível | Manter |
| `MapControl.Render`, `Messages.Translate`, busca linear no `BatchTransferPlanner` e cópia de listas na reprojeção do mapa | São de complexidade | Avaliar no item 6 |
| Escrita de JSON repetida entre conectores | É duplicação | Avaliar no item 7 |

### Verificação

- **Comparação com entradas aleatórias, código antigo contra o novo:** 2 milhões de textos no lexer (12 dialetos), 300 mil literais (9 dialetos), 400 mil textos em todos os tipos do `EditValueParser` e 900 mil linhas no `RowComparer`. Nenhuma diferença. O programa foi temporário e não está no repositório.
- `dotnet build MyDataAdministrator.sln -c Release`: 0 avisos e 0 erros.
- `dotnet format MyDataAdministrator.sln --verify-no-changes`: sem pendências.
- `dotnet test --solution MyDataAdministrator.sln -c Release`: 3.617 testes, 2.856 aprovados, 0 falhas e 761 pulados, como antes.
- As mudanças em CouchDB, MongoDB, Redis e Couchbase não foram exercitadas contra servidores reais, nem o leitor do host auxiliar contra um Db2 real.

## 3. Dependências e APIs

### O que foi analisado e como

- **Pacotes NuGet.** Restore travado e `dotnet list package` com `--outdated`, `--deprecated` e `--vulnerable`, todos com `--include-transitive`. Versões, licenças e dependências dos pacotes alterados foram conferidas no nuget.org; notas de versão e avisos de segurança do MongoDB.Driver e do SharpCompress, no GitHub.
- **Ferramentas.** `dotnet-ef` (`.config`), SDK do `global.json` e gitleaks (versão e SHA-256 contra o arquivo publicado).
- **GitHub Actions.** Cada SHA fixado foi comparado com o da tag anotada ao lado.
- **Containers.** As 23 imagens dos scripts e workflows, inclusive as duas fixadas por digest, consultadas nos registros.
- **Programas de backup baixados pelo aplicativo (`ToolPackages.cs`).** Os cinco endereços e tamanhos, sem baixar os arquivos. O SHA-256 foi comparado com o publicado no MariaDB e no Firebird.
- **APIs por HTTP.** Rotas, cabeçalhos e campos comparados com a documentação oficial: GitHub, Anthropic, OpenAI, DeepSeek, Gemini, Mistral, Ollama, CouchDB e Couchbase. Preços do `AiModelCatalog` conferidos na página da Anthropic.
- **Obsoletos e supressões.** Todos os `#pragma warning disable`, `NoWarn`, `[Obsolete]` e regras do `.editorconfig`.
- **Links** do README, avisos de terceiros, `docs/ai`, `docs/connectors` e manual em português.
- **PRs do Dependabot**, só como informação.

### O que foi encontrado

- **Nada inventado.** Todos os pacotes, versões, ações, imagens e downloads conferidos existem, e as rotas usadas constam na documentação consultada. Os SHAs das ações correspondem às tags, que são as mais novas.
- Nenhum pacote com vulnerabilidade conhecida pelo NuGet. As notas do MongoDB.Driver, porém, citam cinco CVEs corrigidos nas versões 3.14.0 e 3.14.1, que o NuGet ainda não aponta para a 3.5.0.
- **Defeito existente no MongoDB:** com `compressors=zlib` no endereço, o driver 3.5.0 falhava com `TypeLoadException`, porque o SharpCompress fixado (0.48.0) não tem mais o tipo que ele usa. Confirmado num programa temporário.
- **Defeito existente na IA:** respostas interrompidas do Mistral (`model_length`, `error`) e do DeepSeek (`insufficient_system_resource`, `aborted`) eram mostradas como completas.
- Um pacote obsoleto: `Microsoft.Extensions.Logging` 1.0.0, trazido pelo driver do Cassandra.
- Duas APIs com versão mais nova que a usada (GitHub e Anthropic) e dois links quebrados.

### O que foi solucionado

| Item | Mudança |
|---|---|
| `MongoDB.Driver` | 3.5.0 → 3.14.2 (mesma licença). O driver mudou o texto de `MongoServerAddress`, que o conector usava para identificar o servidor; o código foi ajustado, com teste. Passa a exigir MongoDB 4.4 ou mais novo |
| `SharpCompress` | 0.48.0 → 0.50.12, com as correções de segurança publicadas até essa versão. A compressão zlib voltou a funcionar (ida e volta conferida, junto com Snappy e Zstandard) |
| `System.Data.Odbc` | 10.0.0 → 10.0.16 |
| `AWSSDK.DSQL` | 4.1.102 → 4.1.103 (leva o `AWSSDK.Core` a 4.1.100.4) |
| `Microsoft.Extensions.Logging` | Versão transitiva fixada em 10.0.16, a que o aplicativo já usava |
| Respostas interrompidas de Mistral e DeepSeek | Agora são erro, com testes |
| Versão da API da Anthropic | `2023-06-01` → `2026-10-21`, a recomendada. Nenhuma das quebras documentadas atinge o que o aplicativo envia |
| Versão da API do GitHub | `2022-11-28` (suporte até 10/03/2028) → `2026-03-10`. Os campos removidos não são usados |
| APIs obsoletas nos testes | Captura de tela com `PngBitmapEncoderOptions`, `BsonSymbol.Create` no lugar de `BsonSymbolTable`; saíram dois `#pragma` e dois `[Obsolete]` |
| Links | Onigwrap (avisos de terceiros) e referência do Firebird (comentário) |

`THIRD-PARTY-NOTICES.md`, arquivos de lock e `docs/connectors/mongodb.md` foram atualizados.

### O que não foi solucionado e a solução possível

| Item | Por que ficou | Solução possível |
|---|---|---|
| Versões principais: Microsoft.Extensions, EF Core, `Microsoft.Data.Sqlite`, `System.Data.Odbc`, `dotnet-ef` e `Serilog.Extensions.Hosting` 11; Npgsql 11; SqlClient 8; MySqlConnector 3; `TimeProvider.Testing` 11 | Versão principal; o EF Core 11 exige .NET 11, e o projeto fixa o .NET 10 | Atualizar em conjunto, numa migração própria. Npgsql, SqlClient e MySqlConnector podem ir em PRs separados, com o CI |
| PRs do Dependabot 89, 90, 91, 92 e 94 | São essas versões principais. Os PRs 90, 91, 92 e 94 falham no CI; o 89 passa, mas deixaria o `dotnet-ef` à frente do EF Core | Fechar ou manter até a migração. Para não voltarem, ignorar versões principais no `dependabot.yml` |
| `SharpCompress`: avisos corrigidos só na 0.51 (beta) | Não há versão estável com a correção; a 1.0.0 do nuget.org também é listada como afetada. Os avisos vistos tratam de leitura de arquivos compactados, e o driver só usa o zlib da rede | Atualizar quando a 0.51 estável sair |
| Outros pacotes transitivos com versão mais nova (Azure.Core, SkiaSharp, SQLitePCLRaw, TextMateSharp, MSAL etc.) | Quem define a versão é o pacote principal, e não há vulnerabilidade conhecida | Atualizar junto com o pacote principal |
| `ServerCompatibilityMode` do Npgsql (obsoleto), no DuckDB remoto | A alternativa pede uma fonte de dados por conexão | Rever ao migrar para o Npgsql 11 |
| `debugger.yml` testa PostgreSQL 13 e 14, já sem suporte, e não testa 18 e 19 | Mudar a matriz exige rodar o depurador nessas versões | Acrescentar 18 e 19 e avaliar a retirada de 13 e 14 |
| Imagens por tag móvel (`latest`, `8`, `8.4`) | Existem e recebem correções, mas o conteúdo muda sem aviso | Fixar por digest, se a reprodutibilidade for prioridade |
| MD5 no pacote do MySQL | Conforme o comentário do código, a Oracle não publica SHA-256 | Verificar a assinatura GPG |
| `stream_options` no Gemini | A documentação só o mostra num exemplo | Confirmar com uma chave real |

### Verificação

- `dotnet restore --locked-mode`: sem erros. `--vulnerable` e `--deprecated`: nenhum pacote.
- `dotnet build MyDataAdministrator.sln -c Release`: 0 avisos e 0 erros.
- `dotnet format MyDataAdministrator.sln --verify-no-changes`: sem pendências.
- `dotnet test --solution MyDataAdministrator.sln -c Release`: 3.621 testes (4 novos), 2.860 aprovados, 0 falhas e 761 pulados.
- **Não verificado:** o novo driver do MongoDB contra um servidor real (não há um nesta máquina; o CI no Ubuntu roda os testes com MongoDB 8, e com FerretDB quando a imagem sobe), o ODBC e o Aurora DSQL contra servidores, e as chamadas autenticadas a GitHub, Anthropic e aos demais provedores de IA. O conteúdo dos downloads do MySQL, PostgreSQL e MongoDB Tools não foi conferido contra o hash.

## 4. Segurança e permissões

### O que foi analisado e como

Leitura do código, com um cenário concreto para cada achado, a partir das revisões anteriores (PR #106 e `docs/revisao/`):

- **Injeção.** Citação de identificadores e literais por dialeto, scripts de administração, estrutura, edição, busca, monitoramento, backup, catálogos e usuários, editores e administração dos bancos não relacionais, envelopes de MongoDB e Redis, CQL, Mango e SQL++, argumentos dos programas externos e do Git.
- **Autorização e estado.** Classificador somente leitura, análise de risco, confirmação por token, sessões, transações, reconexão, depurador e edição de itens.
- **Segredos.** Cofre no Windows e no Linux, `SecretLease`, segredos nos perfis, logs, auditoria, histórico e rascunhos.
- **Rede.** TLS de cada fábrica de conexão, identidade da nuvem, túnel SSH, host auxiliar e seu pipe, GitHub e provedores de IA.
- **Arquivos e conteúdo não confiável.** Projetos, Git (inclusive clone e envio), importação, exportação e seu relatório, scripts `.sql`, modelo de esquema, diagrama em SVG e PDF, manual e painel Valor.
- **GitHub Actions.** Todos os workflows: permissões, gatilhos, ações fixadas e uso de segredos.

### O que foi encontrado e solucionado

| Severidade | Achado (cenário) | Correção |
|---|---|---|
| Alta | **Valores enviados à IA sem máscara.** Com a máscara de nomes desligada, só `'...'` era tratado como valor; em comandos de MongoDB e Redis, e nos dialetos em que `"..."` pode ser texto (SQLite, MySQL, Couchbase, Cosmos DB, ODBC), o valor entre aspas duplas ia para o provedor. A prévia mostrava o texto | `SqlLiteralMasker` trata `"..."` como valor nesses dialetos |
| Média | **Classificação errada no SQL Server e no Oracle.** Um texto com `EXPLAIN` antes de uma escrita era tido como leitura no T-SQL, em que `EXPLAIN` não protege; no Oracle, `EXPLAIN PLAN` grava numa tabela. No SQL Server, a sessão somente leitura ainda desfaz o comando | T-SQL usa a instrução mais forte do texto; no Oracle é escrita |
| Alta | **Função com efeito colateral entre aspas no PostgreSQL.** `SELECT "pg_terminate_backend"(...)` passava como leitura, e a lista de funções estava incompleta | Nomes entre aspas e `U&"..."` são reconhecidos; lista ampliada |
| Média | `OPENQUERY` e `OPENROWSET` executam comandos em outro servidor e passavam como leitura | São tratadas como função com efeito colateral; `OPENROWSET(BULK ...)` continua leitura |
| Média | `NEXTVAL`, `NEXT VALUE FOR` e `GEN_ID` avançam a sequência e passavam como leitura | São escrita em todos os dialetos |
| Média | ODBC sem dialeto informado: num banco em que o `;` é opcional, a segunda instrução não era vista | O texto é avaliado como se o `;` fosse opcional |
| Média | Comandos que apagam dados sem o aviso de destrutivo: `ALTER TABLE ... TRUNCATE PARTITION`, `CREATE OR REPLACE TABLE/DATABASE/SCHEMA` e `RECREATE TABLE` | São destrutivos e pedem confirmação |
| Média | Comandos com credencial gravados no histórico: `PRAGMA key`, `ENCRYPTION_KEY`, tokens, `sp_addlogin`, `sp_setapprole` e semelhantes | O detector os reconhece, e o texto não é gravado |
| Média | **Repositório preparado por outra pessoa.** `objects/info/alternates` ou `commondir` com `//servidor/pasta` faria o Git, no Windows, tentar entrar nesse servidor com a conta do usuário, antes da conferência da configuração | `GitStorageGuard` recusa o repositório antes do primeiro comando, sem opção de confiar (complemento do ADR-MDA-087) |
| Média | **Senha na mensagem de um commit** não era vista na verificação antes do envio | As mensagens dos commits não enviados também são lidas |
| Baixa | Alteração no GitHub sem resposta (queda, tempo esgotado, erro 5xx ou resposta ilegível) aparecia como falha ou cancelamento, embora pudesse ter sido feita | Erro próprio, `githost.result_unknown`, que pede para conferir antes de repetir |
| Baixa | No Linux, `mda.db` e as cópias `.bak` eram criados com a permissão padrão. Numa pasta de dados escolhida pelo usuário e aberta a outros, o histórico de SQL podia ser lido por eles | O arquivo e a cópia ficam só para o dono (0600) |
| Baixa | O plano medido classificava pelo conector, e não pelo dialeto da conexão (sem efeito hoje: o ODBC não tem planos) | Usa `DialectKey` |

Todas têm teste, exceto a última. O teste do Git usa o programa real no repositório-armadilha; o do GitHub, respostas simuladas.

Dos 64 testes novos da primeira rodada, o da permissão no Linux é pulado no Windows e **ainda não rodou**: o CI no Ubuntu o executa.

### Pontos em aberto corrigidos na segunda rodada

Em cada ponto foi adotada a opção mais restritiva que não tira uma função essencial.

| Severidade | Ponto | Decisão tomada | Efeito para o usuário |
|---|---|---|---|
| Média | "Testar conexão" enviava a senha salva ao endereço alterado no formulário; salvar mantendo a senha faria o mesmo na abertura seguinte | A senha salva só vale para o mesmo servidor, usuário, caminho (túnel ou proxy) e opções do driver, exceto as de TLS. A regra vale também para as senhas do túnel e do proxy ao salvar | Ao mudar um desses campos, é preciso digitar a senha de novo ou removê-la. Mudar nome, grupo, ambiente, banco ou TLS não pede |
| Média | Tokens do Entra ID e do Google iam para qualquer endereço digitado; quem os recebe pode usá-los | Só vão para os domínios oficiais dos serviços, inclusive os das nuvens do governo dos EUA e da China (complemento do ADR-MDA-031) | IP e nome DNS próprio são recusados com identidade da nuvem; use o nome que o provedor dá. O token da AWS não mudou: é assinado para um só servidor |
| Média | DuckDB em servidor aceitava conexão sem TLS | TLS exigido fora deste computador; o certificado só é conferido com "Exigir TLS" (complemento do ADR-MDA-065) | Um servidor DuckDB remoto sem TLS deixa de conectar. `localhost` não muda |
| Média | Comentário condicional do MySQL e do MariaDB: `/*!99999 EXPLAIN */ DELETE ...` passava como leitura, e um `WHERE` dentro do comentário escondia um `DELETE` sem filtro | Instrução que começa dentro do comentário nunca é leitura; `WHERE` dentro dele não conta | Em conexão somente leitura, esse texto é bloqueado; nas demais, pode pedir confirmação a mais |
| Média | Diferença acima de 50 MB no Git era verificada só em parte, e a confirmação não cobria o resto | Leitura em fluxo até o fim (complemento do ADR-MDA-087) | A verificação cobre tudo. Só fica como "não verificado" o arquivo binário ou a linha acima de 16 milhões de caracteres |
| Baixa | PostgreSQL com `standard_conforming_strings=off` lê a contrabarra de outra forma que o classificador | A sessão liga a opção ao abrir, se o servidor informar que está desligada | Num banco assim, a contrabarra em `'...'` passa a ser um caractere comum no aplicativo |
| Baixa | Certificado revogado de uma CA própria era aceito | Recusado quando a lista da CA o declara revogado. Lista ausente ou fora do alcance não recusa (complemento do ADR-MDA-063) | A conexão pode esperar até 3 segundos por lista fora do alcance |
| Sem falha | Limites do XLSX partem dos tamanhos declarados no arquivo | Nada a corrigir: o .NET nunca entrega mais bytes que o tamanho declarado, e há um teste com um arquivo que mente | Nenhum |

Todas as correções têm teste. O do PostgreSQL precisa de servidor e **ainda não rodou**: foi pulado aqui e deve rodar no CI. A lista de domínios foi conferida em parte na documentação dos provedores; nenhuma conexão real à nuvem foi feita.

### O que não foi solucionado e a solução possível

| Item | Por que ficou | Solução possível |
|---|---|---|
| Efeitos escondidos em funções do usuário e SQL dinâmico | Nem um parser saberia o que a função faz no servidor | Usar um usuário do banco só com leitura |
| Banco local sem criptografia | Decisão registrada (ADR-MDA-053), e exigiria um pacote novo | Criptografia de disco ou SQLCipher, por novo ADR |
| Revogação de certificado no PostgreSQL, no SQL Server, no Db2 e no MySQL sem túnel | Quem confere é o driver. A opção do Npgsql recusa também quando a lista não está disponível, o que derrubaria servidores com CA interna | Opção por conexão |
| `host.sha256` fica ao lado do executável que confere | Gravar o resumo dentro do aplicativo não ajuda: quem pode trocar o host pode trocar o aplicativo, na mesma pasta | Assinar os binários (exige um certificado) |
| Pacote do MySQL conferido por MD5 | A Oracle só publica MD5 e assinatura GPG. O endereço HTTPS e o tamanho também são fixos, e trocar o arquivo exigiria uma segunda pré-imagem, que o MD5 ainda resiste | Baixar o pacote, conferir a assinatura GPG e fixar o SHA-256 |
| Imagens do CI por tag | Os digests vêm dos registros, e a troca só pode ser validada rodando o CI | Fixar por digest num PR próprio |

### O que não foi analisado

- Consultas dos leitores de plano, repositórios do EF Core linha a linha, desenho do mapa, inicialização em `Program.cs`, partes `Design` e `Probe` da geração de estrutura e pesquisa de objetos do MongoDB.
- Código das dependências. Não houve teste de invasão nem ferramenta de análise estática de segurança.
- Nada foi exercitado contra servidores reais de banco, a API do GitHub, provedores de IA ou nuvens. Os cenários dos achados foram confirmados por leitura e por testes locais.

### Verificação

- `dotnet build MyDataAdministrator.sln -c Release`: 0 avisos e 0 erros.
- `dotnet format MyDataAdministrator.sln --verify-no-changes`: sem pendências.
- `dotnet test --solution MyDataAdministrator.sln -c Release`: 3.727 testes (106 novos nesta seção, 42 deles na segunda rodada), 2.964 aprovados, 0 falhas e 763 pulados.

## 5. Testes e casos de borda

### O que foi analisado e como

A suíte foi comparada com o código, começando pelo que grava ou destrói dados. Para cada caso de uso, a pergunta foi: que valor, erro, cancelamento ou resposta perdida faria este código gravar algo errado sem que nenhum teste falhasse? A lacuna virou teste. Quando o teste revelou um defeito, o defeito foi corrigido.

- **Código e testes lidos por inteiro:** edição de dados, importação e seus leitores (CSV, JSON e XLSX), transferência de uma tabela, comparação e sincronização de dados, geração de dados, comparação de esquemas, `SessionManager`, `SessionTransactions`, sessões ADO.NET e repositórios de auditoria, perfis, rascunhos, projetos, favoritos, marcadores, tarefas, backup, sincronizações e transferências.
- **Código lido, com os testes vistos só em parte ou pelo nome:** transferência em lote e sua compensação, `ExecuteQueryUseCase`, edição de documentos e chaves, geração de DDL (`RelationalSchemaDdl`), construtor de comandos de edição.
- **Só os nomes e os casos dos testes:** divisor, classificador e análise de risco do SQL Engine, DDL de administração, cópia de banco e reconexão.
- **Busca em toda a pasta `tests/`:** testes sem asserção, testes desligados no código, esperas fixas, medidas de tempo e uso do relógio real; e códigos de erro que nenhum teste cita.

A cobertura já existente do SQL Engine, da edição, da importação, das sessões e da comparação de esquemas é ampla. As lacunas estavam sobretudo nos valores de borda, no cancelamento que parte do servidor, no que fica gravado depois de uma falha e no banco local.

### O que foi encontrado e solucionado

| Severidade | Achado (cenário) | Correção |
|---|---|---|
| Alta | **Número arredondado sem aviso.** Editar, importar, transferir ou sincronizar um número com mais dígitos do que o `decimal` do .NET guarda gravava outro valor. Na comparação de dados, dois números diferentes podiam ser dados como iguais | Número que não cabe com exatidão é recusado com erro. Coluna aproximada (`double`, `real`) continua aceitando. A comparação usa o texto do número |
| Alta | **Linhas copiadas duas vezes na transferência em lote.** No MySQL, MariaDB, Oracle e Firebird, num ciclo com uma tabela já existente e outra nova, as linhas eram confirmadas antes da última chave. Se a chave falhasse, a unidade aparecia como desfeita, mas as linhas ficavam na tabela existente; uma nova tentativa as copiava de novo | A unidade aparece como incompleta, com a tabela e o número de linhas que ficaram, e continua no registro de pendências |
| Alta | **Valor que o driver não leu era gravado como texto.** O marcador `<tipo>` ia para o destino na transferência e na sincronização | A linha é recusada com a mensagem "não pôde ser lido pelo driver", traduzida nos seis idiomas |
| Média | **Mudança de tipo que perde dados sem o aviso de destrutiva** na comparação de esquemas: `integer` → `smallint`, `double` → `real`, `timestamp(6)` → `timestamp(0)`, `longtext` → `text`, `numeric` → `numeric(10,2)`, `integer` → `numeric(5,2)`, `nvarchar` → `varchar` | A comparação considera faixa, dígitos, precisão e capacidade de cada tipo. Na dúvida, marca como destrutiva |
| Média | **Regra `CHECK` diferente tida como igual.** `(a OR b) AND c` e `a OR (b AND c)` só diferem nos parênteses, que eram ignorados | Só os parênteses que não mudam a regra são ignorados |
| Média | **Tabela ignorada na comparação de esquemas.** `public`, `dbo` e `main` valiam como o mesmo esquema em qualquer banco. Com `public.t` e `main.t` no mesmo PostgreSQL, uma delas sumia do resultado | Cada banco tem só o seu esquema padrão |
| Média | **Comando cancelado pelo servidor** (por exemplo, `statement_timeout`) virava exceção sem registro na auditoria em edição, importação, transferência, cópia e geração | É tratado como cancelamento, com a transação desfeita e a auditoria gravada |
| Média | **Datas zero do MySQL** viravam `NULL` na transferência de uma tabela sem nenhum aviso | O relatório informa quantas foram |
| Média | Leitores de importação: JSON com texto que não é UTF-8 ou com meio par substituto, CSV com byte inválido no limite de um bloco de leitura e XLSX com célula de erro na primeira linha lançavam exceção | Erro com código próprio. No XLSX, só a linha é recusada. JSON em Latin-1 agora pode ser escolhido |
| Média | Gerador de dados: em tabelas um-para-um ou de ligação dentro de um ciclo, a segunda rodada podia repetir uma chave, e o banco recusava a gravação | As combinações já usadas são guardadas |
| Baixa | `ENUM` e `SET` do MySQL e `NUMBER`, `BINARY_DOUBLE` e `BINARY_FLOAT` do Oracle eram classificados com o tipo errado ao abrir, filtrar e editar dados | Classificação corrigida |
| Baixa | Comparação de dados por ODBC classificava o comando pelo conector, e não pelo dialeto escolhido | Usa `DialectKey` |
| Baixa | Confiar duas vezes na configuração do Git no mesmo escopo lançava exceção do EF Core | O registro existente é atualizado |

**Os testes que falharam antes da correção:** leitores de importação, cancelamento pelo servidor, gerador, tipos, `CHECK` e esquema padrão, transferência em lote e configuração do Git. Os de arredondamento, valor ilegível, datas zero, `ENUM`/`NUMBER` e ODBC foram escritos junto com a correção e não rodaram contra o código antigo; o defeito foi confirmado por leitura.

**Testes acrescentados ou reforçados:**

- **Comparação e sincronização de dados** e **geração de dados** não tinham testes dos casos de uso com falha, cancelamento e resposta perdida. Agora têm arquivos próprios.
- **Banco local:** sincronizações, transferências em andamento, backups, tarefas, projetos, favoritos e marcadores não tinham teste do repositório contra um SQLite real. Agora têm, inclusive limpeza por idade e quantidade, exclusão da conexão e falha de gravação.
- **Transferência em lote:** cancelamento no meio da cópia, tabela nova com linhas de outra pessoa (nunca excluída) e pedidos inválidos.
- **Transferência de uma tabela:** tabela sobre ela mesma e destino grande demais para conferir as chaves.
- **Importação:** o mapeamento inválido tinha um só caso e passou a ter seis. O relatório é testado contra sobrescrever o arquivo importado e contra deixar arquivo parcial.
- **Asserção fraca:** o teste de CSV com UTF-8 inválido aceitava dois resultados diferentes. Agora exige um.

### O que foi verificado e não precisou de mudança

- **Testes sem asserção:** a busca achou nove. Seis conferem por função auxiliar ou pela própria operação (mover o arquivo depois de fechar a sessão, por exemplo). Dois são medições manuais. Um, `AnUnassignedRecordIsReported`, é da prova de conceito do depurador e só registra a resposta do servidor. O teste de alteração de tabela do Cassandra só confere que cada comando foi aceito, e não o estado final da tabela; os dois precisam de servidor e ficaram como estão.
- **Esperas fixas:** as que foram abertas dão tempo para algo que não deve acontecer, ou para um comando começar. Uma máquina lenta não as faz falhar, mas pode fazê-las deixar passar um defeito. As dos testes que exigem servidor não foram avaliadas uma a uma.
- **Limites de tempo:** os que protegem contra lentidão têm folga (3 a 60 segundos).
- **Desligados no código:** nenhum teste usa `Skip` fixo. Os pulados dependem de servidor ou de sistema.

### O que não foi solucionado e a solução possível

| Item | Por que ficou | Solução possível |
|---|---|---|
| Transferência cancelada em banco sem transação não diz quantas linhas ficaram | O resultado de cancelamento não leva relatório | Devolver o relatório parcial, como na importação |
| `BIGINT UNSIGNED` acima de 9.223.372.036.854.775.807 não pode ser editado | O valor é lido como inteiro com sinal; a edição é recusada, sem gravar errado | Tratar a coluna como decimal |
| A exportação grava o marcador `<tipo>` como texto, sem aviso | O aviso atual só cobre tipos desconhecidos | Contar esses valores nos avisos do relatório |
| Relatório de importação em XLSX para no limite de linhas do formato sem dizer | Só atinge arquivos com mais de 1.048.575 linhas | Avisar ou sugerir CSV |
| Número de linha no CSV conta registros, e não linhas físicas, quando há quebra de linha entre aspas | Mudar altera o relatório atual | Contar as quebras no leitor |
| JSON de uma só lista não tem limite de tamanho por registro | O arquivo tem limite geral, mas um registro enorme ocupa memória | Aplicar o limite do JSONL |
| `SessionManager.OpenAsync` não fecharia a sessão se a leitura das capacidades lançasse exceção | Hipótese: não foi visto um caso em que isso aconteça | Ler as capacidades antes de abrir |
| Códigos de erro sem teste próprio em permissões, catálogos, cópia de banco, Git, projetos, tarefas e SSH | O tempo foi para o que grava dados | Um caso negativo por código, começando por cópia de banco e permissões |

### O que não foi analisado

- `RelationalAdminBuilder`, a parte `Design` da geração de estrutura, o planejador da transferência em lote (só trechos), `CopyDatabaseUseCase` (só trechos) e o corpo do SQL Engine.
- Testes de tela, de Git, de projetos, de IA, do host auxiliar, do depurador, do mapa e do diagrama, além das buscas gerais.
- Testes de contrato e de integração que exigem servidor: foram pulados aqui. **Os efeitos das correções em bancos de servidor não foram exercitados**; o CI no Ubuntu cobre parte deles. Oracle e Db2 têm workflows próprios.

### Verificação

- `dotnet build MyDataAdministrator.sln -c Release`: 0 avisos e 0 erros.
- `dotnet format MyDataAdministrator.sln --verify-no-changes`: sem pendências.
- `dotnet test --solution MyDataAdministrator.sln -c Release`: 3.933 testes (206 novos nesta seção), 3.170 aprovados, 0 falhas e 763 pulados.

## 6. Desempenho e complexidade

### O que foi analisado e como

- **Buscas em `src/`:** assinaturas de eventos e temporizadores sem remoção, recursos não descartados, coleções estáticas ou de serviços únicos que só crescem, esperas síncronas, buscas lineares dentro de laços, consultas dentro de laços e cópias de textos grandes. Os candidatos foram lidos no contexto.
- **Tamanho de classes e métodos:** os maiores foram listados, e os três com ganho mais claro foram divididos.
- **Medição:** programas temporários, já removidos, rodaram o código antigo e o novo na mesma máquina (Windows, Release). Os tempos são o melhor de 3 a 5 repetições, exceto o mapa (mediana de 40 quadros) e a árvore (uma execução). Servem para comparar, não como garantia em outra máquina.

### O que foi encontrado e solucionado

**Vazamentos de memória**

| Achado | Correção | Evidência |
|---|---|---|
| Cada plano de execução mostrado ficava na memória até fechar o aplicativo: a lista de comparação de cada conexão guardava uma assinatura de evento dele | A lista guarda referências fracas | Teste novo, que falha no código antigo |
| Ao trocar de aba ou de página, o editor SQL é recriado, e o anterior ficava preso ao documento pela assinatura dos múltiplos cursores | A assinatura é removida quando o editor é liberado | Teste novo: com a correção desligada, 6 de 6 editores continuavam na memória; com ela, no máximo 1 |

**Tempo e memória**

| Achado | Correção | Antes | Depois |
|---|---|---|---|
| Atualizar os objetos de uma conexão sem esquemas redesenhava a árvore a cada objeto | A árvore é refeita uma vez, no fim | 3.000 tabelas: 245 ms e 4.504.504 alterações na árvore | 31 ms e 3 alterações |
| Abrir um esquema grande procurava cada objeto na lista inteira | A separação por tipo testa só o objeto | 10.000 objetos: 61 ms | 12 ms |
| A grade formatava todas as células, inclusive as fora da tela | A linha é formatada quando aparece | 10.000 × 20 células: 35 ms e 14 MB | 0,2 ms e 0,4 MB (o custo passa para as linhas exibidas) |
| Um texto enorme era tratado por inteiro para mostrar 500 caracteres | O texto é cortado antes | 20 textos de 5 milhões: 29 ms e 191 MB | 0,07 ms e 0,1 MB |
| `MapControl.Render` recriava todos os traçados a cada quadro | Ao arrastar, os traçados são reaproveitados e deslocados. Pontos fora da tela não são desenhados | 5.000 formas: 24 ms para montar o quadro | 7 ms |
| `Messages.Translate` testava todos os modelos de mensagem com expressão regular | Início e fim do texto são comparados antes; a expressão só é criada se for usada | 1.000 textos sem tradução: 72 ms | 7 ms |
| Ordenar tabelas por chave estrangeira recontava todas as chaves a cada passo | As pendências são contadas uma vez e descontadas | 2.000 tabelas em cadeia: 112 ms e 260 MB | 8 ms e 1,7 MB |

Também corrigidos, **sem medição**:

- `BatchTransferPlanner`: a busca linear na pilha (`stack.Contains`) virou consulta a um conjunto.
- `ListTablesUseCase`: a lista de tabelas era lida em páginas de 1.000, e cada página fazia o conector relacional reler o nível inteiro no servidor. A página passou a 10.001, o máximo do conector. Com 5.000 tabelas, eram até 6 leituras e agora é 1.
- Barra de status: a posição do cursor copiava todo o texto antes dele a cada mudança. Agora usa o índice de linhas do editor.
- Diagrama ER: a cada camada reordenada, as posições de todas as camadas eram regravadas. Agora só as da camada alterada.

**Classes e métodos longos**

| Arquivo | Antes | Depois |
|---|---|---|
| `BatchTransferPlanner.cs` | 1.144 linhas | 4 arquivos por assunto (estrutura, chaves, chaves estrangeiras e o fluxo), o maior com cerca de 350 |
| `CompareViewModel.cs` | 1.294 linhas | 860, mais `CompareViewModel.Copy.cs` e `CompareItems.cs` |
| `ImportDataUseCase.RunAsync` | cerca de 220 linhas, com funções internas que alteravam variáveis do método | O envio dos lotes e a contagem de erros viraram duas classes pequenas |

As duas primeiras divisões só moveram código, o que foi conferido linha a linha com o original. A terceira reorganizou a lógica e é coberta pelos testes de importação.

**Conferência de que o resultado não mudou:**

- **Ordem das tabelas:** algoritmo antigo e novo deram o mesmo resultado em 3.000 modelos aleatórios, com ciclos.
- **Mapa:** seis imagens comparadas ponto a ponto. Quatro são idênticas. Nas duas depois de arrastar, 39 pontos têm diferença leve (até 14 em 255) na suavização das bordas.

**Diferença visível, em caso raro:** num texto com quebra de linha só por `\r` (Mac antigo), a barra de status agora conta a linha como a margem do editor. Antes, ignorava essa quebra.

### O que foi verificado e não precisou de mudança

- Os temporizadores das telas param quando a tela sai, e as demais assinaturas de eventos encontradas têm remoção.
- Sessões, túneis, depuração e confirmações pendentes são retirados das listas ao terminar. O histórico de navegação esquece páginas fechadas, e os avisos têm limite.
- As tabelas locais que crescem têm limite e limpeza.
- Os leitores de esquema não fazem uma consulta por tabela.
- A cópia de listas na reprojeção do mapa ocorre no máximo 20 vezes (10.000 formas em lotes de 500), e a tela precisa de uma lista nova para se atualizar.

### O que não foi solucionado e a solução possível

| Item | Por que ficou | Solução possível |
|---|---|---|
| Pintura do mapa com muitas formas | Montar o quadro ficou mais rápido, mas o quadro completo, com pintura por software, só caiu de 48 para 42 ms | Não desenhar formas fora da tela e simplificar as menores que um pixel. Medir antes com placa de vídeo |
| Mapa ao mudar o zoom | Os traçados são refeitos a cada passo, para manter a precisão | Reaproveitar durante o gesto e refazer no fim |
| Árvore de conexões não virtualizada | A virtualização retinha sessões fechadas (decisão anterior) | Reavaliar numa versão nova do Avalonia |
| Rascunhos gravam o texto de todas as abas 2 s após uma alteração | Cada texto tem limite de 1 MiB; não foi medido | Gravar só as abas alteradas |
| `MetricChart` refaz as linhas ao passar o mouse | Até 20.000 pontos; não foi medido | Guardar os traçados, como no mapa |
| Uma consulta por item na busca de objetos e papéis do MongoDB e na segurança do CouchDB | Não foi vista uma consulta única equivalente | Consultas simultâneas com limite, medidas em servidor real |
| Um comando por linha na sincronização de dados | É intencional: cada comando confere que alterou exatamente uma linha | Agrupar só as inclusões |
| Classes com mais de 1.000 linhas: `SessionWorkspaceViewModel`, `ConnectionTreeViewModel`, `PrincipalViewModel`, `ShellViewModel`, `GitViewModel` e `GitClient` | Dividir sem outro motivo traria muita mudança e pouco ganho | Separar por assunto quando a função for alterada |
| Métodos de 155 a 175 linhas em transferência, sincronização, edição de conexão, cópia de banco e IA | São sequências de verificações de segurança, mais fáceis de conferir juntas | Extrair etapas junto com testes de cada uma |

### O que não foi analisado

- Consultas em servidores reais, com volume. Os comandos SQL dos catálogos foram lidos, não medidos.
- Uso prolongado do aplicativo com um analisador de memória. Os vazamentos foram procurados por leitura.
- Tempo de abertura do aplicativo e desempenho no Linux.

### Verificação

- `dotnet build MyDataAdministrator.sln -c Release`: 0 avisos e 0 erros.
- `dotnet format MyDataAdministrator.sln --verify-no-changes`: sem pendências.
- `dotnet test --solution MyDataAdministrator.sln -c Release`: 3.942 testes (9 novos nesta seção), 3.179 aprovados, 0 falhas e 763 pulados, que dependem de servidor ou de sistema.

## 7. Consistência e duplicação

### O que foi analisado e como

- **Duplicação:** todo o `src/` e os auxiliares de `tests/`, com um detector próprio (script temporário, fora do repositório) que ignora `obj`, `bin` e migrations. Ele procura métodos com o mesmo corpo, métodos iguais com nomes e textos trocados e trechos repetidos de 70 símbolos ou mais. Os grupos relevantes foram lidos no código antes de unificar, para separar o que é igual do que só parece igual.
- **Convenções do `CLAUDE.md`:** busca por `async void` fora de eventos, relógio direto, `CommitAsync` sem `SessionTransactions`, uso de `ConnectorId.Value` como dialeto, `Error.Message` sem tradução, sufixo `Async`, localização de serviços, espera síncrona e `Console`. As regras de camadas são conferidas pelos testes de arquitetura.

| Medida | Antes | Depois |
|---|---|---|
| Grupos de métodos idênticos em `src/` | 54 | 43 |
| Grupos iguais com nomes trocados em `src/` | 12 | 8 |
| Pares de trechos repetidos em `src/` | 235 | 164 |
| Grupos de métodos idênticos em `tests/` | 64 | 59 |

Boa parte do que sobrou são métodos de uma a três linhas.

### O que foi encontrado e solucionado

**Casos de uso (`Application`)**

| Repetição | Implementação única |
|---|---|
| Registro de auditoria de operação bloqueada, em 15 casos de uso | `AuditRecorder.RecordBlockedAsync` |
| Texto canônico do hash de confirmação, em 8 | `TextHash.AppendField`, com teste do formato |
| Início de operação em duas sessões (origem e destino), em 5 | `SessionPairOperation` |
| Validação de uma conexão nova, em criar e testar | `ConnectionRequestValidation` |
| Remoção de senhas sem uso no cofre, em 5 | `SecretCleanup` (cada caso mantém sua mensagem de log) |
| Leitura de preferência com valor padrão, em 5 classes | `GetOrNullAsync` |
| Exclusão de arquivo temporário, em 4 | `AtomicFile.TryDelete` |
| Comando só de leitura e sem parâmetros | `DatabaseCommand.Read` |
| Parênteses externos de expressões, no SQL Server e na comparação de esquemas | `SqlParentheses` |
| Cópia da lista só para achar uma posição, em 3 pontos | `IndexOf` para `IReadOnlyList` |

**Conectores**

| Repetição | Implementação única |
|---|---|
| Cliente HTTP com TLS, proxy e autenticação (CouchDB e Couchbase) | `ServerHttpClient`; cada um mantém seu tempo limite |
| Leitura dos identificadores do explorador, 10 cópias em 6 conectores | `ObjectPath` |
| Campos alterados de um documento, em 4 conectores | `JsonText.Changes` |
| Montagem do envelope JSON, em 5 pontos | `JsonText.WriteObject` |
| Coluna desconhecida em filtro ou ordenação, em 6 | `DataPageQuery.NamesUnknownColumn` |
| Capacidades iguais nos manifestos | `RelationalCapabilities` e `ReadOnlyCapabilities.Unsupported` |
| Índices, restrições e gatilhos de uma tabela, em 5 conectores relacionais | `RelationalMetadataProvider.LoadTablePartsAsync` |
| Pastas de índices e gatilhos, em 6 | Tratadas na classe base |
| Coluna do esquema com o tipo portátil, em 8 leitores | `SchemaTypes.Column` |
| Desfazer a transação de proteção (Db2, Firebird e Oracle) | `AdoNetQueryExecutor.RollbackGuardAsync` |
| Número e texto anuláveis do catálogo | `CatalogValue` |
| Aspas em identificadores, em 8 arquivos | `SqlIdentifier`, que já existia |

**Telas e testes**

- Mensagem de estado de 4 páginas (Comparar, Modelo, Sessões e Transferir): `StatusPageViewModel`.
- Testes: `RepositoryFolder` (5 cópias), `LocalDatabaseTestBase` (6 classes) e `TestColumns` (7 classes).

**Convenções**

- A administração, a sincronização de esquema e a transferência em lote classificavam o SQL pelo identificador do conector, e não por `DialectKey`. Foi corrigido. Hoje não muda nada na prática: os dois só diferem no ODBC, que não oferece essas funções.
- Dois métodos assíncronos sem o sufixo `Async` foram renomeados.
- O leitor de textos do teste de traduções se perdia com aspas dentro de um trecho interpolado e só funcionava por coincidência. Foi corrigido no próprio teste, que continua exigindo correspondência exata e não achou texto sem tradução.

**Diferença sem efeito no resultado:** no MySQL e no Firebird, ao abrir uma tabela no explorador, a consulta de chaves estrangeiras passou a rodar antes da de gatilhos. A lista mostrada é a mesma.

### O que não foi solucionado e a solução possível

| Item | Por que ficou | Solução possível |
|---|---|---|
| Regras de permissão, SQL de catálogo e bloqueio de somente leitura por banco | Parecem iguais, mas pertencem a cada banco e mudam em separado | Manter separados |
| Aspas do Oracle | A regra é diferente: não há escape | Manter |
| Escolha do que carregar por tipo de nó em PostgreSQL, Oracle e Db2 | As consultas e os níveis são diferentes | Tabela de consultas por tipo, se surgir outro conector parecido |
| Agrupamento das chaves nos leitores de esquema | Cada catálogo entrega as linhas num formato | Formato intermediário comum, com teste em servidor real |
| Encerramento das duas formas de depuração do PostgreSQL | Depende do estado interno de cada uma | Classe base, junto com os testes de `debugger.yml` |
| Erros HTTP de CouchDB e Couchbase | Códigos e mensagens próprios | Manter |
| `TestAsync` de CouchDB e MongoDB e `Compare` dos editores de documentos | Poucas linhas, com tipos diferentes | Classe base, se entrar outro conector de documentos |
| Paginação das telas de Auditoria e Histórico | Textos e filtros diferentes | Base comum de lista paginada |
| Mensagem de estado em Transferir em lote e Comparar dados | Não são páginas, e uma aceita mensagem vazia | Levar a mensagem para um componente |
| Arraste e zoom do diagrama e da imagem | O cálculo já é único (`PanZoom`); repetem-se os eventos | Comportamento anexado do Avalonia |
| Gravação do relatório de operação, em 3 telas | Cada uma monta dados diferentes | Extrair quando houver uma quarta |
| `DateTime.Now` e `DateTimeOffset.UtcNow` em 3 telas | Usados para exibir ou nomear arquivos; não afetam dados gravados | Injetar `TimeProvider` |
| Auxiliares dos testes de integração por servidor | Cada um prepara seu banco | Unir quando mudarem |

### O que não foi analisado

- Repetição em arquivos de tela (`.axaml`), traduções, scripts e workflows.
- As mudanças nos conectores de servidor não rodaram contra servidores reais nesta máquina: esses testes ficaram entre os pulados e devem ser conferidos no CI.

### Verificação

- `dotnet build MyDataAdministrator.sln -c Release`: 0 avisos e 0 erros.
- `dotnet format MyDataAdministrator.sln --verify-no-changes`: sem pendências.
- `dotnet test --solution MyDataAdministrator.sln -c Release`: 3.959 testes (17 novos nesta seção), 3.196 aprovados, 0 falhas e 763 pulados, que dependem de servidor ou de sistema.

## 8. Dados sensíveis e licenças

### O que foi analisado e como

- **Segredos.** Um script temporário leu os 468 commits e os 7.711 arquivos guardados no Git (todas as versões, inclusive 204 que nenhum branch alcança), com 11 padrões de credencial: chave privada, AWS, GitHub, OpenAI/Anthropic, Google, Slack, Stripe, JWT, NuGet, Azure e senha em endereço. Outra busca procurou senhas e tokens escritos no código, e uma terceira imitou a regra genérica do gitleaks. O gitleaks não está instalado nesta máquina e não foi baixado; no GitHub, as quatro execuções mais recentes do workflow passaram, todas em branches do Dependabot.
- **Dados pessoais.** E-mails, usuário do Windows, caminhos de pastas de usuário, CPF, telefones, IPs internos e domínios em código, documentos, testes e workflows; autores e mensagens dos commits; metadados das 27 imagens versionadas. As 27 capturas do manual em pt-BR, que não são versionadas, foram vistas uma a uma; as dos outros idiomas, não.
- **`Apoio/`.** Só se conferiu se está no Git. Nenhum arquivo de credenciais foi aberto.
- **Licenças.** Os 87 arquivos de lock (214 combinações de pacote e versão) contra o `.nuspec` de cada pacote; os textos que o build copia para `licenses/`; `THIRD-PARTY-NOTICES.md`; gramáticas do TextMateSharp; pacotes npm da prova de conceito; ícones, logotipos, fonte e mapa; e o que o CI e o aplicativo baixam.

### O que foi encontrado

**Segredos: nenhum real, nem no código nem no histórico.** Não há o que trocar.

- Os valores com formato de credencial estão em testes e são fictícios: tokens de exemplo do GitHub, OpenAI e Anthropic em `RedactionTests.cs`, `GitHubApiClientTests.cs` e `GitHostingUseCasesTests.cs`, e senhas em endereços nos testes de Git, IA, publicação e logs.
- O workflow do Oracle tinha uma senha fixa (`oracle.yml`, desde o commit `79acda3`). Ela só valia para um container criado e descartado na própria execução; por isso, continuar no histórico não exige troca. As dos outros bancos já eram sorteadas a cada execução e ocultadas nos logs.
- `Apoio/` não está versionada, nunca esteve no histórico e é coberta pelo `.gitignore`.

**Dados pessoais: só os que o autor publica.**

- Nome, LinkedIn e GitHub do autor na janela Sobre, e a conta do GitHub em arquivos do repositório. Os commits usam o e-mail privado do GitHub.
- Nenhum caminho de usuário, CPF, telefone ou servidor real. Os e-mails, IPs e servidores dos testes são de exemplo.
- As imagens versionadas não têm metadados, e as capturas mostram só dados fictícios, sem caminhos da máquina.

**Licenças: nenhum pacote GPL, LGPL ou AGPL.**

| Licença | Onde | Situação |
|---|---|---|
| MIT, Apache 2.0, BSD-3-Clause e PostgreSQL | Quase todos os pacotes | Compatíveis |
| IDPL (derivada da MPL) | Driver do Firebird | Compatível com o uso sem modificação; texto e origem incluídos |
| SIL OFL 1.1 | Fonte Inter | Compatível; texto incluído |
| Termos da Oracle (não OSI) | Driver do Oracle | Aprovados pelo responsável em 22/12/2026 (ADR-MDA-002) |
| Termos da Microsoft (não OSI) | `Microsoft.Data.SqlClient.SNI.runtime` | Aprovados em 22/12/2026, com uma condição para o instalador |
| MIT, Apache 2.0, BSD e licenças permissivas do TextMate | Gramáticas do editor | Compatíveis |
| Domínio público | Mapa (Natural Earth) e SQLite | Sem restrição |
| Marcas de terceiros | Logotipos dos bancos | Ver pendências |
| GPL 2.0 | MySQL e MariaDB, baixados pelo usuário na página Backup | Não são distribuídos com o aplicativo; a licença aparece antes do download |

O `NetArchTest.Rules`, usado só nos testes, não declara licença no pacote.

### O que foi solucionado

| Achado | Correção |
|---|---|
| Senha fixa do container do Oracle no CI | Passou a ser sorteada e ocultada, como nos outros bancos. **O workflow alterado ainda não rodou** |
| Os avisos de terceiros do `System.Data.Odbc` não iam para `licenses/`, porque o pacote só existe no host auxiliar | O build do Desktop passou a copiá-los. Teste novo confere esse pacote e os do Oracle, da Microsoft (SNI) e do Firebird |
| O ADR-MDA-032, o índice de ADRs e `docs/connectors/oracle.md` diziam que a licença do Oracle ainda pedia revisão ou citavam os termos errados (FUTC) | Textos alinhados à aprovação já registrada no ADR-MDA-002 |

Nenhum pacote mudou, nenhuma licença foi aceita e o histórico não foi reescrito.

### O que não foi solucionado e a solução possível

| Item | Por que ficou | Solução possível |
|---|---|---|
| Logotipos dos bancos | O responsável decidiu usá-los em 22/12/2026, mas várias marcas exigem permissão (`docs/ui/Logotipos-dos-bancos.md`) | Antes da versão pública, pedir permissão ou usar ícones próprios |
| Termos da Microsoft (SNI) no instalador | O instalador é da Fase 9, não iniciada | Incluir termos ao usuário final que protejam o componente, como o ADR-MDA-002 pede |
| Imagens do CI com termos próprios: SQL Server (o script já envia `ACCEPT_EULA=Y`), Oracle Free e emulador do Cosmos DB | Servem só aos testes e não são distribuídas, mas o aceite cabe ao responsável. O Db2 já depende de uma variável que só ele cria | Confirmar o aceite ou usar uma variável, como no Db2 |
| `NetArchTest.Rules` sem licença no pacote | Só é usado nos testes; o repositório do autor não foi consultado | Conferir a licença no repositório |
| Caminho da pasta do projeto dentro das DLLs compiladas nesta máquina | O caminho não tem o nome do usuário. Com `CI=true`, o projeto já liga a opção do .NET que o normaliza | Gerar as versões públicas só no CI |
| Possível alarme falso do gitleaks em `CredentialSourceTests.cs`, linha 62 (commit `cf78289`) | É um nome de servidor fictício, mas parece uma chave para a regra genérica. Só o CI confirma | Se o CI acusar, incluir a linha em `.gitleaksignore` |
| O `CLAUDE.md` ainda diz que a licença do Oracle pede revisão | É o arquivo de instruções do projeto e não foi alterado | O responsável atualiza a frase |

### O que não foi analisado

- O conteúdo de `Apoio/` e de outros arquivos fora do Git.
- O código-fonte dos pacotes: vale a licença que cada um declara. Esta análise não é um parecer jurídico.

### Verificação

- `dotnet build MyDataAdministrator.sln -c Release`: 0 avisos e 0 erros.
- `dotnet format MyDataAdministrator.sln --verify-no-changes`: sem pendências.
- `dotnet test --solution MyDataAdministrator.sln -c Release`: 3.963 testes (4 novos nesta seção), 3.200 aprovados, 0 falhas e 763 pulados.

## O que não foi solucionado e possíveis soluções

Reúne as pendências das seções 1 a 8. O número entre parênteses indica a seção, que traz o motivo completo. Itens que uma etapa posterior resolveu não aparecem.

### Decisões do responsável

| Item | Solução possível |
|---|---|
| Logotipos dos bancos sem permissão clara (8) | Pedir permissão ou usar ícones próprios, antes da versão pública |
| Termos da Microsoft (SNI) no instalador (8) | Incluir os termos na Fase 9 |
| Termos das imagens de SQL Server, Oracle e Cosmos DB no CI (8) | Confirmar o aceite ou usar uma variável, como no Db2 |
| `CLAUDE.md` desatualizado sobre a licença do Oracle (8) | Atualizar a frase |
| Tabelas do agendamento removido no banco local (1) | Migration que as exclua, se aceitar perder os dados |
| Campos preenchidos que nenhuma tela mostra (1) | Mostrar ou remover; os do monitoramento (`Origin`, `Granularity` e `CollectedAtUtc`) o ADR-MDA-042 pede para mostrar |
| Contratos do DADS sem uso (1) | Decidir por ADR se são usados ou saem |
| Identificadores e datas de alguns registros, sem uso (1) | Remover quando o contrato for revisto |
| Banco local sem criptografia (4) | Criptografia de disco ou SQLCipher, por novo ADR |
| `host.sha256` ao lado do executável (4) | Assinar os binários, o que exige um certificado |
| Pastas vazias da estrutura do DADS (1) | Rever no fim da Fase 9 |

### Dependências e CI

| Item | Solução possível |
|---|---|
| Versões principais (.NET 11, EF Core 11, Npgsql 11, SqlClient 8, MySqlConnector 3 e outras) (3) | Migração própria; Npgsql, SqlClient e MySqlConnector podem ir em PRs separados |
| PRs 89, 90, 91, 92 e 94 do Dependabot (3) | Fechar ou manter até a migração; ignorar versões principais no `dependabot.yml` |
| Avisos do `SharpCompress` corrigidos só na versão beta (3) | Atualizar quando a 0.51 estável sair |
| Pacotes transitivos com versão mais nova (3) | Atualizar junto com o pacote principal |
| `ServerCompatibilityMode` obsoleto no DuckDB remoto (3) | Rever na migração para o Npgsql 11 |
| `debugger.yml` sem PostgreSQL 18 e 19 (3) | Acrescentar as duas e avaliar a retirada de 13 e 14 |
| Imagens do CI por tag (3 e 4) | Fixar por digest num PR próprio |
| Pacote do MySQL conferido por MD5 (3 e 4) | Conferir a assinatura GPG e fixar o SHA-256 |
| `stream_options` no Gemini (3) | Confirmar com uma chave real |
| `NetArchTest.Rules` sem licença no pacote (8) | Conferir no repositório do autor |
| Possível alarme falso do gitleaks (8) | Incluir em `.gitleaksignore`, se o CI acusar |
| Caminho da pasta nas DLLs locais (8) | Gerar as versões públicas só no CI |

### Segurança e dados

| Item | Solução possível |
|---|---|
| Efeitos escondidos em funções do banco e SQL dinâmico (4) | Usar um usuário do banco só com leitura |
| Revogação de certificado em PostgreSQL, SQL Server, Db2 e MySQL sem túnel (4) | Opção por conexão |
| Transferência cancelada em banco sem transação não diz quantas linhas ficaram (5) | Devolver o relatório parcial |
| `BIGINT UNSIGNED` muito grande não pode ser editado (5) | Tratar a coluna como decimal |
| Exportação grava o marcador `<tipo>` sem aviso (5) | Contar esses valores nos avisos do relatório |
| Relatório de importação em XLSX para no limite de linhas (5) | Avisar ou sugerir CSV |
| Número de linha do CSV conta registros (5) | Contar as quebras de linha no leitor |
| JSON de uma só lista sem limite por registro (5) | Aplicar o limite do JSONL |
| `SessionManager.OpenAsync` poderia não fechar a sessão numa exceção (hipótese) (5) | Ler as capacidades antes de abrir |
| Códigos de erro sem teste próprio (5) | Um caso negativo por código, começando por cópia de banco e permissões |

### Desempenho

| Item | Solução possível |
|---|---|
| Pintura do mapa com muitas formas (6) | Não desenhar o que está fora da tela e simplificar formas minúsculas |
| Mapa ao mudar o zoom (6) | Reaproveitar os traçados durante o gesto |
| Árvore de conexões não virtualizada (6) | Reavaliar numa versão nova do Avalonia |
| Rascunhos gravam todas as abas (6) | Gravar só as alteradas |
| `MetricChart` refaz as linhas ao passar o mouse (6) | Guardar os traçados |
| Uma consulta por item no MongoDB e no CouchDB (6) | Consultas simultâneas com limite |
| Um comando por linha na sincronização de dados (6) | Agrupar só as inclusões |
| Cópia de cada linha no `RowPipeline` (2) | Rever o contrato, se uma medição justificar |
| Um `Lorem` por valor no gerador de dados (2) | Versionar a semente e reaproveitar |

### Organização do código

| Item | Solução possível |
|---|---|
| Seis classes com mais de 1.000 linhas (6) | Separar por assunto quando a função for alterada |
| Métodos de 155 a 175 linhas (6) | Extrair etapas, com testes |
| Avisos CA1822 (2) | Avaliar um a um, se a regra for ligada |
| Avisos de descarte (CA2000, CA2213 e CA2025) não conferidos por inteiro (2) | Conferir um a um |
| Escolha do que carregar por tipo de nó (7) | Tabela de consultas, se surgir outro conector parecido |
| Agrupamento das chaves nos leitores de esquema (7) | Formato intermediário, com teste em servidor real |
| Encerramento das duas formas de depuração (7) | Classe base, junto com os testes de `debugger.yml` |
| `TestAsync` e `Compare` dos conectores de documentos (7) | Classe base, se entrar outro conector |
| Paginação de Auditoria e Histórico (7) | Base comum de lista paginada |
| Mensagem de estado em Transferir em lote e Comparar dados (7) | Componente próprio |
| Eventos de arraste e zoom (7) | Comportamento anexado do Avalonia |
| Gravação do relatório de operação em 3 telas (7) | Extrair quando houver uma quarta |
| Relógio direto em 3 telas (7) | Injetar `TimeProvider` |
| Auxiliares dos testes por servidor (7) | Unir quando mudarem |

### O que foi mantido de propósito

- Itens usados só por testes e `poc/` (1).
- Leituras síncronas do que já está na memória, avisos CA1863, CA1859, CA1826 e CA1861 e a leitura de comentários no `SqlLexer` (2).
- Regras próprias de cada banco, aspas do Oracle e erros HTTP de CouchDB e Couchbase (7).

### O que falta verificar

- **Servidores reais.** 763 testes foram pulados aqui, a maioria por depender de um servidor. O CI no Ubuntu cobre parte deles; Oracle, Db2 e o depurador têm workflows próprios (3 a 7).
- **Workflow do Oracle**, alterado na seção 8: roda no próximo PR (8).
- **Serviços externos.** Não houve chamada autenticada ao GitHub, aos provedores de IA nem às nuvens (3 e 4).
- **Linux.** O teste da permissão do banco local só roda lá (4), e o desempenho não foi medido (6).
- **Uso prolongado** com um analisador de memória (6).
- **Áreas não analisadas:** estão no fim das seções, quando houver.

## Correção depois do CI

No primeiro CI do PR 108, os jobs de Ubuntu e Windows estouraram 30 minutos sem nenhuma falha de teste: o `UI.Smoke` travava. A sessão headless do Avalonia completa o `Dispatch` na própria thread, o xUnit podia começar ali o teste seguinte, e os testes de `MultiCaretTests` bloqueavam essa thread com `GetAwaiter().GetResult()`, à espera de uma fila que só ela esvaziaria. Eles passaram a ser assíncronos. Regra para novos testes de tela: nunca bloquear esperando o `Dispatch`.

# Revisão de código (27/12/2026)

Revisão feita pelo Claude Opus 5.6 sobre a branch `feature/revisao-de-codigo` (base `71108b0`), seguindo os nove passos pedidos pelo responsável. As correções estão no mesmo conjunto de alterações deste relatório.

## Resumo

Foram corrigidos 17 problemas: 1 de gravidade alta, 8 de média e 8 de baixa. A tabela da seção 4 traz os detalhes.

| # | Passo | Resultado principal |
|---|---|---|
| 1 | Código sem uso | 15 textos da interface removidos; nenhum outro código morto confirmado |
| 2 | Otimização | Procura de senhas antes de publicar em tempo linear; conteúdo publicado deixa de ser duplicado na memória |
| 3 | Dependências | Nenhum pacote obsoleto ou vulnerável; versões novas só relatadas |
| 4 | Segurança e estado | Gravação fora da transação manual, ação do Git no projeto errado e log sem máscara corrigidos |
| 5 | Testes | Casos novos para a maior parte das correções; uma falha intermitente de teste tratada |
| 6 | Desempenho | Expressões de custo quadrático trocadas; pontos a medir relatados |
| 7 | Consistência | Quatro cópias da mesma função unificadas, o que corrigiu nomes escapados na confirmação |
| 8 | Dados e licenças | Nenhum segredo real nem dado pessoal encontrado; nenhuma licença copyleft na lista de terceiros |

## Alcance e limites

O código de produção tem cerca de 135 mil linhas de C#. **Ele não foi lido linha a linha.** As buscas automáticas (código sem uso, API obsoleta, segredos, chamadas perigosas) cobriram o repositório.

**Lido por inteiro:**
- `Application`: transação manual, `ExecuteQueryUseCase`, GitHub, Git, projetos, edição de dados, edição de documentos e chaves, importação, catálogo, controle de acesso, comparação e sincronização de dados, transferência em lote, cópia de tabela, busca em dados e criação de banco local.
- `Infrastructure`: Git, GitHub, processos, projetos, programas externos, log e cofres do Windows e do Linux.
- `Engines`: sessões, segurança, detector de credenciais, comparador de linhas, leitores de CSV e XLSX, escritor de CSV e a parte HTTP da IA.
- `Connectors`: base relacional (sessão, provedor, executor, administração, leitura e edição), executor do SQL Server, provedor do PostgreSQL, edição no Redis e no MongoDB e o canal do processo auxiliar do Db2.
- `Presentation`: página do Git, painel de projetos (a maior parte), página do GitHub e prévia de conteúdo.

**Lido por amostra:** assistente de IA (o envio e o consentimento, não a montagem completa do contexto), repositórios do banco local, abertura de conexão no MySQL, Oracle, Firebird e Cosmos DB, e HTTP do CouchDB e do Couchbase.

**Só por busca:**
- gerador de dados, modelagem, planejador de transferência e agrupamento;
- leitores de metadados e de esquema de cada banco, Cassandra e DynamoDB;
- adaptadores da Anthropic, da OpenAI e do Ollama;
- a maior parte das telas, dos controles e do XAML;
- os testes, lidos apenas onde foram alterados.

**Não executado:** só SQLite, DuckDB embutido e SQL Server LocalDB rodaram aqui. Os outros servidores dependem do CI. Db2, GitHub e os provedores de IA continuam sem teste contra o serviço real. O aplicativo não foi usado manualmente, e nada rodou no Linux.

É uma revisão feita por IA. Não substitui revisão humana nem auditoria de segurança.

## 1. Código sem uso

**Analisado:** identificadores citados uma única vez no repositório, incluindo XAML, reflexão, injeção de dependência e testes.

**Resolvido:** 15 textos removidos de `Strings.cs`, `Strings.resx` e `Strings.en.resx`: `ImportSkip`, `ImportAllOrNothing`, `ImportNoTransaction`, `CatalogRefresh`, `EditColumns`, `EditKeys`, `EditForeignKeys`, `EditReferences`, `EditIndexes`, `EditTriggers`, `CompareCopyStop`, `QueriesPlanTruncated`, `SecurityObjectHint`, `ProjectCreate` e `ProjectRemove`.

**Mantido de propósito:**
- os textos `Search*`, que o AvaloniaEdit procura pelo nome;
- membros usados só por testes, como `HostProcessId`, `IsApplied` e `FlushDraftsAsync`.

**Limite do método:** um membro morto com o mesmo nome de outro em uso não aparece nessa busca.

## 2. Otimização

- **`PublicationScanner.cs:27`:** três expressões podiam ter custo quadrático em linhas longas. Agora usam o modo sem retrocesso do .NET, de tempo linear.
- **`GitProject.cs` (`Lines`):** o texto da diferença era copiado de novo para o cálculo do hash. O hash já cobria o texto inteiro.

Não houve medição antes e depois.

## 3. Dependências e APIs

**Analisado:** `dotnet list package` com `--deprecated`, `--vulnerable --include-transitive` e `--outdated`, nos 85 projetos da solução; restauração travada; supressões de aviso.

**Encontrado:** nenhum pacote obsoleto e nenhum com vulnerabilidade conhecida. A compilação passa com avisos tratados como erros.

**Em aberto, uma atualização por PR e com o CI:**

| Pacote | Atual | Mais recente | Observação |
|---|---|---|---|
| `MongoDB.Driver` | 3.5.0 | 3.14.2 | Precisa de servidor para validar |
| `SharpCompress` | 0.48.0 | 0.50.12 | Validar junto com o MongoDB |
| `Npgsql` | 10.0.4 | 11.0.0 | Versão maior |
| `MySqlConnector` | 2.6.2 | 3.1.0 | Versão maior |
| `Microsoft.Data.SqlClient` | 7.1.2 | 8.0.0 | Versão maior |
| EF Core, `Microsoft.Data.Sqlite` e `Microsoft.Extensions.*` | 10.x | 11.x | Versão maior; o projeto fixa o .NET 10 |
| `Serilog.Extensions.Hosting` | 10.0.0 | 11.0.1 | Versão maior |

A API obsoleta `ServerCompatibilityMode` continua em uso em `DuckDbConnectionFactory.cs:50`, com a justificativa no código. A alternativa exige uma fonte de dados por conexão.

## 4. Segurança, permissões e estado

### Corrigido

| Gravidade | Onde | Problema | Correção |
|---|---|---|---|
| Alta | `ExecuteQueryUseCase.cs` | Se o servidor encerrava a transação manual, as instruções seguintes do script rodavam e eram gravadas na hora, sem poder desfazer | Antes de cada instrução, a perda é detectada; a execução para com `session.transaction_lost` |
| Média | `ExecuteQueryUseCase.cs:305` | Depois de um cancelamento, a tela podia continuar mostrando uma transação que já não existia | O cancelamento também confere o estado da transação |
| Média | `ExecuteQueryUseCase.cs:368` | O aviso de confirmação implícita não aparecia quando a pendência era criada pelo próprio script | O script é percorrido instrução por instrução |
| Média | `GitViewModel.cs:535` e `:622` | Trocar de projeto com a página do Git aberta deixava na tela os arquivos do anterior. "Descartar", "Restaurar" ou "Excluir branch" agia no projeto novo e podia apagar um arquivo de mesmo caminho | A ação só vale para o projeto mostrado; a troca atualiza a página e descarta a pergunta pendente |
| Média | `ImportDataUseCase.cs` (importação parcial) | Cancelar entre a inserção e a confirmação de um lote deixava a transação aberta na sessão | A transação do lote é desfeita |
| Média | `SensitiveDataRedactor.cs:24` | Se a máscara de dados sensíveis passava do tempo limite, o evento podia ir para o log sem máscara | O texto inteiro vira `***` |
| Média | `RelationalEditBuilder.cs:89` | A conferência de concorrência comparava tipos que o banco não compara (`text` no SQL Server, `money` no PostgreSQL, `LONG` no Oracle), e a gravação falhava | Esses tipos ficam fora da comparação (`IDataEditProvider.CanCompare`) |
| Média | `GitParsers.cs:66` | Um commit com data inválida impedia a leitura de todo o histórico | A data inválida vira 01/01/1970 |
| Média | `PublicationScanner.cs:27` | Uma linha preparada podia travar a verificação antes do commit ou do envio | Tempo linear (seção 2) |
| Baixa | `GitViewModel.cs:415` | Uma diferença lenta podia substituir a do arquivo escolhido depois | Só a última escolha é mostrada |
| Baixa | `GitClient.cs:790` | Falha de leitura ao procurar repositórios internos gerava exceção | Vira `project.io_failed`, e a operação não segue |
| Baixa | `GitBranchUseCases.cs` e clone em `GitClient.cs` | Falha de disco sem tratamento ao marcar conflito como resolvido e ao criar a pasta do clone | Viram erro comum, com mensagem |
| Baixa | `HostedRepositoryUseCases.cs:25` | O nome aceitava uma quebra de linha no fim e recusava `_` no dono | Validação do texto inteiro; `_` aceito |
| Baixa | `HostedRepositoryUseCases.cs` | Um cancelamento no GitHub era auditado como falha | Auditado como cancelado |
| Baixa | `AccessControlUseCases.cs:113` | Uma falha em usuários e permissões podia ser auditada como cancelamento | Auditada como falha, com o código |
| Baixa | `HostServer.cs` (Db2) | Cancelar no instante em que o comando terminava podia derrubar o processo auxiliar | O caso é ignorado |
| Baixa | `ObjectNames.cs` | Na edição e na importação, a confirmação mostrava o nome escapado (`Meu%20Pedido`) | Mostra o nome real |

### Conferido por leitura, sem falha encontrada

- O token de confirmação é de uso único e ligado à sessão e ao conteúdo.
- Perfis somente leitura bloqueiam edição, importação, sincronização, catálogo, permissões e edição de documentos e chaves.
- Os cofres do Windows e do Linux não passam o segredo em argumento. O `secret-tool` só é procurado em pastas absolutas do `PATH`.
- O envio à IA confere consentimento, endereço, limite e o hash do texto mostrado. O servidor local só aceita endereço desta máquina.
- A aceitação de qualquer certificado no Cosmos DB só vale para endereço local.
- O log do GitHub e a auditoria não levam token nem nome de repositório.

### Em aberto

- **Mensagem do commit:** não passa pela procura de senhas antes do envio. Solução: incluir as mensagens dos commits a enviar no `PublicationScanner`.
- **Diferenças acima de 50 MB:** são verificadas só em parte. Solução: verificar arquivo por arquivo.
- **Alteração no GitHub com tempo esgotado:** o resultado é desconhecido, mas a mensagem parece falha. Solução: um código próprio, como `transaction.commit_unknown`.
- **Exceção não tratada na tela:** não há tratador global, e ela encerra o aplicativo. Solução: registrar, avisar e oferecer salvar os rascunhos. Exige decidir em quais casos continuar é seguro.
- **Pergunta do clone substituída:** se outra pergunta tomar o lugar dela, a pasta temporária fica no disco. Solução: apagar a pasta antes de mostrar a nova pergunta.
- **DuckDB em servidor:** sem "Exigir TLS", aceita conexão sem cifra. Já registrado em 23/12.
- **Pacote do MySQL para backup:** o fabricante só publica MD5. O endereço HTTPS e o tamanho também são fixos.
- **Demais pendências de 23/12:** senha enviada ao testar uma conexão com endereço alterado, mesmo banco por dois perfis e revogação de CA própria. Não foram reavaliadas.

## 5. Testes e casos de borda

**Casos novos:**
- transação perdida no meio do script, cancelamento e confirmação implícita (`ManualTransactionTests`);
- importação cancelada antes da confirmação do lote (`DataImportTests`);
- página do Git com troca de projeto e diferença lenta (`GitViewModelTests`);
- publicação, nomes do GitHub, tipos não comparáveis, máscara do log e nomes de objetos;
- data inválida e pasta removida, com o Git real (`DesktopCompositionTests.GitHostile.cs`).

**Falha intermitente:** na primeira execução completa, `MetricSamplePersistenceTests.Samples_AreRemovedWithTheirConnection` falhou ao apagar a pasta temporária, porque o Windows ainda segurava um arquivo do SQLite. O projeto passou em três repetições seguidas. A limpeza agora tenta de novo por até dois segundos (`TestFolder.cs`). A causa exata do bloqueio não foi determinada.

**Sem teste próprio:** a correção do `HostServer`, a auditoria de permissões e as falhas de disco no clone e na resolução de conflito.

**Em aberto:** não há medição de cobertura.

## 6. Desempenho e complexidade

- **Git:** cada comando percorre a pasta inteira do projeto à procura de repositórios internos (`GitClient.cs:803`). Em projetos muito grandes isso pode pesar. Solução: guardar o resultado por alguns segundos, depois de medir. Não foi alterado porque é uma proteção.
- **Db2:** uma linha acima de 8 MiB encerra a sessão. Solução: dividir a linha em partes ou devolver um erro que preserve a sessão.
- **Comparação de dados:** números aproximados menores que 10⁻²⁸ são tratados como zero e podem aparecer como iguais (`RowComparer.cs`, `Number`). Solução: comparar `double` pelo valor exato quando os dois lados forem `double`.
- **Plano de execução enviado à IA:** o corte em 5.000 linhas não é avisado (`QueryAnalysisUseCases.cs:84`). Solução: mostrar o aviso na prévia do envio.
- **Arquivos grandes:** `CompareViewModel`, `SessionWorkspaceViewModel`, `TableDesignerViewModel` e `TableBrowserViewModel.Editing`. Dividir em PRs próprios.

## 7. Consistência

**Resolvido:** quatro cópias da função que transforma o identificador em nome foram unificadas em `Application/Common/ObjectNames.cs`. Duas delas não desfaziam o escape.

**Em aberto:**
- o hash do que foi confirmado é montado de forma parecida em vários casos de uso. Unificar muda o conteúdo confirmado e pede cuidado;
- a abertura de documento e a de chave na edição são quase iguais;
- o início das operações com sessão (localizar, registrar e ligar o cancelamento) se repete em muitos casos de uso.

## 8. Dados sensíveis e licenças

**Analisado:** formatos conhecidos de chave (AWS, GitHub, Anthropic, Google e chave privada), senhas escritas no código, e-mails e caminhos pessoais, em todos os arquivos versionados; a lista de licenças em `THIRD-PARTY-NOTICES.md`.

**Encontrado:** quatro valores com formato de chave, todos fictícios e em testes. Os e-mails são de exemplo. Nenhum caminho pessoal. A pasta `Apoio/` não é versionada, e o arquivo de credenciais não foi aberto. O histórico do Git não foi varrido; o CI usa o gitleaks.

**Licenças:** MIT, Apache 2.0, BSD e PostgreSQL, compatíveis com a Apache 2.0. Nenhuma GPL, LGPL ou AGPL na lista. Dois componentes citados ali têm termos próprios, não open source:
- **driver da Oracle (ODP.NET):** a licença permite redistribuir sem modificação. A revisão pelo responsável, pedida no ADR-MDA-032, continua pendente;
- **SNI do SQL Server:** termos da Microsoft para redistribuição dentro de um aplicativo.

O pacote do Cosmos DB é MIT, mas traz bibliotecas nativas com avisos próprios, que vão em `licenses/`.

Isto não é parecer jurídico.

## 9. Verificação final

| Verificação | Resultado |
|---|---|
| `dotnet format --verify-no-changes` | sem diferença |
| `dotnet restore --locked-mode` | sem erro |
| Testes em Release, com LocalDB | 3.279 no total, 2.730 aprovados, 0 falhas, 549 pulados |
| Os mesmos testes antes das mudanças | 3.248 no total, 2.699 aprovados, 0 falhas, 549 pulados |

Os testes pulados precisam, em sua maioria, de servidores que não existem nesta máquina. O CI deve confirmar pelo menos PostgreSQL, MySQL e MariaDB antes do merge.

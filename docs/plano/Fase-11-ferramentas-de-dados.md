# Fase 11: ferramentas de dados (Sprints 71 a 87)

**Estado:** plano proposto em 25/12/2026, a pedido do responsável pelo produto. As decisões de produto foram tomadas no mesmo dia (ver o fim) e a EFT 1.3 foi aprovada. Os ADRs 073 a 081 foram **aprovados** em 25/12/2026, inclusive a inclusão automática de tabelas pelo gerador em Produção e, na transferência, o envio com aviso da tabela cuja regra não tem equivalente. O plano foi feito por leitura do código, dos ADRs e da EFT; "PoC" marca o que só um experimento confirma, e o texto das seções abaixo é o do plano.

**Situação em 26/12/2026:** Sprints 71 a 87 feitas; a fase está **encerrada no código**. O aceite manual está **pendente** em [Fase-11-aceite.md](Fase-11-aceite.md), que também lista o que ficou de fora e o que não foi verificado. O teste de 20 tabelas entre PostgreSQL, SQL Server e MySQL e a compensação contra MySQL e MariaDB foram acrescentados depois e passaram no CI em 26/12/2026 (ver o fim da seção 7). Ficou abaixo do "Pronto quando": a leitura de BLOB sob demanda não foi feita.

## Antes de começar

- **Requisitos na EFT 1.3.** RF-MDA-016 (busca), 036 (gerador), 037 (agrupamento e gráficos), 038 (mapa), 045 (comparação de dados). Os demais itens já tinham base (§5.2, §5.5, §5.6, §5.8, RF-MDA-031).
- **ADRs novos.** 073 transferência com criação, 074 busca, 075 agrupamento e gráficos, 076 comparação de dados, 077 gerador, 078 imagens e documentos, 079 dados espaciais, 080 edição MongoDB, 081 edição Redis. O 073 substitui a decisão 1 do ADR-027; 080 e 081 estendem os ADRs 023 e 024.
- **Defeito já corrigido** (commit `ebe0ef8`): `BrowseTableDataUseCase.KindOf` tratava colunas `point` como inteiras.

## Regras comuns

- Toda escrita segue o padrão atual: prévia, token de confirmação ligado ao SHA-256 do pedido, `IRiskEvaluator`, bloqueio em somente leitura, `SessionTransactions.CommitAsync` e auditoria sem valores.
- Cada caso de uso de escrita entra em `ConfirmationRuleTests` (o `CopyDatabaseUseCase` ainda não está lá). O que lê linhas entra nas proibições de `AiRuleTests`.
- Linhas nunca vão para log, auditoria, histórico ou IA.
- Textos nos dois `Strings*.resx`, capacidade nova declarada em todos os manifestos.

## Regras de interface e código

Pedidas pelo responsável pelo produto em 25/12/2026, valem para os ADRs 073 a 081. Cada ADR diz só o que é próprio dele.

- **Menu e ícone.** Pode criar menu ou item quando fizer falta. Todo item tem ícone de `Assets/Icons.axaml`; ícone novo entra lá, com o mesmo traço. Item no menu principal ou com atalho entra no `ShortcutRegistry`; um teste confere os do menu principal, e o desta fase passa a conferir também os de contexto.
- **Tela no padrão das áreas internas.** Página: `NoticeBox` com ícone, título e ajuda, margens e fonte das demais, botões com `ButtonIcon`, um botão `accent`, `StatusLine`. Tabelas com as classes `table`, `th` e `tr`. Views com binding compilado e `DataTemplate` explícito; casos de uso por `IUseCaseRunner`.
- **Barra de progresso em toda operação com banco ou dados.** Determinada quando há total, indeterminada quando não há, com texto da etapa e Cancelar. Operação curta mostra a barra depois de meio segundo, para não piscar. A porcentagem nunca é inventada.
- **Sucesso e falha visíveis e com ícone.** Resultado de ação: `UserNotices.Post`, que abre a `MessageWindow`, e a `StatusLine` na página. Validação de campo e contagens ficam no lugar onde ocorrem. O ícone nunca é o único sinal: há sempre texto.
- **Verificar antes de criar.** Cada sprint começa por uma busca no código pelo que já existe, e a descrição do PR lista o que foi reaproveitado e por que algo novo foi preciso.
- **Evitar redundância.** Peça usada por duas funcionalidades é componente comum, criado uma vez. Tela antiga passa a usá-lo quando a sprint mexer nela.
- **Código seguro.** Valores em parâmetros, identificadores citados pelo dialeto, texto gerado conferido pelo classificador; entrada externa com limite de tamanho; mensagem de erro sem valores nem credenciais no log; autorização e confirmação no caso de uso, nunca só na tela; revisão de segurança (`/security-review`) antes de cada PR que grava.

**O que o código já tem e o que falta** (leitura em 25/12/2026)

| Tema | Existe | Falta |
|---|---|---|
| Progresso | `IProgress<OperationProgress>` com `Completed` e `Total`; barras em cerca de dez telas | Componente comum. Quase todas são indeterminadas, mesmo com total conhecido; `CatalogWindow`, `AdminActionWindow`, `PasteTableWindow` e `ImportWindow` não têm barra |
| Mensagens | `UserNotices`, `MessageWindow`, `StatusLine` com ícones de sucesso e falha | A `MessageWindow` usa sino para sucesso e "X" de fechar para erro; a `ConfirmWindow` não tem ícone; a `CatalogWindow` mostra só texto |
| Confirmação | `ConfirmationPromptViewModel`, `IConfirmationTokens` | Moldura repetida em Transferir, Comparar (duas vezes) e Backup |
| Menus e ícones | Menu Ferramentas com todas as páginas, `ShortcutRegistry`, cerca de 60 ícones | Ícones de mapa, imagem, documento, código, soma e gerador |
| Arquivos | Gravação por temporário e renomeação | O mesmo código está escrito em pelo menos cinco lugares |

**Componentes comuns novos**

| Id | Componente | Criado em | Usado por |
|---|---|---|---|
| C1 | `OperationPanel` e `OperationViewModel`: barra determinada ou indeterminada, etapa, contagem, Cancelar, atraso de meio segundo | ADR-073, Sprint 71 | todos |
| C2 | `ConfirmationBox`: moldura de confirmação com ícone, lista de efeitos e botões | ADR-073, Sprint 71 | 073, 076, 077, 080, 081 |
| C3 | Ajuste da `MessageWindow` e da `ConfirmWindow` para os ícones `Success`, `Failure` e `Warning` | ADR-073, Sprint 71 | todo o aplicativo |
| C4 | `AtomicFile` (em `BuildingBlocks`), que substitui as cópias existentes, e o relatório de operação em TXT, CSV e XLSX | ADR-073, Sprint 72 | 073, 075 a 078 |
| C5 | Eixo, escala e dica extraídos do `MetricChart` | ADR-075, Sprint 77 | 075 e Monitoramento |
| C6 | Pan e zoom extraídos do `ErDiagramControl` | ADR-078, Sprint 82 | 078, 079 e diagrama ER |
| C7 | Janela de edição de item: conteúdo, prévia, confirmação e situação | ADR-080, Sprint 85 | 080 e 081 |

## 1. Gerador de dados fictícios (Sprints 80 e 81, esforço M/G)

**Uso.** Menu da tabela, "Gerar dados fictícios": quantidade (padrão 1.000, máximo 1.000.000) e semente; gerador sugerido por coluna (nome, e-mail, cidade, data, número, lista, sequência, texto, UUID, valor de outra tabela) e percentual de nulos; prévia de 20 linhas sem gravar; confirmação; progresso, cancelar e relatório.

**Reaproveita.** `ISchemaReader` (tipos, chaves, FKs), `IDataEditProvider.BuildInsertBatch`, ordenação do `ISchemaPlanner` (ordem das FKs), lotes do `TransferSink`, plano de soluções e classificador de erros do ADR-073, C1 a C4.

**Desenho.** Projeto `Engines/DataGeneration` com `IValueGeneratorCatalog` e `IRowGenerator`; `PreviewGeneratedDataUseCase` e `GenerateDataUseCase`. Identidade fica fora do `INSERT`; PK e UNIQUE por sequência ou nova tentativa limitada; FK sorteia entre até 10.000 chaves existentes. `CHECK` não é interpretado (a prévia avisa). Só relacionais com `schema.read` e `data.import`; Oracle e Firebird gravam uma linha por `INSERT`.

**Dependências.** Tabela referenciada vazia não trava: se a FK é obrigatória, ela entra no lote, em cadeia, com quantidade proposta; se é anulável, a coluna fica nula. Chaves geradas pelo servidor são lidas de volta na mesma transação. Autorreferência e ciclo com FK anulável são gravados em rodadas, sem `UPDATE`. Cada grupo de tabelas ligadas termina inteiro ou é desfeito. Sem solução automática, a tabela vem desmarcada e o resto segue: ciclo todo obrigatório, autorreferência obrigatória com identidade, referenciada sem permissão ou com coluna que não se sabe gerar.

**Segurança.** Só acrescenta. Confirmação sempre, com as tabelas incluídas em destaque, também em Produção (sem bloqueio), auditoria `data.generate`. E-mails em `example.com`; CPF e CNPJ inválidos por padrão.

**Pacote.** Bogus (MIT com partes BSD-3, localidade pt_BR; confirmar versão). PoC de determinismo e qualidade. Alternativa: listas próprias.

**Fora da v1.** Expressões, mascaramento de dados existentes, NoSQL, gerar para arquivo. Colunas calculadas pelo banco não são detectadas: permitir "não preencher".

**Pronto quando.** Mesma semente gera as mesmas linhas; tipos, tamanhos e FKs respeitados nos 6 relacionais prioritários; cancelar desfaz quando há transação; 100 mil linhas com memória estável. Nenhum caso de tabela referenciada vazia deixa o usuário sem saída ou FK órfã. Sprint 80: geradores, prévia, gravação de uma tabela, FK para tabelas com linhas, FK anulável e autorreferência. Sprint 81: inclusão automática, várias tabelas, rodadas dos ciclos, grupos e relatório. O item de menu só é liberado no fim da 81, para a trava nunca chegar ao usuário. Se a 81 não couber, os ciclos passam a uma sprint própria.

## 2. Comparação de dados (Sprints 78 e 79, esforço G)

**Uso.** Aba "Dados" na página Comparar e "Comparar dados com" no menu da tabela: origem e destino, colunas e chave; ignorar colunas, tolerância numérica, precisão de data, espaços finais, vazio igual a nulo; resultado em iguais, diferentes, só na origem e só no destino, com células destacadas. Depois, "Sincronizar destino", num só sentido, escolhendo inserir, alterar e excluir (excluir desmarcado).

**Reaproveita.** `BuildReadAllCommand`, `IStreamingQueryExecutor`, `ResolveMapping` e `TransferValues`, `IsRowKey`, `IDataEditProvider`, `SnapshotIsolationLevel`.

**Desenho.** Não intercalar leituras ordenadas (cada servidor ordena texto e GUID de um jeito). Usar hash em passagens: lê a origem e guarda hash da chave e dos valores (SHA-256 truncado); lê o destino e classifica; relê as chaves que sobraram; busca só as linhas a exibir. Uma sessão basta para duas tabelas do mesmo banco. Limites iniciais: 5 milhões de linhas, 10.000 diferenças exibidas. `IRowComparer` em `Engines/Migration`, `CompareTableDataUseCase` e `SyncTableDataUseCase`. Um normalizador único trata decimal, booleano, fuso, precisão de data, `CHAR` e texto vazio no Oracle; tipo sem equivalência é "não comparável", nunca "igual".

**Segurança.** Comparar é leitura. Sincronizar é escrita, destrutiva se excluir: confirma sempre, parâmetros, transação, auditoria `data.sync` com contagens; relê as linhas antes de gravar. Nunca bidirecional.

**Pacotes.** Nenhum. PoC de memória e tempo com 1 e 5 milhões.

**Limites.** Sem chave única não compara. Sem fotografia fora de PostgreSQL e MySQL/MariaDB: avisar. Fora da v1: várias tabelas, NoSQL, exportar script.

**Pronto quando.** Tipos equivalentes entre os 6 relacionais não geram falsa diferença; chave de texto com colações distintas funciona; após sincronizar, a nova comparação dá zero.

## 3. Agrupamentos, cálculos e gráficos (Sprints 75 a 77, esforço M/G)

**Uso.** Na barra da grade: cálculos (contagem, distintos, nulos, soma, média, mínimo, máximo) sobre a seleção ou coluna; agrupar por até 3 colunas em nova aba; gráfico de barras, linhas, dispersão ou pizza, com PNG. Um rótulo diz o alcance: "200 linhas carregadas" ou "tabela inteira".

**Reaproveita.** `ResultRowViewModel.Raw`, filtros da grade (ADR-057), `RelationalBrowseBuilder`, leitura em fluxo do `ExportDataUseCase`, eixo e dica do `MetricChart` (que só desenha série no tempo).

**Desenho.** Linhas carregadas: `IRowAggregator` puro em `Engines/Data`. Tabela inteira: `IDataBrowseProvider.BuildAggregateCommand` (`GROUP BY` no dialeto, com os filtros). Consulta inteira: reexecuta a leitura em fluxo e agrega, sem embrulhar o SQL do usuário. Gráfico: `ChartModel` e `DataChart`. Cuidar de média de inteiros no SQL Server e estouro em somas. NoSQL só agrega o carregado.

**Segurança.** Só leitura; o texto gerado passa pelo classificador; reexecutar exige uma única instrução de leitura e avisa.

**Pacotes.** Nenhum.

**Limites.** 10.000 grupos; 1.000 pontos e 10 séries, avisando o corte. Fora da v1: tabela dinâmica, colunas por expressão, painéis salvos.

**Pronto quando.** Agregado do servidor bate com o local em cada dialeto; há tabela equivalente ao gráfico e nada depende só de cor. Sprints: 75 local, 76 servidor, 77 gráficos.

## 4A. Imagens e documentos (Sprint 82, esforço P/M)

**Uso.** O painel "Valor" ganha modos automáticos: texto, JSON e XML formatados, hexadecimal, imagem (ajustar, zoom, dimensões) e "Salvar como". PDF e Office mostram tipo e tamanho e só podem ser salvos.

**Desenho.** `ContentDetector` pela assinatura dos bytes, `ValuePreviewViewModel`, `ImagePreview`. Medir o custo dos BLOBs, pois a página lê as células inteiras; se for alto, ler a célula sob demanda.

**Segurança.** Conteúdo não confiável: checar dimensões antes de decodificar (20 MiB, 50 megapixels), decodificar fora da UI, XML sem DTD, HTML e SVG só como texto, nunca abrir no programa padrão.

**Fora da v1.** Exibir PDF (componente nativo, outro ADR), áudio, vídeo, trocar imagem. **Pronto quando** arquivos corrompidos ou bombas de imagem não derrubam o aplicativo.

## 4B. Mapa (Sprints 83 e 84, esforço G)

**Uso.** Resultado com coluna espacial ganha a visão "Mapa" (pontos, linhas, áreas, zoom); clicar na forma seleciona a linha, e vice-versa. Sem coluna espacial, o usuário indica latitude e longitude.

**Desenho.** `SpatialValue` (SRID + WKB) produzido pelo conector, leitor WKB próprio e `MapView` próprio, com pan e zoom como o `ErDiagramControl`. Hoje o SQL Server devolve o texto `<geography>`. Na v1: exporta como WKT, edição somente leitura, transferência recusada com mensagem.

| Banco | Caminho | Estado |
|---|---|---|
| MySQL/MariaDB | SRID + WKB; conferir ordem dos eixos | PoC |
| **PostgreSQL + PostGIS** (`geometry`, `geography`) | EWKB; outros SRID reprojetados pelo servidor com `ST_Transform` | **v1, obrigatório** (a PoC escolhe só a forma de leitura) |
| **PostgreSQL, tipos nativos** | conversão no conector, sem SRID | **v1, obrigatório** |
| SQL Server | bytes do tipo, sem `Microsoft.SqlServer.Types` | PoC |
| SQLite (GeoPackage) | cabeçalho próprio + WKB | v1 |
| MongoDB | GeoJSON | v1 |
| DuckDB | depende do driver (ADR-013 não baixa extensões) | PoC |
| Oracle, Db2, Firebird | sem suporte | declarar |

**Privacidade.** Mapa offline, com o contorno de países do Natural Earth (domínio público) embutido. Sem rede na v1: pedir blocos de mapa revela a região dos dados.

**Pacotes.** Nenhum previsto para o PostgreSQL; o plugin `Npgsql.NetTopologySuite` 10.0.4 (licença PostgreSQL) já foi aceito e só entra se a PoC mostrar que é necessário. Talvez `NetTopologySuite.IO.SqlServerBytes` (BSD-3-Clause) para o SQL Server. Mapsui não, por mirar o Avalonia 11.

**Limites.** SRID 4326 e 3857 sobre o mapa; no PostGIS, os demais são reprojetados pelo servidor; nos outros bancos, plano sem fundo, com aviso; 10.000 formas. Fora da v1: reprojeção fora do PostGIS, edição, raster, curvas. **Pronto quando** o PostgreSQL passa em todos os casos do ADR-079, um ponto conhecido cai no mesmo lugar em todos os bancos suportados e um teste confirma que nada usa rede externa. O CI precisa de uma imagem com PostGIS. Sprints: 83 PoC, PostgreSQL e demais leituras; 84 mapa e reprojeção.

## 5. Busca no banco inteiro (Sprints 73 e 74, esforço M)

**Uso.** Página "Buscar no banco". Aba Objetos: tabela, coluna, view, rotina, índice, gatilho e, se pedido, o texto da definição; duplo clique abre no explorador. Aba Dados: texto, escopo, tipos de coluna e limites; resultado por tabela (coluna, chave, trecho); duplo clique abre a tabela filtrada.

**Desenho.** `IDatabaseConnector.ObjectSearch` (`IObjectSearchProvider`), uma consulta de catálogo por dialeto. Dados: `IDataBrowseProvider.BuildSearchCommand`, com `OR` entre colunas, e `SearchDataUseCase`, tabela a tabela, em sessão própria para não travar o editor. MongoDB: regex nos campos amostrados, avisando a omissão possível; demais NoSQL, só objetos. Hoje a busca existe apenas por nível da árvore.

**Segurança.** Leitura. Termo e trechos não são gravados. Mostrar o número de tabelas antes (RN-MDA-009) e avisar da carga em Produção.

**Limites.** Só texto por padrão, 100 achados por tabela, 1.000 no total, 30 s por tabela. Tabela com falha aparece como "não pesquisada". Fora da v1: índice local, binários, substituir.

**Pronto quando** acha texto e coluna plantados em cada SGBD, trata `%`, `_` e `[` como literais e cancela em segundos. Sprints: 73 objetos, 74 dados.

## 6. Edição em MongoDB e Redis (Sprints 85 e 86, esforço G)

**Uso.** MongoDB: editar o documento em JSON, ver os campos que mudam e confirmar; novo, duplicar, excluir. Redis: tela por tipo (texto, hash, lista, conjunto, zset), expiração e exclusão; stream só leitura.

**Desenho.** Portas novas `IDocumentEditProvider` e `IKeyValueEditProvider`; os envelopes do editor continuam somente leitura. Capacidades `data.document_edit` e `data.key_edit`. **Não gravar a partir dos valores da grade:** a conversão atual muda tipos (int32 vira long, documento vira JSON relaxado) e um `_id` de texto pode passar por ObjectId. MongoDB: Extended JSON canônico, `$set`/`$unset` só do que mudou, filtro por `_id` e valores originais; zero documentos é conflito. Redis: transação condicional, preservando a expiração; item de lista pode ser incluído, alterado e removido por posição (marcador temporário com `LSET` e `LREM` na mesma transação, para não atingir itens repetidos); valor não UTF-8 ou acima de 1 MiB fica somente leitura. FerretDB e Valkey só declaram a capacidade após testes próprios.

**Segurança.** Sem desfazer: confirmação sempre, exclusão destrutiva, somente leitura bloqueia no caso de uso e no conector, auditoria só com hash. Conexão perdida é "resultado desconhecido", sem repetição.

**Pacotes.** Nenhum. PoC de ida e volta dos tipos BSON e das condições do Redis.

**Fora da v1.** Incluir no meio da lista do Redis (adiado pelo responsável), `updateMany`, `deleteMany`, criar coleção, comandos livres, transações, GridFS, `FLUSHDB`, outros NoSQL.

**Pronto quando** alterar um campo não muda o tipo dos outros, edição concorrente é recusada, a expiração é preservada e remover a posição N de uma lista retira só esse item. Sprints: 85 MongoDB, 86 Redis.

## 7. Transferência que cria as tabelas (Sprints 71 e 72, esforço G)

**O que já existe.** Comparar com destino vazio cria as tabelas que faltam e copia os dados (ADR-064, `CopyDatabaseUseCase`). Faltam escolher tabelas, renomear, trocar tipos e o fluxo único.

**Uso.** Página Transferir, modo "Várias tabelas": origem, destino e esquema; por tabela, criar, usar existente vazia ou ignorar, com nome editável; prévia do DDL com um plano de soluções já preenchido; uma confirmação, progresso e relatório.

**Desenho.** `BatchTransferUseCase`, extraindo a cópia por tabela do `CopyDatabaseUseCase`: trabalha por unidade (uma tabela, ou as tabelas de um ciclo de FKs), na ordem das dependências. A unidade termina com dados, chaves, índices e FKs, ou é desfeita. PostgreSQL, SQL Server, SQLite e DuckDB usam uma transação. MySQL, MariaDB, Oracle e Firebird criam a estrutura completa, copiam os dados por último e, na falha, apagam só o que a unidade criou. Dependentes de uma tabela que falhou não são transferidas. Nada trava à espera do usuário: tabela referenciada que falta entra no lote; FK, índice, `CHECK` ou tipo não aceito vira o equivalente do destino; sem equivalente, a tabela vai com todos os dados e a regra ausente aparece na confirmação e no relatório. Nenhuma linha é alterada para uma regra caber. Só coluna que não pode ser lida deixa a tabela desmarcada, com a solução a um clique. Falha descoberta na execução desfaz a unidade e aplica o plano B confirmado, ou deixa a solução pronta para o fim. Aceitar dois bancos da mesma conexão (hoje recusado por comparar só o `ConnectionId`). SQLite e DuckDB: FK no `CREATE TABLE`; no DuckDB, a FK que fecha um ciclo não é recriada. Db2 só tabelas existentes. NoSQL fora.

**Segurança.** Confirmação sobre o hash do script, tabelas, contagens e `DROP` de compensação, avaliada como destrutiva onde há compensação; nunca apaga tabela que já existia; auditoria `data.transfer` e `data.transfer.undo`; registro em `migration_runs`.

**Limites.** Unidades concluídas são mantidas, e "Continuar" refaz só as desfeitas ou não iniciadas. Sem DDL transacional, uma queda de conexão ou do processo pode deixar uma tabela criada, em geral vazia: o aplicativo registra a unidade no banco local (`transfer_units`) e avisa depois, sem apagar sozinho. O ADR-064 não foi executado contra MariaDB e PostgreSQL reais: testar primeiro. Fora da v1: views, rotinas, paralelismo, carga nativa.

**Pronto quando** 20 tabelas com FKs, ciclo e identidade passam entre PostgreSQL, SQL Server e MySQL no CI, e uma falha injetada em qualquer passo, sem perda de conexão, deixa no destino só tabelas completas; e cada solução do ADR-073 tem teste, com as linhas iguais às da origem. Sprint 71: componentes C1 a C3, análise com plano de soluções e unidades com DDL transacional. Sprint 72: compensação, planos B, registro local, retomada, relatório (C4) e tela. É a parte que mais cresceu: se não couber, dividir a 72 antes de começar.

Situação do aceite automatizado: o teste das 20 tabelas e da falha injetada está em `tests/Integration/Integration.Desktop/DesktopCompositionTests.BatchTransfer.Matrix.cs`; localmente só as pernas com SQL Server (LocalDB) e a origem SQLite rodaram; as de PostgreSQL e MySQL passaram no CI em 26/12/2026 (ver [Fase-11-aceite.md](Fase-11-aceite.md)).

## Ordem

| Ordem | Sprints | Entrega | Depende de |
|---|---|---|---|
| 1 | 71, 72 | Transferência em lote | — |
| 2 | 73, 74 | Busca | — |
| 3 | 75 a 77 | Agrupamentos e gráficos | EFT 1.3 |
| 4 | 78, 79 | Comparação de dados | cópia por tabela (71) |
| 5 | 80, 81 | Gerador | EFT 1.3, ordem de FK, plano de soluções e C1 a C4 (71, 72) |
| 6 | 82 | Imagens e documentos | — |
| 7 | 83, 84 | Mapa, com PostgreSQL obrigatório | EFT 1.3, PoC, PostGIS no CI |
| 8 | 85, 86 | MongoDB e Redis | editor JSON (82) |
| 9 | 87 | Conferência das regras de interface em todas as telas novas, matriz, documentação e `Fase-11-aceite.md` | todas |

**Relação com a Fase 9.** A Fase 11 vem primeiro. A Fase 9 (Sprints 63 a 70, incluindo o banco local cifrado) será executada depois, mantendo a numeração. Como não há versão publicada antes, a versão candidata já leva a Fase 11, e a revisão da Sprint 69 precisa cobri-la.

## Decisões do responsável pelo produto (25/12/2026)

1. Fase 11 antes; a Fase 9 fica para depois.
2. EFT 1.3 aprovada, com os RF-MDA-016, 036, 037, 038 e 045.
3. Gerador em Produção: só pedir confirmação.
4. Bogus aceito; NetTopologySuite aceito se a PoC pedir.
5. Mapa somente offline na primeira versão.
6. PDF apenas para salvar.
7. Exclusões permitidas na sincronização de dados (desmarcadas por padrão).
8. Gravação em MongoDB e Redis autorizada.
9. Transferência: tabelas já concluídas são mantidas quando houver falha, com retomada, e nenhuma fica sem índices ou chaves por causa da falha.
10. Mapa: PostgreSQL com PostGIS é obrigatório na primeira versão.
11. Redis: itens de lista podem ser incluídos, alterados e removidos desde a primeira versão. Incluir no meio da lista fica para depois.
12. Transferência: aprovado apagar as tabelas recém-criadas da unidade que falhou no MySQL, MariaDB, Oracle e Firebird.
13. Transferência: FK ou índice que não possa ser criado não trava mais a tabela; o aplicativo propõe a solução pronta (ADR-073).
14. Plugin `Npgsql.NetTopologySuite` aceito, se a PoC mostrar que é necessário.
15. Regras de interface e código acima valem para os nove ADRs.
16. Gerador: tabela referenciada vazia não trava mais a geração; o aplicativo a inclui no lote ou traz a solução pronta (ADR-077).

# Fase 11: ferramentas de dados (Sprints 71 a 87)

**Estado:** plano proposto em 25/12/2026, a pedido do responsável pelo produto. Nenhuma sprint começou e nada aqui está aprovado. Foi feito por leitura do código, dos ADRs e da EFT, sem build nem testes; "PoC" marca o que só um experimento confirma.

## Antes de começar

- **Requisitos na EFT.** Sem requisito hoje: gerador de dados, agrupamento e gráficos, mapa. Precisam de uma EFT 1.3 (§17.4). Propostos: RF-MDA-016 (busca), 036 (gerador), 037 (agrupamento e gráficos), 038 (mapa), 045 (comparação de dados). Os demais itens já têm base (§5.2, §5.5, §5.6, §5.8, RF-MDA-031).
- **ADRs novos.** 073 transferência com criação, 074 busca, 075 agrupamento e gráficos, 076 comparação de dados, 077 gerador, 078 imagens e documentos, 079 dados espaciais, 080 edição MongoDB, 081 edição Redis. O 073 substitui a decisão 1 do ADR-027; 080 e 081 estendem os ADRs 023 e 024.
- **Defeito a corrigir antes do mapa.** `BrowseTableDataUseCase.KindOf` testa `Contains("INT")`, e `POINT` contém `INT`: colunas `point` são tratadas como inteiras.

## Regras comuns

- Toda escrita segue o padrão atual: prévia, token de confirmação ligado ao SHA-256 do pedido, `IRiskEvaluator`, bloqueio em somente leitura, `SessionTransactions.CommitAsync` e auditoria sem valores.
- Cada caso de uso de escrita entra em `ConfirmationRuleTests` (o `CopyDatabaseUseCase` ainda não está lá). O que lê linhas entra nas proibições de `AiRuleTests`.
- Linhas nunca vão para log, auditoria, histórico ou IA.
- Menus no `ShortcutRegistry`, textos nos dois `Strings*.resx`, capacidade nova declarada em todos os manifestos.

## 1. Gerador de dados fictícios (Sprints 80 e 81, esforço M)

**Uso.** Menu da tabela, "Gerar dados fictícios": quantidade (padrão 1.000, máximo 1.000.000) e semente; gerador sugerido por coluna (nome, e-mail, cidade, data, número, lista, sequência, texto, UUID, valor de outra tabela) e percentual de nulos; prévia de 20 linhas sem gravar; confirmação; progresso, cancelar e relatório.

**Reaproveita.** `ISchemaReader` (tipos, chaves, FKs), `IDataEditProvider.BuildInsertBatch`, `ISchemaPlanner.PlanCreate` (ordem das FKs), lotes do `TransferSink`.

**Desenho.** Projeto `Engines/DataGeneration` com `IValueGeneratorCatalog` e `IRowGenerator`; `PreviewGeneratedDataUseCase` e `GenerateDataUseCase`. Identidade fica fora do `INSERT`; PK e UNIQUE por sequência ou nova tentativa limitada; FK sorteia entre até 10.000 chaves existentes. `CHECK` não é interpretado (a prévia avisa). Só relacionais com `schema.read` e `data.import`; Oracle e Firebird gravam uma linha por `INSERT`.

**Segurança.** Só acrescenta. Confirmação sempre, auditoria `data.generate`, proposta de bloquear em Produção. E-mails em `example.com`; CPF e CNPJ inválidos por padrão.

**Pacote.** Bogus (MIT com partes BSD-3, localidade pt_BR; confirmar versão). PoC de determinismo e qualidade. Alternativa: listas próprias.

**Fora da v1.** Expressões, mascaramento de dados existentes, NoSQL, gerar para arquivo. Colunas calculadas pelo banco não são detectadas: permitir "não preencher".

**Pronto quando.** Mesma semente gera as mesmas linhas; tipos, tamanhos e FKs respeitados nos 6 relacionais prioritários; cancelar desfaz quando há transação; 100 mil linhas com memória estável. Sprint 80: uma tabela. Sprint 81: várias ligadas por FK.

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
| PostgreSQL + PostGIS | EWKB sem plugin | PoC |
| SQL Server | bytes do tipo, sem `Microsoft.SqlServer.Types` | PoC |
| SQLite (GeoPackage) | cabeçalho próprio + WKB | v1 |
| MongoDB | GeoJSON | v1 |
| DuckDB | depende do driver (ADR-013 não baixa extensões) | PoC |
| Oracle, Db2, Firebird | sem suporte | declarar |

**Privacidade.** Mapa offline, com o contorno de países do Natural Earth (domínio público) embutido. Sem rede na v1: pedir blocos de mapa revela a região dos dados.

**Pacotes.** Talvez `NetTopologySuite.IO.SqlServerBytes` (conferir licença). Mapsui não, por mirar o Avalonia 11.

**Limites.** SRID 4326 e 3857 sobre o mapa; os demais em plano sem fundo, com aviso; 10.000 formas. Fora da v1: reprojeção, edição, raster, curvas. **Pronto quando** um ponto conhecido cai no mesmo lugar em todos os bancos e um teste confirma que nada usa rede. Sprints: 83 correção, PoC e leitura; 84 mapa.

## 5. Busca no banco inteiro (Sprints 73 e 74, esforço M)

**Uso.** Janela "Buscar no banco". Aba Objetos: tabela, coluna, view, rotina, índice, gatilho e, se pedido, o texto da definição; duplo clique abre no explorador. Aba Dados: texto, escopo, tipos de coluna e limites; resultado por tabela (coluna, chave, trecho); duplo clique abre a tabela filtrada.

**Desenho.** `IDatabaseConnector.ObjectSearch` (`IObjectSearchProvider`), uma consulta de catálogo por dialeto. Dados: `IDataBrowseProvider.BuildSearchCommand`, com `OR` entre colunas, e `SearchDataUseCase`, tabela a tabela, em sessão própria para não travar o editor. MongoDB: regex nos campos amostrados, avisando a omissão possível; demais NoSQL, só objetos. Hoje a busca existe apenas por nível da árvore.

**Segurança.** Leitura. Termo e trechos não são gravados. Mostrar o número de tabelas antes (RN-MDA-009) e avisar da carga em Produção.

**Limites.** Só texto por padrão, 100 achados por tabela, 1.000 no total, 30 s por tabela. Tabela com falha aparece como "não pesquisada". Fora da v1: índice local, binários, substituir.

**Pronto quando** acha texto e coluna plantados em cada SGBD, trata `%`, `_` e `[` como literais e cancela em segundos. Sprints: 73 objetos, 74 dados.

## 6. Edição em MongoDB e Redis (Sprints 85 e 86, esforço G)

**Uso.** MongoDB: editar o documento em JSON, ver os campos que mudam e confirmar; novo, duplicar, excluir. Redis: tela por tipo (texto, hash, lista, conjunto, zset), expiração e exclusão; stream só leitura.

**Desenho.** Portas novas `IDocumentEditProvider` e `IKeyValueEditProvider`; os envelopes do editor continuam somente leitura. Capacidades `data.document_edit` e `data.key_edit`. **Não gravar a partir dos valores da grade:** a conversão atual muda tipos (int32 vira long, documento vira JSON relaxado) e um `_id` de texto pode passar por ObjectId. MongoDB: Extended JSON canônico, `$set`/`$unset` só do que mudou, filtro por `_id` e valores originais; zero documentos é conflito. Redis: transação condicional, preservando a expiração; valor não UTF-8 ou acima de 1 MiB fica somente leitura. FerretDB e Valkey só declaram a capacidade após testes próprios.

**Segurança.** Sem desfazer: confirmação sempre, exclusão destrutiva, somente leitura bloqueia no caso de uso e no conector, auditoria só com hash. Conexão perdida é "resultado desconhecido", sem repetição.

**Pacotes.** Nenhum. PoC de ida e volta dos tipos BSON e das condições do Redis.

**Fora da v1.** `updateMany`, `deleteMany`, criar coleção, comandos livres, transações, GridFS, `FLUSHDB`, outros NoSQL.

**Pronto quando** alterar um campo não muda o tipo dos outros, edição concorrente é recusada e a expiração é preservada. Sprints: 85 MongoDB, 86 Redis.

## 7. Transferência que cria as tabelas (Sprints 71 e 72, esforço M)

**O que já existe.** Comparar com destino vazio cria as tabelas que faltam e copia os dados (ADR-064, `CopyDatabaseUseCase`). Faltam escolher tabelas, renomear, trocar tipos e o fluxo único.

**Uso.** Página Transferir, modo "Várias tabelas": origem, destino e esquema; por tabela, criar, usar existente vazia ou ignorar, com nome editável; prévia do DDL e dos tipos (sem equivalente, a tabela fica bloqueada até escolher outro); uma confirmação, progresso e relatório.

**Desenho.** `BatchTransferUseCase`, extraindo a cópia por tabela do `CopyDatabaseUseCase`: cria tabelas com PK, copia cada uma na própria transação e cria índices e FKs no fim. FK para fora da seleção é omitida com aviso. Aceitar dois bancos da mesma conexão (hoje recusado por comparar só o `ConnectionId`). SQLite: FK no `CREATE TABLE`, ciclo recusado. MySQL, MariaDB e Oracle confirmam DDL sozinhos. Db2 só tabelas existentes. NoSQL fora.

**Segurança.** Confirmação sobre o hash do script, tabelas e contagens; nunca apaga; auditoria `data.transfer` e registro em `migration_runs`.

**Limites.** Falha no meio deixa tabelas criadas: o relatório diz o estado de cada uma e "Continuar" repete só as pendentes. O ADR-064 não foi executado contra MariaDB e PostgreSQL reais: testar primeiro. Fora da v1: views, rotinas, paralelismo, carga nativa.

**Pronto quando** 20 tabelas com FKs, ciclo e identidade passam entre PostgreSQL, SQL Server e MySQL no CI, e uma falha na tabela N deixa N-1 completas e relatadas.

## Ordem

| Ordem | Sprints | Entrega | Depende de |
|---|---|---|---|
| 1 | 71, 72 | Transferência em lote | — |
| 2 | 73, 74 | Busca | — |
| 3 | 75 a 77 | Agrupamentos e gráficos | EFT 1.3 |
| 4 | 78, 79 | Comparação de dados | cópia por tabela (71) |
| 5 | 80, 81 | Gerador | EFT 1.3, ordem de FK (71) |
| 6 | 82 | Imagens e documentos | — |
| 7 | 83, 84 | Mapa | EFT 1.3, PoC, correção de `KindOf` |
| 8 | 85, 86 | MongoDB e Redis | editor JSON (82) |
| 9 | 87 | Matriz, documentação e `Fase-11-aceite.md` | todas |

**Relação com a Fase 9.** Recomenda-se concluir a Fase 9 antes e lançar a Fase 11 como 1.1: são 17 sprints de superfície nova, inclusive escrita, que reabririam a revisão da versão candidata. Se algo precisar entrar na 1.0, só as Sprints 71 e 72, depois da 63.

## Decisões do responsável pelo produto

1. Fase 9 antes (recomendado) ou depois.
2. Aprovar a EFT 1.3 com os RF-MDA-016, 036, 037, 038 e 045.
3. Gerador em Produção: bloquear (recomendado) ou só confirmar.
4. Aceitar o Bogus e, se a PoC pedir, o NetTopologySuite.
5. Mapa somente offline na primeira versão (recomendado).
6. PDF apenas salvar (recomendado) ou componente nativo.
7. Permitir exclusões na sincronização de dados, desmarcadas por padrão.
8. Autorizar escrita em MongoDB e Redis.
9. Transferência: aceitar tabelas concluídas quando houver falha, com retomada (recomendado).

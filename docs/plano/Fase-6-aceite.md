# Fase 6 — aceite (conectores adicionais e cloud)

Estado em 21/12/2026: **código encerrado** (Sprints 34 a 41 e 43). A **Sprint 42** foi feita em 21/12/2026 depois da aprovação dos ADR-MDA-002 e 004: o **Db2** está no código (processo auxiliar, ADR-MDA-039 e 040; nunca testado em servidor real) e o **Informix ficou Reservado** (ADR-MDA-041). O **aceite manual está pendente** (itens abaixo).

## Evidências automáticas por sprint

| Sprint | Entrega | ADR | Testes de evidência |
|---|---|---|---|
| 34 | Opções do conector no perfil (`provider_options`), Valkey e FerretDB | 028, 029 | testes do perfil, `Integration.Redis`/`Integration.MongoDb` |
| 35 | Aurora PostgreSQL e MySQL, AlloyDB, Cloud SQL (3), Azure SQL (2), SingleStore | 030 | `CapabilityMatrixTests`, contratos herdados |
| 36 | Token IAM (AWS), Entra ID e Google IAM; Aurora DSQL | 031 | testes com provedor de token falso |
| 37 | Oracle (ODP.NET) com dialeto PL/SQL | 032 | contrato `OracleConnectorContractTests` no workflow `oracle.yml` |
| 38 | Firebird com `SET TERM` e PSQL | 033 | `FirebirdConnectorContractTests` (job Ubuntu), `FirebirdDialectTests` |
| 39 | Cassandra e CouchDB, somente leitura | 034, 035 | `Integration.Cassandra`, `Integration.CouchDb`, `CouchDbAndCassandraTests` |
| 40 | Couchbase por HTTP (SQL++) | 036 | `Integration.Couchbase`, `Couchbase_*` em `CouchDbAndCassandraTests` |
| 41 | DynamoDB e Cosmos DB (API NoSQL) | 037, 038 | `Integration.DynamoDb`, `DynamoDbTests` (inclui o cliente do Cosmos em modo Gateway), `Integration.CosmosDb` (só com `MDA_TEST_COSMOSDB`) |
| 42 | Db2 e Informix | ADR-002 e ADR-004 aprovados em 21/12/2026; PoC do host auxiliar feita; reestimada em [`Sprint-42-db2-informix.md`](Sprint-42-db2-informix.md) | **Db2 feito; Informix Reservado** |
| 43 | Matriz de capacidades, `docs/connectors/`, este documento | — | `CapabilityMatrixTests` |

CI verde (Windows e Ubuntu, mais o workflow do Oracle) de cada sprint: ver o PR da fase no GitHub.

## Critérios de aceite da fase (plano)

- [x] Todo conector novo herda `ConnectorContractTests` (relacionais) ou tem um projeto de integração próprio (NoSQL), com a matriz de capacidades completa e explicada.
- [x] Dialeto explícito no SQL Engine para todo conector registrado (`Integration.Desktop`).
- [x] Nenhum conector novo de NoSQL escreve: o texto é validado antes de sair do processo (`SingleReadGuard`, envelopes) e o capability diz `Unsupported`.
- [x] Segredos e tokens só em memória (`SecretLease`); endereços nunca levam credenciais.
- [x] Testes de arquitetura dos projetos novos (`ProductionAssemblies`, `LayerDependencyTests`).
- [ ] Db2: com o cliente IBM instalado, preencher `client_path`, conectar, navegar, abrir dados, executar, cancelar e esvaziar uma tabela; rodar `Db2ConnectorContractTests` (`MDA_TEST_DB2`, `MDA_TEST_DB2_CLIENT`). Nada disso foi feito em servidor real. Informix: **Reservado** (ADR-MDA-041).

## Desvios deliberados em relação ao plano

- **Couchbase e CouchDB sem pacote**: HTTP puro (`HttpClient`), em vez do `CouchbaseNetClient` previsto, para evitar o grafo de dependências do SDK em um conector de leitura (ADR-MDA-034 e 036). Couchbase roda no job Ubuntu comum, e não em workflow separado, enquanto o tempo do job permitir.
- **Cosmos DB**: integração só com `MDA_TEST_COSMOSDB` (emulador ou conta de teste); o CI comum cobre a criação do cliente em modo Gateway (ADR-MDA-038).
- **Container do Cosmos** é o identificador depois de `FROM` (e o parâmetro reservado `mda_container` nas páginas de tabela), em vez de um envelope próprio.
- Abrir dados dos NoSQL novos pagina por deslocamento, sem ordenação (Cassandra, DynamoDB) ou com ordenação dependente de índice (Cosmos, Couchbase).

## Pacotes novos da fase

`AWSSDK.RDS` e `AWSSDK.DSQL` (com `AWSSDK.Core`), `Azure.Identity`, `Google.Apis.Auth`, `Oracle.ManagedDataAccess.Core` (licença Oracle FUTC, não OSI: **aprovada pelo responsável em 21/12/2026**, ADR-MDA-002), `FirebirdSql.Data.FirebirdClient`, `CassandraCSharpDriver`, `AWSSDK.DynamoDBv2`, `Microsoft.Azure.Cosmos` e `Newtonsoft.Json` (referência explícita exigida pelo Cosmos). Detalhes e licenças em `THIRD-PARTY-NOTICES.md`.

## Pendências manuais

- [ ] Nuvem real: Aurora (token IAM), Azure SQL (Entra ID), Cloud SQL e AlloyDB (Google IAM), Aurora DSQL, com conta própria.
- [ ] Serviços sem teste automático: SingleStore (exige licença), Azure SQL MI, AlloyDB.
- [ ] DynamoDB em conta AWS real (credenciais do ambiente e da chave) e Cosmos DB em conta real ou no emulador.
- [x] Oracle: licença FUTC aprovada pelo responsável em 21/12/2026.
- [ ] Oracle: verificação em uma instância real (não só o container Free).
- [ ] Couchbase e Cassandra em clusters reais (índices, autenticação, TLS).
- [ ] Interface: criar um perfil de cada conector novo, testar a conexão, explorar e abrir dados (portas padrão, opções do provedor, mensagens de erro).

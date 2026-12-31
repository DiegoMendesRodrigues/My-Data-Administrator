# Conectores oficiais

Versões testadas de cada banco e driver: [compatibilidade](compatibilidade.md).

Conectores das Fases 2 e 6 (EFT §3.5 e §25). Todos rodam no processo do aplicativo, são registrados no `ConnectorRegistry` pelo composition root (`DesktopHost`) e passam pela mesma suíte de contrato (`ConnectorContractTests`). Não há carregamento de plugins (EFT §2.2).

| Conector | Documento | Driver | ADR |
|---|---|---|---|
| SQLite | [sqlite.md](sqlite.md) | Microsoft.Data.Sqlite 10.0 | [ADR-MDA-009](../ADR/ADR-MDA-009-driver-sqlite.md) |
| PostgreSQL | [postgresql.md](postgresql.md) | Npgsql 10.0 | [ADR-MDA-010](../ADR/ADR-MDA-010-driver-postgresql.md) |
| SQL Server | [sqlserver.md](sqlserver.md) | Microsoft.Data.SqlClient 7.1 | [ADR-MDA-011](../ADR/ADR-MDA-011-driver-sqlserver.md) |
| MySQL e MariaDB | [mysql-mariadb.md](mysql-mariadb.md) | MySqlConnector 2.6 | [ADR-MDA-012](../ADR/ADR-MDA-012-driver-mysql-mariadb.md) |
| DuckDB | [duckdb.md](duckdb.md) | DuckDB.NET.Data.Full 2.0 | [ADR-MDA-013](../ADR/ADR-MDA-013-driver-duckdb.md) |
| MongoDB, FerretDB | [mongodb.md](mongodb.md), [ferretdb.md](ferretdb.md) | MongoDB.Driver | [ADR-MDA-023](../ADR/ADR-MDA-023-conectores-de-documentos-mongodb.md), [029](../ADR/ADR-MDA-029-valkey-e-ferretdb.md), [080](../ADR/ADR-MDA-080-edicao-mongodb.md) |
| Redis, Valkey | [redis.md](redis.md), [valkey.md](valkey.md) | StackExchange.Redis | [ADR-MDA-024](../ADR/ADR-MDA-024-conectores-chave-valor-redis.md), [029](../ADR/ADR-MDA-029-valkey-e-ferretdb.md), [081](../ADR/ADR-MDA-081-edicao-redis.md) |
| Aurora (PostgreSQL, MySQL, DSQL), Cloud SQL (3), AlloyDB, Azure SQL (2), SingleStore | [aurora-postgresql.md](aurora-postgresql.md), [aurora-mysql.md](aurora-mysql.md), [aurora-dsql.md](aurora-dsql.md), [cloudsql-postgresql.md](cloudsql-postgresql.md), [cloudsql-mysql.md](cloudsql-mysql.md), [cloudsql-sqlserver.md](cloudsql-sqlserver.md), [alloydb.md](alloydb.md), [azure-sql.md](azure-sql.md), [azure-sql-mi.md](azure-sql-mi.md), [singlestore.md](singlestore.md) | os do PostgreSQL, MySQL e SQL Server, mais AWSSDK.RDS/DSQL, Azure.Identity e Google.Apis.Auth | [ADR-MDA-030](../ADR/ADR-MDA-030-servicos-gerenciados-com-usuario-e-senha.md), [031](../ADR/ADR-MDA-031-autenticacao-por-identidade-da-nuvem.md) |
| Oracle | [oracle.md](oracle.md) | Oracle.ManagedDataAccess.Core | [ADR-MDA-032](../ADR/ADR-MDA-032-driver-oracle.md) |
| Firebird | [firebird.md](firebird.md) | FirebirdSql.Data.FirebirdClient 10.3 | [ADR-MDA-033](../ADR/ADR-MDA-033-driver-firebird.md) |
| CouchDB | [couchdb.md](couchdb.md) | HTTP (sem pacote) | [ADR-MDA-034](../ADR/ADR-MDA-034-couchdb.md) |
| Cassandra | [cassandra.md](cassandra.md) | CassandraCSharpDriver 3.23 | [ADR-MDA-035](../ADR/ADR-MDA-035-driver-cassandra.md) |
| Couchbase | [couchbase.md](couchbase.md) | HTTP (sem pacote) | [ADR-MDA-036](../ADR/ADR-MDA-036-couchbase.md) |
| DynamoDB | [dynamodb.md](dynamodb.md) | AWSSDK.DynamoDBv2 4.1 | [ADR-MDA-037](../ADR/ADR-MDA-037-driver-dynamodb.md) |
| Cosmos DB (API NoSQL) | [cosmosdb.md](cosmosdb.md) | Microsoft.Azure.Cosmos 3.65 | [ADR-MDA-038](../ADR/ADR-MDA-038-driver-cosmosdb.md) |

## Matriz de capacidades

Cada conector declara, por capacidade, se ela é completa, parcial, somente leitura ou não suportada (`CapabilityManifest`). A interface e os casos de uso consultam esse manifesto antes de oferecer uma operação. Assim, "não suportado pelo conector" aparece separado de "falhou por permissão ou dependência" (RF-MDA-015). Toda capacidade que não é completa traz uma explicação.

A tabela abaixo é gerada a partir dos manifestos. O teste `CapabilityMatrixTests` (em `tests/Contracts/Contracts.Connectors`) falha se ela divergir do código, e `MDA_UPDATE_DOCS=true` a regrava.

| Chave | Significado |
|---|---|
| `query.execute` | Executar SQL e ler os result sets |
| `query.cancel` | Cancelar um comando em execução, mantendo a sessão utilizável |
| `transactions` | Abrir, confirmar e desfazer transações explícitas |
| `metadata.browse` | Navegar pelos objetos no explorador |
| `metadata.create_script` | Gerar o DDL de um objeto (RF-MDA-011) |

<!-- capability-matrix:start -->
| | SQLite | PostgreSQL | SQL Server | MySQL | MariaDB | DuckDB | MongoDB | Redis | Valkey | Amazon Aurora PostgreSQL | Google AlloyDB for PostgreSQL | Amazon Aurora DSQL | Google Cloud SQL for PostgreSQL | Amazon Aurora MySQL | Google Cloud SQL for MySQL | SingleStore | Azure SQL Database | Azure SQL Managed Instance | Google Cloud SQL for SQL Server | FerretDB | Oracle Database | Firebird | IBM Db2 | ODBC | CouchDB | Couchbase | Azure Cosmos DB (NoSQL API) | Amazon DynamoDB | Cassandra |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| Id | `sqlite` | `postgresql` | `sqlserver` | `mysql` | `mariadb` | `duckdb` | `mongodb` | `redis` | `valkey` | `aurora-postgresql` | `alloydb` | `aurora-dsql` | `cloudsql-postgresql` | `aurora-mysql` | `cloudsql-mysql` | `singlestore` | `azure-sql` | `azure-sql-mi` | `cloudsql-sqlserver` | `ferretdb` | `oracle` | `firebird` | `db2` | `odbc` | `couchdb` | `couchbase` | `cosmosdb` | `dynamodb` | `cassandra` |
| Versão do conector | 1.0.0 | 1.0.0 | 1.0.0 | 1.0.0 | 1.0.0 | 1.0.0 | 1.0.0 | 1.0.0 | 1.0.0 | 1.0.0 | 1.0.0 | 1.0.0 | 1.0.0 | 1.0.0 | 1.0.0 | 1.0.0 | 1.0.0 | 1.0.0 | 1.0.0 | 1.0.0 | 1.0.0 | 1.0.0 | 1.0.0 | 1.0.0 | 1.0.0 | 1.0.0 | 1.0.0 | 1.0.0 | 1.0.0 |
| Autenticação | None | UsernamePassword, Integrated | UsernamePassword, Integrated | UsernamePassword | UsernamePassword | None, UsernamePassword | None, UsernamePassword | None, UsernamePassword | None, UsernamePassword | UsernamePassword, ExternalIdentity | UsernamePassword, ExternalIdentity | ExternalIdentity | UsernamePassword, ExternalIdentity | UsernamePassword, ExternalIdentity | UsernamePassword, ExternalIdentity | UsernamePassword | UsernamePassword, ExternalIdentity | UsernamePassword, ExternalIdentity | UsernamePassword, Integrated | None, UsernamePassword | UsernamePassword | UsernamePassword | UsernamePassword | UsernamePassword, None | None, UsernamePassword | None, UsernamePassword | UsernamePassword | None, UsernamePassword | None, UsernamePassword |
| Plataformas | windows, linux | windows, linux | windows, linux | windows, linux | windows, linux | windows, linux | windows, linux | windows, linux | windows, linux | windows, linux | windows, linux | windows, linux | windows, linux | windows, linux | windows, linux | windows, linux | windows, linux | windows, linux | windows, linux | windows, linux | windows, linux | windows, linux | windows, linux | windows, linux | windows, linux | windows, linux | windows, linux | windows, linux | windows, linux |
| `query.execute` | Completa | Completa | Completa | Completa | Completa | Completa | Somente leitura | Somente leitura | Somente leitura | Completa | Completa | Completa | Completa | Completa | Completa | Completa | Completa | Completa | Completa | Somente leitura | Completa | Completa | Completa | Completa | Somente leitura | Somente leitura | Somente leitura | Somente leitura | Somente leitura |
| `query.cancel` | Completa | Completa | Completa | Completa | Completa | Completa | Completa | Parcial | Parcial | Completa | Completa | Completa | Completa | Completa | Completa | Completa | Completa | Completa | Completa | Completa | Completa | Completa | Parcial | Parcial | Completa | Completa | Completa | Completa | Parcial |
| `transactions` | Completa | Completa | Completa | Completa | Completa | Completa | Não suportada | Não suportada | Não suportada | Completa | Completa | Parcial | Completa | Completa | Completa | Parcial | Completa | Completa | Completa | Não suportada | Completa | Completa | Completa | Parcial | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada |
| `metadata.browse` | Completa | Completa | Completa | Completa | Completa | Completa | Parcial | Parcial | Parcial | Completa | Completa | Completa | Completa | Completa | Completa | Completa | Parcial | Completa | Completa | Parcial | Completa | Completa | Completa | Parcial | Parcial | Parcial | Parcial | Parcial | Parcial |
| `metadata.create_script` | Completa | Parcial | Parcial | Completa | Completa | Parcial | Não suportada | Não suportada | Não suportada | Parcial | Parcial | Parcial | Parcial | Completa | Completa | Completa | Parcial | Parcial | Parcial | Não suportada | Parcial | Parcial | Parcial | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada |
| `data.edit` | Completa | Completa | Completa | Completa | Completa | Completa | Não suportada | Não suportada | Não suportada | Completa | Completa | Parcial | Completa | Completa | Completa | Parcial | Completa | Completa | Completa | Não suportada | Completa | Completa | Completa | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada |
| `data.document_edit` | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Parcial | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Parcial | Não suportada | Não suportada | Não suportada | Não suportada | Parcial | Parcial | Parcial | Parcial | Parcial |
| `data.key_edit` | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Parcial | Parcial | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada |
| `data.container_admin` | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Parcial | Parcial | Parcial | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Parcial | Não suportada | Não suportada | Não suportada | Não suportada | Parcial | Parcial | Parcial | Parcial | Parcial |
| `data.index_admin` | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Parcial | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Parcial | Não suportada | Não suportada | Não suportada | Não suportada | Parcial | Parcial | Parcial | Parcial | Parcial |
| `data.export` | Completa | Completa | Completa | Completa | Completa | Completa | Não suportada | Não suportada | Não suportada | Completa | Completa | Completa | Completa | Completa | Completa | Completa | Completa | Completa | Completa | Não suportada | Completa | Completa | Completa | Completa | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada |
| `data.import` | Completa | Completa | Completa | Completa | Completa | Completa | Não suportada | Não suportada | Não suportada | Completa | Completa | Parcial | Completa | Completa | Completa | Parcial | Completa | Completa | Completa | Não suportada | Parcial | Parcial | Completa | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada |
| `admin.table.create` | Completa | Completa | Completa | Completa | Completa | Completa | Não suportada | Não suportada | Não suportada | Completa | Completa | Completa | Completa | Completa | Completa | Parcial | Completa | Completa | Completa | Não suportada | Completa | Completa | Parcial | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada |
| `admin.table.rename` | Completa | Completa | Completa | Completa | Completa | Parcial | Não suportada | Não suportada | Não suportada | Completa | Completa | Completa | Completa | Completa | Completa | Parcial | Completa | Completa | Completa | Não suportada | Completa | Não suportada | Parcial | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada |
| `admin.table.truncate` | Parcial | Completa | Completa | Completa | Completa | Completa | Não suportada | Não suportada | Não suportada | Completa | Completa | Completa | Completa | Completa | Completa | Parcial | Completa | Completa | Completa | Não suportada | Completa | Parcial | Parcial | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada |
| `admin.table.drop` | Completa | Completa | Completa | Completa | Completa | Completa | Não suportada | Não suportada | Não suportada | Completa | Completa | Completa | Completa | Completa | Completa | Parcial | Completa | Completa | Completa | Não suportada | Completa | Completa | Completa | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada |
| `admin.schema.create` | Não suportada | Completa | Completa | Não suportada | Não suportada | Completa | Não suportada | Não suportada | Não suportada | Completa | Completa | Completa | Completa | Não suportada | Não suportada | Parcial | Completa | Completa | Completa | Não suportada | Não suportada | Não suportada | Parcial | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada |
| `admin.schema.drop` | Não suportada | Completa | Completa | Não suportada | Não suportada | Completa | Não suportada | Não suportada | Não suportada | Completa | Completa | Completa | Completa | Não suportada | Não suportada | Parcial | Completa | Completa | Completa | Não suportada | Não suportada | Não suportada | Parcial | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada |
| `admin.object.drop` | Completa | Completa | Completa | Completa | Completa | Completa | Não suportada | Não suportada | Não suportada | Completa | Completa | Completa | Completa | Completa | Completa | Parcial | Completa | Completa | Completa | Não suportada | Completa | Completa | Parcial | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada |
| `admin.sequence.write` | Não suportada | Completa | Completa | Não suportada | Completa | Parcial | Não suportada | Não suportada | Não suportada | Completa | Completa | Completa | Completa | Não suportada | Não suportada | Não suportada | Completa | Completa | Completa | Não suportada | Completa | Parcial | Parcial | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada |
| `admin.index.create` | Completa | Completa | Completa | Completa | Completa | Completa | Não suportada | Não suportada | Não suportada | Completa | Completa | Completa | Completa | Completa | Completa | Parcial | Completa | Completa | Completa | Não suportada | Completa | Completa | Completa | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada |
| `admin.index.drop` | Completa | Completa | Completa | Completa | Completa | Completa | Não suportada | Não suportada | Não suportada | Completa | Completa | Completa | Completa | Completa | Completa | Parcial | Completa | Completa | Completa | Não suportada | Completa | Completa | Completa | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada |
| `schema.read` | Completa | Completa | Completa | Completa | Completa | Completa | Não suportada | Não suportada | Não suportada | Completa | Completa | Parcial | Completa | Completa | Completa | Parcial | Completa | Completa | Completa | Não suportada | Completa | Completa | Completa | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada |
| `schema.sync` | Parcial | Completa | Parcial | Completa | Completa | Parcial | Não suportada | Não suportada | Não suportada | Completa | Completa | Não suportada | Completa | Completa | Completa | Parcial | Parcial | Parcial | Parcial | Não suportada | Completa | Completa | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada |
| `schema.transactional_ddl` | Completa | Completa | Completa | Não suportada | Não suportada | Completa | Não suportada | Não suportada | Não suportada | Completa | Completa | Não suportada | Completa | Não suportada | Não suportada | Não suportada | Completa | Completa | Completa | Não suportada | Não suportada | Completa | Completa | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada |
| `data.transfer` | Completa | Completa | Completa | Completa | Completa | Completa | Não suportada | Não suportada | Não suportada | Completa | Completa | Parcial | Completa | Completa | Completa | Parcial | Completa | Completa | Completa | Não suportada | Parcial | Parcial | Completa | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada |
| `data.browse` | Completa | Completa | Completa | Completa | Completa | Completa | Parcial | Parcial | Parcial | Completa | Completa | Completa | Completa | Completa | Completa | Completa | Completa | Completa | Completa | Parcial | Completa | Completa | Completa | Parcial | Parcial | Parcial | Parcial | Parcial | Parcial |
| `access.read` | Não suportada | Completa | Completa | Completa | Completa | Não suportada | Não suportada | Não suportada | Não suportada | Completa | Completa | Não suportada | Completa | Completa | Completa | Parcial | Parcial | Completa | Completa | Não suportada | Completa | Completa | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada |
| `access.principals.write` | Não suportada | Completa | Completa | Completa | Completa | Não suportada | Não suportada | Não suportada | Não suportada | Completa | Completa | Não suportada | Completa | Completa | Completa | Parcial | Parcial | Completa | Completa | Não suportada | Completa | Completa | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada |
| `access.privileges.write` | Não suportada | Completa | Completa | Completa | Completa | Não suportada | Não suportada | Não suportada | Não suportada | Completa | Completa | Não suportada | Completa | Completa | Completa | Parcial | Parcial | Completa | Completa | Não suportada | Completa | Completa | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada | Não suportada |
| `query.execute` (perfil somente leitura) | Somente leitura | Somente leitura | Somente leitura | Somente leitura | Somente leitura | Somente leitura | Somente leitura | Somente leitura | Somente leitura | Somente leitura | Somente leitura | Somente leitura | Somente leitura | Somente leitura | Somente leitura | Somente leitura | Somente leitura | Somente leitura | Somente leitura | Somente leitura | Somente leitura | Somente leitura | Somente leitura | Somente leitura | Somente leitura | Somente leitura | Somente leitura | Somente leitura | Somente leitura |

Observações declaradas pelos conectores (texto do manifesto):

- **SQLite**, `schema.sync`: SQLite cannot alter or drop a column's type, nullability or default, nor add or drop a constraint on an existing table; those steps appear as incompatibilities and block the script.
- **SQLite**, `data.document_edit`: A relational database has no documents to edit.
- **SQLite**, `data.container_admin`: A relational database is administered by its own screens.
- **SQLite**, `data.index_admin`: A relational database is administered by its own screens.
- **SQLite**, `data.key_edit`: A relational database has no keys to edit.
- **SQLite**, `admin.table.truncate`: SQLite has no TRUNCATE: the rows are removed with DELETE, so triggers fire and AUTOINCREMENT counters do not restart.
- **SQLite**, `admin.schema.create`: A schema here is the database or the user, or does not exist.
- **SQLite**, `admin.schema.drop`: A schema here is the database or the user, or does not exist.
- **SQLite**, `admin.sequence.write`: SQLite has no sequences.
- **SQLite**, `access.read`: Users and roles are not managed for this database (ADR-MDA-069).
- **SQLite**, `access.principals.write`: Users and roles are not managed for this database (ADR-MDA-069).
- **SQLite**, `access.privileges.write`: Users and roles are not managed for this database (ADR-MDA-069).
- **SQLite**, `query.execute` (somente leitura): The database file is opened read-only.
- **PostgreSQL**, `data.document_edit`: A relational database has no documents to edit.
- **PostgreSQL**, `data.container_admin`: A relational database is administered by its own screens.
- **PostgreSQL**, `data.index_admin`: A relational database is administered by its own screens.
- **PostgreSQL**, `data.key_edit`: A relational database has no keys to edit.
- **PostgreSQL**, `metadata.create_script`: Table scripts are rebuilt from the catalog: columns, defaults, constraints and indexes.
- **PostgreSQL**, `query.execute` (somente leitura): Sessions run with default_transaction_read_only=on.
- **SQL Server**, `schema.sync`: SQL Server keeps a default as a named constraint, so a change of default is not scripted.
- **SQL Server**, `data.document_edit`: A relational database has no documents to edit.
- **SQL Server**, `data.container_admin`: A relational database is administered by its own screens.
- **SQL Server**, `data.index_admin`: A relational database is administered by its own screens.
- **SQL Server**, `data.key_edit`: A relational database has no keys to edit.
- **SQL Server**, `metadata.create_script`: Table scripts are rebuilt from the catalog: columns, keys, foreign keys, checks, defaults and indexes.
- **SQL Server**, `query.execute` (somente leitura): Each command runs in a transaction that is rolled back if it changed data.
- **MySQL**, `schema.transactional_ddl`: MySQL and MariaDB commit each DDL statement on its own; a failure in the middle leaves the earlier steps applied.
- **MySQL**, `data.document_edit`: A relational database has no documents to edit.
- **MySQL**, `data.container_admin`: A relational database is administered by its own screens.
- **MySQL**, `data.index_admin`: A relational database is administered by its own screens.
- **MySQL**, `data.key_edit`: A relational database has no keys to edit.
- **MySQL**, `admin.schema.create`: A schema here is the database or the user, or does not exist.
- **MySQL**, `admin.schema.drop`: A schema here is the database or the user, or does not exist.
- **MySQL**, `admin.sequence.write`: MySQL has no sequences.
- **MySQL**, `query.execute` (somente leitura): Sessions run SET SESSION TRANSACTION READ ONLY.
- **MariaDB**, `schema.transactional_ddl`: MySQL and MariaDB commit each DDL statement on its own; a failure in the middle leaves the earlier steps applied.
- **MariaDB**, `data.document_edit`: A relational database has no documents to edit.
- **MariaDB**, `data.container_admin`: A relational database is administered by its own screens.
- **MariaDB**, `data.index_admin`: A relational database is administered by its own screens.
- **MariaDB**, `data.key_edit`: A relational database has no keys to edit.
- **MariaDB**, `admin.schema.create`: A schema here is the database or the user, or does not exist.
- **MariaDB**, `admin.schema.drop`: A schema here is the database or the user, or does not exist.
- **MariaDB**, `query.execute` (somente leitura): Sessions run SET SESSION TRANSACTION READ ONLY.
- **DuckDB**, `transactions`: Snapshot isolation only.
- **DuckDB**, `schema.sync`: DuckDB cannot add or drop constraints on an existing table; those steps appear as incompatibilities and block the script.
- **DuckDB**, `data.document_edit`: A relational database has no documents to edit.
- **DuckDB**, `data.container_admin`: A relational database is administered by its own screens.
- **DuckDB**, `data.index_admin`: A relational database is administered by its own screens.
- **DuckDB**, `data.key_edit`: A relational database has no keys to edit.
- **DuckDB**, `admin.table.rename`: DuckDB refuses to rename a table that an index or another catalog entry depends on.
- **DuckDB**, `admin.sequence.write`: DuckDB creates and drops sequences but cannot alter one.
- **DuckDB**, `access.read`: Users and roles are not managed for this database (ADR-MDA-069).
- **DuckDB**, `access.principals.write`: Users and roles are not managed for this database (ADR-MDA-069).
- **DuckDB**, `access.privileges.write`: Users and roles are not managed for this database (ADR-MDA-069).
- **DuckDB**, `metadata.create_script`: Constraints have no separate script; they are part of the table.
- **DuckDB**, `query.execute` (somente leitura): A database file is opened with ACCESS_MODE=READ_ONLY; on a DuckDB server the application refuses what is not a read.
- **MongoDB**, `query.execute`: Only find and countDocuments, written as a JSON command; no SQL.
- **MongoDB**, `metadata.browse`: Fields are inferred from a sample of 100 documents.
- **MongoDB**, `metadata.create_script`: Collections have no create script.
- **MongoDB**, `data.browse`: Paged by offset, sorted by _id unless a sort is chosen; nested values appear as JSON.
- **MongoDB**, `data.document_edit`: One document at a time, confirmed; nested values are edited inside their top-level field; views and time series are read-only.
- **MongoDB**, `data.container_admin`: Databases, collections, views and validators; no time series or capped options.
- **MongoDB**, `data.index_admin`: Indexes are created and removed; to change one, remove it and create it again.
- **MongoDB**, `transactions`: Commands are read-only (ADR-MDA-023); writes go through the screens of one document or one collection (ADR-MDA-080, 096).
- **MongoDB**, `schema.read`: The connector has no relational structure to read.
- **MongoDB**, `data.transfer`: The connector is read-only and has no tables to write.
- **MongoDB**, `schema.sync`: The connector has no relational structure to change.
- **MongoDB**, `schema.transactional_ddl`: The connector has no DDL.
- **MongoDB**, `data.edit`: Commands are read-only (ADR-MDA-023); writes go through the screens of one document or one collection (ADR-MDA-080, 096).
- **MongoDB**, `data.key_edit`: The connector does not edit keys.
- **MongoDB**, `data.export`: Commands are read-only (ADR-MDA-023); writes go through the screens of one document or one collection (ADR-MDA-080, 096).
- **MongoDB**, `data.import`: Commands are read-only (ADR-MDA-023); writes go through the screens of one document or one collection (ADR-MDA-080, 096).
- **MongoDB**, `admin.table.create`: Commands are read-only (ADR-MDA-023); writes go through the screens of one document or one collection (ADR-MDA-080, 096).
- **MongoDB**, `admin.table.rename`: Commands are read-only (ADR-MDA-023); writes go through the screens of one document or one collection (ADR-MDA-080, 096).
- **MongoDB**, `admin.table.truncate`: Commands are read-only (ADR-MDA-023); writes go through the screens of one document or one collection (ADR-MDA-080, 096).
- **MongoDB**, `admin.table.drop`: Commands are read-only (ADR-MDA-023); writes go through the screens of one document or one collection (ADR-MDA-080, 096).
- **MongoDB**, `admin.schema.create`: Commands are read-only (ADR-MDA-023); writes go through the screens of one document or one collection (ADR-MDA-080, 096).
- **MongoDB**, `admin.schema.drop`: Commands are read-only (ADR-MDA-023); writes go through the screens of one document or one collection (ADR-MDA-080, 096).
- **MongoDB**, `admin.object.drop`: Commands are read-only (ADR-MDA-023); writes go through the screens of one document or one collection (ADR-MDA-080, 096).
- **MongoDB**, `admin.sequence.write`: Commands are read-only (ADR-MDA-023); writes go through the screens of one document or one collection (ADR-MDA-080, 096).
- **MongoDB**, `admin.index.create`: Commands are read-only (ADR-MDA-023); writes go through the screens of one document or one collection (ADR-MDA-080, 096).
- **MongoDB**, `admin.index.drop`: Commands are read-only (ADR-MDA-023); writes go through the screens of one document or one collection (ADR-MDA-080, 096).
- **MongoDB**, `access.read`: Commands are read-only (ADR-MDA-023); writes go through the screens of one document or one collection (ADR-MDA-080, 096).
- **MongoDB**, `access.principals.write`: Commands are read-only (ADR-MDA-023); writes go through the screens of one document or one collection (ADR-MDA-080, 096).
- **MongoDB**, `access.privileges.write`: Commands are read-only (ADR-MDA-023); writes go through the screens of one document or one collection (ADR-MDA-080, 096).
- **MongoDB**, `query.execute` (somente leitura): Only find and countDocuments, written as a JSON command; no SQL.
- **Redis**, `query.execute`: Only scan, read and info, written as a JSON command; no SQL.
- **Redis**, `query.cancel`: The call stops waiting at once; the server finishes the command.
- **Redis**, `metadata.browse`: Databases with keys and one table of keys per database; values are read with the read command.
- **Redis**, `metadata.create_script`: Keys have no create script.
- **Redis**, `data.browse`: Keys in order over the first 100,000 matches; filter by key and type only; no sort.
- **Redis**, `data.key_edit`: One key at a time, confirmed; text, hash, list, set, sorted set and stream entries and groups; binary values as hexadecimal; modules are not edited.
- **Redis**, `data.container_admin`: Only emptying a logical database (FLUSHDB), on a single server.
- **Redis**, `transactions`: Commands are read-only (ADR-MDA-024); only one key at a time is changed (ADR-MDA-081).
- **Redis**, `schema.read`: The connector has no relational structure to read.
- **Redis**, `data.transfer`: The connector is read-only and has no tables to write.
- **Redis**, `schema.sync`: The connector has no relational structure to change.
- **Redis**, `schema.transactional_ddl`: The connector has no DDL.
- **Redis**, `data.edit`: Commands are read-only (ADR-MDA-024); only one key at a time is changed (ADR-MDA-081).
- **Redis**, `data.document_edit`: The connector does not edit documents.
- **Redis**, `data.index_admin`: Commands are read-only (ADR-MDA-024); only one key at a time is changed (ADR-MDA-081).
- **Redis**, `data.export`: Commands are read-only (ADR-MDA-024); only one key at a time is changed (ADR-MDA-081).
- **Redis**, `data.import`: Commands are read-only (ADR-MDA-024); only one key at a time is changed (ADR-MDA-081).
- **Redis**, `admin.table.create`: Commands are read-only (ADR-MDA-024); only one key at a time is changed (ADR-MDA-081).
- **Redis**, `admin.table.rename`: Commands are read-only (ADR-MDA-024); only one key at a time is changed (ADR-MDA-081).
- **Redis**, `admin.table.truncate`: Commands are read-only (ADR-MDA-024); only one key at a time is changed (ADR-MDA-081).
- **Redis**, `admin.table.drop`: Commands are read-only (ADR-MDA-024); only one key at a time is changed (ADR-MDA-081).
- **Redis**, `admin.schema.create`: Commands are read-only (ADR-MDA-024); only one key at a time is changed (ADR-MDA-081).
- **Redis**, `admin.schema.drop`: Commands are read-only (ADR-MDA-024); only one key at a time is changed (ADR-MDA-081).
- **Redis**, `admin.object.drop`: Commands are read-only (ADR-MDA-024); only one key at a time is changed (ADR-MDA-081).
- **Redis**, `admin.sequence.write`: Commands are read-only (ADR-MDA-024); only one key at a time is changed (ADR-MDA-081).
- **Redis**, `admin.index.create`: Commands are read-only (ADR-MDA-024); only one key at a time is changed (ADR-MDA-081).
- **Redis**, `admin.index.drop`: Commands are read-only (ADR-MDA-024); only one key at a time is changed (ADR-MDA-081).
- **Redis**, `access.read`: Commands are read-only (ADR-MDA-024); only one key at a time is changed (ADR-MDA-081).
- **Redis**, `access.principals.write`: Commands are read-only (ADR-MDA-024); only one key at a time is changed (ADR-MDA-081).
- **Redis**, `access.privileges.write`: Commands are read-only (ADR-MDA-024); only one key at a time is changed (ADR-MDA-081).
- **Redis**, `query.execute` (somente leitura): Only scan, read and info, written as a JSON command; no SQL.
- **Valkey**, `query.execute`: Only scan, read and info, written as a JSON command; no SQL.
- **Valkey**, `query.cancel`: The call stops waiting at once; the server finishes the command.
- **Valkey**, `metadata.browse`: Databases with keys and one table of keys per database; values are read with the read command.
- **Valkey**, `metadata.create_script`: Keys have no create script.
- **Valkey**, `data.browse`: Keys in order over the first 100,000 matches; filter by key and type only; no sort.
- **Valkey**, `data.key_edit`: One key at a time, confirmed; text, hash, list, set, sorted set and stream entries and groups; binary values as hexadecimal; modules are not edited.
- **Valkey**, `data.container_admin`: Only emptying a logical database (FLUSHDB), on a single server.
- **Valkey**, `transactions`: Commands are read-only (ADR-MDA-024); only one key at a time is changed (ADR-MDA-081).
- **Valkey**, `schema.read`: The connector has no relational structure to read.
- **Valkey**, `data.transfer`: The connector is read-only and has no tables to write.
- **Valkey**, `schema.sync`: The connector has no relational structure to change.
- **Valkey**, `schema.transactional_ddl`: The connector has no DDL.
- **Valkey**, `data.edit`: Commands are read-only (ADR-MDA-024); only one key at a time is changed (ADR-MDA-081).
- **Valkey**, `data.document_edit`: The connector does not edit documents.
- **Valkey**, `data.index_admin`: Commands are read-only (ADR-MDA-024); only one key at a time is changed (ADR-MDA-081).
- **Valkey**, `data.export`: Commands are read-only (ADR-MDA-024); only one key at a time is changed (ADR-MDA-081).
- **Valkey**, `data.import`: Commands are read-only (ADR-MDA-024); only one key at a time is changed (ADR-MDA-081).
- **Valkey**, `admin.table.create`: Commands are read-only (ADR-MDA-024); only one key at a time is changed (ADR-MDA-081).
- **Valkey**, `admin.table.rename`: Commands are read-only (ADR-MDA-024); only one key at a time is changed (ADR-MDA-081).
- **Valkey**, `admin.table.truncate`: Commands are read-only (ADR-MDA-024); only one key at a time is changed (ADR-MDA-081).
- **Valkey**, `admin.table.drop`: Commands are read-only (ADR-MDA-024); only one key at a time is changed (ADR-MDA-081).
- **Valkey**, `admin.schema.create`: Commands are read-only (ADR-MDA-024); only one key at a time is changed (ADR-MDA-081).
- **Valkey**, `admin.schema.drop`: Commands are read-only (ADR-MDA-024); only one key at a time is changed (ADR-MDA-081).
- **Valkey**, `admin.object.drop`: Commands are read-only (ADR-MDA-024); only one key at a time is changed (ADR-MDA-081).
- **Valkey**, `admin.sequence.write`: Commands are read-only (ADR-MDA-024); only one key at a time is changed (ADR-MDA-081).
- **Valkey**, `admin.index.create`: Commands are read-only (ADR-MDA-024); only one key at a time is changed (ADR-MDA-081).
- **Valkey**, `admin.index.drop`: Commands are read-only (ADR-MDA-024); only one key at a time is changed (ADR-MDA-081).
- **Valkey**, `access.read`: Commands are read-only (ADR-MDA-024); only one key at a time is changed (ADR-MDA-081).
- **Valkey**, `access.principals.write`: Commands are read-only (ADR-MDA-024); only one key at a time is changed (ADR-MDA-081).
- **Valkey**, `access.privileges.write`: Commands are read-only (ADR-MDA-024); only one key at a time is changed (ADR-MDA-081).
- **Valkey**, `query.execute` (somente leitura): Only scan, read and info, written as a JSON command; no SQL.
- **Amazon Aurora PostgreSQL**, `data.document_edit`: A relational database has no documents to edit.
- **Amazon Aurora PostgreSQL**, `data.container_admin`: A relational database is administered by its own screens.
- **Amazon Aurora PostgreSQL**, `data.index_admin`: A relational database is administered by its own screens.
- **Amazon Aurora PostgreSQL**, `data.key_edit`: A relational database has no keys to edit.
- **Amazon Aurora PostgreSQL**, `metadata.create_script`: Table scripts are rebuilt from the catalog: columns, defaults, constraints and indexes.
- **Amazon Aurora PostgreSQL**, `query.execute` (somente leitura): Sessions run with default_transaction_read_only=on.
- **Google AlloyDB for PostgreSQL**, `data.document_edit`: A relational database has no documents to edit.
- **Google AlloyDB for PostgreSQL**, `data.container_admin`: A relational database is administered by its own screens.
- **Google AlloyDB for PostgreSQL**, `data.index_admin`: A relational database is administered by its own screens.
- **Google AlloyDB for PostgreSQL**, `data.key_edit`: A relational database has no keys to edit.
- **Google AlloyDB for PostgreSQL**, `metadata.create_script`: Table scripts are rebuilt from the catalog: columns, defaults, constraints and indexes.
- **Google AlloyDB for PostgreSQL**, `query.execute` (somente leitura): Sessions run with default_transaction_read_only=on.
- **Amazon Aurora DSQL**, `transactions`: Optimistic concurrency: a conflicting transaction fails and must be retried. Aurora DSQL has no foreign keys, one DDL statement per transaction and at most 3,000 rows changed per transaction.
- **Amazon Aurora DSQL**, `schema.read`: No foreign keys exist to read. Not verified against the service (paid, outside the CI).
- **Amazon Aurora DSQL**, `data.transfer`: Aurora DSQL has no foreign keys, one DDL statement per transaction and at most 3,000 rows changed per transaction.
- **Amazon Aurora DSQL**, `schema.sync`: Aurora DSQL has no foreign keys, one DDL statement per transaction and at most 3,000 rows changed per transaction.
- **Amazon Aurora DSQL**, `schema.transactional_ddl`: Aurora DSQL has no foreign keys, one DDL statement per transaction and at most 3,000 rows changed per transaction.
- **Amazon Aurora DSQL**, `data.edit`: A conflicting transaction fails when saved and nothing is kept. Aurora DSQL has no foreign keys, one DDL statement per transaction and at most 3,000 rows changed per transaction.
- **Amazon Aurora DSQL**, `data.document_edit`: A relational database has no documents to edit.
- **Amazon Aurora DSQL**, `data.container_admin`: A relational database is administered by its own screens.
- **Amazon Aurora DSQL**, `data.index_admin`: A relational database is administered by its own screens.
- **Amazon Aurora DSQL**, `data.key_edit`: A relational database has no keys to edit.
- **Amazon Aurora DSQL**, `data.import`: Aurora DSQL has no foreign keys, one DDL statement per transaction and at most 3,000 rows changed per transaction.
- **Amazon Aurora DSQL**, `access.read`: Access is managed by IAM in Aurora DSQL.
- **Amazon Aurora DSQL**, `access.principals.write`: Access is managed by IAM in Aurora DSQL.
- **Amazon Aurora DSQL**, `access.privileges.write`: Access is managed by IAM in Aurora DSQL.
- **Amazon Aurora DSQL**, `metadata.create_script`: Table scripts are rebuilt from the catalog: columns, defaults, constraints and indexes.
- **Amazon Aurora DSQL**, `query.execute` (somente leitura): Sessions run with default_transaction_read_only=on.
- **Google Cloud SQL for PostgreSQL**, `data.document_edit`: A relational database has no documents to edit.
- **Google Cloud SQL for PostgreSQL**, `data.container_admin`: A relational database is administered by its own screens.
- **Google Cloud SQL for PostgreSQL**, `data.index_admin`: A relational database is administered by its own screens.
- **Google Cloud SQL for PostgreSQL**, `data.key_edit`: A relational database has no keys to edit.
- **Google Cloud SQL for PostgreSQL**, `metadata.create_script`: Table scripts are rebuilt from the catalog: columns, defaults, constraints and indexes.
- **Google Cloud SQL for PostgreSQL**, `query.execute` (somente leitura): Sessions run with default_transaction_read_only=on.
- **Amazon Aurora MySQL**, `schema.transactional_ddl`: MySQL and MariaDB commit each DDL statement on its own; a failure in the middle leaves the earlier steps applied.
- **Amazon Aurora MySQL**, `data.document_edit`: A relational database has no documents to edit.
- **Amazon Aurora MySQL**, `data.container_admin`: A relational database is administered by its own screens.
- **Amazon Aurora MySQL**, `data.index_admin`: A relational database is administered by its own screens.
- **Amazon Aurora MySQL**, `data.key_edit`: A relational database has no keys to edit.
- **Amazon Aurora MySQL**, `admin.schema.create`: A schema here is the database or the user, or does not exist.
- **Amazon Aurora MySQL**, `admin.schema.drop`: A schema here is the database or the user, or does not exist.
- **Amazon Aurora MySQL**, `admin.sequence.write`: MySQL has no sequences.
- **Amazon Aurora MySQL**, `query.execute` (somente leitura): Sessions run SET SESSION TRANSACTION READ ONLY.
- **Google Cloud SQL for MySQL**, `schema.transactional_ddl`: MySQL and MariaDB commit each DDL statement on its own; a failure in the middle leaves the earlier steps applied.
- **Google Cloud SQL for MySQL**, `data.document_edit`: A relational database has no documents to edit.
- **Google Cloud SQL for MySQL**, `data.container_admin`: A relational database is administered by its own screens.
- **Google Cloud SQL for MySQL**, `data.index_admin`: A relational database is administered by its own screens.
- **Google Cloud SQL for MySQL**, `data.key_edit`: A relational database has no keys to edit.
- **Google Cloud SQL for MySQL**, `admin.schema.create`: A schema here is the database or the user, or does not exist.
- **Google Cloud SQL for MySQL**, `admin.schema.drop`: A schema here is the database or the user, or does not exist.
- **Google Cloud SQL for MySQL**, `admin.sequence.write`: MySQL has no sequences.
- **Google Cloud SQL for MySQL**, `query.execute` (somente leitura): Sessions run SET SESSION TRANSACTION READ ONLY.
- **SingleStore**, `transactions`: Only READ COMMITTED transactions. Not verified against a SingleStore server (paid service, outside the CI).
- **SingleStore**, `schema.read`: Foreign keys are read as declared but SingleStore does not enforce them. Not verified against a SingleStore server (paid service, outside the CI).
- **SingleStore**, `data.transfer`: Not verified against a SingleStore server (paid service, outside the CI).
- **SingleStore**, `schema.sync`: Foreign keys are not enforced by the server, so a synchronized key only documents the model. Not verified against a SingleStore server (paid service, outside the CI).
- **SingleStore**, `schema.transactional_ddl`: MySQL and MariaDB commit each DDL statement on its own; a failure in the middle leaves the earlier steps applied.
- **SingleStore**, `data.edit`: Not verified against a SingleStore server (paid service, outside the CI).
- **SingleStore**, `data.document_edit`: A relational database has no documents to edit.
- **SingleStore**, `data.container_admin`: A relational database is administered by its own screens.
- **SingleStore**, `data.index_admin`: A relational database is administered by its own screens.
- **SingleStore**, `data.key_edit`: A relational database has no keys to edit.
- **SingleStore**, `data.import`: Not verified against a SingleStore server (paid service, outside the CI).
- **SingleStore**, `admin.table.create`: Not verified against a SingleStore server (paid service, outside the CI).
- **SingleStore**, `admin.table.rename`: Not verified against a SingleStore server (paid service, outside the CI).
- **SingleStore**, `admin.table.truncate`: Not verified against a SingleStore server (paid service, outside the CI).
- **SingleStore**, `admin.table.drop`: Not verified against a SingleStore server (paid service, outside the CI).
- **SingleStore**, `admin.schema.create`: Not verified against a SingleStore server (paid service, outside the CI).
- **SingleStore**, `admin.schema.drop`: Not verified against a SingleStore server (paid service, outside the CI).
- **SingleStore**, `admin.object.drop`: Not verified against a SingleStore server (paid service, outside the CI).
- **SingleStore**, `admin.sequence.write`: MySQL has no sequences.
- **SingleStore**, `admin.index.create`: Not verified against a SingleStore server (paid service, outside the CI).
- **SingleStore**, `admin.index.drop`: Not verified against a SingleStore server (paid service, outside the CI).
- **SingleStore**, `access.read`: Not verified against a SingleStore server (paid service, outside the CI).
- **SingleStore**, `access.principals.write`: Not verified against a SingleStore server (paid service, outside the CI).
- **SingleStore**, `access.privileges.write`: Not verified against a SingleStore server (paid service, outside the CI).
- **SingleStore**, `query.execute` (somente leitura): Sessions run SET SESSION TRANSACTION READ ONLY.
- **Azure SQL Database**, `metadata.browse`: Azure SQL Database exposes only the database of the connection: the explorer lists that database, never the others of the server.
- **Azure SQL Database**, `schema.sync`: SQL Server keeps a default as a named constraint, so a change of default is not scripted.
- **Azure SQL Database**, `data.document_edit`: A relational database has no documents to edit.
- **Azure SQL Database**, `data.container_admin`: A relational database is administered by its own screens.
- **Azure SQL Database**, `data.index_admin`: A relational database is administered by its own screens.
- **Azure SQL Database**, `data.key_edit`: A relational database has no keys to edit.
- **Azure SQL Database**, `access.read`: Users and roles of the database only, with contained users; not verified against Azure SQL Database.
- **Azure SQL Database**, `access.principals.write`: Users and roles of the database only, with contained users; not verified against Azure SQL Database.
- **Azure SQL Database**, `access.privileges.write`: Users and roles of the database only, with contained users; not verified against Azure SQL Database.
- **Azure SQL Database**, `metadata.create_script`: Table scripts are rebuilt from the catalog: columns, keys, foreign keys, checks, defaults and indexes.
- **Azure SQL Database**, `query.execute` (somente leitura): Each command runs in a transaction that is rolled back if it changed data.
- **Azure SQL Managed Instance**, `schema.sync`: SQL Server keeps a default as a named constraint, so a change of default is not scripted.
- **Azure SQL Managed Instance**, `data.document_edit`: A relational database has no documents to edit.
- **Azure SQL Managed Instance**, `data.container_admin`: A relational database is administered by its own screens.
- **Azure SQL Managed Instance**, `data.index_admin`: A relational database is administered by its own screens.
- **Azure SQL Managed Instance**, `data.key_edit`: A relational database has no keys to edit.
- **Azure SQL Managed Instance**, `metadata.create_script`: Table scripts are rebuilt from the catalog: columns, keys, foreign keys, checks, defaults and indexes.
- **Azure SQL Managed Instance**, `query.execute` (somente leitura): Each command runs in a transaction that is rolled back if it changed data.
- **Google Cloud SQL for SQL Server**, `schema.sync`: SQL Server keeps a default as a named constraint, so a change of default is not scripted.
- **Google Cloud SQL for SQL Server**, `data.document_edit`: A relational database has no documents to edit.
- **Google Cloud SQL for SQL Server**, `data.container_admin`: A relational database is administered by its own screens.
- **Google Cloud SQL for SQL Server**, `data.index_admin`: A relational database is administered by its own screens.
- **Google Cloud SQL for SQL Server**, `data.key_edit`: A relational database has no keys to edit.
- **Google Cloud SQL for SQL Server**, `metadata.create_script`: Table scripts are rebuilt from the catalog: columns, keys, foreign keys, checks, defaults and indexes.
- **Google Cloud SQL for SQL Server**, `query.execute` (somente leitura): Each command runs in a transaction that is rolled back if it changed data.
- **FerretDB**, `query.execute`: Only find and countDocuments, written as a JSON command; no SQL.
- **FerretDB**, `metadata.browse`: Fields are inferred from a sample of 100 documents.
- **FerretDB**, `metadata.create_script`: Collections have no create script.
- **FerretDB**, `data.browse`: Paged by offset, sorted by _id unless a sort is chosen; nested values appear as JSON.
- **FerretDB**, `data.document_edit`: One document at a time, confirmed; nested values are edited inside their top-level field; views and time series are read-only.
- **FerretDB**, `data.container_admin`: Databases and collections; FerretDB has no views or validators (ADR-MDA-097).
- **FerretDB**, `data.index_admin`: Indexes are created and removed; to change one, remove it and create it again.
- **FerretDB**, `transactions`: Commands are read-only (ADR-MDA-023); writes go through the screens of one document or one collection (ADR-MDA-080, 096).
- **FerretDB**, `schema.read`: The connector has no relational structure to read.
- **FerretDB**, `data.transfer`: The connector is read-only and has no tables to write.
- **FerretDB**, `schema.sync`: The connector has no relational structure to change.
- **FerretDB**, `schema.transactional_ddl`: The connector has no DDL.
- **FerretDB**, `data.edit`: Commands are read-only (ADR-MDA-023); writes go through the screens of one document or one collection (ADR-MDA-080, 096).
- **FerretDB**, `data.key_edit`: The connector does not edit keys.
- **FerretDB**, `data.export`: Commands are read-only (ADR-MDA-023); writes go through the screens of one document or one collection (ADR-MDA-080, 096).
- **FerretDB**, `data.import`: Commands are read-only (ADR-MDA-023); writes go through the screens of one document or one collection (ADR-MDA-080, 096).
- **FerretDB**, `admin.table.create`: Commands are read-only (ADR-MDA-023); writes go through the screens of one document or one collection (ADR-MDA-080, 096).
- **FerretDB**, `admin.table.rename`: Commands are read-only (ADR-MDA-023); writes go through the screens of one document or one collection (ADR-MDA-080, 096).
- **FerretDB**, `admin.table.truncate`: Commands are read-only (ADR-MDA-023); writes go through the screens of one document or one collection (ADR-MDA-080, 096).
- **FerretDB**, `admin.table.drop`: Commands are read-only (ADR-MDA-023); writes go through the screens of one document or one collection (ADR-MDA-080, 096).
- **FerretDB**, `admin.schema.create`: Commands are read-only (ADR-MDA-023); writes go through the screens of one document or one collection (ADR-MDA-080, 096).
- **FerretDB**, `admin.schema.drop`: Commands are read-only (ADR-MDA-023); writes go through the screens of one document or one collection (ADR-MDA-080, 096).
- **FerretDB**, `admin.object.drop`: Commands are read-only (ADR-MDA-023); writes go through the screens of one document or one collection (ADR-MDA-080, 096).
- **FerretDB**, `admin.sequence.write`: Commands are read-only (ADR-MDA-023); writes go through the screens of one document or one collection (ADR-MDA-080, 096).
- **FerretDB**, `admin.index.create`: Commands are read-only (ADR-MDA-023); writes go through the screens of one document or one collection (ADR-MDA-080, 096).
- **FerretDB**, `admin.index.drop`: Commands are read-only (ADR-MDA-023); writes go through the screens of one document or one collection (ADR-MDA-080, 096).
- **FerretDB**, `access.read`: Commands are read-only (ADR-MDA-023); writes go through the screens of one document or one collection (ADR-MDA-080, 096).
- **FerretDB**, `access.principals.write`: Commands are read-only (ADR-MDA-023); writes go through the screens of one document or one collection (ADR-MDA-080, 096).
- **FerretDB**, `access.privileges.write`: Commands are read-only (ADR-MDA-023); writes go through the screens of one document or one collection (ADR-MDA-080, 096).
- **FerretDB**, `query.execute` (somente leitura): Only find and countDocuments, written as a JSON command; no SQL.
- **Oracle Database**, `data.transfer`: Oracle has no multi-row VALUES before 23ai; rows go one INSERT each.
- **Oracle Database**, `schema.transactional_ddl`: Oracle commits each DDL statement on its own; a failure in the middle leaves the earlier steps applied.
- **Oracle Database**, `data.document_edit`: A relational database has no documents to edit.
- **Oracle Database**, `data.container_admin`: A relational database is administered by its own screens.
- **Oracle Database**, `data.index_admin`: A relational database is administered by its own screens.
- **Oracle Database**, `data.key_edit`: A relational database has no keys to edit.
- **Oracle Database**, `data.import`: Rows go one INSERT each, so large imports are slower than in the other relational connectors.
- **Oracle Database**, `admin.schema.create`: A schema here is the database or the user, or does not exist.
- **Oracle Database**, `admin.schema.drop`: A schema here is the database or the user, or does not exist.
- **Oracle Database**, `metadata.create_script`: Scripts come from DBMS_METADATA and need access to the object; packages are not listed.
- **Oracle Database**, `query.execute` (somente leitura): Each command runs in a SET TRANSACTION READ ONLY transaction that is rolled back; DDL commits on its own, so the statement classifier is the guard for it.
- **Firebird**, `data.transfer`: Firebird has no multi-row VALUES; rows go one INSERT each.
- **Firebird**, `data.document_edit`: A relational database has no documents to edit.
- **Firebird**, `data.container_admin`: A relational database is administered by its own screens.
- **Firebird**, `data.index_admin`: A relational database is administered by its own screens.
- **Firebird**, `data.key_edit`: A relational database has no keys to edit.
- **Firebird**, `data.import`: Rows go one INSERT each, so large imports are slower than in the other relational connectors.
- **Firebird**, `admin.table.rename`: Firebird has no statement to rename a table.
- **Firebird**, `admin.table.truncate`: Firebird has no TRUNCATE: the rows are removed with DELETE and triggers fire.
- **Firebird**, `admin.schema.create`: A schema here is the database or the user, or does not exist.
- **Firebird**, `admin.schema.drop`: A schema here is the database or the user, or does not exist.
- **Firebird**, `admin.sequence.write`: Only the start, the increment and restarting.
- **Firebird**, `metadata.create_script`: Tables, views, sequences and indexes are rebuilt from the catalog; routines and triggers come as the stored body without their header.
- **Firebird**, `query.execute` (somente leitura): Each command runs in a READ ONLY transaction that is rolled back; the server refuses any write.
- **IBM Db2**, `query.cancel`: Cancelling depends on the driver obeying the interrupt; otherwise the helper is ended after a grace period.
- **IBM Db2**, `schema.sync`: The DDL for Db2 was not validated against a real server, so no schema script is generated.
- **IBM Db2**, `data.document_edit`: A relational database has no documents to edit.
- **IBM Db2**, `data.container_admin`: A relational database is administered by its own screens.
- **IBM Db2**, `data.index_admin`: A relational database is administered by its own screens.
- **IBM Db2**, `data.key_edit`: A relational database has no keys to edit.
- **IBM Db2**, `admin.table.create`: Not validated against a real Db2 server yet.
- **IBM Db2**, `admin.table.rename`: Not validated against a real Db2 server yet.
- **IBM Db2**, `admin.table.truncate`: TRUNCATE ... IMMEDIATE cannot run in a transaction that already changed the table.
- **IBM Db2**, `admin.schema.create`: Not verified against a real Db2 server.
- **IBM Db2**, `admin.schema.drop`: Not verified against a real Db2 server.
- **IBM Db2**, `admin.object.drop`: Not verified against a real Db2 server.
- **IBM Db2**, `admin.sequence.write`: Not verified against a real Db2 server.
- **IBM Db2**, `access.read`: Users and roles are not managed for this database (ADR-MDA-069).
- **IBM Db2**, `access.principals.write`: Users and roles are not managed for this database (ADR-MDA-069).
- **IBM Db2**, `access.privileges.write`: Users and roles are not managed for this database (ADR-MDA-069).
- **IBM Db2**, `metadata.create_script`: Tables are rebuilt from columns and the primary key; views, routines and triggers come as the stored text.
- **IBM Db2**, `query.execute` (somente leitura): Db2 has no read-only session: each command runs in a transaction that is rolled back.
- **ODBC**, `query.cancel`: Depends on the driver; otherwise the helper is ended after a grace period.
- **ODBC**, `transactions`: Depends on the driver and the database.
- **ODBC**, `metadata.browse`: Only what the driver reports: schemas, tables, views and columns.
- **ODBC**, `data.browse`: Pages are read and skipped on this computer; no keys, search or calculation on the server.
- **ODBC**, `schema.read`: A generic ODBC connection does not know the dialect or the catalog of the server well enough (ADR-MDA-090).
- **ODBC**, `data.transfer`: A generic ODBC connection does not know the dialect or the catalog of the server well enough (ADR-MDA-090).
- **ODBC**, `schema.sync`: A generic ODBC connection does not know the dialect or the catalog of the server well enough (ADR-MDA-090).
- **ODBC**, `schema.transactional_ddl`: A generic ODBC connection does not know the dialect or the catalog of the server well enough (ADR-MDA-090).
- **ODBC**, `data.edit`: A generic ODBC connection does not know the dialect or the catalog of the server well enough (ADR-MDA-090).
- **ODBC**, `data.document_edit`: A generic ODBC connection does not know the dialect or the catalog of the server well enough (ADR-MDA-090).
- **ODBC**, `data.container_admin`: A generic ODBC connection does not know the dialect or the catalog of the server well enough (ADR-MDA-090).
- **ODBC**, `data.index_admin`: A generic ODBC connection does not know the dialect or the catalog of the server well enough (ADR-MDA-090).
- **ODBC**, `data.key_edit`: A generic ODBC connection does not know the dialect or the catalog of the server well enough (ADR-MDA-090).
- **ODBC**, `data.import`: A generic ODBC connection does not know the dialect or the catalog of the server well enough (ADR-MDA-090).
- **ODBC**, `admin.table.create`: A generic ODBC connection does not know the dialect or the catalog of the server well enough (ADR-MDA-090).
- **ODBC**, `admin.table.rename`: A generic ODBC connection does not know the dialect or the catalog of the server well enough (ADR-MDA-090).
- **ODBC**, `admin.table.truncate`: A generic ODBC connection does not know the dialect or the catalog of the server well enough (ADR-MDA-090).
- **ODBC**, `admin.table.drop`: A generic ODBC connection does not know the dialect or the catalog of the server well enough (ADR-MDA-090).
- **ODBC**, `admin.schema.create`: A generic ODBC connection does not know the dialect or the catalog of the server well enough (ADR-MDA-090).
- **ODBC**, `admin.schema.drop`: A generic ODBC connection does not know the dialect or the catalog of the server well enough (ADR-MDA-090).
- **ODBC**, `admin.object.drop`: A generic ODBC connection does not know the dialect or the catalog of the server well enough (ADR-MDA-090).
- **ODBC**, `admin.sequence.write`: A generic ODBC connection does not know the dialect or the catalog of the server well enough (ADR-MDA-090).
- **ODBC**, `admin.index.create`: A generic ODBC connection does not know the dialect or the catalog of the server well enough (ADR-MDA-090).
- **ODBC**, `admin.index.drop`: A generic ODBC connection does not know the dialect or the catalog of the server well enough (ADR-MDA-090).
- **ODBC**, `access.read`: A generic ODBC connection does not know the dialect or the catalog of the server well enough (ADR-MDA-090).
- **ODBC**, `access.principals.write`: A generic ODBC connection does not know the dialect or the catalog of the server well enough (ADR-MDA-090).
- **ODBC**, `access.privileges.write`: A generic ODBC connection does not know the dialect or the catalog of the server well enough (ADR-MDA-090).
- **ODBC**, `metadata.create_script`: A generic ODBC connection does not know the dialect or the catalog of the server well enough (ADR-MDA-090).
- **ODBC**, `query.execute` (somente leitura): Read-only depends only on the statement classifier: ODBC has no read-only mode.
- **CouchDB**, `query.execute`: Only find and countDocuments, written as a JSON command (Mango); no SQL.
- **CouchDB**, `metadata.browse`: Databases are listed as collections of documents; fields are inferred from a sample of 100 documents. Without an administrator, name the database in the profile.
- **CouchDB**, `metadata.create_script`: Databases have no create script.
- **CouchDB**, `data.browse`: Paged by offset in _id order; sorting needs a Mango index on the field; nested values appear as JSON.
- **CouchDB**, `data.document_edit`: One document at a time, confirmed, refused when its _rev changed; attachments are not edited.
- **CouchDB**, `data.container_admin`: Databases and design documents; _security is not edited.
- **CouchDB**, `data.index_admin`: Mango JSON indexes are created and removed.
- **CouchDB**, `transactions`: Commands are read-only (ADR-MDA-034); writes go through the screens of one document or database (ADR-MDA-096, 099).
- **CouchDB**, `schema.read`: The connector has no relational structure to read.
- **CouchDB**, `data.transfer`: The connector is read-only and has no tables to write.
- **CouchDB**, `schema.sync`: The connector has no relational structure to change.
- **CouchDB**, `schema.transactional_ddl`: The connector has no DDL.
- **CouchDB**, `data.edit`: Commands are read-only (ADR-MDA-034); writes go through the screens of one document or database (ADR-MDA-096, 099).
- **CouchDB**, `data.key_edit`: The connector does not edit keys.
- **CouchDB**, `data.export`: Commands are read-only (ADR-MDA-034); writes go through the screens of one document or database (ADR-MDA-096, 099).
- **CouchDB**, `data.import`: Commands are read-only (ADR-MDA-034); writes go through the screens of one document or database (ADR-MDA-096, 099).
- **CouchDB**, `admin.table.create`: Commands are read-only (ADR-MDA-034); writes go through the screens of one document or database (ADR-MDA-096, 099).
- **CouchDB**, `admin.table.rename`: Commands are read-only (ADR-MDA-034); writes go through the screens of one document or database (ADR-MDA-096, 099).
- **CouchDB**, `admin.table.truncate`: Commands are read-only (ADR-MDA-034); writes go through the screens of one document or database (ADR-MDA-096, 099).
- **CouchDB**, `admin.table.drop`: Commands are read-only (ADR-MDA-034); writes go through the screens of one document or database (ADR-MDA-096, 099).
- **CouchDB**, `admin.schema.create`: Commands are read-only (ADR-MDA-034); writes go through the screens of one document or database (ADR-MDA-096, 099).
- **CouchDB**, `admin.schema.drop`: Commands are read-only (ADR-MDA-034); writes go through the screens of one document or database (ADR-MDA-096, 099).
- **CouchDB**, `admin.object.drop`: Commands are read-only (ADR-MDA-034); writes go through the screens of one document or database (ADR-MDA-096, 099).
- **CouchDB**, `admin.sequence.write`: Commands are read-only (ADR-MDA-034); writes go through the screens of one document or database (ADR-MDA-096, 099).
- **CouchDB**, `admin.index.create`: Commands are read-only (ADR-MDA-034); writes go through the screens of one document or database (ADR-MDA-096, 099).
- **CouchDB**, `admin.index.drop`: Commands are read-only (ADR-MDA-034); writes go through the screens of one document or database (ADR-MDA-096, 099).
- **CouchDB**, `access.read`: Commands are read-only (ADR-MDA-034); writes go through the screens of one document or database (ADR-MDA-096, 099).
- **CouchDB**, `access.principals.write`: Commands are read-only (ADR-MDA-034); writes go through the screens of one document or database (ADR-MDA-096, 099).
- **CouchDB**, `access.privileges.write`: Commands are read-only (ADR-MDA-034); writes go through the screens of one document or database (ADR-MDA-096, 099).
- **CouchDB**, `query.execute` (somente leitura): Only find and countDocuments, written as a JSON command (Mango); no SQL.
- **Couchbase**, `query.execute`: Only SELECT statements, refused before they leave the process and sent with readonly:true so the query service refuses writes too.
- **Couchbase**, `metadata.browse`: Buckets, scopes and collections; fields are inferred from a sample of 100 documents and need a usable index on the collection.
- **Couchbase**, `metadata.create_script`: Collections have no create script.
- **Couchbase**, `data.browse`: Paged by offset in document key order (the _id column); needs a usable index; nested values appear as JSON.
- **Couchbase**, `data.document_edit`: One document at a time by key, confirmed, refused when its CAS changed.
- **Couchbase**, `data.container_admin`: Buckets, scopes and collections; a bucket is created with its memory quota only and needs a cluster administrator.
- **Couchbase**, `data.index_admin`: SQL++ indexes on fields and the primary index.
- **Couchbase**, `transactions`: Statements are read-only (ADR-MDA-036); writes go through the screens of one document or container (ADR-MDA-096, 100).
- **Couchbase**, `schema.read`: The connector has no relational structure to read.
- **Couchbase**, `data.transfer`: The connector is read-only and has no tables to write.
- **Couchbase**, `schema.sync`: The connector has no relational structure to change.
- **Couchbase**, `schema.transactional_ddl`: The connector has no DDL.
- **Couchbase**, `data.edit`: Statements are read-only (ADR-MDA-036); writes go through the screens of one document or container (ADR-MDA-096, 100).
- **Couchbase**, `data.key_edit`: The connector does not edit keys.
- **Couchbase**, `data.export`: Statements are read-only (ADR-MDA-036); writes go through the screens of one document or container (ADR-MDA-096, 100).
- **Couchbase**, `data.import`: Statements are read-only (ADR-MDA-036); writes go through the screens of one document or container (ADR-MDA-096, 100).
- **Couchbase**, `admin.table.create`: Statements are read-only (ADR-MDA-036); writes go through the screens of one document or container (ADR-MDA-096, 100).
- **Couchbase**, `admin.table.rename`: Statements are read-only (ADR-MDA-036); writes go through the screens of one document or container (ADR-MDA-096, 100).
- **Couchbase**, `admin.table.truncate`: Statements are read-only (ADR-MDA-036); writes go through the screens of one document or container (ADR-MDA-096, 100).
- **Couchbase**, `admin.table.drop`: Statements are read-only (ADR-MDA-036); writes go through the screens of one document or container (ADR-MDA-096, 100).
- **Couchbase**, `admin.schema.create`: Statements are read-only (ADR-MDA-036); writes go through the screens of one document or container (ADR-MDA-096, 100).
- **Couchbase**, `admin.schema.drop`: Statements are read-only (ADR-MDA-036); writes go through the screens of one document or container (ADR-MDA-096, 100).
- **Couchbase**, `admin.object.drop`: Statements are read-only (ADR-MDA-036); writes go through the screens of one document or container (ADR-MDA-096, 100).
- **Couchbase**, `admin.sequence.write`: Statements are read-only (ADR-MDA-036); writes go through the screens of one document or container (ADR-MDA-096, 100).
- **Couchbase**, `admin.index.create`: Statements are read-only (ADR-MDA-036); writes go through the screens of one document or container (ADR-MDA-096, 100).
- **Couchbase**, `admin.index.drop`: Statements are read-only (ADR-MDA-036); writes go through the screens of one document or container (ADR-MDA-096, 100).
- **Couchbase**, `access.read`: Statements are read-only (ADR-MDA-036); writes go through the screens of one document or container (ADR-MDA-096, 100).
- **Couchbase**, `access.principals.write`: Statements are read-only (ADR-MDA-036); writes go through the screens of one document or container (ADR-MDA-096, 100).
- **Couchbase**, `access.privileges.write`: Statements are read-only (ADR-MDA-036); writes go through the screens of one document or container (ADR-MDA-096, 100).
- **Couchbase**, `query.execute` (somente leitura): Only SELECT statements, refused before they leave the process and sent with readonly:true so the query service refuses writes too.
- **Azure Cosmos DB (NoSQL API)**, `query.execute`: Only SELECT statements of the NoSQL API, which cannot write; anything else is refused before it leaves the process. The container is the identifier after FROM.
- **Azure Cosmos DB (NoSQL API)**, `metadata.browse`: Databases, containers (with the partition key), fields inferred from a sample of 100 items, and the included and composite index paths.
- **Azure Cosmos DB (NoSQL API)**, `metadata.create_script`: Containers have no create script.
- **Azure Cosmos DB (NoSQL API)**, `data.browse`: Paged by OFFSET/LIMIT; sorting needs an index on the property; nested values appear as JSON; system properties are hidden.
- **Azure Cosmos DB (NoSQL API)**, `data.document_edit`: One item at a time, confirmed, refused when its ETag changed; not for hierarchical partition keys. Entra ID and a real account were not tested.
- **Azure Cosmos DB (NoSQL API)**, `data.container_admin`: Databases, containers (400 RU/s manual or serverless) and throughput; throughput was not tested against a real account.
- **Azure Cosmos DB (NoSQL API)**, `data.index_admin`: The indexing policy of a container; not tested against a real account.
- **Azure Cosmos DB (NoSQL API)**, `transactions`: Statements are read-only (ADR-MDA-038); writes go through the screens of one item, database or container (ADR-MDA-096, 103).
- **Azure Cosmos DB (NoSQL API)**, `schema.read`: The connector has no relational structure to read.
- **Azure Cosmos DB (NoSQL API)**, `data.transfer`: The connector is read-only and has no tables to write.
- **Azure Cosmos DB (NoSQL API)**, `schema.sync`: The connector has no relational structure to change.
- **Azure Cosmos DB (NoSQL API)**, `schema.transactional_ddl`: The connector has no DDL.
- **Azure Cosmos DB (NoSQL API)**, `data.edit`: Statements are read-only (ADR-MDA-038); writes go through the screens of one item, database or container (ADR-MDA-096, 103).
- **Azure Cosmos DB (NoSQL API)**, `data.key_edit`: The connector does not edit keys.
- **Azure Cosmos DB (NoSQL API)**, `data.export`: Statements are read-only (ADR-MDA-038); writes go through the screens of one item, database or container (ADR-MDA-096, 103).
- **Azure Cosmos DB (NoSQL API)**, `data.import`: Statements are read-only (ADR-MDA-038); writes go through the screens of one item, database or container (ADR-MDA-096, 103).
- **Azure Cosmos DB (NoSQL API)**, `admin.table.create`: Statements are read-only (ADR-MDA-038); writes go through the screens of one item, database or container (ADR-MDA-096, 103).
- **Azure Cosmos DB (NoSQL API)**, `admin.table.rename`: Statements are read-only (ADR-MDA-038); writes go through the screens of one item, database or container (ADR-MDA-096, 103).
- **Azure Cosmos DB (NoSQL API)**, `admin.table.truncate`: Statements are read-only (ADR-MDA-038); writes go through the screens of one item, database or container (ADR-MDA-096, 103).
- **Azure Cosmos DB (NoSQL API)**, `admin.table.drop`: Statements are read-only (ADR-MDA-038); writes go through the screens of one item, database or container (ADR-MDA-096, 103).
- **Azure Cosmos DB (NoSQL API)**, `admin.schema.create`: Statements are read-only (ADR-MDA-038); writes go through the screens of one item, database or container (ADR-MDA-096, 103).
- **Azure Cosmos DB (NoSQL API)**, `admin.schema.drop`: Statements are read-only (ADR-MDA-038); writes go through the screens of one item, database or container (ADR-MDA-096, 103).
- **Azure Cosmos DB (NoSQL API)**, `admin.object.drop`: Statements are read-only (ADR-MDA-038); writes go through the screens of one item, database or container (ADR-MDA-096, 103).
- **Azure Cosmos DB (NoSQL API)**, `admin.sequence.write`: Statements are read-only (ADR-MDA-038); writes go through the screens of one item, database or container (ADR-MDA-096, 103).
- **Azure Cosmos DB (NoSQL API)**, `admin.index.create`: Statements are read-only (ADR-MDA-038); writes go through the screens of one item, database or container (ADR-MDA-096, 103).
- **Azure Cosmos DB (NoSQL API)**, `admin.index.drop`: Statements are read-only (ADR-MDA-038); writes go through the screens of one item, database or container (ADR-MDA-096, 103).
- **Azure Cosmos DB (NoSQL API)**, `access.read`: Statements are read-only (ADR-MDA-038); writes go through the screens of one item, database or container (ADR-MDA-096, 103).
- **Azure Cosmos DB (NoSQL API)**, `access.principals.write`: Statements are read-only (ADR-MDA-038); writes go through the screens of one item, database or container (ADR-MDA-096, 103).
- **Azure Cosmos DB (NoSQL API)**, `access.privileges.write`: Statements are read-only (ADR-MDA-038); writes go through the screens of one item, database or container (ADR-MDA-096, 103).
- **Azure Cosmos DB (NoSQL API)**, `query.execute` (somente leitura): Only SELECT statements of the NoSQL API, which cannot write; anything else is refused before it leaves the process. The container is the identifier after FROM.
- **Amazon DynamoDB**, `query.execute`: Only PartiQL SELECT statements; the connector refuses anything else before it reaches the SDK. A SELECT without the key reads (and bills) the whole table.
- **Amazon DynamoDB**, `metadata.browse`: Tables, key attributes, attributes inferred from a sample of 100 items, and secondary indexes.
- **Amazon DynamoDB**, `metadata.create_script`: Tables have no create script.
- **Amazon DynamoDB**, `data.browse`: Paged by skipping rows (a filter or a page past the first reads the skipped items too); no sort; nested values appear as JSON.
- **Amazon DynamoDB**, `data.document_edit`: One item at a time as DynamoDB JSON, confirmed, always with a condition expression.
- **Amazon DynamoDB**, `data.container_admin`: Tables (on demand by default), TTL and deletion protection; creating a table can cost money.
- **Amazon DynamoDB**, `data.index_admin`: Global secondary indexes, projecting all attributes.
- **Amazon DynamoDB**, `transactions`: Statements are read-only (ADR-MDA-037); writes go through the screens of one item or table (ADR-MDA-096, 102).
- **Amazon DynamoDB**, `schema.read`: The connector has no relational structure to read.
- **Amazon DynamoDB**, `data.transfer`: The connector is read-only and has no tables to write.
- **Amazon DynamoDB**, `schema.sync`: The connector has no relational structure to change.
- **Amazon DynamoDB**, `schema.transactional_ddl`: The connector has no DDL.
- **Amazon DynamoDB**, `data.edit`: Statements are read-only (ADR-MDA-037); writes go through the screens of one item or table (ADR-MDA-096, 102).
- **Amazon DynamoDB**, `data.key_edit`: The connector does not edit keys.
- **Amazon DynamoDB**, `data.export`: Statements are read-only (ADR-MDA-037); writes go through the screens of one item or table (ADR-MDA-096, 102).
- **Amazon DynamoDB**, `data.import`: Statements are read-only (ADR-MDA-037); writes go through the screens of one item or table (ADR-MDA-096, 102).
- **Amazon DynamoDB**, `admin.table.create`: Statements are read-only (ADR-MDA-037); writes go through the screens of one item or table (ADR-MDA-096, 102).
- **Amazon DynamoDB**, `admin.table.rename`: Statements are read-only (ADR-MDA-037); writes go through the screens of one item or table (ADR-MDA-096, 102).
- **Amazon DynamoDB**, `admin.table.truncate`: Statements are read-only (ADR-MDA-037); writes go through the screens of one item or table (ADR-MDA-096, 102).
- **Amazon DynamoDB**, `admin.table.drop`: Statements are read-only (ADR-MDA-037); writes go through the screens of one item or table (ADR-MDA-096, 102).
- **Amazon DynamoDB**, `admin.schema.create`: Statements are read-only (ADR-MDA-037); writes go through the screens of one item or table (ADR-MDA-096, 102).
- **Amazon DynamoDB**, `admin.schema.drop`: Statements are read-only (ADR-MDA-037); writes go through the screens of one item or table (ADR-MDA-096, 102).
- **Amazon DynamoDB**, `admin.object.drop`: Statements are read-only (ADR-MDA-037); writes go through the screens of one item or table (ADR-MDA-096, 102).
- **Amazon DynamoDB**, `admin.sequence.write`: Statements are read-only (ADR-MDA-037); writes go through the screens of one item or table (ADR-MDA-096, 102).
- **Amazon DynamoDB**, `admin.index.create`: Statements are read-only (ADR-MDA-037); writes go through the screens of one item or table (ADR-MDA-096, 102).
- **Amazon DynamoDB**, `admin.index.drop`: Statements are read-only (ADR-MDA-037); writes go through the screens of one item or table (ADR-MDA-096, 102).
- **Amazon DynamoDB**, `access.read`: Statements are read-only (ADR-MDA-037); writes go through the screens of one item or table (ADR-MDA-096, 102).
- **Amazon DynamoDB**, `access.principals.write`: Statements are read-only (ADR-MDA-037); writes go through the screens of one item or table (ADR-MDA-096, 102).
- **Amazon DynamoDB**, `access.privileges.write`: Statements are read-only (ADR-MDA-037); writes go through the screens of one item or table (ADR-MDA-096, 102).
- **Amazon DynamoDB**, `query.execute` (somente leitura): Only PartiQL SELECT statements; the connector refuses anything else before it reaches the SDK. A SELECT without the key reads (and bills) the whole table.
- **Cassandra**, `query.execute`: Only SELECT statements; the connector refuses anything else before it reaches the driver.
- **Cassandra**, `query.cancel`: The call stops waiting at once; the server finishes the query.
- **Cassandra**, `metadata.browse`: Keyspaces, tables, materialized views, columns (partition and clustering keys marked) and secondary indexes.
- **Cassandra**, `metadata.create_script`: The create script is not rebuilt from the driver metadata.
- **Cassandra**, `data.browse`: Paged by skipping rows; equals and comparison filters use ALLOW FILTERING; no sort; collections appear as JSON.
- **Cassandra**, `data.document_edit`: One row at a time as JSON, confirmed, always with a lightweight transaction; counter tables are not edited.
- **Cassandra**, `data.container_admin`: Keyspaces and tables: create, alter, drop and truncate, from a JSON definition.
- **Cassandra**, `data.index_admin`: Secondary indexes on one column.
- **Cassandra**, `transactions`: Statements are read-only (ADR-MDA-035); writes go through the screens of one row or object (ADR-MDA-096, 101).
- **Cassandra**, `schema.read`: The connector has no relational structure to read.
- **Cassandra**, `data.transfer`: The connector is read-only and has no tables to write.
- **Cassandra**, `schema.sync`: The connector has no relational structure to change.
- **Cassandra**, `schema.transactional_ddl`: The connector has no DDL.
- **Cassandra**, `data.edit`: Statements are read-only (ADR-MDA-035); writes go through the screens of one row or object (ADR-MDA-096, 101).
- **Cassandra**, `data.key_edit`: The connector does not edit keys.
- **Cassandra**, `data.export`: Statements are read-only (ADR-MDA-035); writes go through the screens of one row or object (ADR-MDA-096, 101).
- **Cassandra**, `data.import`: Statements are read-only (ADR-MDA-035); writes go through the screens of one row or object (ADR-MDA-096, 101).
- **Cassandra**, `admin.table.create`: Statements are read-only (ADR-MDA-035); writes go through the screens of one row or object (ADR-MDA-096, 101).
- **Cassandra**, `admin.table.rename`: Statements are read-only (ADR-MDA-035); writes go through the screens of one row or object (ADR-MDA-096, 101).
- **Cassandra**, `admin.table.truncate`: Statements are read-only (ADR-MDA-035); writes go through the screens of one row or object (ADR-MDA-096, 101).
- **Cassandra**, `admin.table.drop`: Statements are read-only (ADR-MDA-035); writes go through the screens of one row or object (ADR-MDA-096, 101).
- **Cassandra**, `admin.schema.create`: Statements are read-only (ADR-MDA-035); writes go through the screens of one row or object (ADR-MDA-096, 101).
- **Cassandra**, `admin.schema.drop`: Statements are read-only (ADR-MDA-035); writes go through the screens of one row or object (ADR-MDA-096, 101).
- **Cassandra**, `admin.object.drop`: Statements are read-only (ADR-MDA-035); writes go through the screens of one row or object (ADR-MDA-096, 101).
- **Cassandra**, `admin.sequence.write`: Statements are read-only (ADR-MDA-035); writes go through the screens of one row or object (ADR-MDA-096, 101).
- **Cassandra**, `admin.index.create`: Statements are read-only (ADR-MDA-035); writes go through the screens of one row or object (ADR-MDA-096, 101).
- **Cassandra**, `admin.index.drop`: Statements are read-only (ADR-MDA-035); writes go through the screens of one row or object (ADR-MDA-096, 101).
- **Cassandra**, `access.read`: Statements are read-only (ADR-MDA-035); writes go through the screens of one row or object (ADR-MDA-096, 101).
- **Cassandra**, `access.principals.write`: Statements are read-only (ADR-MDA-035); writes go through the screens of one row or object (ADR-MDA-096, 101).
- **Cassandra**, `access.privileges.write`: Statements are read-only (ADR-MDA-035); writes go through the screens of one row or object (ADR-MDA-096, 101).
- **Cassandra**, `query.execute` (somente leitura): Only SELECT statements; the connector refuses anything else before it reaches the driver.
<!-- capability-matrix:end -->

## Monitoramento e backup (Fase 7)

`Monitoring` (`IMonitoringProvider`) e `Backup` (`IBackupProvider`) são portas **opcionais** do `IDatabaseConnector`: o membro padrão devolve `null` e não existe chave em `CapabilityKeys`, pois a matriz acima exige toda chave em todo conector. Quem não tem a porta de monitoramento não mostra a função; a página Backup explica por que não há backup (ADR-MDA-042, 046 e 059). O backup por programa usa a porta `ToolBackup`. A tabela abaixo é a referência do que cada conector oferece.

| Conector | Sessões, bloqueios, métricas, consultas e planos | Backup e restauração |
|---|---|---|
| PostgreSQL | Sim (`pg_stat_activity`, `pg_stat_statements` quando existe) | Sim (`pg_dump`/`pg_restore`, programas no computador) |
| SQL Server | Sim (DMVs, `SHOWPLAN_TEXT`) | Sim (`BACKUP`/`RESTORE DATABASE`, caminho do servidor) |
| MySQL e MariaDB | Sim (`performance_schema`) | Sim (`mysqldump`/`mariadb-dump`) |
| SQLite | Não | Sim (`VACUUM INTO`) |
| DuckDB | Não | Sim (`EXPORT`/`IMPORT DATABASE`) |
| Serviços gerenciados derivados (Aurora, AlloyDB, Cloud SQL, Azure SQL e SQL MI) | Herdam o código do motor, **sem teste próprio**; privilégios de monitoramento costumam ser restritos pelo provedor (capacidade parcial) | Aurora PostgreSQL e MySQL, AlloyDB e Cloud SQL PostgreSQL/MySQL herdam os programas do motor. Não nos do Azure (o Azure SQL Database não tem `BACKUP`/`RESTORE`; o SQL MI só faz cópia para URL); o Cloud SQL para SQL Server herda os comandos, que o provedor pode não permitir; sem teste |
| Firebird | Não | Só backup (`gbak`) |
| MongoDB, Redis, Valkey | Não | Só backup (`mongodump`, `redis-cli --rdb`) |
| Aurora DSQL, SingleStore, FerretDB (sem a porta), Oracle, Db2, demais NoSQL | Não | Não |

Os programas de backup (ADR-MDA-059) rodam contra servidores descartáveis no job Ubuntu do CI (`ToolBackupServerTests`); **não foram conferidos no Windows nem com TLS**.

Regras comuns:

- **Leitura por padrão.** Coletar e listar nunca altera o banco. Encerrar sessão, fazer backup e restaurar são as únicas escritas e passam pelo Security Engine: confirmação por token, auditoria sem texto (`monitor.kill_session`, `backup.run`, `backup.restore`).
- **Origem e granularidade** acompanham cada valor (RF-MDA-052). Sem privilégio (`pg_monitor`, `VIEW SERVER STATE`, `performance_schema`), a função fica parcial com a mensagem do papel necessário.
- **Segundo plano só com o aplicativo aberto.** A coleta de métricas (30 s) e os alertas rodam enquanto o aplicativo e a conexão com sessão estão abertos; não há serviço do sistema. O agendamento de tarefas foi removido (ADR-MDA-047).
- **Sem e-mail nem webhook** nos alertas; sem métrica do sistema operacional do servidor (CPU e disco) fora do que o SGBD informa.

## Pastas do servidor e administração (ADR-MDA-071)

Pastas que o conector declara em cada conexão aberta. "(a)" tem ações (criar, excluir, habilitar etc.), sempre com prévia, confirmação e auditoria; o perfil somente leitura as bloqueia. A porta não tem chave de capacidade.

| Conector | No banco e em Administrar | Informações do sistema |
|---|---|---|
| PostgreSQL, Aurora PostgreSQL, AlloyDB, Cloud SQL | Bancos de dados (a), Triggers de evento (a), Publicações (a), Assinaturas (a), Extensões (a), Tablespaces (a), Jobs do pg_cron (a) | Métodos de acesso, Codificações, Ordenações, Linguagens, Extensões disponíveis (a), Parâmetros |
| SQL Server, Azure SQL Managed Instance, Cloud SQL | Bancos de dados (a), Triggers de banco (a), Publicações, Assinaturas, Assemblies (a), Grupos de arquivos, Jobs (a), Servidores vinculados | Ordenações, Linguagens, Configurações, Propriedades |
| Azure SQL Database | O do SQL Server sem Publicações, Assinaturas, Jobs e Servidores vinculados | O do SQL Server |
| MySQL, MariaDB, Aurora e Cloud SQL MySQL | Bancos de dados (a), Eventos (a), Tablespaces | Engines, Conjuntos de caracteres, Ordenações, Plugins, Variáveis, Status |
| Oracle | Tablespaces, Links de banco, Diretórios, Jobs (a), Triggers de banco (a) | NLS, Opções, Conjuntos de caracteres |
| Db2 (não executado contra servidor real) | Tablespaces, Buffer pools, Papéis, Monitores de eventos | Configuração |
| Firebird | Triggers de banco (a), Papéis | Ordenações, Conjuntos de caracteres, Banco |
| SQLite | Bancos anexados | Ordenações, Opções, Funções, Módulos, Pragmas |
| DuckDB | Bancos anexados, Extensões | Ordenações, Configurações |
| MongoDB, FerretDB | Bancos de dados, Usuários | Servidor |
| Redis, Valkey | Clientes | Servidor, Configuração, Módulos |
| Cassandra | Papéis | Nós |
| CouchDB | Bancos de dados, Tarefas ativas | Servidor |
| Couchbase, DynamoDB, Cosmos DB | Buckets, tabelas ou containers com detalhes | — |
| Aurora DSQL, SingleStore | — | — |

Os relacionais ganham também **Administrar > Tarefas** (tarefas salvas) e, onde há monitoramento, atalhos para sessões e bloqueios.

## Busca no banco inteiro (ADR-MDA-074, RF-MDA-016)

Não há chave de capacidade: o conector que oferece a porta `ObjectSearch` busca objetos, e o que gera `BuildSearchCommand` busca dados. A busca só lê.

| Conector | Objetos | Texto das definições | Dados | Estimativa de linhas antes da busca |
|---|---|---|---|---|
| PostgreSQL e derivados do mesmo conector | Sim | Views, rotinas, gatilhos | Sim | Sim |
| SQL Server e derivados | Sim | Views, rotinas, gatilhos | Sim | Sim |
| MySQL, MariaDB e derivados | Sim | Views, rotinas, gatilhos | Sim | Sim |
| SQLite | Sim | Views e gatilhos | Sim | Não |
| DuckDB | Sim | Views e macros | Sim | Sim |
| Oracle | Sim | Views (começo do texto, `text_vc`), rotinas e gatilhos | Sim | Sim |
| Firebird | Sim | Views, rotinas, gatilhos | Sim | Não |
| MongoDB e FerretDB | Coleções, campos amostrados, views e índices | Não | Sim, só nos campos de uma amostra | Não |
| Db2 e os demais não relacionais | Não | Não | Não | Não |

Limites: 100 achados por tabela, 1.000 no total, 30 s por tabela, 400 colunas por tabela e 5.000 tabelas. O que fica de fora aparece em "Não pesquisados". Maiúsculas e acentos seguem o banco. O MySQL e o MariaDB ocultam do catálogo as tabelas sem permissão, então elas não aparecem na lista de não pesquisadas. Só SQLite, DuckDB e SQL Server LocalDB foram executados nos testes locais; PostgreSQL, MySQL e MariaDB rodam no CI; Oracle, Firebird e MongoDB não têm teste da busca contra servidor.

## Dados espaciais (ADR-MDA-079, RF-MDA-038)

| Conector | Formas | Observação |
|---|---|---|
| PostgreSQL | `geometry` e `geography` do PostGIS e os tipos nativos | Reprojeção de outros SRIDs pelo servidor (`ST_Transform`); `line` só na grade |
| SQL Server | `geometry` e `geography` | Curvas e `FullGlobe` continuam como o nome do tipo |
| MySQL e MariaDB | tipos geométricos | Outros SRIDs ficam no plano |
| SQLite | GeoPackage, em coluna declarada com tipo espacial | SpatiaLite não é lido |
| MongoDB | documento GeoJSON | |
| DuckDB | não suportado | O driver não lê `GEOMETRY` |
| Oracle, Db2, Firebird | não suportado | |

Em qualquer conector, duas colunas numéricas podem ser mostradas no mapa como latitude e longitude. Coluna espacial é somente leitura, não é transferida entre bancos e não é comparada.

## Ferramentas de dados (Fase 11)

| Função | Onde funciona | Observação |
|---|---|---|
| Transferência em lote com criação de tabelas (ADR-MDA-073) | Relacionais | Sem DDL transacional (MySQL, MariaDB, Oracle, Firebird) a falha é compensada apagando o que a unidade criou; Db2 só tabelas existentes |
| Comparação e sincronização de dados (ADR-MDA-076) | Relacionais com edição de dados | Exige chave primária ou única não nula |
| Gerador de dados fictícios (ADR-MDA-077) | Relacionais com `schema.read`, `data.edit` e `data.import` | Só insere; Oracle e Firebird gravam uma linha por `INSERT` |
| Busca no banco inteiro (ADR-MDA-074) | Veja a tabela [acima](#busca-no-banco-inteiro-adr-mda-074-rf-mda-016) | Só lê |
| Agrupamento, cálculos e gráficos (ADR-MDA-075) | Linhas carregadas: qualquer conector; tabela inteira (`GROUP BY` no servidor): relacionais | Só lê |
| Painel Valor com imagem, JSON, XML e "Salvar como" (ADR-MDA-078) | Qualquer conector | Não há leitura de BLOB sob demanda |
| Mapa (ADR-MDA-079) | Veja [Dados espaciais](#dados-espaciais-adr-mda-079-rf-mda-038) | Offline |
| Edição de documento (ADR-MDA-080, ampliada na Fase 14) | MongoDB, FerretDB, CouchDB, Couchbase, Cosmos DB, Cassandra, DynamoDB | Um item por vez; FerretDB não testado |
| Edição de chave (ADR-MDA-081, ampliada na Fase 14) | Redis, Valkey | Uma chave por vez; Valkey não testado |

O que foi e o que não foi verificado está em [Fase-11-aceite.md](../plano/Fase-11-aceite.md).

## Túnel SSH e proxy SOCKS (ADR-MDA-088)

A aba "SSH/Proxy" da conexão oferece o que o conector declara em `ConnectorDescriptor.Network`.

| Conectores | Como a rota funciona | `verify-full` pela rota |
|---|---|---|
| PostgreSQL e derivados (Aurora, Cloud SQL, AlloyDB), MySQL, MariaDB, SingleStore, SQL Server e Cloud SQL para SQL Server, Firebird, Redis, Valkey | túnel SSH com porta local | sim, contra o nome real |
| Oracle, Db2 | túnel SSH com porta local | não: conexão com TLS exigido é recusada |
| MongoDB, FerretDB, CouchDB, Couchbase, Cosmos DB, DynamoDB | proxy SOCKS5 direto ou sobre o túnel SSH | sim |
| Azure SQL (os dois), Cassandra, SQLite, DuckDB | sem rota | — |

Limites: a porta local do túnel pode ser usada por outros programas do computador (a autenticação do banco continua valendo); Redis em cluster ou sentinel e `mongodb+srv` não usam rota; o backup por `mongodump` é recusado em conexão com rota, e o de MySQL/MariaDB é recusado com `verify-full`.

O CI confere o túnel contra um servidor OpenSSH com PostgreSQL e MySQL, sem TLS. O proxy SOCKS, o proxy na frente do SSH, o `verify-full` pelo túnel, o backup pelo túnel e os demais conectores **não foram conferidos contra servidores reais**.

## O que vale para todos

- **Segredos:** a senha vem do cofre do sistema (`ISecretStore`) só durante a abertura e nunca vai para o SQLite local nem para os logs. Nenhum conector usa pool de conexões, para que a senha não fique em cache e fechar a sessão encerre a conexão.
- **Somente leitura (RF-MDA-004):** em perfis somente leitura, o `ConservativeStatementClassifier` da aplicação bloqueia o que não for leitura, e cada conector acrescenta o mecanismo do próprio banco, descrito no documento de cada um. Essas proteções previnem acidentes: a autorização final é do SGBD. Para produção, use um login sem permissão de escrita.
- **TLS:** `Exigir TLS` valida o certificado e o nome do host. Sem ele, o conector usa TLS quando o servidor oferece.
- **Resultados:** cada result set é materializado até 10.001 linhas. A primeira página vai para a interface, e a linha excedente só indica que há mais.
- **Cancelamento:** o token de cancelamento chega ao driver. Uma sessão aceita uma operação por vez, e fechar a sessão cancela o que estiver em andamento.
- **Erros:** códigos do driver viram erros do domínio (`Authentication`, `Forbidden`, `Syntax`, `Timeout`, `Connectivity` etc.) com código estável por conector (`postgresql.*`, `sqlserver.*` e assim por diante).

## Testes

| Conector | Onde roda no CI | Variável local |
|---|---|---|
| SQLite, DuckDB | Windows e Ubuntu, com arquivos temporários | nenhuma |
| PostgreSQL | Ubuntu, container `postgres:17-alpine` | `MDA_TEST_POSTGRES` |
| SQL Server | Ubuntu, container `mssql/server:2022-latest` (Developer, só para testes) | `MDA_TEST_SQLSERVER` (no Windows, o LocalDB serve) |
| MySQL | Ubuntu, container `mysql:8.4` | `MDA_TEST_MYSQL` |
| MariaDB | Ubuntu, container `mariadb:11.4` | `MDA_TEST_MARIADB` |
| Oracle | Workflow `oracle.yml` (container `gvenzl/oracle-free`) | `MDA_TEST_ORACLE` |
| Firebird | Ubuntu, container `firebirdsql/firebird:5.0.4` | `MDA_TEST_FIREBIRD` |
| CouchDB | Ubuntu, container `couchdb:3.4` | `MDA_TEST_COUCHDB` (`host:porta;usuário;senha`) |
| Cassandra | Ubuntu, container `cassandra:5.0` | `MDA_TEST_CASSANDRA` (`host:porta`) |
| Couchbase | Ubuntu, container `couchbase:community-7.6.2` | `MDA_TEST_COUCHBASE` (`host;usuário;senha`) |
| DynamoDB | Ubuntu, container `amazon/dynamodb-local` | `MDA_TEST_DYNAMODB` (`host:porta`) |
| Cosmos DB | Só com emulador ou conta de teste (ignorado sem a variável) | `MDA_TEST_COSMOSDB` (`host:porta;chave`) |

A variável traz uma string de conexão de administração. Cada execução cria um banco próprio e o remove no fim. Sem a variável, os testes do servidor são pulados. No job Ubuntu do CI, `MDA_REQUIRE_TEST_SERVERS=true` transforma a falta de servidor em falha, para que a condição de saída da fase ("operações declaradas testadas") nunca seja cumprida por testes pulados.

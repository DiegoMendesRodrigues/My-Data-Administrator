# Compatibilidade de bancos e drivers

Critério no [ADR-MDA-054](../ADR/ADR-MDA-054-compatibilidade-de-sgbd-e-drivers.md) (proposto). Situação da versão 0.9.0.

## Testados no CI

| Banco | Versão testada | Driver | Alcance do teste |
|---|---|---|---|
| SQLite | 3.54.1 (SQLite3 Multiple Ciphers 2.8.0, embutido) | Microsoft.Data.Sqlite 10.0.16 | Contrato e integração, Windows e Linux |
| DuckDB | a do pacote 2.0.1 | DuckDB.NET 2.0.1 | Contrato e integração, Windows e Linux |
| PostgreSQL | 17 (PostGIS 3.5); depurador de 13 a 17 | Npgsql 10.0.4 | Contrato e integração |
| SQL Server | 2022 | Microsoft.Data.SqlClient 7.1.2 | Contrato e integração |
| MySQL | 8.4 | MySqlConnector 2.6.2 | Contrato e integração |
| MariaDB | 11.4 | MySqlConnector 2.6.2 | Contrato e integração |
| Firebird | 5.0.4 | FirebirdClient 10.3.4 | Contrato |
| Oracle | 23 Free | Oracle.ManagedDataAccess.Core 23.26.401 | Contrato (workflow próprio) |
| IBM Db2 | 12.1.6.0 Community | Cliente IBM do usuário | Só a suíte de contrato (workflow próprio) |
| MongoDB | 8 | MongoDB.Driver 3.14.2 | Integração |
| FerretDB | 2 (imagem de avaliação) | MongoDB.Driver 3.14.2 | Integração, quando a imagem sobe |
| Redis | 7 | StackExchange.Redis 3.6.0 | Integração |
| Valkey | 8 | StackExchange.Redis 3.6.0 | Integração |
| Cassandra | 5.0 | CassandraCSharpDriver 3.23.0 | Integração |
| CouchDB | 3.4 | HTTP | Integração |
| Couchbase | Community 7.6.2 | HTTP | Integração |
| Amazon DynamoDB | DynamoDB Local | AWSSDK.DynamoDBv2 4.1.100.1 | Integração |
| Azure Cosmos DB | emulador | Microsoft.Azure.Cosmos 3.65.0 | Integração, quando o emulador sobe |

## Não executados contra um serviço real

SingleStore, DuckDB em servidor, Amazon Aurora (PostgreSQL, MySQL, DSQL), Google Cloud SQL, AlloyDB, Azure SQL Database, Azure SQL Managed Instance e os serviços gerenciados dos bancos não relacionais. Usam o conector do banco de origem.

## ODBC

Depende do driver instalado pelo usuário; o CI testa um driver em Linux.

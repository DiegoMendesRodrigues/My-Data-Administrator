# Appendix: what each database allows {#apendice}

Summary of capabilities. "Complete" means query, explore, open and edit data, import, export, manage tables and model. Limitations of each database appear in each item. Several of them have not yet been verified on real servers.

## Relational and embedded {#apendice-relacionais}

- **SQLite**: complete. No users or sessions; emptying uses `DELETE`; schema synchronization does not alter columns or constraints. Backup by copy.
- **DuckDB**: complete. File, `:memory:` or server. No users or monitoring; does not draw geometries; renaming a table fails if something depends on it.
- **PostgreSQL**: complete, plus debugger, sessions, metrics, alerts, backup and users.
- **SQL Server**: complete, sessions, metrics, alerts, backup on the server and users. Synchronization does not alter default values.
- **MySQL and MariaDB**: complete, sessions, metrics, alerts, backup and users. Structure changes have no transaction.
- **Oracle**: complete, with one row per insert. No monitoring, backup or map.
- **Firebird**: complete, without renaming tables and without monitoring; backup only with `gbak`.
- **IBM Db2**: queries, explorer, editing, import, export, model and transfer to existing tables. No structure comparison, search, map, backup or monitoring. Requires the IBM driver.
- **ODBC**: query, explore tables and views, open data and export. No editing, import, administration or monitoring; no tunnel.

## Managed services {#apendice-gerenciados}

- **Amazon Aurora PostgreSQL, Google AlloyDB, Cloud SQL for PostgreSQL**: like PostgreSQL, without the debugger; cloud identity available.
- **Amazon Aurora MySQL, Cloud SQL for MySQL**: like MySQL.
- **Amazon Aurora DSQL**: AWS identity only; no foreign keys, synchronization or monitoring; per-transaction limits.
- **Azure SQL Database**: like SQL Server, one database per connection, no backup.
- **Azure SQL Managed Instance, Cloud SQL for SQL Server**: like SQL Server, with the provider's limits.
- **SingleStore**: like MySQL, without monitoring or backup; foreign keys are not enforced. Never tested against a real server.

## Non-relational {#apendice-nao-relacionais}

In all of them, the editor is read-only, and there is no export, import, transaction, model or transfer.

- **MongoDB**: edit documents, collections, databases, indexes, views, validator and users; search; backup with `mongodump`.
- **FerretDB**: like MongoDB, without editing of documents, views, validators or backup.
- **CouchDB, Couchbase, Cosmos DB, DynamoDB, Cassandra**: editing of one item at a time and administration of containers and indexes, depending on the database. No backup. Users in CouchDB, Couchbase and Cassandra.
- **Redis and Valkey**: edit keys, empty a logical database, users and backup with `redis-cli`.

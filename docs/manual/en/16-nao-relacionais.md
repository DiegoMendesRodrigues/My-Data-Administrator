# Non-relational databases {#nao-relacionais}

MongoDB, FerretDB, CouchDB, Couchbase, Azure Cosmos DB, DynamoDB, Cassandra, Redis and Valkey have a **read-only** editor and their own windows for making changes, one item at a time.

## How to query {#consultar-nosql}

In MongoDB, FerretDB and CouchDB the command is a JSON:

```json
{"find":"orders","database":"store","filter":{"total":{"$gt":100}},"sort":{"total":-1},"limit":100}
{"countDocuments":"orders","filter":{}}
```

In Redis and Valkey:

```json
{"scan":"user:*","limit":100}
{"read":"user:1"}
{"info":"memory"}
```

In Cassandra, a CQL `SELECT` statement. In Couchbase, SQL++ `SELECT`. In DynamoDB, PartiQL `SELECT`. In Cosmos DB, a `SELECT` of the NoSQL API:

```sql
SELECT * FROM "orders" WHERE "id" = 'p1';
```

Each execution accepts a single command, and everything that writes is refused. In DynamoDB, a query without the partition key scans the whole table and may incur cost.

## Explore and open data {#explorar-nosql}

The fields shown come from a sample of documents, so a rare field may be missing. **Open data** pages through the documents or keys; in Redis the list is sorted by key and cannot be sorted by column. There is no export, import or transactions in these databases. Charts, grouping, the Value panel and the map work on the loaded rows.

## Edit documents {#editar-documentos}

In the cell (or collection) menu: **Edit document...**, **New document...**, **Duplicate document...** and **Delete document...**. The window reads the item on the server, you use **Review changes** and then **Write**. If the item changed since it was read, nothing is written: use **Read again**. Views, time series, very large documents and keys that do not change are read-only or can only be deleted. Each action is confirmed, sent a single time and blocked on read-only connections.

## Edit Redis and Valkey keys {#editar-chaves}

In the menu: **New key...**, **Edit key...**, **Set expiry...** and **Delete key...**. Text, hash, list, set, sorted set and stream are supported. The current expiry is preserved. Values that are not UTF-8 text are edited in hexadecimal; renaming never overwrites another key. **Empty...** on the logical database erases all the keys of that database and asks for confirmation.

## Databases, collections and indexes {#estruturas-nosql}

Depending on the database, the tree menu offers **New database...**, **Drop database...**, **New collection...**, **Drop collection or view...**, **Rename collection...**, **New index...**, **Drop index...**, **New view...**, **Edit view...**, **Validator...**, **New scope...**, **New keyspace...**, **New table...**, **New container...** and **Alter structure...**. Definitions are written in JSON; some run on the server, may take a while or be charged by the provider (the screen warns you).

## Users {#usuarios-nosql}

Where the database allows (MongoDB, FerretDB, Redis, Valkey, CouchDB, Couchbase and Cassandra), the **Security** folder creates users and permissions, always with a preview. In Redis the changes are lost when the server restarts if you do not save them on it. DynamoDB and Cosmos DB use the cloud identities.

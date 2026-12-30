# Apêndice: o que cada banco permite {#apendice}

Resumo das capacidades. "Completo" quer dizer consultar, explorar, abrir e editar dados, importar, exportar, administrar tabelas e modelar. Limitações por banco aparecem em cada item. Várias delas ainda não foram verificadas em servidores reais.

## Relacionais e embutidos {#apendice-relacionais}

- **SQLite**: completo. Sem usuários e sessões; o esvaziar usa `DELETE`; a sincronização de esquema não altera colunas nem restrições. Backup por cópia.
- **DuckDB**: completo. Arquivo, `:memory:` ou servidor. Sem usuários nem monitoramento; não desenha geometrias; renomear tabela falha se algo depende dela.
- **PostgreSQL**: completo, mais depurador, sessões, métricas, alertas, backup e usuários.
- **SQL Server**: completo, sessões, métricas, alertas, backup no servidor e usuários. Sincronização não altera valores padrão.
- **MySQL e MariaDB**: completo, sessões, métricas, alertas, backup e usuários. Estrutura não tem transação.
- **Oracle**: completo, com uma linha por inserção. Sem monitoramento, backup nem mapa.
- **Firebird**: completo, sem renomear tabela e sem monitoramento; backup só com `gbak`.
- **IBM Db2**: consultas, explorador, edição, importação, exportação, modelo e transferência para tabelas existentes. Sem comparar estrutura, busca, mapa, backup ou monitoramento. Precisa do driver da IBM.
- **ODBC**: consultar, explorar tabelas e views, abrir dados e exportar. Sem edição, importação, administração ou monitoramento; sem túnel.

## Serviços gerenciados {#apendice-gerenciados}

- **Amazon Aurora PostgreSQL, Google AlloyDB, Cloud SQL para PostgreSQL**: como o PostgreSQL, sem depurador; identidade da nuvem disponível.
- **Amazon Aurora MySQL, Cloud SQL para MySQL**: como o MySQL.
- **Amazon Aurora DSQL**: só identidade AWS; sem chaves estrangeiras, sincronização nem monitoramento; limites por transação.
- **Azure SQL Database**: como o SQL Server, um banco por conexão, sem backup.
- **Azure SQL Managed Instance, Cloud SQL para SQL Server**: como o SQL Server, com limites do provedor.
- **SingleStore**: como o MySQL, sem monitoramento nem backup; chaves estrangeiras não são aplicadas. Nunca testado contra um servidor real.

## Não relacionais {#apendice-nao-relacionais}

Em todos, o editor é somente leitura, e não há exportação, importação, transação, modelo ou transferência.

- **MongoDB**: editar documento, coleções, bancos, índices, views, validador e usuários; busca; backup com `mongodump`.
- **FerretDB**: como o MongoDB, sem edição de documentos, views, validadores nem backup.
- **CouchDB, Couchbase, Cosmos DB, DynamoDB, Cassandra**: edição de um item por vez e administração de contêineres e índices, conforme o banco. Sem backup. Usuários em CouchDB, Couchbase e Cassandra.
- **Redis e Valkey**: editar chaves, esvaziar banco lógico, usuários e backup com `redis-cli`.

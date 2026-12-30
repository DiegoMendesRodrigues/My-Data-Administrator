# Apêndice: o que cada base de dados permite {#apendice}

Resumo das capacidades. "Completo" significa consultar, explorar, abrir e editar dados, importar, exportar, administrar tabelas e modelar. As limitações de cada base de dados aparecem no respetivo item. Várias ainda não foram verificadas em servidores reais.

## Relacionais e incorporadas {#apendice-relacionais}

- **SQLite**: completo. Sem utilizadores nem sessões; o esvaziamento utiliza `DELETE`; a sincronização de esquema não altera colunas nem restrições. Cópia de segurança por cópia.
- **DuckDB**: completo. Ficheiro, `:memory:` ou servidor. Sem utilizadores nem monitorização; não desenha geometrias; mudar o nome de uma tabela falha se algo depender dela.
- **PostgreSQL**: completo, com depurador, sessões, métricas, alertas, cópia de segurança e utilizadores.
- **SQL Server**: completo, sessões, métricas, alertas, cópia de segurança no servidor e utilizadores. A sincronização não altera valores predefinidos.
- **MySQL e MariaDB**: completo, sessões, métricas, alertas, cópia de segurança e utilizadores. A estrutura não tem transação.
- **Oracle**: completo, com uma linha por inserção. Sem monitorização, cópia de segurança nem mapa.
- **Firebird**: completo, sem mudar o nome de tabelas e sem monitorização; cópia de segurança apenas com `gbak`.
- **IBM Db2**: consultas, explorador, edição, importação, exportação, modelo e transferência para tabelas existentes. Sem comparar estrutura, pesquisa, mapa, cópia de segurança ou monitorização. Requer o controlador da IBM.
- **ODBC**: consultar, explorar tabelas e views, abrir dados e exportar. Sem edição, importação, administração ou monitorização; sem túnel.

## Serviços geridos {#apendice-gerenciados}

- **Amazon Aurora PostgreSQL, Google AlloyDB, Cloud SQL para PostgreSQL**: como o PostgreSQL, sem depurador; identidade da nuvem disponível.
- **Amazon Aurora MySQL, Cloud SQL para MySQL**: como o MySQL.
- **Amazon Aurora DSQL**: apenas identidade AWS; sem chaves estrangeiras, sincronização nem monitorização; limites por transação.
- **Azure SQL Database**: como o SQL Server, uma base de dados por ligação, sem cópia de segurança.
- **Azure SQL Managed Instance, Cloud SQL para SQL Server**: como o SQL Server, com os limites do fornecedor.
- **SingleStore**: como o MySQL, sem monitorização nem cópia de segurança; as chaves estrangeiras não são aplicadas. Nunca testado contra um servidor real.

## Não relacionais {#apendice-nao-relacionais}

Em todas, o editor é só de leitura, e não há exportação, importação, transação, modelo ou transferência.

- **MongoDB**: editar documentos, coleções, bases de dados, índices, views, validador e utilizadores; pesquisa; cópia de segurança com `mongodump`.
- **FerretDB**: como o MongoDB, sem edição de documentos, views, validadores nem cópia de segurança.
- **CouchDB, Couchbase, Cosmos DB, DynamoDB, Cassandra**: edição de um item de cada vez e administração de contentores e índices, consoante a base de dados. Sem cópia de segurança. Utilizadores no CouchDB, Couchbase e Cassandra.
- **Redis e Valkey**: editar chaves, esvaziar a base de dados lógica, utilizadores e cópia de segurança com `redis-cli`.

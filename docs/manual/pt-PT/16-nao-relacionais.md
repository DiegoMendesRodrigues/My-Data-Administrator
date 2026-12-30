# Bases de dados não relacionais {#nao-relacionais}

MongoDB, FerretDB, CouchDB, Couchbase, Azure Cosmos DB, DynamoDB, Cassandra, Redis e Valkey têm um editor **Só de leitura** e janelas próprias para alterar, um item de cada vez.

## Como consultar {#consultar-nosql}

No MongoDB, FerretDB e CouchDB, o comando é um JSON:

```json
{"find":"encomendas","database":"loja","filter":{"total":{"$gt":100}},"sort":{"total":-1},"limit":100}
{"countDocuments":"encomendas","filter":{}}
```

No Redis e no Valkey:

```json
{"scan":"user:*","limit":100}
{"read":"user:1"}
{"info":"memory"}
```

No Cassandra, uma instrução CQL `SELECT`. No Couchbase, um `SELECT` SQL++. No DynamoDB, um `SELECT` PartiQL. No Cosmos DB, um `SELECT` da API NoSQL:

```sql
SELECT * FROM "encomendas" WHERE "id" = 'p1';
```

Cada execução aceita um único comando, e tudo o que grava é recusado. No DynamoDB, uma consulta sem a chave de partição percorre a tabela inteira e pode gerar custos.

## Explorar e abrir dados {#explorar-nosql}

Os campos apresentados vêm de uma amostra de documentos, pelo que um campo raro pode faltar. **Abrir dados** pagina os documentos ou as chaves; no Redis a lista é ordenada por chave e não se ordena por coluna. Não há exportação, importação nem transações nestas bases de dados. Os gráficos, o agrupamento, o painel Valor e o mapa funcionam sobre as linhas carregadas.

## Editar documentos {#editar-documentos}

No menu da célula (ou da coleção): **Editar documento...**, **Novo documento...**, **Duplicar documento...** e **Eliminar documento...**. A janela lê o item no servidor, utiliza **Rever alterações** e depois **Gravar**. Se o item mudou desde a leitura, nada é gravado: utilize **Reler**. As views, as séries temporais, os documentos muito grandes e as chaves que não mudam são só de leitura ou apenas podem ser eliminados. Cada ação é confirmada, enviada uma única vez e bloqueada em ligações só de leitura.

## Editar chaves do Redis e Valkey {#editar-chaves}

No menu: **Nova chave...**, **Editar chave...**, **Definir expiração...** e **Eliminar chave...**. São suportados texto, hash, lista, conjunto, conjunto ordenado e stream. A expiração atual é preservada. Os valores que não são texto UTF-8 são editados em hexadecimal; mudar o nome nunca substitui outra chave. **Esvaziar...** na base de dados lógica apaga todas as chaves dessa base de dados e pede confirmação.

## Bases de dados, coleções e índices {#estruturas-nosql}

Consoante a base de dados, o menu da árvore oferece **Nova base de dados...**, **Eliminar base de dados...**, **Nova coleção...**, **Eliminar coleção ou view...**, **Mudar o nome da coleção...**, **Novo índice...**, **Eliminar índice...**, **Nova view...**, **Editar view...**, **Validador...**, **Novo âmbito...**, **Novo keyspace...**, **Nova tabela...**, **Novo contentor...** e **Alterar estrutura...**. As definições são escritas em JSON; algumas são executadas no servidor, podem demorar ou ser cobradas pelo fornecedor (o ecrã avisa).

## Utilizadores {#usuarios-nosql}

Onde a base de dados o permite (MongoDB, FerretDB, Redis, Valkey, CouchDB, Couchbase e Cassandra), a pasta **Segurança** cria utilizadores e permissões, sempre com pré-visualização. No Redis, as alterações desaparecem ao reiniciar o servidor se não as guardar nele. O DynamoDB e o Cosmos DB utilizam as identidades da nuvem.

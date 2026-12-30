# Bancos não relacionais {#nao-relacionais}

MongoDB, FerretDB, CouchDB, Couchbase, Azure Cosmos DB, DynamoDB, Cassandra, Redis e Valkey têm um editor **somente leitura** e janelas próprias para alterar, um item por vez.

## Como consultar {#consultar-nosql}

No MongoDB, FerretDB e CouchDB o comando é um JSON:

```json
{"find":"pedidos","database":"loja","filter":{"total":{"$gt":100}},"sort":{"total":-1},"limit":100}
{"countDocuments":"pedidos","filter":{}}
```

No Redis e no Valkey:

```json
{"scan":"user:*","limit":100}
{"read":"user:1"}
{"info":"memory"}
```

No Cassandra, uma instrução CQL `SELECT`. No Couchbase, SQL++ `SELECT`. No DynamoDB, PartiQL `SELECT`. No Cosmos DB, um `SELECT` da API NoSQL:

```sql
SELECT * FROM "pedidos" WHERE "id" = 'p1';
```

Cada execução aceita um só comando, e tudo que grava é recusado. No DynamoDB, uma consulta sem a chave de partição varre a tabela inteira e pode gerar custo.

## Explorar e abrir dados {#explorar-nosql}

Os campos mostrados vêm de uma amostra de documentos, então um campo raro pode faltar. **Abrir dados** pagina os documentos ou as chaves; no Redis a lista é ordenada por chave e não se ordena por coluna. Não há exportação, importação nem transações nesses bancos. Gráficos, agrupamento, painel Valor e mapa funcionam sobre as linhas carregadas.

## Editar documentos {#editar-documentos}

No menu da célula (ou da coleção): **Editar documento...**, **Novo documento...**, **Duplicar documento...** e **Excluir documento...**. A janela lê o item no servidor, você usa **Revisar mudanças** e depois **Gravar**. Se o item mudou desde a leitura, nada é gravado: use **Reler**. Views, séries temporais, documentos muito grandes e chaves que não mudam são somente leitura ou só podem ser excluídos. Cada ação é confirmada, enviada uma única vez e bloqueada em conexões somente leitura.

## Editar chaves do Redis e Valkey {#editar-chaves}

No menu: **Nova chave...**, **Editar chave...**, **Definir expiração...** e **Excluir chave...**. Há suporte a texto, hash, lista, conjunto, conjunto ordenado e stream. A expiração atual é preservada. Valores que não são texto UTF-8 são editados em hexadecimal; renomear nunca sobrescreve outra chave. **Esvaziar...** no banco lógico apaga todas as chaves daquele banco e pede confirmação.

## Bancos, coleções e índices {#estruturas-nosql}

Conforme o banco, o menu da árvore oferece **Novo banco...**, **Excluir banco...**, **Nova coleção...**, **Excluir coleção ou view...**, **Renomear coleção...**, **Novo índice...**, **Excluir índice...**, **Nova view...**, **Editar view...**, **Validador...**, **Novo escopo...**, **Novo keyspace...**, **Nova tabela...**, **Novo container...** e **Alterar estrutura...**. Definições são escritas em JSON; algumas rodam no servidor, podem demorar ou ser cobradas pelo provedor (a tela avisa).

## Usuários {#usuarios-nosql}

Onde o banco permite (MongoDB, FerretDB, Redis, Valkey, CouchDB, Couchbase e Cassandra), a pasta **Segurança** cria usuários e permissões, sempre com prévia. No Redis as mudanças somem ao reiniciar o servidor se você não as salvar nele. DynamoDB e Cosmos DB usam as identidades da nuvem.

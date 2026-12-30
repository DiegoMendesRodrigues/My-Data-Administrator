# Fase 14 — Aceite manual

**Status:** pendente. Os itens abaixo não são cobertos por testes automatizados. Anote o sistema, a data e o resultado de cada um. Use sempre um banco descartável ou uma conta de teste: criar recursos no DynamoDB, no Cosmos DB e no Couchbase Capella pode custar dinheiro.

## Em todas as telas da fase

1. Ícones nos itens de menu e botões, barra de progresso, confirmação e mensagens de sucesso e de falha.
2. Conexão somente leitura: nenhuma ação grava.
3. Conexão de produção: a confirmação aparece.
4. Senha nunca aparece na prévia, no histórico, na auditoria nem nos logs.

## Relacionais (ADRs 092 a 095)

1. Criar banco SQLite, DuckDB e Firebird; PDB no Oracle.
2. Excluir e editar rotinas, triggers, views, sequências, tipos e sinônimos.
3. Tela de tabela no Firebird e no Db2.
4. Usuários no Oracle, no Firebird, no Azure SQL Database e no SingleStore.
5. Editar um LOB de texto e um binário perto de 16 MiB.
6. Duas janelas alterando a mesma linha: a segunda gravação é recusada.

## Db2

O workflow `db2.yml` só roda com a variável `MDA_DB2_LICENSE_ACCEPTED=true` no repositório, que é o aceite das licenças da IBM pelo responsável (dado em 30/12/2026). Nesse dia a suíte de contrato passou contra o Db2 Community em container (41 testes, 5 pulados). Ela não exercita a tela de tabela, os objetos nem as demais funções da Fase 14 no Db2.

## Não relacionais (ADRs 096 a 104)

1. MongoDB, FerretDB, CouchDB, Couchbase, Cassandra, DynamoDB e Cosmos DB: inserir, alterar e excluir um item; alterar o mesmo item por fora antes de gravar e ver a recusa.
2. Criar e excluir banco, coleção ou tabela e índice.
3. Redis e Valkey: stream, grupo de consumo, `FLUSHDB` com o número do banco digitado.
4. Usuários: criar, conceder, entrar com o usuário e excluir.

## Conta real

| Serviço | O que conferir | Data e resultado |
|---|---|---|
| Azure Cosmos DB | Throughput, política de índices, serverless, chave só de leitura, ETag | |
| Amazon DynamoDB | Criação de tabela e de índice global, TTL, proteção contra exclusão | |
| Couchbase Capella | Recusa da gestão de usuários com mensagem clara | |
| MongoDB Atlas | Recusa da gestão de usuários com mensagem clara | |
| ElastiCache, Azure Cache, Memorystore | Recusa de `ACL` com mensagem clara | |
| Amazon Keyspaces | Recusa de papéis com mensagem clara | |
| Azure SQL Database e SingleStore | Usuários e permissões | |

## Limitações conhecidas

- Linhas do Cassandra e itens do DynamoDB aparecem como "documento" na janela de edição.
- CouchDB não cria um papel solto; Couchbase usa os papéis do servidor.
- Redis não remove um padrão de chave ou de canal isolado.
- SingleStore nunca foi executado contra um servidor real; no Db2 só a suíte de contrato rodou.

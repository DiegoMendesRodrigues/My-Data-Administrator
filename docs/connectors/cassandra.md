# Apache Cassandra (`cassandra`)

Conector de família distribuída. O editor de comandos é somente leitura; linhas, keyspaces, tabelas e índices são alterados por telas próprias ([ADR-MDA-101](../ADR/ADR-MDA-101-escrita-cassandra.md)). Leitura: [ADR-MDA-035](../ADR/ADR-MDA-035-driver-cassandra.md). Driver: `CassandraCSharpDriver` 3.23 (Apache 2.0).

## Perfil

| Campo | Valor |
|---|---|
| Endereço | `host` ou `host:porta` (padrão 9042); vários pontos de contato separados por vírgula. Nunca usuário ou senha. |
| Banco/catálogo | Keyspace opcional. |
| Autenticação | Nenhuma ou usuário e senha (senha no cofre). |
| TLS | Quando exigido, com validação do certificado. |

## Editor

CQL com uma única instrução `SELECT` por execução; qualquer outra coisa é recusada antes de chegar ao servidor. `SELECT` sem a chave de partição pode exigir `ALLOW FILTERING`, e o servidor avisa quando for o caso.

## Limitações

- Uma linha por vez, como objeto JSON, sempre confirmada e sempre com LWT (`IF`): quem mudou o valor antes ganha. A chave primária não muda; tabelas com contadores não são editadas; na janela a linha aparece como "documento".
- Criar, alterar (adicionar ou excluir colunas, replicação), esvaziar e excluir por definição em JSON; índices secundários de uma coluna. Perfil que nomeia um keyspace lista só esse keyspace.
- Sem importação, transferência nem edição na grade. Nenhuma gravação é repetida.
- Abrir dados pagina descartando as primeiras linhas (CQL não tem `OFFSET`), então páginas muito adiante custam mais; sem ordenação por coluna.
- Cancelar não interrompe a consulta no servidor.
- Não verificado em Cassandra real localmente: a integração roda no job Ubuntu do CI.

## Ferramentas de dados (Fase 11)

Sem busca no banco, sem comparação de dados, gerador, transferência ou edição. Agrupamento, gráficos, painel Valor e mapa por latitude e longitude valem sobre as linhas carregadas ([README.md](README.md#ferramentas-de-dados-fase-11)).

## Usuários e permissões (ADR-MDA-104)

- Papéis, `GRANT` e `REVOKE`; exigem `PasswordAuthenticator` e `CassandraAuthorizer` no servidor. No Keyspaces o servidor recusa.

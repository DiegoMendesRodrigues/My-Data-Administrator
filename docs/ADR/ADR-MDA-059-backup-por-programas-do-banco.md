# ADR-MDA-059 — Backup pelos programas do próprio banco

| Campo | Valor |
|---|---|
| Status | Aprovado pelo responsável pelo produto (25/12/2026). Ressalva na aprovação: os itens "Não conferido" da seção Validação (Windows, TLS, versões diferentes, bancos gerenciados e esquemas além de uma tabela simples). |
| Data | 2026-12-23 |
| Requisitos | EFT §5.9, RF-MDA-054, ADR-MDA-015/016 (confirmação e auditoria), ADR-MDA-003 (segredos) |
| Substitui | A seção "Adiado" do ADR-MDA-046 |

> Alterado em parte pelo [ADR-MDA-061](ADR-MDA-061-download-das-ferramentas-de-backup.md): o aplicativo pode baixar os programas quando o usuário pede.

## Contexto

O ADR-MDA-046 cobriu só os bancos que fazem backup por comando SQL (SQL Server, SQLite e DuckDB). MySQL, MariaDB, PostgreSQL, Firebird, MongoDB, Redis e Valkey fazem backup por um programa de cliente.

## Decisão

1. **Porta opcional** `IDatabaseConnector.ToolBackup` (`IToolBackupProvider`): o conector só monta argumentos. `IExternalToolRunner` (`Infrastructure/ExternalTools`) acha e roda o programa. Confirmação, auditoria e histórico são os do ADR-MDA-046, inclusive o bloqueio de backup e restauração em perfil somente leitura.

| Conector | Backup | Restauração |
|---|---|---|
| PostgreSQL, AlloyDB, Cloud SQL e Aurora PostgreSQL | `pg_dump` (formato custom) | `pg_restore --clean --if-exists --single-transaction` |
| MySQL, Aurora e Cloud SQL MySQL | `mysqldump --single-transaction` | `mysql --binary-mode` |
| MariaDB | `mariadb-dump` | `mariadb --sandbox` |
| Firebird | `gbak -b` | não oferecida (banco em uso) |
| MongoDB | `mongodump --archive` | não (conector somente leitura) |
| Redis e Valkey | `redis-cli`/`valkey-cli --rdb` | não |

2. **Sem programa embutido nem download.** O programa é procurado na pasta indicada pelo usuário e nas pastas absolutas do `PATH`; no Windows só `.exe`. A pasta fica em `preferences` (`backup.tools.<família>`).
3. **Senha nunca em argumento.** Vai por variável do processo filho (`PGPASSWORD`, `ISC_PASSWORD`, `REDISCLI_AUTH`) ou por arquivo temporário na pasta de dados (`tmp/`, só do usuário), apagado ao fim (MySQL `--defaults-extra-file`, MongoDB `--config`). Sem shell; as variáveis `PG*`, `MYSQL*`, `ISC_*` e afins do ambiente são removidas; a saída de erro perde a senha antes de chegar à tela e nunca vai para log ou auditoria.
Os testes contra servidores mostraram dois limites: com `--one-database` o cliente do MySQL e do MariaDB ignora o arquivo inteiro (o dump não tem `USE`), então a opção saiu e um arquivo com `USE`, `CREATE DATABASE` ou `DROP DATABASE` é recusado; e o `gbak` não substitui um banco em uso, então o Firebird não oferece restauração.

4. **TLS do perfil nunca é rebaixado.** Quando o programa não garante a criptografia exigida (Firebird), o backup é recusado.
5. **Arquivo só ganha o nome ao final**: grava em `.nome.guid.tmp`, confere que não está vazio (no MySQL/MariaDB, que termina em `-- Dump completed`) e renomeia; falha apaga o temporário. Restaurar usa sempre o banco da conexão.
6. **Autenticação por identidade da nuvem** não é aceita nos programas de MySQL (`backup.auth_unsupported`).

## Fora

Oracle e Db2 (ferramentas que gravam no servidor), Cassandra, Couchbase e CouchDB (cópia por nó do cluster), DynamoDB, Cosmos DB, Azure SQL, Cloud SQL para SQL Server e Aurora DSQL (backup do provedor), SingleStore e FerretDB (não verificados). A tela mostra o motivo.

## Consequências

- O usuário precisa instalar as ferramentas de cliente, em versão compatível com o servidor (um `pg_dump` mais antigo que o servidor é recusado pelo próprio programa).
- A conferência do `pg_dump`, do `gbak`, do `mongodump` e do `redis-cli` se limita ao código de saída e ao arquivo não vazio.

## Validação

Testes automatizados dos argumentos, do fluxo (confirmação, arquivo temporário, falha) e do processo (senha por variável, ocultada na saída, sem arquivo sobrando). O ADR só passa a Aprovado depois de ida e volta (backup e restauração) por banco, no CI ou em máquina com as ferramentas.

`ToolBackupServerTests` roda os programas reais, pelas imagens dos próprios servidores, contra os containers do job Ubuntu. Na execução 51850285804 de `main` (25/12/2026) nenhum dos seus casos foi pulado e não houve falha:

| Banco | Conferido |
|---|---|
| PostgreSQL, MySQL, MariaDB | backup, `DELETE` e restauração, com a contagem de linhas de volta |
| Firebird | backup gera arquivo não vazio |
| MongoDB, Redis, Valkey | o arquivo do backup contém o que foi gravado |

**Não conferido:** execução no Windows, a procura dos programas numa instalação real, versões diferentes entre cliente e servidor, TLS, bancos gerenciados e bancos com mais que uma tabela simples.

## Emenda (23/12/2026): certificados raiz

O `mysqldump` recusa `VERIFY_IDENTITY` sem um arquivo de autoridades, e o `pg_dump` para Windows não lê a loja do sistema.
Com TLS exigido no perfil, o executor grava as raízes confiáveis do computador (menos as revogadas pelo sistema) num arquivo
temporário, passa-o ao programa (`--ssl-ca` ou `PGSSLROOTCERT`) e o apaga ao fim. A verificação do servidor não é rebaixada.

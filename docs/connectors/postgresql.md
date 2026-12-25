# PostgreSQL (`postgresql`)

Conector P1. Decisão do driver: [ADR-MDA-010](../ADR/ADR-MDA-010-driver-postgresql.md).

| Item | Comportamento |
|---|---|
| Driver | Npgsql 10 (gerenciado, sem dependência nativa) |
| Endereço | `host[:porta]` (5432 por padrão). Banco do perfil, ou `postgres` |
| Autenticação | `UsernamePassword` (senha do cofre) ou `Integrated` (GSS/SSPI) |
| TLS | `Exigir TLS` → `SslMode=VerifyFull`; sem ele, `Prefer` |
| Somente leitura | `default_transaction_read_only=on` na sessão; o servidor recusa escrita (SQLSTATE 25006) |
| Cancelamento | Cancel request do protocolo; a transação em andamento é abortada pelo servidor |
| Outros bancos | Pasta "Bancos de dados": cada banco diferente do da conexão abre a própria sessão, com a mesma credencial e o mesmo limite de sessões ([ADR-MDA-072](../ADR/ADR-MDA-072-nivel-bancos-de-dados.md)) |
| Explorador | Servidor → bancos → schemas → tabelas, views, views materializadas, sequences, funções, procedures → colunas, constraints, índices, triggers |
| DDL | Tabelas montadas a partir do catálogo (colunas, defaults, constraints, índices); views, funções e índices por `pg_get_*def` |

## Limitações

- O DDL de tabela é reconstruído e não cobre tudo: partições, `ALTER TABLE ... OWNER`, permissões e opções de armazenamento ficam de fora (capacidade `Parcial`).
- Quem tem permissão pode desligar o `default_transaction_read_only` com `SET`. O classificador da aplicação bloqueia isso em perfis somente leitura, mas a proteção definitiva é um login sem escrita.

## Administração (Sprint 21, ADR-MDA-020)

Todas as ações geram DDL do dialeto (`TRUNCATE`, `ALTER TABLE ... RENAME`, `DROP INDEX schema.nome`). Nomes com maiúsculas entre aspas diferenciam maiúsculas de minúsculas (aviso na prévia).

## Monitoramento (Fase 7, ADR-MDA-042 a 044)

Sessões, bloqueios (`pg_stat_activity`, `pg_blocking_pids`), métricas (conexões, transações, cache, tamanho dos bancos), consultas custosas (`pg_stat_statements`: **só quando a extensão existe**, senão a página diz por quê) e plano por `EXPLAIN` (nunca `ANALYZE`). Encerrar sessão usa `pg_terminate_backend`, com confirmação, e não aceita a própria sessão. O papel `pg_monitor` dá acesso às visões de outros usuários. **Backup:** `pg_dump`/`pg_restore` ficaram adiados; o conector não tem a porta `Backup`. Aurora PostgreSQL, AlloyDB e Cloud SQL herdam o código sem teste próprio; o Aurora DSQL não tem a porta.

## Vacuum

Vacuum de tabela e do banco de dados: `VACUUM`. Passa pela mesma prévia, confirmação e auditoria das outras ações de administração.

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
| Explorador | Servidor → bancos → schemas → tabelas, views, views materializadas, sequences, funções, procedures → colunas, constraints, índices, triggers |
| DDL | Tabelas montadas a partir do catálogo (colunas, defaults, constraints, índices); views, funções e índices por `pg_get_*def` |

## Limitações

- O DDL de tabela é reconstruído e não cobre tudo: partições, `ALTER TABLE ... OWNER`, permissões e opções de armazenamento ficam de fora (capacidade `Parcial`).
- Quem tem permissão pode desligar o `default_transaction_read_only` com `SET`. O classificador da aplicação bloqueia isso em perfis somente leitura, mas a proteção definitiva é um login sem escrita.

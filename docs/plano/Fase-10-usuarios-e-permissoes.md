# Fase 10 — Usuários, papéis e permissões (ADR-MDA-069)

Uma sprint por fase do ADR. EFT §5.3; a forma das ações segue os RF-MDA-012 a 015.

| Sprint | Entrega | Situação |
|---|---|---|
| 58 | PostgreSQL somente leitura: porta `IAccessControlProvider`, chaves `access.*`, pasta "Segurança" na árvore e aba do usuário ou papel | Feita no código; contrato só roda com `MDA_TEST_POSTGRES` |
| 59 | PostgreSQL: papéis e privilégios | Não iniciada |
| 60 | PostgreSQL: criar, alterar e excluir usuários e senha | Não iniciada |
| 61 | SQL Server | Não iniciada |
| 62 | MySQL e MariaDB | Não iniciada |

## Limites da Sprint 58

- Privilégios lidos: banco da sessão, esquemas, tabelas, views e sequências; concessões diretas, herdadas de papéis e de `PUBLIC`, com a origem.
- Privilégios por coluna e default privileges aparecem sinalizados, sem edição.
- Funções, tipos e outros objetos não são listados.
- O aplicativo não calcula o privilégio efetivo (a opção `INHERIT` de cada associação não é avaliada).

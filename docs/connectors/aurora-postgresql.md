# Amazon Aurora PostgreSQL-Compatible (`aurora-postgresql`)

Serviço gerenciado que fala o protocolo do PostgreSQL. Decisão: [ADR-MDA-030](../ADR/ADR-MDA-030-servicos-gerenciados-com-usuario-e-senha.md).

| Item | Comportamento |
|---|---|
| Driver | O mesmo do PostgreSQL (Npgsql 9); nenhum pacote novo |
| Endereço | `host[:porta]` (porta padrão 5432) |
| Autenticação | `UsernamePassword` (a senha só no cofre do sistema); identidade da nuvem (IAM, Entra ID) na Sprint 36 |
| Dialeto | O do PostgreSQL no editor e na sincronização de esquema |

## Diferenças em relação ao PostgreSQL

- Tudo o que vale para o PostgreSQL vale aqui (capacidades e limites): [postgresql.md](postgresql.md).

O manifesto próprio está na matriz de [README.md](README.md).

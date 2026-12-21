# Google Cloud SQL for SQL Server (`cloudsql-sqlserver`)

Serviço gerenciado que fala o protocolo do SQL Server. Decisão: [ADR-MDA-030](../ADR/ADR-MDA-030-servicos-gerenciados-com-usuario-e-senha.md).

| Item | Comportamento |
|---|---|
| Driver | O mesmo do SQL Server (Microsoft.Data.SqlClient); nenhum pacote novo |
| Endereço | `host[:porta]` (porta padrão 1433) |
| Autenticação | `UsernamePassword` (a senha só no cofre do sistema); identidade da nuvem (IAM, Entra ID) na Sprint 36 |
| Dialeto | O do SQL Server no editor e na sincronização de esquema |

## Diferenças em relação ao SQL Server

- Tudo o que vale para o SQL Server vale aqui (capacidades e limites): [sqlserver.md](sqlserver.md).

O manifesto próprio está na matriz de [README.md](README.md).

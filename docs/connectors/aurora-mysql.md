# Amazon Aurora MySQL-Compatible (`aurora-mysql`)

Serviço gerenciado que fala o protocolo do MySQL. Decisão: [ADR-MDA-030](../ADR/ADR-MDA-030-servicos-gerenciados-com-usuario-e-senha.md).

| Item | Comportamento |
|---|---|
| Driver | O mesmo do MySQL (MySqlConnector); nenhum pacote novo |
| Endereço | `host[:porta]` (porta padrão 3306) |
| Autenticação | `UsernamePassword` (a senha só no cofre do sistema); identidade da nuvem (IAM, Entra ID) na Sprint 36 |
| Dialeto | O do MySQL no editor e na sincronização de esquema |

## Diferenças em relação ao MySQL

- Tudo o que vale para o MySQL vale aqui (capacidades e limites): [mysql-mariadb.md](mysql-mariadb.md).

O manifesto próprio está na matriz de [README.md](README.md).

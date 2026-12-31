# Azure SQL Database (`azure-sql`)

Serviço gerenciado que fala o protocolo do SQL Server. Decisão: [ADR-MDA-030](../ADR/ADR-MDA-030-servicos-gerenciados-com-usuario-e-senha.md).

| Item | Comportamento |
|---|---|
| Driver | O mesmo do SQL Server (Microsoft.Data.SqlClient); nenhum pacote novo |
| Endereço | `host[:porta]` (porta padrão 1433) |
| Autenticação | `UsernamePassword` (a senha só no cofre do sistema); `ExternalIdentity` (Microsoft Entra ID, ADR-MDA-031) |
| Dialeto | O do SQL Server no editor e na sincronização de esquema |

## Diferenças em relação ao SQL Server

- **Um banco por conexão.** O Azure SQL Database não tem `USE` entre bancos: o explorador lista só o banco da conexão (`metadata.browse` Parcial). Para outro banco, crie outra conexão.
- TLS é obrigatório no serviço; mantenha a opção de TLS do perfil ligada.

O manifesto próprio está na matriz de [README.md](README.md).

## Identidade da nuvem (Microsoft Entra ID)

- Autenticação `ExternalIdentity`: o aplicativo pede um token de curta duração a cada abertura e o usa no lugar da senha; nada é gravado (cofre, banco local ou log).
- Credenciais: só as que a máquina já tem, por Azure CLI (`az login`). Sem credencial, o erro diz como entrar.
- Opções do conector (campo "Opções do conector", `chave=valor`): `tenant`.
- Exige "Exigir TLS" ligado. O usuário é o usuário do banco ligado à identidade.
- O token só é enviado aos domínios da Microsoft: `*.database.windows.net` (inclusive Private Link), `*.database.usgovcloudapi.net`, `*.database.chinacloudapi.cn`, `*.sql.azuresynapse.net`, `*.database.fabric.microsoft.com` e `*.datawarehouse.fabric.microsoft.com`. IP e nome próprio são recusados (`connection.identity_host_refused`).

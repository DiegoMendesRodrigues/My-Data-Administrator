# Google Cloud SQL for PostgreSQL (`cloudsql-postgresql`)

Serviço gerenciado que fala o protocolo do PostgreSQL. Decisão: [ADR-MDA-030](../ADR/ADR-MDA-030-servicos-gerenciados-com-usuario-e-senha.md).

| Item | Comportamento |
|---|---|
| Driver | O mesmo do PostgreSQL (Npgsql); nenhum pacote novo |
| Endereço | `host[:porta]` (porta padrão 5432) |
| Autenticação | `UsernamePassword` (a senha só no cofre do sistema); `ExternalIdentity` (Google Cloud IAM, ADR-MDA-031) |
| Dialeto | O do PostgreSQL no editor e na sincronização de esquema |

## Diferenças em relação ao PostgreSQL

- Tudo o que vale para o PostgreSQL vale aqui (capacidades e limites): [postgresql.md](postgresql.md).

O manifesto próprio está na matriz de [README.md](README.md).

## Identidade da nuvem (Google Cloud IAM)

- Autenticação `ExternalIdentity`: o aplicativo pede um token de curta duração a cada abertura e o usa no lugar da senha; nada é gravado (cofre, banco local ou log).
- Credenciais: só as que a máquina já tem, por `gcloud auth application-default login`. Sem credencial, o erro diz como entrar.
- Opções do conector (campo "Opções do conector", `chave=valor`): nenhuma.
- Exige "Exigir TLS" ligado. O usuário é o usuário do banco ligado à identidade.
- O token só é enviado aos domínios do Google: `*.sql.goog`, `*.sql-psa.goog`, `*.sql-psc.goog`, `*.alloydb.goog` e `*.alloydb-psc.goog`. IP e nome próprio são recusados (`connection.identity_host_refused`); com usuário e senha continuam aceitos.

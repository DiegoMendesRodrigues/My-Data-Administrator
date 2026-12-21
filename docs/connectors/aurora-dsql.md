# Amazon Aurora DSQL (`aurora-dsql`)

Serviço sem servidor que fala o protocolo do PostgreSQL e **só aceita token IAM**. Decisão: [ADR-MDA-031](../ADR/ADR-MDA-031-autenticacao-por-identidade-da-nuvem.md).

| Item | Comportamento |
|---|---|
| Driver | O do PostgreSQL (Npgsql); token pelo `AWSSDK.DSQL` |
| Endereço | `host[:porta]` (porta padrão 5432), por exemplo `id.dsql.us-east-1.on.aws` |
| Autenticação | Só `ExternalIdentity` (AWS IAM); usuário `admin` usa o token de administrador |
| Opções | `aws_profile`, `region` (a região sai do nome do host quando possível) |
| TLS | Obrigatório |

## Diferenças em relação ao PostgreSQL

- Sem chaves estrangeiras, um comando DDL por transação e no máximo 3.000 linhas alteradas por transação: importação e transferência grandes falham em lotes maiores (`Parcial`).
- Concorrência otimista: uma transação em conflito falha e precisa ser repetida (`Transações` Parcial).
- Sincronização de esquema e DDL transacional **não suportados**.
- **Não verificado contra o serviço** (pago, fora do CI): aceite manual do responsável.

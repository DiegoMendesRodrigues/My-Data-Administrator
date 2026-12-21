# SingleStore (`singlestore`)

Serviço gerenciado que fala o protocolo do MySQL. Decisão: [ADR-MDA-030](../ADR/ADR-MDA-030-servicos-gerenciados-com-usuario-e-senha.md).

| Item | Comportamento |
|---|---|
| Driver | O mesmo do MySQL (MySqlConnector); nenhum pacote novo |
| Endereço | `host[:porta]` (porta padrão 3306) |
| Autenticação | `UsernamePassword` (a senha só no cofre do sistema); identidade da nuvem (IAM, Entra ID) na Sprint 36 |
| Dialeto | O do MySQL no editor e na sincronização de esquema |

## Diferenças em relação ao MySQL

- Chaves estrangeiras são aceitas mas **não aplicadas** pelo servidor: a leitura e a sincronização de esquema as tratam como documentação do modelo.
- Transações só em `READ COMMITTED`; o modo somente leitura do perfil depende do Security Engine, pois o servidor pode recusar `SET SESSION TRANSACTION READ ONLY`.
- **Não verificado contra um servidor** (serviço pago, fora do CI): as capacidades estão como Parcial até o aceite manual.

O manifesto próprio está na matriz de [README.md](README.md).

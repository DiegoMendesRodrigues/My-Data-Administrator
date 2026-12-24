# Fase 10 — Usuários, papéis e permissões (ADR-MDA-069)

Uma sprint por fase do ADR. EFT §5.3; a forma das ações segue os RF-MDA-012 a 015.

| Sprint | Entrega | Situação |
|---|---|---|
| 58 | PostgreSQL somente leitura: porta `IAccessControlProvider`, chaves `access.*`, pasta "Segurança" na árvore e aba do usuário ou papel | Feita no código; contrato só roda com `MDA_TEST_POSTGRES` |
| 59 | PostgreSQL: papéis e privilégios | Feita no código; integração só com `MDA_TEST_POSTGRES` |
| 60 | PostgreSQL: criar, alterar e excluir usuários e senha | Feita no código; integração só com `MDA_TEST_POSTGRES` |
| 61 | SQL Server | Feita no código; testada no LocalDB |
| 62 | MySQL e MariaDB | Feita no código; integração só com `MDA_TEST_MYSQL` e `MDA_TEST_MARIADB` |

## Limites

- Privilégios lidos: banco da conexão (PostgreSQL e SQL Server) ou servidor (MySQL e MariaDB), esquemas, tabelas, views e sequências; diretos, herdados de papéis e de `PUBLIC`, com a origem. Funções, tipos, colunas e default privileges não são editados.
- O aplicativo não calcula o privilégio efetivo.
- Ler no MySQL e no MariaDB exige `SELECT` no banco `mysql`.

## Pendente

- Aceite manual da tela nos três bancos.
- Árvore de esquema e objeto com caixas (hoje é um formulário).
- Oferecer atualizar o cofre quando a senha trocada é a da própria conexão.
- Confirmar como os servidores mascaram a senha nos logs.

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

## Feito depois das sprints (25/12/2026)

- Privilégios marcados numa árvore de esquema e objeto com caixas (tabelas, views, sequências e esquemas; no MySQL e no MariaDB, também bancos). A caixa de um esquema com objetos marca todos, um comando por objeto. Privilégios de banco (PostgreSQL e SQL Server) e de servidor continuam no formulário.
- Ao trocar a senha do usuário da própria conexão, o aplicativo oferece atualizar o cofre e só grava com consentimento. Uma sessão aberta que precise reconectar passa a ler a senha nova.

Em 25/12/2026 o responsável pelo produto testou no Windows a árvore de privilégios e a oferta de atualizar o cofre, com um roteiro, e informou que funcionou. O servidor usado no teste não foi registrado.

## Pendente

- Aceite manual da tela nos três bancos.
- Aceite manual da árvore de privilégios e da oferta de atualizar o cofre nos demais servidores e no Linux.
- Confirmar como os servidores mascaram a senha nos logs.

# ADR-MDA-012 — Driver dos conectores MySQL e MariaDB

| Campo | Valor |
|---|---|
| Status | Proposto |
| Data | 2026-12-19 |
| Requisitos | RF-MDA-003, RF-MDA-004, RF-MDA-005, RF-MDA-006, RF-MDA-010, RF-MDA-011, RF-MDA-023, CA-MDA-009 |
| Substitui | — |

## Contexto

MySQL e MariaDB são conectores P1 da Fase 2 (EFT §3.5 e §25). Os dois compartilham protocolo e boa parte do dialeto, mas divergem em recursos (sequences e `RETURNING` no MariaDB; autenticação `caching_sha2_password` no MySQL 8) e evoluem separadamente. O catálogo da EFT os trata como bancos distintos.

## Opções consideradas

1. **MySqlConnector** (MIT, comunidade) — ADO.NET verdadeiramente assíncrono, cancelamento por `KILL QUERY`, TLS com validação, suporte explícito a MySQL e MariaDB. Muito usado, inclusive como base do provider Pomelo do EF Core.
2. **MySql.Data / Connector/NET** (GPL-2.0 com exceção FOSS, Oracle) — oficial do MySQL, mas a licença GPL é incompatível com a distribuição sob Apache 2.0 sem análise jurídica, e a API assíncrona historicamente bloqueia threads.
3. **MariaDB Connector/ODBC** — exigiria driver nativo instalado.

## Decisão

Opção 1, versão 2.6.x, num único projeto (`Connectors/Relational/MySql`) com **dois conectores** registrados: `mysql` e `mariadb`. Eles compartilham a implementação e diferem no ID, no nome e nas capacidades que vierem a divergir. Regras:
- `Endpoint` é `host[:porta]` (3306 por padrão); banco opcional, e a árvore mostra todos os bancos visíveis ao usuário, exceto os de sistema;
- autenticação por usuário e senha;
- `Exigir TLS` usa `SslMode=VerifyFull`; sem ele, `Preferred`. `AllowPublicKeyRetrieval` fica desligado, para evitar troca de chave sem TLS;
- sem pool, `Application Name`, `AllowUserVariables=true` (scripts com `@variáveis`) e `AllowZeroDateTime=true` (datas zeradas não quebram a leitura);
- perfil somente leitura executa `SET SESSION TRANSACTION READ ONLY` ao abrir: o servidor rejeita escrita com o erro 1792;
- cancelamento pelo token: o driver envia `KILL QUERY` por outra conexão; a sessão e a transação continuam. Se o servidor encerrar o comando interrompido normalmente (`SLEEP` devolve 1), o executor devolve cancelado e descarta o resultado;
- scripts de criação vêm do próprio servidor (`SHOW CREATE ...`); índices e constraints são extraídos do `SHOW CREATE TABLE`.

## Consequências

- Um pacote novo (`MySqlConnector`), sem dependência nativa.
- O `READ ONLY` de sessão previne acidentes, mas quem tem permissão pode desligá-lo, e o classificador da aplicação bloqueia isso em perfis somente leitura. A proteção definitiva é um usuário só com `SELECT`.
- Diferenças de dialeto entre MySQL e MariaDB ficam para o SQL Engine (Fase 3).

## Validação

`ConnectorContractTests` e `Integration.MySql` rodam no CI (Ubuntu) contra containers `mysql:8.4` e `mariadb:11.4`; sem as variáveis `MDA_TEST_MYSQL` e `MDA_TEST_MARIADB` os testes são pulados.

**Aprovação:** o merge do PR que introduz este ADR o aprova; ao mergear, mude o status para Aprovado.

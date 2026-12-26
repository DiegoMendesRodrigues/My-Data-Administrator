# MySQL (`mysql`) e MariaDB (`mariadb`)

Dois conectores sobre a mesma implementação (`Connectors/Relational/MySql`), que diferem no ID, no nome e nas capacidades que vierem a divergir. Decisão do driver: [ADR-MDA-012](../ADR/ADR-MDA-012-driver-mysql-mariadb.md).

| Item | Comportamento |
|---|---|
| Driver | MySqlConnector 2.6 (MIT, gerenciado) |
| Endereço | `host[:porta]` (3306 por padrão). Banco opcional: sem ele, a árvore mostra todos os bancos visíveis, exceto os de sistema |
| Autenticação | `UsernamePassword` |
| TLS | `Exigir TLS` → `SslMode=VerifyFull`; sem ele, `Preferred`. `AllowPublicKeyRetrieval` desligado |
| Somente leitura | `SET SESSION TRANSACTION READ ONLY` ao abrir; o servidor recusa escrita (erro 1792) |
| Cancelamento | `KILL QUERY` por outra conexão; sessão e transação continuam |
| Explorador | Servidor → bancos → tabelas, views, sequences (MariaDB), funções, procedures → colunas, constraints, índices, triggers |
| DDL | Do próprio servidor (`SHOW CREATE ...`) |

## Diferenças conhecidas

- MariaDB tem sequences, e o `SHOW CREATE` mostra larguras de exibição (`bigint(20)`) e nomes de trigger sem aspas; o MySQL 8 não.
- Diferenças de dialeto ficam para o SQL Engine (Fase 3).

## Limitações

- `AllowZeroDateTime=true`: datas zeradas (`0000-00-00`) são lidas sem erro, em vez de interromper a leitura.
- O `READ ONLY` de sessão pode ser desligado por quem tem permissão; a proteção definitiva é um usuário só com `SELECT`.

## Administração (Sprint 21, ADR-MDA-020)

Todas as ações geram DDL do dialeto; o MySQL e o MariaDB confirmam DDL na hora (aviso na prévia) e `DATETIMEOFFSET` vira `DATETIME(6)` sem fuso.

## Monitoramento (Fase 7, ADR-MDA-042 a 044)

Sessões, bloqueios, métricas, consultas custosas (`performance_schema.events_statements_summary_by_digest`) e plano por `EXPLAIN`, no MySQL e no MariaDB. O `performance_schema` precisa estar ligado e o usuário precisa de acesso a ele. O **MariaDB não tem testes próprios** de monitoramento: usa o código do MySQL. **Backup** (ADR-MDA-059): `mysqldump`/`mariadb-dump`, programas do computador, rodados contra servidor no job Ubuntu do CI (não conferidos no Windows nem com TLS). Aurora MySQL e Cloud SQL MySQL herdam o código sem teste próprio; o SingleStore não tem monitoramento nem backup.

## Ferramentas de dados (Fase 11)

Busca de objetos e de dados, transferência em lote com criação de tabelas, comparação e sincronização de dados, gerador de dados fictícios, agrupamento e gráficos, painel Valor e mapa. Limites e o que não foi verificado: [README.md](README.md#ferramentas-de-dados-fase-11) e [Fase-11-aceite.md](../plano/Fase-11-aceite.md).

Sem DDL transacional, a transferência que falha apaga o que a unidade criou. Uma queda de conexão pode deixar uma tabela criada, que o aplicativo registra e avisa. Mapa: tipos geométricos; outros SRIDs ficam no plano.

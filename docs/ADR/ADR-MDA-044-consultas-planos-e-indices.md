# ADR-MDA-044 — Consultas custosas, planos e índices

| Campo | Valor |
|---|---|
| Status | Aprovado (decisão da execução da Sprint 46, delegada pelo responsável em 2026-12-21) |
| Data | 2026-12-22 |
| Requisitos | EFT §5.8, RF-MDA-052, ADR-MDA-042 |

## Decisão

1. **Consultas custosas**: `IMonitoringProvider.BuildTopQueriesCommand()` lê as estatísticas do próprio servidor (`pg_stat_statements`, `sys.dm_exec_query_stats`, `performance_schema.events_statements_summary_by_digest`), com colunas fixas. Os números são **acumulados** desde a criação ou o reinício das estatísticas e a tela diz isso. Se a extensão ou a view está desligada, a mensagem do servidor é mostrada; nada é instalado nem ligado.
2. **Plano sem executar**: `BuildPlanScript` usa só `EXPLAIN` (nunca `ANALYZE`) no PostgreSQL e MySQL/MariaDB e `SET SHOWPLAN_TEXT ON/OFF` no SQL Server; o servidor planeja e **não executa** a instrução. Aceita exatamente **uma** instrução completa (divisor do SQL Engine), até 20.000 caracteres; o comando de limpeza (`SHOWPLAN OFF`) é sempre enviado. Não passa pelo histórico nem pela confirmação, pois não altera nada.
3. **Índices**: só achados com evidência do servidor: não usados (PostgreSQL `pg_stat_user_indexes` com `idx_scan = 0`, sem únicos nem PK; MySQL `sys.schema_unused_indexes`) e ausentes (SQL Server `dm_db_missing_index_*`, com o impacto). Sem a view, `null` e a página diz que não há suporte. O aplicativo **não sugere** índice por heurística própria e não gera `CREATE INDEX` aqui.
4. **Privacidade**: o texto das consultas vem do servidor, é cortado em 1000 caracteres, só aparece na tela e **nunca vai a log, auditoria ou histórico**. Sem capacidades novas em `CapabilityKeys` (porta opcional, como no ADR-042).
5. **Fora**: plano gráfico, `EXPLAIN ANALYZE`, comparação de planos, Aurora DSQL e SingleStore.

## Consequências

- O plano de SQL Server em texto (`SHOWPLAN_TEXT`) é menos rico que o XML; suficiente para a primeira versão.
- MySQL: `sys.schema_unused_indexes` depende do esquema `sys` e do `performance_schema` ligado; o teste de integração exige só o plano.

## Complemento (2026-12-24)

O SQL Server, com `SHOWPLAN_TEXT`, responde a uma consulta a tabelas com dois conjuntos de resultados: o texto da instrução e, depois, a árvore do plano. O plano mostrado passa a ser o **último** conjunto. Acima de 5.000 linhas o plano é cortado, e a tela avisa.

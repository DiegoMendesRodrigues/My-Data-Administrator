# ADR-MDA-022 — Importação em volume

| Campo | Valor |
|---|---|
| Status | Aprovado (emenda o ADR-MDA-019) |
| Data | 2026-12-21 |
| Requisitos | RF-MDA-032, RF-MDA-035 |

## Decisão

1. **INSERT multilinha.** A importação deixa de enviar um `INSERT` por linha: agrupa as linhas válidas em `INSERT ... VALUES (...), (...)` (`IDataEditProvider.BuildInsertBatch`), sempre com parâmetros. O tamanho do lote é `MaxRowsPerInsert(colunas)`, que respeita os limites do servidor: SQL Server 2.000 parâmetros (limite real 2.100) e 1.000 linhas; demais conectores 30.000 parâmetros (limites reais: PostgreSQL 32.767, SQLite 32.766 nas versões atuais, DuckDB e MySQL/MariaDB sem limite prático) e 1.000 linhas. A conferência passa a ser "linhas afetadas = linhas enviadas" e, em falha, o relatório aponta a **primeira linha do arquivo do lote** que falhou. Tudo continua numa só transação (sem `transactions`, para na primeira falha, como no ADR-019).
2. **Carga nativa adiada.** `COPY` (Npgsql), `SqlBulkCopy`, `MySqlBulkCopy` e o Appender do DuckDB **não** entram agora: cada um exige API específica do driver fora do contrato comum, tratamento próprio de transação e erro por linha e testes em servidor. Só serão adotados se a medição (100 mil e 1 milhão de linhas, em máquina real) mostrar que o INSERT multilinha não atende; nesse caso, novo ADR e a capacidade `data.import.bulk`.
3. A auditoria, a confirmação e o token do ADR-019 não mudam.

### Decisão do responsável pelo produto (2026-12-21): carga nativa adiada

O responsável pelo produto aceitou manter a **carga nativa adiada**. A medição de 100 mil linhas (Windows 11, SQLite, serviços reais do aplicativo: importação aplicada em 9,99 s, cerca de 10 mil linhas por segundo; análise do arquivo em 283 ms; ver `docs/plano/Fase-4-aceite.md`) não mostra falha do INSERT multilinha, e não se espera medição em servidores antes de decidir. A carga nativa só será reaberta, por novo ADR e com a capacidade `data.import.bulk`, se surgir lentidão medida em servidor (PostgreSQL, SQL Server, MySQL) ou em volumes maiores (1 milhão de linhas).

## Consequências

Menos idas ao banco (até ~1.000 vezes menos comandos) sem nova dependência. Mensagens de erro do banco falam do lote; a linha informada é a primeira dele.

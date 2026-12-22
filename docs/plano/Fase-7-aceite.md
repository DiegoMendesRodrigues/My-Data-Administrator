# Fase 7 — aceite (monitoramento e DBA)

Estado em 22/12/2026: **código encerrado** (Sprints 44 a 50). O **aceite manual está pendente**: ele exige um DBA, ambientes com carga e as páginas novas rodando, o que nenhum teste automático cobre.

## Evidências automáticas por sprint

| Sprint | Entrega | ADR | Testes de evidência |
|---|---|---|---|
| 44 | Porta `IMonitoringProvider`, sessões, bloqueios, encerrar sessão, página "Sessões" | 042 | `MonitoringUseCasesTests`, contratos nos servidores do CI |
| 45 | Métricas, `metric_samples`, laço de coleta, página "Monitoramento" | 043 | `MetricsUseCasesTests`, `Integration.Persistence` |
| 46 | Consultas custosas, planos, índices, página "Consultas" | 044 | `QueryAnalysisUseCasesTests` |
| 47 | Alertas locais, `alert_rules`/`alert_events`, página "Alertas" | 045 | `AlertUseCasesTests` |
| 48 | Backup e restauração, `backup_runs`, página "Backup" | 046 | `BackupUseCasesTests`, ida e volta em SQLite e DuckDB |
| 49 | (removido) Agendamento local, `scheduled_tasks`/`scheduled_runs`, página "Tarefas" | 047 | `ScheduleUseCasesTests`, `SchedulePersistenceTests`, `TasksViewModelTests` |
| 50 | Documentação por SGBD (`docs/connectors/`), este documento | — | `CapabilityMatrixTests` (sem chave nova) |

Nenhum pacote novo entrou na fase. A matriz de capacidades não ganhou chaves `monitor.*` e `backup.*`: as portas são opcionais e valem `null` onde não existem (o teste de matriz exige toda chave em todo conector); a tabela por conector está em `docs/connectors/README.md`.

## Critérios de aceite da fase (plano)

- [x] Sessões, métricas, consultas e planos para PostgreSQL, SQL Server e MySQL/MariaDB.
- [x] Encerrar sessão, fazer backup e restaurar passam por confirmação por token e auditoria sem texto.
- [x] Alertas e histórico locais com retenção; sem e-mail nem webhook.
- [x] Backup e restauração de ida e volta em SQLite e DuckDB nos testes.
- [x] Tarefas rodam, falham, repetem e ficam no histórico; documentado que não disparam com o aplicativo fechado.
- [x] Restauração e escrita nunca são agendadas; backup agendado é confirmado uma vez na criação e recusado em perfil somente leitura e em produção sem `AllowProduction`.
- [ ] Validação por um DBA em ambiente com carga (ver abaixo).

## Desvios e limites conhecidos

- **`pg_dump`/`pg_restore` e `mysqldump`/`mysql` adiados:** PostgreSQL e MySQL/MariaDB não têm backup nesta fase.
- **Sem porta de monitoramento:** Aurora DSQL e SingleStore. Os demais serviços gerenciados herdam o código do motor sem teste próprio (Azure SQL Database pode recusar `BACKUP`).
- **MariaDB** não tem testes próprios de monitoramento nem de backup.
- **SQL Server:** transações e métricas de cache não foram verificadas no LocalDB.
- **Segundo plano:** coleta, alertas e agendador só rodam com o aplicativo e a conexão abertos (ADR-MDA-047).
- **Db2** nunca foi executado em servidor real; **Informix** está Reservado (Fase 6).
- Assinatura de código (SignPath) não contratada e o host auxiliar não está empacotado para publicação: ficam para a Fase 9.

## Pendências manuais

- [ ] Abrir cada página nova (Sessões, Monitoramento, Consultas, Alertas, Backup, Tarefas) no aplicativo rodando e conferir leiaute, textos pt-BR/inglês, tema escuro e leitor de tela.
- [ ] PostgreSQL com carga: sessões, bloqueios, `pg_stat_statements`, plano; encerrar uma sessão de teste.
- [ ] SQL Server real (não só LocalDB): DMVs, Query Store, `SHOWPLAN_TEXT`, backup e restauração em pasta do servidor.
- [ ] MySQL e MariaDB com `performance_schema`: sessões, consultas, plano.
- [ ] Custo da coleta: medir o efeito do ciclo de 30 s num banco carregado.
- [ ] Alertas: criar regra, ver disparar e resolver, silenciar; conferir o contador da barra de status.
- [ ] Tarefas: consulta e backup agendados, falha com nova tentativa, execução `skipped` sem sessão e `missed` após suspender o computador.
- [ ] Restauração de SQLite e DuckDB pela interface, com a prévia e a confirmação.

> Removido em 22/12/2026 a pedido do responsável pelo produto: o agendamento de tarefas saiu do aplicativo. As tabelas `scheduled_tasks` e `scheduled_runs` continuam no banco local, sem uso.

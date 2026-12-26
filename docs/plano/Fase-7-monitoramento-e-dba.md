# Fase 7: Monitoramento e DBA (Sprints 44 a 50)

**Atualização:** Sprints 44 a 50 feitas e fase encerrada no código, com aceite manual pendente em [Fase-7-aceite.md](Fase-7-aceite.md). O agendamento de tarefas foi removido em 22/12/2026 (ADR-MDA-047). O texto abaixo é o do plano.

**Situação (21/12/2026): plano estimado e aprovado para execução sequencial** pelo responsável pelo produto ("realizar todos os sprints da próxima fase, sem me perguntar; em decisão pendente, aprova a sugestão"). É o estágio 8 do roadmap da EFT §13 ("Monitoramento e DBA: métricas, sessões, locks, diagnósticos e backup/restauração conforme suporte"). Os estágios 6 e 7 foram feitos na Fase 6; a Fase 8 será a IA (estágio 9) e a Fase 9 a consolidação e o lançamento (estágio 10).

**Requisitos:** EFT §5.9 (backup e restauração), §5.10 (monitoramento e desempenho), §5.11 (automação), RF-MDA-050 a 054, RNF-MDA-003 e 004 (segredos), CA de segurança (operação destrutiva só com confirmação e auditoria).

**Condição de saída:** para os conectores relacionais prioritários, o usuário vê sessões, locks e métricas **com a origem e a granularidade declaradas**, consultas custosas e planos, recebe alertas locais, faz backup e restauração pelos mecanismos do SGBD com confirmação, e agenda tarefas locais com histórico. O que o SGBD ou o serviço não oferece fica `Unsupported` com explicação, nunca simulado (mesmo princípio da Fase 6).

## Estado de partida (verificado no código)

- Há `IDatabaseConnector` com portas por operação e `CapabilityKeys`; falta uma porta de monitoramento e uma de backup.
- O Security Engine, a confirmação por token, a auditoria (`audit_events`) e o histórico de migrações (`migration_runs`) já existem e servem de modelo: operação destrutiva (encerrar sessão, restaurar) usa o mesmo fluxo.
- `Engines/Monitoring`, `Engines/Backup` e `Engines/Automation` não existem; a EFT §10 já reserva os nomes.
- A coleta é **local e sem servidor central** (EFT §2): tudo roda no processo do aplicativo, e o agendamento só dispara enquanto o aplicativo está aberto (decisão 4).

## Sprints

| Sprint | Entrega | Pronto quando | Depende de |
|---|---|---|---|
| 44 | **Base de monitoramento e sessões.** Porta `IMonitoringProvider` (capacidades `monitor.sessions`, `monitor.locks`, `monitor.metrics`, `monitor.queries`), DTOs com **origem** (banco, servidor, serviço) e **granularidade** de cada valor; sessões e bloqueios para PostgreSQL, SQL Server e MySQL/MariaDB (`pg_stat_activity`, `sys.dm_exec_sessions`, `performance_schema`); encerrar sessão pelo Security Engine (confirmação, auditoria `monitor.kill_session`); página "Sessões" | Teste de contrato nos três servidores; encerrar uma sessão exige confirmação | Fase 6 |
| 45 | **Métricas e histórico local.** `IMetricsCollector` (conexões, transações, cache, tamanho dos bancos, crescimento); coleta periódica em segundo plano enquanto há sessão aberta; tabela `metric_samples` (migration) com retenção (7 dias por padrão) e agregação; gráficos de linha e indicadores no painel "Monitoramento" (reutiliza o desenho do `ErPainter` para o gráfico, sem pacote) | Série histórica aparece e é podada; sem métrica disponível, a tela diz por quê | 44 |
| 46 | **Consultas custosas e planos.** Top consultas (`pg_stat_statements` quando existir, Query Store e DMVs no SQL Server, `performance_schema.events_statements_summary`); `EXPLAIN` por conector com a árvore do plano; índices ausentes e não usados só quando o SGBD dá a evidência | Plano exibido para os três SGBDs; capacidade `Partial` quando falta a extensão | 44 |
| 47 | **Alertas locais.** Regras (métrica, comparador, limite, janela), avaliação a cada coleta, estado (disparado, resolvido, silenciado), aviso na barra de status e na página; **sem e-mail nem webhook** nesta fase (sem segredo novo a guardar) | Regra dispara e resolve; histórico de alertas com retenção | 45 |
| 48 | **Backup e restauração.** `IBackupProvider` por conector: SQL Server `BACKUP/RESTORE DATABASE` (T-SQL, caminho do servidor), SQLite (API de backup do driver e `VACUUM INTO`), DuckDB (`EXPORT/IMPORT DATABASE`), PostgreSQL e MySQL/MariaDB por **`pg_dump`/`pg_restore` e `mysqldump`/`mysql` instalados pelo usuário** (executável chamado sem shell, caminho no perfil, segredo só por variável do processo filho, nunca na linha de comando); histórico `backup_runs` (sem texto de comando nem segredo); **restauração é de risco alto**: prévia, confirmação forte, auditoria; validação de integridade quando o formato permite | Backup e restauração de ida e volta em SQLite e DuckDB nos testes; ferramentas externas com teste condicionado à presença do executável | 44 |
| 49 | **Automação local.** `IScheduler` (`Engines/Automation`): tarefas de consulta de leitura, exportação, backup e coleta; agenda manual, intervalo e diário/semanal; timeout, tentativas e espera; histórico `scheduled_runs` (início, duração, resultado, erro sem segredo); tarefa **destrutiva só com perfil e confirmação gravados no momento da criação** e nunca em perfil de produção sem sinalizador explícito; página "Tarefas" | Tarefa roda, falha, tenta de novo e fica no histórico; não dispara com o aplicativo fechado (comportamento documentado) | 48 |
| 50 (feita) | **Encerramento.** Matriz de capacidades (`monitor.*`, `backup.*`), `docs/connectors/` com os limites por SGBD, `docs/plano/Fase-7-aceite.md`, `CLAUDE.md` | Aceite manual escrito | todas |

## Decisões de desenho (aprovadas por delegação)

1. **Origem e granularidade são parte do dado** (RF-MDA-052): todo valor traz `Source` (banco, servidor hospedeiro, serviço de nuvem) e `Granularity` (instantâneo, por intervalo de N s, acumulado desde o início do servidor). Uma métrica de servidor hospedeiro (CPU, I/O) só aparece onde o SGBD a oferece (SQL Server DMV, Aurora/Azure por API da nuvem ficam fora desta fase); no restante a capacidade é `Unsupported`.
2. **Só leitura por padrão.** Coletar e listar nunca altera o banco e usa uma sessão própria de monitoramento (não a do editor), limitada a uma consulta por vez; encerrar sessão e restaurar são as únicas escritas e passam pelo Security Engine.
3. **Backup nativo, não reimplementado.** Onde o SGBD tem o comando (SQL Server, SQLite, DuckDB), usa-se o comando; onde o mecanismo maduro é um executável (PostgreSQL, MySQL/MariaDB), o usuário o instala e o perfil guarda o caminho (mesmo princípio do ADR-MDA-002: nada redistribuído). Sem o executável: erro `Dependency` com a instrução.
4. **Agendamento só com o aplicativo aberto.** Um serviço do sistema operacional (Task Scheduler, systemd) é outro nível de segurança e de instalação; fica fora desta fase e é registrado como limitação. A página "Tarefas" avisa.
5. **Sem pacote novo previsto.** Gráficos reutilizam o desenho próprio; a agenda é um temporizador interno com cálculo da próxima execução (sem Quartz/Cron). Qualquer pacote que se mostre necessário entra com ADR e aviso.
6. **ADRs novos:** 042 (porta e modelo de monitoramento: origem, granularidade, sessão própria), 043 (histórico de métricas e alertas locais), 044 (backup e restauração: nativo e executáveis do usuário), 045 (agendamento local).

## Riscos

1. **Privilégios:** as visões de monitoramento exigem papéis do SGBD (`pg_monitor`, `VIEW SERVER STATE`, acesso ao `performance_schema`). Falta de privilégio vira capacidade `Partial` com a mensagem do papel necessário, não erro opaco.
2. **Custo da coleta:** a coleta periódica não pode pesar no banco. Intervalo mínimo de 5 s, uma consulta curta por ciclo, parada ao fechar a sessão.
3. **Restauração destrutiva:** o maior risco da fase. Só com prévia, confirmação forte e auditoria; nunca agendada.
4. **Testes:** backup nativo e monitoramento dependem de servidores reais; vão no job Ubuntu e no LocalDB onde possível, e o que exige ferramenta externa fica condicionado (`MDA_REQUIRE_TEST_SERVERS`).
5. **Escopo de nuvem:** métricas de CloudWatch, Azure Monitor e Cloud Monitoring (serviços gerenciados) ficam para depois; esta fase mede o que o próprio banco informa.

## Fora do escopo

IA (Fase 8); instaladores, assinatura e releases (Fase 9); replicação e alta disponibilidade; métricas do sistema operacional do servidor (CPU, disco) fora do que o SGBD informa; notificação por e-mail ou webhook; agente em segundo plano com o aplicativo fechado.

## Estimativa

Sete sprints; as maiores são 44 (porta, DTOs e três SGBDs), 46 e 48 (planos e backup por SGBD). A estimativa assume servidores de teste já existentes no CI (PostgreSQL, MySQL, MariaDB, SQL Server) e **não** inclui o aceite manual por um DBA, que é o que de fato valida as visões em ambientes com carga.

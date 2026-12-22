# ADR-MDA-047 — Agendamento local de tarefas

| Campo | Valor |
|---|---|
| Status | **Substituído: funcionalidade removida** (antes: aprovado, decisão da execução da Sprint 49, delegada pelo responsável em 2026-12-21) |
| Data | 2026-12-22 |
| Requisitos | EFT §5.9, RF-MDA-055, ADR-MDA-046 (backup), ADR-MDA-015/016 (confirmação e auditoria) |

Removido em 22/12/2026 a pedido do responsável pelo produto: o agendamento de tarefas saiu do aplicativo. As tabelas `scheduled_tasks` e `scheduled_runs` continuam no banco local, sem uso.

## Decisão

1. **Só dois tipos de tarefa**: consulta **somente leitura** (uma única instrução classificada como leitura e sem sinal de credencial, pois o texto fica no banco local, relida a cada execução; só conta as linhas, até 10.000, sem guardar valores) e **backup** (ADR-046). Nunca restauração, nunca escrita, nunca exportação.
2. **Roda só com o aplicativo aberto e a conexão com sessão aberta**: o agendador (`ScheduleLoop`, 15 s) não abre sessões nem guarda segredos. Sem sessão, a execução é registrada como `skipped` (`schedule.no_session`). O que venceu há mais de 5 minutos (aplicativo fechado ou suspenso) é registrado como `missed` e reagendado, **não executado atrasado**.
3. **Sem sobreposição**: uma tarefa não roda duas vezes ao mesmo tempo (`ScheduleRunGuard`). Cada tentativa tem tempo limite; falhas repetem até `MaxAttempts` (1 a 5) com espera configurável.
4. **Agenda**: a cada N segundos (60 a 604.800), diária ou semanal em hora local (ajuste para horário inexistente no horário de verão).
5. **Backup agendado é confirmado uma vez, ao criar** (token ligado ao hash da conexão e do caminho); recusado em perfil somente leitura e em produção sem o marcador explícito `AllowProduction`. A execução usa o fluxo de `IBackupUseCases` e, por isso, é auditada (`backup.run`) e entra no histórico de backups. Consultas agendadas não entram no histórico de SQL nem na auditoria (só leitura e contagem).
6. **Persistência** (migration `AddScheduledTasks`): `scheduled_tasks` (apagada com a conexão) e `scheduled_runs` (resultado, duração, tentativas, código de erro, linhas; **nunca mensagem do servidor**); 30 dias e 5.000 execuções; até 50 tarefas por conexão.

## Consequências

- Não há serviço em segundo plano com o aplicativo fechado: quem precisa disso usa o agendador do sistema operacional.
- A página "Tarefas" avisa isso e mostra a próxima execução e o histórico.

# ADR-MDA-042 — Porta de monitoramento: origem, granularidade e sessão própria

| Campo | Valor |
|---|---|
| Status | Aprovado (decisão da execução da Sprint 44, delegada pelo responsável em 2026-12-21) |
| Data | 2026-12-22 |
| Requisitos | EFT §5.8 (monitoramento), RF-MDA-050, RN-MDA-009, ADR-MDA-015, ADR-MDA-016 |

## Contexto

A Fase 7 mostra o que acontece no servidor: sessões, esperas por bloqueio e, adiante, métricas, consultas custosas, backup e agendamento. Os DBAs julgam pelo número, então é preciso dizer **de onde** ele vem e **como** foi medido, e encerrar uma sessão é destrutivo.

## Decisão

1. **`IMonitoringProvider`** (`Application.Abstractions`) é uma porta opcional: `IDatabaseConnector.Monitoring` é um membro de interface com implementação padrão `null`. Sem ele o conector é "não suportado" nessa visão. **Não há chave nova em `CapabilityKeys`**: a matriz de capacidades exige todas as chaves em todos os manifestos (20 conectores) e, para sessões, a presença da porta já diz tudo. Quando houver métricas e planos com graus diferentes por versão (Sprints 45 e 46), as chaves entram.
2. **O provedor só gera comandos** com colunas de nome fixo (`session_id`, `user_name`… e `blocked_id`, `blocking_id`…); o caso de uso os executa pelo `QueryExecutor` do conector e mapeia por nome. Assim cada dialeto fica em um lugar e a leitura é igual para todos. PostgreSQL (`pg_stat_activity`, `pg_blocking_pids`), SQL Server (`sys.dm_exec_sessions`, `sys.dm_exec_requests`) e MySQL/MariaDB (`information_schema.PROCESSLIST`, `sys.innodb_lock_waits` no MySQL e `INNODB_LOCK_WAITS` no MariaDB). Aurora DSQL e SingleStore ficam sem a porta (catálogos diferentes, não verificados).
3. **Origem e granularidade**: todo resultado traz `Origin` (`server`, `database` ou `service`) e `Granularity` (`instantaneous`, `cumulative`, `sampled`) e a hora da leitura; a interface os mostra. As sessões são sempre instantâneas.
4. **Sessão própria**: a leitura roda na sessão do usuário (uma operação por vez, como o resto), e cada linha diz se é a sessão que está olhando (`is_current`, `pg_backend_pid()`, `@@SPID`, `CONNECTION_ID()`). A lista da interface a omite e **encerrar a própria sessão é recusado** (`monitor.own_session`).
5. **Encerrar sessão** (`KILL n`, `pg_terminate_backend(n)`; o id só pode ser um número positivo): passa pelo Security Engine como intenção administrativa e destrutiva, **sempre confirma** (token ligado ao SHA-256 do comando, uso único, 2 min), é recusado e auditado em perfil somente leitura e audita `monitor.kill_session` com hash, ambiente e alvo, **sem o texto**. Fora do histórico de SQL.
6. **O texto do comando alheio** (`query_text`) pode ter literais: aparece na tela, mas nunca vai para log, auditoria ou histórico; é cortado em 1000 caracteres no servidor.

## Consequências

- A sessão do usuário faz as leituras; um servidor sem permissão devolve o erro do SGBD (`VIEW SERVER STATE`, `pg_monitor`, `PROCESS`) e a tela o mostra.
- Os três SGBDs foram escritos contra a documentação; o SQL Server foi executado no LocalDB e PostgreSQL e MySQL rodam nos testes de integração do CI. MariaDB e o MySQL 5.7 não têm teste próprio.
- Sprint 45 reaproveita a porta e a origem/granularidade para métricas.

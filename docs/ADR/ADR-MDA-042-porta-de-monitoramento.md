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

## Complemento (25/12/2026): árvore de quem bloqueia quem

- A consulta de bloqueios traz também os dados do bloqueador (usuário, estado, transação aberta e comando), para a árvore não depender da lista de sessões, cortada em 500.
- `BuildExtraLocksCommand` é uma segunda leitura que pode falhar sem perder a primeira: travas de metadados (MySQL: `sys.schema_table_lock_waits`; MariaDB: `performance_schema.metadata_locks`) e o aviso de falta de permissão no SQL Server. O aplicativo não liga o `performance_schema`.
- PostgreSQL: tempo de espera por `pg_locks.waitstart` (14+); antes disso, o tempo do comando, marcado como estimado.
- Os ids `0` (transação preparada, PostgreSQL), `-2` e `-3` (SQL Server) aparecem com rótulo e sem encerrar; `-4` e `-5` (latches) ficam fora.
- Executado só no SQL Server (LocalDB), com duas sessões disputando uma linha. PostgreSQL, MySQL, MariaDB e as travas de metadados não foram executados localmente.

## Consequências

- A sessão do usuário faz as leituras; um servidor sem permissão devolve o erro do SGBD (`VIEW SERVER STATE`, `pg_monitor`, `PROCESS`) e a tela o mostra.
- Os três SGBDs foram escritos contra a documentação; o SQL Server foi executado no LocalDB e PostgreSQL e MySQL rodam nos testes de integração do CI. MariaDB e o MySQL 5.7 não têm teste próprio.
- Sprint 45 reaproveita a porta e a origem/granularidade para métricas.

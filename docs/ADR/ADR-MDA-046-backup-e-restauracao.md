# ADR-MDA-046 — Backup e restauração

| Campo | Valor |
|---|---|
| Status | Aprovado (decisão da execução da Sprint 48, delegada pelo responsável em 2026-12-21) |
| Data | 2026-12-22 |
| Requisitos | EFT §5.9, RF-MDA-054, ADR-MDA-020 (administração), ADR-MDA-015/016 (confirmação e auditoria) |

## Decisão

1. **Porta opcional** `IDatabaseConnector.Backup` (`IBackupProvider`, padrão `null`, sem chave nova em `CapabilityKeys`): o conector só **monta os comandos** (`BackupScript`: preparação, comando principal, verificação opcional e limpeza); o caso de uso confirma, executa e audita.
2. **Comandos nativos** nesta sprint: SQL Server `BACKUP DATABASE … WITH COPY_ONLY, INIT, CHECKSUM` seguido de `RESTORE VERIFYONLY … WITH CHECKSUM`, e `RESTORE DATABASE … WITH REPLACE` (com `USE master`, `SINGLE_USER WITH ROLLBACK IMMEDIATE` antes e `MULTI_USER` sempre ao final); SQLite `VACUUM INTO` (a restauração é trocar o arquivo, que uma sessão não faz: `Unsupported` com a explicação); DuckDB `EXPORT DATABASE … (FORMAT PARQUET)` e `IMPORT DATABASE`. O caminho é literal com aspas dobradas, até 1000 caracteres, sem caracteres de controle; no SQL Server o caminho é **da máquina do servidor**, e a tela avisa.
3. **Sempre confirmado**: token ligado ao SHA-256 do script inteiro e do tipo (outro caminho invalida); restauração é marcada destrutiva (risco do Security Engine); perfil somente leitura é recusado e auditado (`Blocked`). Auditoria `backup.run`/`backup.restore` só com hash, contagem de comandos e resultado, **sem texto de comando nem caminho**. A limpeza do script (por exemplo `MULTI_USER`) é enviada mesmo se o principal falhar ou for cancelado.
4. **Histórico** `backup_runs` (migration `AddBackupRuns`): conexão, tipo, **caminho informado pelo usuário**, resultado, verificação, código de erro, duração; 365 dias e 1.000 execuções; apagado com a conexão. Nunca guarda texto de comando nem segredo.
5. **Nunca agendada** (a Sprint 49 não pode agendar restauração).

## Adiado (limite desta sprint)

Substituído em 23/12/2026 pelo [ADR-MDA-059](ADR-MDA-059-backup-por-programas-do-banco.md).

PostgreSQL e MySQL/MariaDB por `pg_dump`/`pg_restore` e `mysqldump`: exigem executável do usuário, caminho no perfil (opções do conector, ADR-MDA-028), segredo por variável do processo filho e um executor de processo; **não foram feitos**. Esses conectores ficam sem a porta (`unsupported` com explicação), e o item entra como pendência da Fase 7.

## Consequências

- Testado de ida e volta em SQLite (cópia), DuckDB (exportar e importar em banco vazio) e SQL Server (LocalDB: backup, verificação, exclusão de linha, restauração). `IMPORT DATABASE` do DuckDB falha em banco que já tem os objetos.
- Restaurar o banco corrente do SQL Server desconecta as outras sessões dele.

# Backup and restore {#backup}

The **Backup** page makes safety copies and restores them.

## Make a backup {#fazer-backup}
<!-- covers: pageBackup -->

**Tools** › **Backup**.

![The backup page](shot:backup)

1. Choose the connection. The screen shows the type of database.
2. Click **Back up...** and choose the file or folder.
3. Check the confirmation; **See the command that will run** shows what is going to run.
4. Click **Confirm**.

The **History** lists what was done. In SQL Server the path is on the server machine, and it is typed in.

## Restore {#restaurar}

**Restore from a file...** replaces the current data, may disconnect other sessions and cannot be undone. The screen asks for confirmation and warns when the connection is a production one. Read-only connections block backup and restore.

## What each database offers {#backup-bancos}

- SQL Server: the server's own `BACKUP` and `RESTORE` commands.
- SQLite: a consistent copy through `VACUUM INTO` (the destination cannot exist).
- DuckDB: `EXPORT` and `IMPORT DATABASE`, into a folder.
- PostgreSQL: `pg_dump` and `pg_restore`.
- MySQL and MariaDB: `mysqldump` and `mariadb-dump`.
- Firebird (`gbak`), MongoDB (`mongodump`), Redis and Valkey (`redis-cli`): backup only.
- Oracle, Db2, clusters, services managed by the provider and the others: no backup from the application; the screen explains why.

## Database programs {#programas-backup}

When the backup uses a program, the application looks for it on the computer. If it does not find it, use **Choose the folder of the programs** or, on Windows, **Download the tools**: the screen shows the name, size and license and asks for confirmation; the file is verified and kept in the data folder, without installing anything in Windows. The programs do not use a tunnel or proxy in all cases, and the screen refuses when it cannot guarantee the required encryption. Backup through programs has not yet been verified on Windows or with TLS; test the restore before relying on it.

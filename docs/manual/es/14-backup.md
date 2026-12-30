# Copia de seguridad y restauración {#backup}

La página **Copia de seguridad** hace copias de seguridad y restauraciones.

## Hacer una copia de seguridad {#fazer-backup}
<!-- covers: pageBackup -->

**Herramientas** › **Copia de seguridad**.

![La página de copia de seguridad](shot:backup)

1. Elija la conexión. La pantalla muestra el tipo de base de datos.
2. Haga clic en **Hacer copia de seguridad...** y elija el archivo o la carpeta.
3. Revise la confirmación; **Ver el comando que se ejecutará** muestra lo que se va a ejecutar.
4. Haga clic en **Confirmar**.

El **Historial** enumera lo que se hizo. En SQL Server la ruta es la de la máquina del servidor, y se escribe a mano.

## Restaurar {#restaurar}

**Restaurar desde un archivo...** sustituye los datos actuales, puede desconectar otras sesiones y no se puede deshacer. La pantalla pide confirmación y avisa cuando la conexión es de producción. Las conexiones de solo lectura bloquean la copia de seguridad y la restauración.

## Qué ofrece cada base de datos {#backup-bancos}

- SQL Server: instrucciones `BACKUP` y `RESTORE` del propio servidor.
- SQLite: copia coherente mediante `VACUUM INTO` (el destino no puede existir).
- DuckDB: `EXPORT` e `IMPORT DATABASE`, en una carpeta.
- PostgreSQL: `pg_dump` y `pg_restore`.
- MySQL y MariaDB: `mysqldump` y `mariadb-dump`.
- Firebird (`gbak`), MongoDB (`mongodump`), Redis y Valkey (`redis-cli`): solo copia de seguridad.
- Oracle, Db2, clústeres, servicios que administra el proveedor y los demás: sin copia de seguridad desde la aplicación; la pantalla explica el motivo.

## Programas de la base de datos {#programas-backup}

Cuando la copia de seguridad usa un programa, la aplicación lo busca en el equipo. Si no lo encuentra, use **Indicar la carpeta de los programas** o, en Windows, **Descargar las herramientas**: la pantalla muestra el nombre, el tamaño y la licencia y pide confirmación; el archivo se verifica y queda en la carpeta de datos, sin instalar nada en Windows. Los programas no usan túnel ni proxy en todos los casos, y la pantalla rechaza la operación cuando no pueden garantizar el cifrado exigido. La copia de seguridad mediante programas todavía no se ha comprobado en Windows ni con TLS; pruebe la restauración antes de confiar en ella.

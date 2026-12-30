# Apéndice: qué permite cada base de datos {#apendice}

Resumen de las capacidades. "Completo" significa consultar, explorar, abrir y editar datos, importar, exportar, administrar tablas y modelar. Las limitaciones de cada base de datos aparecen en cada elemento. Varias de ellas todavía no se han verificado en servidores reales.

## Relacionales y embebidas {#apendice-relacionais}

- **SQLite**: completo. Sin usuarios ni sesiones; el vaciado usa `DELETE`; la sincronización de esquema no modifica columnas ni restricciones. Copia de seguridad por copia.
- **DuckDB**: completo. Archivo, `:memory:` o servidor. Sin usuarios ni supervisión; no dibuja geometrías; cambiar el nombre de una tabla falla si algo depende de ella.
- **PostgreSQL**: completo, además de depurador, sesiones, métricas, alertas, copia de seguridad y usuarios.
- **SQL Server**: completo, sesiones, métricas, alertas, copia de seguridad en el servidor y usuarios. La sincronización no modifica los valores predeterminados.
- **MySQL y MariaDB**: completo, sesiones, métricas, alertas, copia de seguridad y usuarios. La estructura no tiene transacciones.
- **Oracle**: completo, con una fila por inserción. Sin supervisión, copia de seguridad ni mapa.
- **Firebird**: completo, sin cambiar el nombre de las tablas y sin supervisión; copia de seguridad solo con `gbak`.
- **IBM Db2**: consultas, explorador, edición, importación, exportación, modelo y transferencia a tablas existentes. Sin comparar estructura, búsqueda, mapa, copia de seguridad ni supervisión. Necesita el controlador de IBM.
- **ODBC**: consultar, explorar tablas y vistas, abrir datos y exportar. Sin edición, importación, administración ni supervisión; sin túnel.

## Servicios administrados {#apendice-gerenciados}

- **Amazon Aurora PostgreSQL, Google AlloyDB, Cloud SQL para PostgreSQL**: como PostgreSQL, sin depurador; identidad en la nube disponible.
- **Amazon Aurora MySQL, Cloud SQL para MySQL**: como MySQL.
- **Amazon Aurora DSQL**: solo identidad de AWS; sin claves externas, sincronización ni supervisión; límites por transacción.
- **Azure SQL Database**: como SQL Server, una base de datos por conexión, sin copia de seguridad.
- **Azure SQL Managed Instance, Cloud SQL para SQL Server**: como SQL Server, con los límites del proveedor.
- **SingleStore**: como MySQL, sin supervisión ni copia de seguridad; las claves externas no se aplican. Nunca se ha probado contra un servidor real.

## No relacionales {#apendice-nao-relacionais}

En todas, el editor es de solo lectura, y no hay exportación, importación, transacciones, modelo ni transferencia.

- **MongoDB**: editar documentos, colecciones, bases de datos, índices, vistas, validador y usuarios; búsqueda; copia de seguridad con `mongodump`.
- **FerretDB**: como MongoDB, sin edición de documentos, vistas, validadores ni copia de seguridad.
- **CouchDB, Couchbase, Cosmos DB, DynamoDB, Cassandra**: edición de un elemento cada vez y administración de contenedores e índices, según la base de datos. Sin copia de seguridad. Usuarios en CouchDB, Couchbase y Cassandra.
- **Redis y Valkey**: editar claves, vaciar la base de datos lógica, usuarios y copia de seguridad con `redis-cli`.

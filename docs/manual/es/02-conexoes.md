# Conexiones {#conexoes}

Una conexión guarda lo que la aplicación necesita para llegar a una base de datos: tipo, dirección, usuario y opciones. La contraseña queda en el almacén de credenciales del sistema operativo (Administrador de credenciales en Windows; Secret Service en Linux), nunca en la base de datos local de la aplicación ni en los registros.

> En Linux el almacén se usa mediante el programa `secret-tool`, del paquete `libsecret-tools`. Sin él, no se pueden guardar conexiones con contraseña.

## Crear una conexión {#nova-conexao}
<!-- covers: newConnection -->

1. Elija **Base de datos** › **Nueva conexión…** ({key:newConnection}).
2. En **Seleccione el tipo de base de datos**, elija la base de datos y haga clic en **Siguiente**.
3. Rellene los datos.
4. Haga clic en **Probar** para comprobar. La prueba no guarda nada.
5. Haga clic en **Finalizar** para guardar, o en **Cancelar**.

![Elección del tipo de base de datos](shot:connection-type)

Los tipos disponibles incluyen SQLite, DuckDB, PostgreSQL, SQL Server, MySQL, MariaDB, Oracle, Firebird, IBM Db2, ODBC, MongoDB, FerretDB, CouchDB, Couchbase, Azure Cosmos DB, Redis, Valkey, Cassandra, Amazon DynamoDB y servicios administrados de Amazon, Google, Microsoft y SingleStore.

El botón **Atrás** vuelve a la elección del tipo (solo en conexiones nuevas). El tipo de una conexión guardada no se puede cambiar.

## Los campos de la conexión {#campos-conexao}

![Datos de la conexión](shot:connection-settings)

En la pestaña **Principal**:

- **Nombre**: cómo aparece la conexión en el panel.
- **Autenticación**: **Sin autenticación**, **Usuario y contraseña**, **Integrada** o **Identidad externa**, según la base de datos.
- **Nombre de host (FQDN)** y **Puerto**, para bases de datos en servidor. Si el puerto está en blanco se usa el predeterminado, mostrado como sugerencia.
- **Archivo**, para SQLite y DuckDB, con el botón **Examinar...**.
- **Base de datos (opcional)**: la base de datos inicial. En Redis y Valkey es el **Número de base de datos (opcional)**, de 0 a 255.
- **Usuario** y **Contraseña**. Al editar, deje la contraseña en blanco para conservar la guardada, o marque **Quitar la contraseña guardada**. Si cambia el servidor, el usuario o el camino hasta él (túnel, proxy u opciones del controlador), la contraseña guardada no se usa, ni siquiera para probar: escríbala de nuevo.

En la pestaña **Avanzado** están el **Entorno**, el **Grupo (opcional)**, la opción **Solo lectura** y **Exigir TLS**. El entorno puede ser **Local**, **Desarrollo**, **Pruebas**, **Preproducción**, **Producción**, **Nube** u **Otro**. En **Producción**, la aplicación pide más confirmaciones (consulte [Seguridad](#seguranca)).

La pestaña **Propiedades del controlador** solo aparece cuando la base de datos tiene opciones propias. Ejemplos: `aws_profile` y `region` (identidad de AWS), `tenant` (Microsoft Entra ID), `client_path` (carpeta del cliente de IBM para Db2) y `query_port` (Couchbase). Las contraseñas nunca van en estas opciones.

> SQLite y DuckDB nunca crean un archivo al conectar: una ruta incorrecta produce un error. Para crear una base de datos nueva, consulte más abajo.

## Crear una base de datos SQLite o DuckDB {#novo-banco-arquivo}
<!-- covers: newSqlite, newDuckDb -->

Use **Base de datos** › **Nueva base de datos SQLite…** o **Nueva base de datos DuckDB…**. Elija el archivo; la aplicación crea la base de datos y usted guarda la conexión para usarla. Un archivo que ya existe nunca se sobrescribe.

En DuckDB, la dirección `:memory:` abre una base de datos solo en memoria, útil para consultar archivos CSV, Parquet y JSON:

```sql
SELECT * FROM 'ventas.csv';
```

## Certificados (SSL) {#ssl}

La pestaña **SSL**, cuando existe, tiene el **Modo SSL** y, según la base de datos, **Certificado de CA**, **Certificado del servidor**, **Certificado de cliente** y **Clave privada de cliente**. Los archivos son PEM, opcionales, y la clave no puede tener contraseña. La aplicación guarda solo la ruta. Si elige un modo que no valida completamente el servidor, aparece un aviso. Con DuckDB en servidor, la conexión a otro equipo siempre usa TLS; **Exigir TLS** también comprueba el certificado.

## Túnel SSH y proxy {#tunel-ssh}

La pestaña **SSH/Proxy** permite llegar a la base de datos por un camino intermedio. En **Conexión** elija **Directa**, **Túnel SSH** o **Proxy SOCKS5**.

En el túnel SSH indique **Servidor SSH**, **Puerto**, **Usuario** y la **Autenticación SSH** (**Contraseña** o **Clave privada**, con **Archivo de la clave** y **Frase de contraseña de la clave**). También es posible pasar por un proxy hasta SSH (**Proxy para llegar a SSH**). El proxy HTTP recibe usuario y contraseña sin cifrado, y la pantalla lo avisa.

En la primera conexión, la aplicación muestra la huella digital de la clave del servidor SSH. Compruébela con el administrador antes de hacer clic en **Confiar en la clave**. Si la clave cambia después, la conexión se rechaza; si el cambio es legítimo, quite la clave antigua en [Preferencias](#preferencias).

> Azure SQL, Cassandra, SQLite, DuckDB y ODBC no admiten túnel ni proxy. Las bases de datos de documentos, CouchDB, Cosmos DB y DynamoDB usan el proxy SOCKS5 (directo o sobre el túnel). Mientras la conexión está abierta, otros programas del equipo pueden usar el puerto local del túnel.

## Identidad en la nube {#identidade-nuvem}

Algunos servicios admiten **Identidad externa**: AWS IAM, Microsoft Entra ID o Google IAM. La aplicación pide un token de corta duración en cada apertura, con las credenciales que el equipo ya tiene (por ejemplo, `aws sso login` o `az login`). No se guarda ningún token. Active **Exigir TLS**. Con Entra ID y Google, el token solo se envía a las direcciones oficiales del servicio: use el nombre DNS que el proveedor da al servidor, no una IP ni un nombre propio.

## ODBC y Db2 {#odbc-db2}

En **ODBC**, elija la **Fuente de datos** como `DSN=nombre` o `DRIVER=nombre` (la pantalla enumera los **Orígenes de datos y controladores encontrados**) y el **Dialecto SQL del servidor**. Los atributos adicionales van en la opción `attributes`, sin contraseñas. ODBC ofrece consulta, navegación y exportación, sin edición.

En **Db2**, el controlador de IBM no viene con la aplicación. Instale IBM Data Server Driver y, si hace falta, indique la carpeta en `client_path`.

## La página Conectar {#pagina-conectar}
<!-- covers: connect -->

**Base de datos** › **Conectar…** ({key:connect}) abre la lista de conexiones. Filtre por nombre, grupo, conector o dirección. Para cada conexión puede usar **Abrir sesión**, **Nueva sesión**, **Probar**, **Editar**, **Duplicar** o **Eliminar**.

- **Abrir sesión** muestra la sesión existente, si ya hay una. Use **Nueva sesión** para abrir otra.
- **Duplicar** copia la conexión (y la contraseña) con el nombre seguido de "(copia)".
- **Eliminar** pide confirmación y borra la conexión y la contraseña guardada. No se puede deshacer, y una conexión con una sesión abierta no se puede eliminar.

## Editar y desconectar {#editar-conexao}
<!-- covers: editConnection, disconnect -->

Seleccione la conexión en el panel y use **Base de datos** › **Editar conexión...** ({key:editConnection}). En el menú del clic derecho también tiene **Cambiar nombre**.

**Base de datos** › **Desconectar** cierra la sesión actual. Si hay scripts sin guardar o una transacción abierta, la aplicación pregunta antes.

## Sesiones que se caen {#reconexao}

Las sesiones abiertas en servidores se mantienen activas y se vuelven a abrir cuando la conexión se cae. La aplicación lo avisa: las variables, la base de datos elegida con `USE` y las tablas temporales vuelven al valor predeterminado. Una instrucción nunca se repite sola. Si la caída ocurre con una transacción abierta, el servidor la deshace y usted tiene que ejecutarla de nuevo. Db2 y DuckDB no tienen esta reconexión.

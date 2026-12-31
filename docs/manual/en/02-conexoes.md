# Connections {#conexoes}

A connection stores what the application needs to reach a database: type, address, user and options. The password is kept in the operating system vault (Credential Manager on Windows; Secret Service on Linux), never in the local database of the application or in the logs.

> On Linux the vault is used through the `secret-tool` program, from the `libsecret-tools` package. Without it, connections with a password cannot be saved.

## Create a connection {#nova-conexao}
<!-- covers: newConnection -->

1. Choose **Database** › **New connection…** ({key:newConnection}).
2. In **Choose the type of database**, choose the database and click **Next**.
3. Fill in the details.
4. Click **Test** to check them. The test does not save anything.
5. Click **Finish** to save, or **Cancel**.

![Choosing the type of database](shot:connection-type)

The available types include SQLite, DuckDB, PostgreSQL, SQL Server, MySQL, MariaDB, Oracle, Firebird, IBM Db2, ODBC, MongoDB, FerretDB, CouchDB, Couchbase, Azure Cosmos DB, Redis, Valkey, Cassandra, Amazon DynamoDB and managed services from Amazon, Google, Microsoft and SingleStore.

The **Back** button returns to the choice of type (only for new connections). The type of a saved connection cannot be changed.

## The connection fields {#campos-conexao}

![Connection details](shot:connection-settings)

On the **Main** tab:

- **Name**: how the connection appears in the panel.
- **Authentication**: **No authentication**, **User name and password**, **Integrated** or **External identity**, depending on the database.
- **Hostname (FQDN)** and **Port**, for server databases. A blank port uses the default one, shown as a hint.
- **File**, for SQLite and DuckDB, with the **Browse...** button.
- **Database (optional)**: the initial database. In Redis and Valkey it is the **Database number (optional)**, from 0 to 255.
- **User name** and **Password**. When editing, leave the password blank to keep the saved one, or check **Remove the saved password**. If you change the server, the user or the way to it (tunnel, proxy or driver options), the saved password is not used, not even to test: type it again.

The **Advanced** tab holds the **Environment**, the **Group (optional)**, the **Read-only** option and **Require TLS**. The environment can be **Local**, **Development**, **Test**, **Staging**, **Production**, **Cloud** or **Other**. In **Production**, the application asks for more confirmations (see [Security](#seguranca)).

The **Driver properties** tab only appears when the database has options of its own. Examples: `aws_profile` and `region` (AWS identity), `tenant` (Microsoft Entra ID), `client_path` (folder of the IBM client for Db2) and `query_port` (Couchbase). Passwords never go into these options.

> SQLite and DuckDB never create a file when connecting: a wrong path gives an error. To create a new database, see below.

## Create a SQLite or DuckDB database {#novo-banco-arquivo}
<!-- covers: newSqlite, newDuckDb -->

Use **Database** › **New SQLite database…** or **New DuckDB database…**. Choose the file; the application creates the database and you save the connection to use it. An existing file is never overwritten.

In DuckDB, the address `:memory:` opens a database in memory only, useful for querying CSV, Parquet and JSON files:

```sql
SELECT * FROM 'sales.csv';
```

## Certificates (SSL) {#ssl}

The **SSL** tab, when present, has the **SSL mode** and, depending on the database, **CA certificate**, **Server certificate**, **Client certificate** and **Client private key**. The files are PEM, optional, and the key cannot have a password. The application stores only the path. If you choose a mode that does not fully validate the server, a warning appears. With DuckDB on a server, a connection to another computer always uses TLS; **Require TLS** also checks the certificate.

## SSH tunnel and proxy {#tunel-ssh}

The **SSH/Proxy** tab lets you reach the database through an intermediate path. In **Connection** choose **Direct**, **SSH tunnel** or **SOCKS5 proxy**.

For the SSH tunnel enter **SSH server**, **Port**, **User** and the **SSH authentication** (**Password** or **Private key**, with **Key file** and **Key passphrase**). You can also go through a proxy to reach SSH (**Proxy to reach SSH**). The HTTP proxy receives the user name and password without encryption, and the screen warns you.

On the first connection, the application shows the fingerprint of the SSH server key. Check it with the administrator before clicking **Trust the key**. If the key changes later, the connection is refused; if the change is legitimate, remove the old key in [Preferences](#preferencias).

> Azure SQL, Cassandra, SQLite, DuckDB and ODBC do not accept a tunnel or a proxy. Document databases, CouchDB, Cosmos DB and DynamoDB use the SOCKS5 proxy (direct or over the tunnel). While the connection is open, other programs on the computer can use the local port of the tunnel.

## Cloud identity {#identidade-nuvem}

Some services accept **External identity**: AWS IAM, Microsoft Entra ID or Google IAM. The application requests a short-lived token at each opening, using the credentials the computer already has (for example, `aws sso login` or `az login`). No token is stored. Turn on **Require TLS**. With Entra ID and Google, the token is sent only to the official addresses of the service: use the DNS name the provider gives to the server, not an IP address or a name of your own.

## ODBC and Db2 {#odbc-db2}

In **ODBC**, choose the **Data source** as `DSN=name` or `DRIVER=name` (the screen lists the **Sources and drivers found**) and the **SQL dialect of the server**. Extra attributes go into the `attributes` option, without passwords. ODBC offers querying, browsing and export, without editing.

In **Db2**, the IBM driver does not come with the application. Install the IBM Data Server Driver and, if needed, enter the folder in `client_path`.

## The Connect page {#pagina-conectar}
<!-- covers: connect -->

**Database** › **Connect…** ({key:connect}) opens the list of connections. Filter by name, group, connector or address. For each connection you can **Open session**, **New session**, **Test**, **Edit**, **Duplicate** or **Delete**.

- **Open session** shows the existing session, if there is one. Use **New session** to open another.
- **Duplicate** copies the connection (and the password) with "(copy)" added to the name.
- **Delete** asks for confirmation and erases the connection and the saved password. It cannot be undone, and a connection with an open session cannot be deleted.

## Edit and disconnect {#editar-conexao}
<!-- covers: editConnection, disconnect -->

Select the connection in the panel and use **Database** › **Edit connection...** ({key:editConnection}). The right-click menu also offers **Rename**.

**Database** › **Disconnect** closes the current session. If there are unsaved scripts or an open transaction, the application asks first.

## Sessions that drop {#reconexao}

Sessions open on servers are kept alive and reopened when the connection drops. The application warns you: variables, the database chosen with `USE` and temporary tables go back to the default. A command is never repeated by itself. If the drop happens with an open transaction, the server rolls it back and you need to execute it again. Db2 and DuckDB do not have this reconnection.

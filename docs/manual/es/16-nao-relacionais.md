# Bases de datos no relacionales {#nao-relacionais}

MongoDB, FerretDB, CouchDB, Couchbase, Azure Cosmos DB, DynamoDB, Cassandra, Redis y Valkey tienen un editor de **Solo lectura** y ventanas propias para modificar, un elemento cada vez.

## Cómo consultar {#consultar-nosql}

En MongoDB, FerretDB y CouchDB la consulta es un JSON:

```json
{"find":"pedidos","database":"tienda","filter":{"total":{"$gt":100}},"sort":{"total":-1},"limit":100}
{"countDocuments":"pedidos","filter":{}}
```

En Redis y Valkey:

```json
{"scan":"user:*","limit":100}
{"read":"user:1"}
{"info":"memory"}
```

En Cassandra, una instrucción CQL `SELECT`. En Couchbase, SQL++ `SELECT`. En DynamoDB, PartiQL `SELECT`. En Cosmos DB, un `SELECT` de la API NoSQL:

```sql
SELECT * FROM "pedidos" WHERE "id" = 'p1';
```

Cada ejecución admite una sola instrucción, y todo lo que escribe se rechaza. En DynamoDB, una consulta sin la clave de partición recorre toda la tabla y puede generar costes.

## Explorar y abrir datos {#explorar-nosql}

Los campos mostrados vienen de una muestra de documentos, así que un campo poco frecuente puede faltar. **Abrir datos** pagina los documentos o las claves; en Redis la lista se ordena por clave y no se puede ordenar por columna. En estas bases de datos no hay exportación, importación ni transacciones. Los gráficos, la agrupación, el panel Valor y el mapa funcionan sobre las filas cargadas.

## Editar documentos {#editar-documentos}

En el menú de la celda (o de la colección): **Editar documento...**, **Nuevo documento...**, **Duplicar documento...** y **Eliminar documento...**. La ventana lee el elemento en el servidor; usted usa **Revisar cambios** y después **Grabar**. Si el elemento cambió desde la lectura, no se graba nada: use **Volver a leer**. Las vistas, las series temporales, los documentos muy grandes y las claves que no cambian son de solo lectura o solo se pueden eliminar. Cada acción se confirma, se envía una única vez y se bloquea en conexiones de solo lectura.

## Editar claves de Redis y Valkey {#editar-chaves}

En el menú: **Nueva clave...**, **Editar clave...**, **Definir caducidad...** y **Eliminar clave...**. Se admiten cadena, hash, lista, conjunto, conjunto ordenado y stream. La caducidad actual se conserva. Los valores que no son texto UTF-8 se editan en hexadecimal; cambiar el nombre nunca sobrescribe otra clave. **Vaciar...** en la base de datos lógica borra todas las claves de esa base de datos y pide confirmación.

## Bases de datos, colecciones e índices {#estruturas-nosql}

Según la base de datos, el menú del árbol ofrece **Nueva base de datos...**, **Eliminar base de datos...**, **Nueva colección...**, **Eliminar colección o vista...**, **Cambiar nombre de la colección...**, **Nuevo índice...**, **Eliminar índice...**, **Nueva vista...**, **Editar vista...**, **Validador...**, **Nuevo ámbito...**, **Nuevo keyspace...**, **Nueva tabla...**, **Nuevo contenedor...** y **Modificar estructura...**. Las definiciones se escriben en JSON; algunas se ejecutan en el servidor, pueden tardar o el proveedor puede cobrarlas (la pantalla lo avisa).

## Usuarios {#usuarios-nosql}

Donde la base de datos lo permite (MongoDB, FerretDB, Redis, Valkey, CouchDB, Couchbase y Cassandra), la carpeta **Seguridad** crea usuarios y permisos, siempre con vista previa. En Redis los cambios desaparecen al reiniciar el servidor si usted no los guarda en él. DynamoDB y Cosmos DB usan las identidades de la nube.

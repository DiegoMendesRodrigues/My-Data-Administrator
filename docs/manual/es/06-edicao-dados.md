# Editar datos y transacciones {#edicao-dados}

Usted modifica datos en la cuadrícula de una tabla abierta, sin escribir SQL. No se graba nada sin que lo pida.

## Cuándo se puede editar la cuadrícula {#quando-editar}

La fila se identifica por la clave primaria o, si no la hay, por un índice único sin valores nulos. Son de solo lectura:

- las tablas sin clave
- las vistas
- las conexiones marcadas como **Solo lectura**

El resultado de un `SELECT` escrito en el editor no se edita directamente: abra la tabla con **Abrir datos**.

## Modificar una celda {#editar-celula}
<!-- covers: editCell -->

1. Haga doble clic en la celda, pulse {key:editCell} o use **Editar celda**. El valor pasa al panel **Valor**.
2. Cambie el valor. Enter lo aplica, Esc lo deshace.
3. Haga clic en **Guardar** en el pie (o en **Cancelar** para descartarlo).

**Establecer NULL** graba un vacío. Los números y las fechas usan el formato ISO, por ejemplo `1234.50` y `2026-12-20T08:30:00`. Las fechas en formato día/mes se rechazan. Los datos binarios de hasta 8 KiB se editan en hexadecimal.

Cambiar una columna de clave pide confirmación, porque otras tablas pueden modificarse a la vez (o la grabación puede rechazarse).

## Añadir, duplicar y eliminar filas {#linhas}

En el pie: **Añadir fila**, **Duplicar fila** y **Eliminar fila**. En una fila nueva, un campo vacío usa el valor predeterminado de la columna.

![El formulario de una fila](shot:row-edit)

El formulario de la fila tiene **Guardar cambios**, que graba al momento (en producción además pide confirmación). Al eliminar se abre una ventana con la pregunta; si confirma, borra esa fila.

## Pegar varias celdas {#colar-celulas}

Copie un bloque de una hoja de cálculo, seleccione la primera celda y use **Pegar** (o Ctrl+V). Es todo o nada: si una columna no se puede editar, no se pega nada. Las filas entran en la lista de **Cambios pendientes** para que las revise.

Con cambios pendientes, la paginación, la ordenación, los filtros y el cierre quedan bloqueados hasta que guarde o descarte.

## Cómo funciona la grabación {#gravacao}

Al guardar, la aplicación graba todo en una transacción. Cada instrucción debe afectar exactamente a una fila. Si otra persona cambió o quitó la fila después de que usted la leyera, no se graba nada: actualice y vuelva a hacerlo.

Si la conexión se cae justo en el momento de grabar, la aplicación avisa de que no se puede saber el resultado. Compruebe los datos antes de intentarlo de nuevo.

## Transacción manual {#transacao}
<!-- covers: toggleAutoCommit, commitTransaction, rollbackTransaction -->

De forma predeterminada el **Auto-commit** está activado: cada instrucción se confirma al momento. Para reunir varias instrucciones:

1. Desactive el **Auto-commit** (en la barra del editor, o en **Editor SQL** › **Alternar auto-commit**).
2. Si quiere, elija el **Nivel de aislamiento** (el predeterminado es el del servidor).
3. Ejecute sus instrucciones.
4. Haga clic en **Confirmar (Commit)** para grabar, o en **Deshacer (Rollback)** para descartar (también en **Editor SQL** › **Confirmar transacción** y **Deshacer transacción**).

```sql
UPDATE productos SET existencias = existencias - 2 WHERE id = 3;
INSERT INTO lineas_pedido (pedido_id, producto_id, cantidad, precio) VALUES (20, 3, 2, 32.00);
```

La pantalla muestra cuántos cambios hay abiertos y desde hace cuánto tiempo, porque la transacción puede retener bloqueos en el servidor. Al cerrar la sesión, elija **Confirmar y cerrar** o **Deshacer y cerrar**. Con el auto-commit desactivado, use los botones, y no un `COMMIT` escrito. Algunos servidores confirman por sí solos la transacción al ejecutar ciertas instrucciones (como las de estructura en MySQL); la aplicación lo avisa.

Mientras hay una transacción abierta, las acciones que escriben fuera del editor se rechazan.

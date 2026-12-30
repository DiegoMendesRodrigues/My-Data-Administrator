# Seguridad: confirmaciones, solo lectura, auditoría e historial {#seguranca}

La aplicación ayuda a evitar accidentes. La autorización final es siempre de la base de datos: para producción, use un usuario con los permisos mínimos.

## Confirmaciones {#confirmacoes}

Antes de ejecutar, la aplicación analiza la instrucción:

- `DROP`, `TRUNCATE`, `DELETE` o `UPDATE` sin `WHERE` y `ALTER ... DROP` piden confirmación en cualquier entorno.
- En conexiones de **Producción**, también piden confirmación las instrucciones que modifican datos o estructura, las administrativas y las que no se han podido clasificar.
- Las lecturas pasan directamente.

```sql
DELETE FROM lineas_pedido;
```

![La petición de confirmación](shot:confirmation)

Aparece un aviso en la parte superior de la pestaña. Haga clic en **Ejecutar de todos modos** o en **Cancelar**. La confirmación vale una sola vez, por poco tiempo y solo para ese texto; si cancela, no se envía nada al servidor.

## Solo lectura {#somente-leitura}

Marque **Solo lectura** en la pestaña **Avanzado** de la conexión. La aplicación bloquea todo lo que no sea lectura, y cada base de datos aplica además su propia protección. En ODBC, la protección es solo el análisis de la instrucción.

## Auditoría {#auditoria}
<!-- covers: pageAudit -->

**Herramientas** › **Auditoría** registra lo que modificó, o intentó modificar, las bases de datos: operaciones, bloqueos y confirmaciones. Las lecturas no entran. El texto SQL y los valores nunca se guardan, solo un código de comprobación.

![La página de auditoría](shot:audit)

Filtre por conexión y por resultado. La lista muestra **Fecha y hora**, **Conexión**, **Operación**, **Destino**, **Resultado** y **Detalles**, con 50 registros por página (**Anterior** y **Siguiente**).

En **Registro de auditoría** activa o desactiva **Registrar eventos de auditoría** y define los **Días de retención** y el **Máximo de eventos** (predeterminado: activada, 7 días, 1.500). También está el botón para borrarlo, con confirmación.

## Historial de instrucciones {#historico}
<!-- covers: pageHistory -->

**Herramientas** › **Historial** muestra lo que usted ha ejecutado, con éxito, error, cancelación o bloqueo.

![El historial de instrucciones](shot:history)

- Filtre por **Conexión**.
- **Abrir en el editor** añade el texto al editor de una sesión abierta de la conexión, sin ejecutarlo.
- **Eliminar** borra una entrada; **Borrar historial** lo borra todo, con confirmación.

En **Configuración del historial**, elija el **Modo**:

- **Texto completo** (predeterminado): graba el texto, salvo el que parece contener contraseñas.
- **Solo metadatos**: graba fecha, duración, resultado y un código de la instrucción.
- **Desactivado**: no graba nada, y los borradores del editor no se guardan.

Defina también los **Días de retención** y el **Máximo de entradas** (predeterminado: 90 días y 10.000) y haga clic en **Guardar configuración**. Los textos muy largos se recortan. El historial queda solo en su equipo.

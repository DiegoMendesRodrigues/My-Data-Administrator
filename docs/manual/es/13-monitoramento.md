# Supervisión: sesiones, consultas y alertas {#monitoramento}

Estas páginas funcionan con PostgreSQL, SQL Server, MySQL y MariaDB (y servicios basados en ellos, con limitaciones de permisos). Los datos vienen del propio servidor.

## Sesiones y bloqueos {#sessoes}
<!-- covers: sessions -->

**Base de datos** › **Sesiones** ({key:sessions}) muestra quién está conectado al servidor y quién bloquea a quién.

- Haga clic en **Actualizar**, o marque **Actualizar cada 5 s**.
- La tabla **Sesiones abiertas** muestra usuario, base de datos, origen, estado, duración, espera e instrucción.
- **Esperas por bloqueo** muestra el árbol de bloqueos (**Mostrar como lista** cambia la vista).
- **Finalizar sesión** pide confirmación (**Finalizar de todos modos** o **Mantener**) y queda en la auditoría. La sesión de la propia aplicación aparece marcada y no se puede finalizar.

Si el usuario no puede leer los bloqueos, la lista de sesiones sigue y la pantalla explica el motivo.

## Métricas {#metricas}
<!-- covers: pageMetrics -->

**Herramientas** › **Supervisión** muestra gráficos de conexiones abiertas, sesiones activas, transacciones por segundo, aciertos de caché y tamaño de las bases de datos. Elija la conexión y el **Período** (de 15 minutos a 7 días). Pase el ratón para ver el valor de una hora.

La recogida se produce cada 30 segundos mientras la conexión está abierta (o use **Recoger ahora**). Los datos quedan solo en este equipo, durante 7 días.

## Consultas, planes e índices {#consultas}
<!-- covers: pageQueries -->

**Herramientas** › **Consultas** ayuda a descubrir qué hace lenta la base de datos.

![La página de consultas y planes](shot:queries-plan)

- **Más costosas**: haga clic en **Cargar**. Las cifras las acumula el servidor. En PostgreSQL hace falta la extensión `pg_stat_statements`; en MySQL y MariaDB, `performance_schema`.
- **Plan**: escriba una instrucción y haga clic en **Mostrar plan**. La instrucción no se ejecuta.
- **Índices**: indicaciones de índices que pueden faltar o sobrar.

## Explicar el plan en el editor {#explicar-plano}
<!-- covers: explainPlan -->

En el editor, **Explicar plan** ({key:explainPlan}), disponible en el menú **Editor SQL**, en la barra lateral del editor y en el menú contextual, abre la pestaña **Plan** con los pasos en forma de árbol, el paso más costoso y el **Texto original**. Funciona en PostgreSQL, SQL Server, MySQL, MariaDB, SQLite y DuckDB.

```sql
SELECT * FROM pedidos WHERE cliente_id = 1;
```

En la pestaña del plan:

- **Gráfico**: muestra los pasos en cajas.
- **Copiar plan original**.
- **Guardar para comparar** y **Comparar con el guardado**: compare antes y después de crear un índice.
- **Ejecutar y medir** (lecturas, salvo en SQLite): pregunta antes, ejecuta de verdad y deshace la transacción. Los efectos fuera de ella no se deshacen, y en producción el aviso es enérgico.

## Alertas {#alertas}
<!-- covers: pageAlerts -->

**Herramientas** › **Alertas** avisa cuando una medida supera el límite.

1. Elija la conexión, la **Métrica**, la **Condición** (**mayor que** o **menor que**), el **Límite** y la **Ventana (minutos)**.
2. Haga clic en **Crear regla**.

Cada regla se puede activar, desactivar, **Silenciar 1 h** o eliminar. Las alertas disparadas aparecen en la barra de estado, donde puede descartarlas. El **Historial** muestra cuándo se dispararon y volvieron a la normalidad. La evaluación solo se ejecuta con la aplicación abierta y la conexión activa; no se envía nada por correo electrónico.

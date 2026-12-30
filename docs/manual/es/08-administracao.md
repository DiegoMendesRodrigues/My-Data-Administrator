# Administración y objetos de la base de datos {#administracao}

Crear, modificar y eliminar tablas, índices y otros objetos, sin escribir SQL. Toda acción muestra la instrucción antes de ejecutarla y exige confirmación.

## Crear una tabla {#tela-tabela}
<!-- covers: newTable -->

En el clic derecho de la carpeta **Tablas**, elija **Crear tabla nueva...** ({key:newTable}).

![La pantalla de tabla nueva](shot:admin-create-table)

Arriba están el **Nombre de la tabla**, la **Descripción de la tabla** (no todas las bases de datos la guardan) y, cuando lo haya, el tipo. Las pestañas son:

- **Columnas**: **Nombre de la columna**, **Tipo de datos**, **Longitud**, **No nulo**, **Autoincremento**, **Clave primaria**, **Predeterminado** y **Descripción**
- **Claves**: claves únicas compuestas y restricciones `CHECK`
- **Claves externas**: columnas, **Tabla de destino**, columnas de destino, **Al eliminar** y **Al actualizar**
- **Índices**: nombre, columnas y **Única**
- **Referencias**: claves de otras tablas que apuntan a esta
- **Desencadenadores**: abre una plantilla en el editor
- **DDL**: la instrucción, actualizada mientras usted rellena
- **Virtual**: elementos que solo existen en la aplicación y no se guardan al cerrar la pestaña

Haga clic en **Guardar**, revise la instrucción y use **Confirmar y crear**. **Revertir** descarta lo que ha cambiado. Si la creación se detiene a mitad, la aplicación indica cuántos pasos se aplicaron.

## Modificar una tabla {#alterar-tabela}

En el menú de la tabla, **Editar...** abre la misma pantalla en la pestaña elegida. Al guardar, revise las instrucciones y use **Confirmar y ejecutar**. En algunos casos la pantalla rechaza cambios que perderían información (por ejemplo, un índice parcial) y pide usar el editor SQL.

Las bases de datos sin soporte para la pantalla muestran el aviso. Firebird no permite cambiar el nombre de las tablas, y en SQLite algunos cambios de columna no son posibles.

## Copiar y pegar una tabla {#copiar-tabela}
<!-- covers: copyTable, pasteTable -->

Seleccione la tabla y use {key:copyTable}; seleccione el destino y use {key:pasteTable} (o **Copiar** y **Pegar** en el menú). La ventana **Pegar tabla** pide el **Nombre de la nueva tabla**, permite **Copiar también los datos** y muestra la instrucción en **Revisar comando**. Las claves externas no se copian.

## Cambiar nombre, vaciar y eliminar {#renomear-excluir}
<!-- covers: renameTable, dropTable -->

- **Cambiar nombre** ({key:renameTable}): no actualiza las vistas ni los procedimientos que usan la tabla.
- **Vaciar tabla**: borra las filas y conserva la tabla. En SQLite y Firebird es un `DELETE`, que dispara desencadenadores.
- **Eliminar tabla** ({key:dropTable}): borra la tabla y los datos.

Las tres muestran la ventana con el **Script que se ejecutará** y piden **Ejecutar**. En un perfil de solo lectura, la acción se bloquea. En MySQL y otros, la base de datos confirma la instrucción al momento: no hay forma de deshacerla.

## Esquemas, vistas y otros objetos {#outros-objetos}
<!-- covers: createSchema, dropSchema, dropView, dropObject, refreshView, alterSequence, editDefinition -->

Según la base de datos, el menú ofrece:

- **Nuevo esquema** y **Eliminar esquema**
- **Eliminar vista** y **Eliminar objeto**
- **Actualizar datos de la vista** (vista materializada; quien la lee espera hasta que termine)
- **Modificar secuencia**: incremento, mínimo, máximo, caché, siguiente valor y ciclo
- **Editar definición**: abre el texto del objeto en el editor

Para crear, use los elementos **Nueva secuencia**, **Nueva función** o **Nuevo procedimiento** de las carpetas. Las rutinas sobrecargadas (con el mismo nombre) hay que modificarlas desde el editor.

## Vacuum {#vacuum}

**Vacuum de tabla** y **Vacuum de la base de datos** existen en PostgreSQL y DuckDB; en SQLite, solo el de la base de datos. En DuckDB, solo actualiza las estadísticas.

## Carpetas del servidor {#pastas-servidor}

Debajo de la conexión pueden aparecer **Bases de datos**, **Información del sistema** y **Administrar**. Haga doble clic en un elemento (o use **Propiedades**) para ver los detalles y la definición. **Nuevo...** en el menú de la carpeta crea el objeto cuando la base de datos lo permite; **Ver script** muestra la instrucción y **Confirmar y ejecutar** la ejecuta. Algunas instrucciones solo se pueden copiar (**Copiar comando**) y ejecutar en el servidor.

**Administrar** › **Tareas** guarda un script o una ruta de copia de seguridad. Una tarea se ejecuta solo cuando usted la abre; no hay programación.

Para crear una base de datos, use **Nueva base de datos...** (o la carpeta **Bases de datos**), cuando la haya.

## Usuarios y permisos {#usuarios}

La carpeta **Seguridad**, con **Usuarios** y **Roles**, aparece donde la base de datos lo ofrece (PostgreSQL, SQL Server, MySQL, MariaDB, Oracle, Firebird y otras). Use **Nuevo usuario...** o **Nuevo rol...** en el menú de la carpeta, o haga doble clic en un elemento.

La pantalla tiene **General**, **Miembro de**, **Miembros** y **Privilegios**. Cada campo tiene una explicación. El proceso es:

1. Rellene los campos y haga clic en **Guardar**. La aplicación muestra el SQL en **Cambios pendientes**, con la contraseña oculta.
2. Revíselo en **Ver SQL**.
3. Haga clic en **Aplicar**, o en **Descartar**.

Para conceder, elija el privilegio y el objeto en **Conceder un permiso**; para retirar, seleccione la fila y haga clic en **Revocar el seleccionado**. En las instrucciones, un error a mitad puede dejar el cambio a medias. La aplicación avisa si está cambiando su propio acceso, el de `PUBLIC` o el del último superusuario. Si cambia la contraseña de la propia conexión, pregunta si debe actualizar la contraseña guardada.

El grupo `PUBLIC` es de solo lectura. SQLite y DuckDB no tienen usuarios.

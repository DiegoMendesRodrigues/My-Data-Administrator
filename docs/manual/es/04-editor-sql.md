# Editor SQL {#editor-sql}

El editor SQL es el área donde usted escribe y ejecuta instrucciones en una sesión. Tiene resaltado de sintaxis, varias pestañas y resultados debajo del texto.

![El editor SQL con un resultado](shot:editor-results)

## Abrir un editor {#abrir-editor}
<!-- covers: newScript -->

Use **Editor SQL** › **Nuevo editor SQL** ({key:newScript}), el botón **+** junto a las pestañas o el elemento **Editor SQL** del menú de la conexión. Si no hay ninguna conexión abierta, la aplicación lleva a la lista de conexiones.

## Ejecutar instrucciones {#executar}
<!-- covers: execute, executeScript, executeNewResult, cancelExecution -->

Ejemplo con la base de datos de demostración:

```sql
SELECT c.nombre, c.ciudad, p.fecha, p.total
  FROM clientes c
  JOIN pedidos p ON p.cliente_id = c.id
 ORDER BY p.total DESC;
```

- **Ejecutar** ({key:execute}) ejecuta la selección o, sin selección, la instrucción donde está el cursor.
- **Ejecutar script** ({key:executeScript}) ejecuta la selección o el texto entero.
- En el menú contextual del editor, **Ejecutar** › **Consulta SQL en una pestaña nueva** ({key:executeNewResult}) abre el resultado en un resultado aparte y conserva los anteriores.
- **Cancelar ejecución** ({key:cancelExecution}) interrumpe la instrucción en curso.

Las instrucciones de un script se ejecutan una a una, en la misma sesión. La ejecución se detiene en el primer error y no abre ninguna transacción por sí sola. Cada instrucción genera un resultado (**Resultado 1**, **Resultado 2**...) o un recuento de filas afectadas. Cada resultado muestra como máximo las primeras filas y avisa cuando hay más.

Una sesión ejecuta una operación a la vez: mientras una pestaña ejecuta, las demás no pueden hacerlo.

Las instrucciones que modifican datos en producción o que borran algo piden confirmación antes. Consulte [Confirmaciones](#confirmacoes).

## Pestañas y archivos {#abas-arquivos}
<!-- covers: openScript, save, saveAs, closeEditorTab, nextTab, previousTab -->

Cada pestaña tiene su texto, archivo, resultados y estado.

- **Abrir script…** ({key:openScript}) abre un archivo `.sql`.
- **Guardar** ({key:save}) y **Guardar como…** ({key:saveAs}) graban el texto.
- **Cerrar pestaña** del editor ({key:closeEditorTab}); si hay cambios, la aplicación pregunta si debe guardarlos o descartarlos.
- **Pestaña siguiente del editor** ({key:nextTab}) y **Pestaña anterior del editor** ({key:previousTab}).

Los archivos se leen y se graban en UTF-8, conservando el BOM y los saltos de línea. Un archivo que no es UTF-8 válido se lee como Latin-1, con un aviso, y se guarda así.

## Menú contextual del editor {#menu-editor}
<!-- covers: renameScript, revertScript, importScript, exportScript -->

Haga clic derecho en el texto. El menú ofrece **Ejecutar**, **Explicar plan**, **Archivo**, **Formatear** y **Asistente SQL**, además de cortar, copiar, pegar y **Seleccionar todo**.

En el submenú **Archivo**:

- **Cambiar nombre del script SQL** ({key:renameScript})
- **Revertir**: descarta los cambios y vuelve al texto guardado, previa confirmación
- **Importar un script SQL** ({key:importScript})
- **Exportar el script SQL**

## Formatear el texto {#formatar}
<!-- covers: formatSql, upperCase, lowerCase, removeSpaces, trimStart, trimEnd, commentLines, uncommentLines, editorSelectAll -->

En el submenú **Formatear** (se aplica a la selección):

- **Formatear SQL** ({key:formatSql}): ordena palabras y espacios
- **A mayúsculas** ({key:upperCase}) y **A minúsculas** ({key:lowerCase})
- **Quitar espacios**, **Quitar espacios iniciales** y **Quitar espacios finales**
- **Convertir la línea en comentario** y **Convertir el comentario en código SQL**

**Seleccionar todo** ({key:editorSelectAll}) marca todo el texto.

## Buscar y reemplazar {#localizar}
<!-- covers: find, findNext, findPrevious -->

{key:find} abre el panel de búsqueda. {key:findNext} va a la coincidencia siguiente y {key:findPrevious} a la anterior. El panel permite **Distinguir mayúsculas y minúsculas**, **Solo palabras completas**, **Usar expresiones regulares** y reemplazar.

## Varios cursores y selección en columna {#cursores}
<!-- covers: addNextOccurrence, selectAllOccurrences, addCursorClick, columnSelection -->

- **Seleccionar la coincidencia siguiente** ({key:addNextOccurrence}) de la palabra seleccionada.
- **Seleccionar todas las coincidencias** ({key:selectAllOccurrences}).
- {key:addCursorClick} añade un cursor; Esc vuelve a uno solo.
- **Selección en columna** ({key:columnSelection}), o Alt arrastrando el ratón.

## Autocompletar {#autocompletar}
<!-- covers: complete -->

Pulse {key:complete} para ver sugerencias: palabras del dialecto, tablas y, después de `tabla.`, columnas. No hay sugerencias dentro de textos entre comillas ni de comentarios.

## Plantillas de código {#modelos-codigo}
<!-- covers: codeSnippets -->

Una plantilla de código escribe una instrucción lista a partir de una abreviatura. Escriba la abreviatura y pulse Tab, o use la sugerencia. Las predefinidas son: `sel`, `selw`, `cnt`, `grp`, `jn`, `lj`, `ins`, `upd`, `del` y `ct`. Los campos de la plantilla se recorren con Tab. La plantilla solo escribe texto, nunca ejecuta.

![La ventana de plantillas de código](shot:snippets)

Abra la ventana en **Editor SQL** › **Plantillas de código...** (también en Preferencias). Permite **Nueva**, **Duplicar**, **Guardar**, **Eliminar**, **Importar...** y **Exportar...** (archivo JSON). En el campo **Comando**, use `${nombre}` para un campo y `${cursor}` para la posición final. Las plantillas predefinidas se pueden desactivar (**Ofrecer en el editor**) o duplicar, pero no modificar. No guarde contraseñas en ellas: el texto queda sin cifrar.

## Parámetros y variables {#parametros}

Un script puede pedir valores en el momento de ejecutarse:

```sql
SELECT * FROM pedidos WHERE cliente_id = :cliente AND total > :minimo;
SELECT * FROM ${tabla};
```

`:nombre` es un parámetro, enviado aparte del SQL. `${nombre}` es un fragmento de texto que se escribe en el SQL antes de ejecutar, sin protección contra inyección. La ventana **Valores del script** pide los valores, muestra el **SQL que se ejecutará** y no guarda nada: los valores quedan solo en memoria. Las conexiones ODBC no admiten `:nombre`.

## Borradores y documentos grandes {#rascunhos}

En el modo de historial **Texto completo**, la aplicación guarda las pestañas de cada conexión y las restaura cuando vuelve a abrir la sesión. Los textos con contraseñas no se guardan.

Los documentos muy grandes se abren sin resaltado, con un aviso. Una línea gigante deja el editor en solo lectura; el botón **Dividir en líneas** ayuda.

## Generar UUID {#uuid}
<!-- covers: generateUuid -->

**Herramientas** › **Generar UUID** ({key:generateUuid}) escribe un identificador en el campo, editor o celda en el que estaba; si no hay dónde, lo copia al portapapeles.

## Moverse entre las áreas {#regioes}
<!-- covers: nextRegion, previousRegion -->

{key:nextRegion} lleva el foco del explorador al editor y a los resultados; {key:previousRegion} vuelve. Es útil para trabajar con el teclado.

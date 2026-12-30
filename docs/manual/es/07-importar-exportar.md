# Importar y exportar {#importar-exportar}

Usted lleva datos de una tabla o consulta a un archivo, y trae un archivo a una tabla. Funciona en las bases de datos relacionales (ODBC solo exporta).

## Exportar {#exportar}

Hay tres caminos: **Exportar datos** en el pie de la cuadrícula, o **Exportar datos...** en el menú de la celda o en el menú de la tabla.

![La exportación de datos](shot:export-panel)

1. Ajuste las **Opciones de exportación**, si quiere.
2. Haga clic en **Exportar datos** y elija el nombre y el formato del archivo.
3. Siga el progreso; **Cancelar** interrumpe.

Los formatos son **CSV**, **TSV**, **JSON**, **JSON Lines** (un objeto por línea), **Excel (XLSX)** y **Script SQL (INSERT)**.

Las opciones son **Encabezado** (nombres de las columnas), **BOM UTF-8 (Excel)** y **Proteger fórmulas** (evita que los textos se conviertan en fórmulas en una hoja de cálculo).

La exportación lee la tabla entera (con el filtro y el orden de la cuadrícula), no solo la página. Exportar el resultado de una consulta vuelve a ejecutar la instrucción. XLSX tiene un límite de 1.048.575 filas, y la aplicación avisa cuando recorta o convierte algún valor.

## Importar {#importar}

Use **Importar datos...** en el menú de una tabla, de la carpeta **Tablas** o de la conexión. Se abre el asistente **Transferencia de datos**.

![El asistente de importación](shot:import-panel)

1. **Origen de la importación**: elija el **Formato de origen**: CSV, TSV, XLSX, JSON o JSONL.
2. **Archivo de entrada**: elija el archivo. Ajuste **La primera fila es el encabezado**, **Codificación Latin-1 (en lugar de UTF-8)** y el delimitador.
3. **Asignación de tablas**: elija **Tabla existente** o **Nueva tabla** y asocie cada columna de la tabla con una columna del archivo. Para una tabla nueva, revise los tipos sugeridos y la clave primaria.
4. **Configuración de la carga de datos**: en XLSX, elija la **Hoja**; marque, si quiere, **Un campo vacío en una columna de texto se convierte en NULL**.
5. **Confirmación**: revise el resumen y haga clic en **Importar**.

Use **Siguiente** y **Atrás** para moverse entre los pasos.

Las filas válidas se insertan y permanecen en la base de datos aunque otras fallen. Importar el mismo archivo de nuevo puede duplicar filas. Al final, la aplicación muestra cuántas entraron y cuáles no, y puede guardar el informe en TXT, CSV o XLSX.

Para practicar, exporte la tabla `productos` a CSV e impórtela en una tabla nueva llamada `productos_copia`.

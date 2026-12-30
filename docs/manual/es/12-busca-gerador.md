# Buscar en la base de datos y generar datos {#busca-gerador}

Dos herramientas para las bases de datos relacionales (la búsqueda también en MongoDB).

## Buscar en la base de datos {#buscar}
<!-- covers: searchDatabase -->

**Herramientas** › **Buscar en la base de datos...** (o el menú de la conexión o de la base de datos) busca en toda la base de datos. La búsqueda usa una sesión propia, solo lee y no guarda ni el término ni los fragmentos.

![La búsqueda en la base de datos](shot:search)

Pestaña **Objetos**: escriba el **Texto que buscar** y haga clic en **Buscar**. Busca nombres de tablas, columnas, vistas, rutinas, índices y desencadenadores; marque **Buscar también en el texto de las definiciones** para mirar el contenido. Con doble clic, o Enter, se localiza el objeto en el explorador.

Pestaña **Datos**: busca el texto en las filas. Elija el **Esquema**, marque si quiere incluir números, fechas y UUID, haga clic en **Ver lo que se leerá** y después en **Iniciar búsqueda**. Con doble clic se abre la tabla filtrada por la columna encontrada.

Ejemplo: buscar `Viento` en la pestaña Datos de la base de datos de demostración encuentra el cliente Librería Viento Sur.

La búsqueda no distingue mayúsculas de minúsculas. Hay límites (por tabla, en total y de tiempo); lo que quedó fuera aparece en **No buscados**. En producción, la búsqueda lee tablas enteras y puede cargar el servidor. En MongoDB, solo se buscan los campos de una muestra.

## Generar datos ficticios {#gerador}
<!-- covers: generateData -->

**Generar datos ficticios...** (menú **Herramientas** o de la tabla) inserta filas inventadas, útiles para pruebas. Solo inserta, nunca modifica ni borra.

![El generador de datos ficticios](shot:data-generator)

1. **Tablas y cantidad**: defina las **Filas** y la **Semilla** (la misma semilla genera los mismos datos). Las tablas referenciadas se incluyen automáticamente.
2. **Generadores**: para cada columna elija nombre, correo electrónico, ciudad, código postal, número, fecha, lista de valores, **No rellenar** y otros; defina el porcentaje de **Nulos (%)**.
3. **Vista previa**: no se graba nada.
4. **Confirmación**: haga clic en **Grabar las filas** o **No grabar**.
5. **Informe**: se puede guardar.

Use **Siguiente**, **Atrás** y **Cerrar**. Los números CPF y CNPJ (documentos de identificación brasileños) generados son inválidos a propósito; los teléfonos pueden existir de verdad. Las restricciones `CHECK` no se interpretan y la base de datos puede rechazar filas. Las conexiones de solo lectura no graban, y en producción el aviso es enérgico. Después no hay forma de deshacerlo.

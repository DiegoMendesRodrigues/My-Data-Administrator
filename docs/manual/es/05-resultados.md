# Resultados y cuadrícula {#resultados}

Los resultados aparecen debajo del editor y también cuando usa **Abrir datos** en una tabla. La línea del resultado muestra la instrucción que lo generó.

## Tres vistas {#visoes}

Las pestañas de la izquierda alternan entre:

- **Cuadrícula**: filas y columnas
- **Texto**: el resultado como texto
- **Registro**: una fila cada vez, campo por campo (solo lectura)

La cuadrícula muestra el número de fila y un icono del tipo de cada columna.

## Navegar y copiar {#navegar-grade}
<!-- covers: refreshResult -->

En el pie están **Actualizar** ({key:refreshResult}), **Primera fila**, **Fila anterior**, **Fila siguiente**, **Última fila**, **Exportar datos** y el **Tamaño del conjunto de resultados** (200 por defecto). En una tabla abierta, **Fila siguiente** al final de la página lee la página siguiente.

Para copiar, seleccione la celda o varias filas y use Ctrl+C.

El menú del clic derecho de una celda ofrece **Copiar**, **Pegar**, **Filtrar**, **Borrar filtros**, **Ordenar** (**Ascendente** o **Descendente**), **Editar**, **Guardar valor como...**, **Exportar datos...**, **Agrupar y calcular...**, **Mapa**, **Gráfico...** y **Actualizar**.

## Abrir los datos de una tabla {#abrir-dados}

![Los datos de una tabla](shot:table-data)

**Abrir datos** (o doble clic en la tabla) muestra una página de filas. Ordene haciendo clic en el encabezado: la ordenación se hace en la base de datos, sobre la tabla entera. Sin clave primaria ni ordenación, el orden puede cambiar entre páginas.

Si la lectura falla, el área muestra el motivo y el botón **Reintentar**.

## Filtrar y ordenar {#filtros}

Use **Personalizar filtros** para abrir la ventana **Ordenación y filtro del resultado**.

![La ventana de filtros](shot:table-filter)

En cada columna define **Visible**, **Fijada** (no se desplaza hacia los lados), **Orden** (**Ascendente** o **Descendente**), **Criterio** y **Valor**. Hay un campo **Buscar columna por nombre**. Los criterios son: **es igual a**, **es distinto de**, **contiene**, **empieza por**, **menor que**, **menor o igual que**, **mayor que**, **mayor o igual que**, **es nulo** y **no es nulo**. Haga clic en **Aplicar**.

En una tabla abierta, el filtro se aplica en la base de datos, a la tabla entera. En un resultado del editor, se aplica solo a las filas ya cargadas y no vuelve a ejecutar la instrucción. La ventana indica cuál es el caso.

**Quitar todos los filtros** vuelve al original.

## Panel Valor {#painel-valor}
<!-- covers: saveValue -->

A la derecha está el panel **Valor**, con el contenido de la celda seleccionada. Reconoce y muestra **Texto**, **JSON**, **XML**, **Hexadecimal**, **Imagen** (con **Acercar**, **Alejar** y **Ajustar**) y **Documento**. Los documentos como PDF y Office no se muestran: guárdelos y ábralos en otro programa.

El botón **Guardar valor como...** graba el contenido en un archivo. Las imágenes muy grandes (más de 20 MB o 50 megapíxeles) solo se pueden guardar. Para valores leídos en parte, use **Cargar el valor completo** (hasta 16 MiB). En las columnas binarias editables está **Sustituir por el contenido de un archivo…**.

## Agrupar y calcular {#agrupar}
<!-- covers: gridGroup -->

**Agrupar y calcular...** (en el pie o en el menú de la celda) suma y resume datos sin escribir SQL.

1. En **Calcular sobre**, elija las filas cargadas, las seleccionadas, la **Tabla entera** o la **Consulta entera (se ejecuta de nuevo)**.
2. En **Agrupar por**, marque las columnas.
3. Elija los **Cálculos**: **Recuento**, **Distintos**, **Nulos**, **Suma**, **Media**, **Mínimo** y **Máximo**.
4. Haga clic en **Calcular**. El resultado se abre en una pestaña nueva.

Para saber el total por ciudad, abra `vw_pedidos_por_cliente`, agrupe por `ciudad` y sume `total`. La pantalla avisa cuando el resultado se recorta o es aproximado.

## Gráficos {#graficos}
<!-- covers: gridChart -->

La vista **Gráfico** (o **Gráfico...** en el menú) dibuja las filas cargadas. Elija el **Tipo de gráfico** (**Barras**, **Líneas**, **Dispersión** o **Circular**), las **Categorías (eje X)** y los **Valores (series)**. Está la **Tabla del gráfico**, para leer las cifras, y **Guardar PNG...**.

![Un gráfico de barras](shot:chart)

El gráfico circular usa una sola serie y no admite valores negativos; el de dispersión exige números en el eje X.

## Mapa {#mapa}
<!-- covers: gridMap -->

Cuando el resultado tiene una columna espacial, o columnas de latitud y longitud, la vista **Mapa** dibuja los puntos y las formas. El mapa funciona sin internet, con contornos de Natural Earth, y permite **Guardar PNG**. En **Capa** elige **Longitud y latitud** o **Plano**. Hay un límite de formas y de complejidad, indicado en la propia pantalla.

Las columnas espaciales son de solo lectura. DuckDB, Oracle, Db2 y Firebird no dibujan geometrías.

# Modelado y diagrama ER {#modelagem}

La página **Modelo** muestra la estructura de una base de datos: tablas, columnas, claves, claves externas, índices y restricciones. No se modifica nada en la base de datos. Sirve para las bases de datos relacionales.

## Leer la estructura {#ler-estrutura}
<!-- covers: pageModel -->

1. Abra una conexión.
2. Vaya a **Herramientas** › **Modelo** (o **Ver modelo** en el menú de una tabla o de la carpeta **Tablas**).
3. Elija la **Conexión abierta** y, si quiere, el **Esquema (opcional)**.
4. Haga clic en **Leer estructura**.

![El árbol de la estructura](shot:model-tree)

Los **Avisos de la lectura** indican lo que no entró en el modelo. **Guardar modelo...** graba un archivo `.mdamodel.json` sin dirección ni contraseña; **Abrir modelo...** lo vuelve a abrir más tarde, incluso sin conexión.

## Diagrama ER {#diagrama}
<!-- covers: zoomIn, zoomOut, zoomReset, pan -->

La vista **Diagrama** dibuja las tablas y las relaciones.

![El diagrama de relaciones](shot:model-diagram)

- Arrastre para moverlo, o use las flechas ({key:pan}).
- La rueda del ratón, {key:zoomIn} y {key:zoomOut} controlan el zoom; {key:zoomReset} lo ajusta a la pantalla.
- Haga clic en una tabla para seleccionarla; el árbol la acompaña y es la alternativa para teclado y lector de pantalla.
- **Pantalla completa** amplía el diagrama; Esc sale.
- **Exportar PNG**, **Exportar SVG** y **Exportar PDF** guardan el dibujo.

## Generar DDL {#gerar-ddl}

Elija la base de datos en **Generar DDL para** y haga clic en **Generar DDL**. La vista previa no se ejecuta. Al convertir a otra base de datos, la aplicación señala lo que no tiene equivalente como **Incompatible** o **Aviso**.

## Diccionario de datos {#dicionario}

En la página Modelo, **Diccionario (Markdown)** o **Diccionario (HTML)** genera un documento con las tablas, columnas, claves, índices y restricciones, sin usar IA.

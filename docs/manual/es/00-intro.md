# Le damos la bienvenida a My Data Administrator {#introducao}

My Data Administrator es una aplicación de escritorio para trabajar con bases de datos. Con ella puede conectarse a una base de datos, explorar las tablas, escribir y ejecutar instrucciones SQL, modificar datos, importar y exportar archivos, dibujar el diagrama de las tablas, supervisar el servidor y mucho más.

La aplicación es de código abierto (licencia Apache 2.0) y funciona en Windows 11 y en Linux (Debian, MX Linux, Ubuntu, Linux Mint, Pop!_OS, Zorin OS y Fedora). Funciona solo en su equipo: no hay servidor central ni cuenta obligatoria.

Este manual es para quien nunca ha usado la aplicación.

## La ventana del manual {#janela-manual}
<!-- covers: userManual -->

Abra el manual en **Ayuda** › **Manual de usuario** ({key:userManual}). Aparece en una ventana propia, en el idioma de la interfaz.

- A la izquierda, el **Índice** enumera capítulos y secciones. Haga clic en un elemento para ir a él.
- El campo **Buscar en el manual (Ctrl+F)**, abajo, busca en todo el manual, sin distinguir mayúsculas ni acentos. Use **Anterior** y **Siguiente** (o F3) para recorrer las coincidencias.
- Los textos resaltados como enlace llevan a otra sección.
- **Cerrar** cierra la ventana.

## Cómo leer este manual {#como-ler}

- Los nombres de menús, botones y opciones aparecen en negrita, como **Archivo** › **Preferencias**.
- Las teclas que se muestran son las configuradas en su aplicación. Si cambia un atajo, el manual muestra la tecla nueva.
- Los ejemplos usan una base de datos SQLite de demostración, descrita más adelante.
- No todas las funciones existen en todas las bases de datos. Lo que la suya no ofrece queda desactivado, oculto o con una explicación en pantalla. El [apéndice](#apendice) resume lo que permite cada base de datos.

## Primeros pasos {#primeiros-passos}

1. Abra la aplicación. La ventana se abre maximizada, con el área central vacía.
2. Cree una conexión en **Base de datos** › **Nueva conexión…**. Consulte [Conexiones](#conexoes).
3. En el panel **Conexiones**, a la izquierda, expanda la conexión para ver los objetos de la base de datos.
4. Abra un editor SQL y ejecute una instrucción. Consulte [Editor SQL](#editor-sql).

## La base de datos de demostración {#banco-demo}

Los ejemplos usan una pequeña base de datos de una tienda ficticia, con estas tablas:

- `clientes` (id, nombre, ciudad, creado_en)
- `productos` (id, nombre, precio, existencias)
- `pedidos` (id, cliente_id, fecha, total)
- `lineas_pedido` (pedido_id, producto_id, cantidad, precio)

También hay la vista `vw_pedidos_por_cliente` y dos índices. El script completo está en el archivo `demo.sql`, que acompaña a este manual.

Para crear la base de datos:

1. Use **Base de datos** › **Nueva base de datos SQLite…** y elija dónde guardar el archivo.
2. Guarde la conexión que la aplicación abre para la base de datos nueva, con el nombre que quiera (por ejemplo, Tienda).
3. Abra un editor SQL en esa conexión, pegue el contenido de `demo.sql` y ejecute el script entero con {key:executeScript}.
4. Actualice el árbol para ver las tablas.

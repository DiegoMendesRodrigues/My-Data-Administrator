# El explorador de objetos {#explorador}

El panel **Conexiones** es un árbol: grupos, conexiones y, dentro de cada conexión abierta, los objetos de la base de datos. Una conexión conectada se marca con un punto verde. Al expandir una conexión cerrada, se conecta.

![El árbol de conexiones abierto](shot:explorer-tree)

## Qué aparece en el árbol {#arvore}

Según la base de datos, verá carpetas como **Tablas**, **Vistas**, **Vistas materializadas**, **Colecciones**, **Índices**, **Funciones**, **Procedimientos**, **Secuencias**, **Desencadenadores**, **Sinónimos**, **Paquetes**, **Tipos de datos** y **Tablas externas**. Algunas bases de datos organizan todo dentro de **Esquemas**. Dentro de una tabla hay **Columnas**, **Claves**, **Claves externas**, **Índices** y **Desencadenadores**.

En PostgreSQL y SQL Server, la carpeta **Bases de datos** permite abrir otras bases de datos del servidor. Cada base de datos abierta es una sesión propia.

Las listas muy grandes muestran solo los primeros objetos y lo avisan. Una carpeta vacía puede significar que el usuario no tiene permiso para ver los objetos.

## Acciones en la conexión {#menu-conexao}

Haga clic derecho en una conexión para:

- **Editor SQL**: abre el editor en la sesión. Hacer doble clic en una conexión conectada hace lo mismo.
- **Nueva conexión…**, **Editar conexión...** y **Cambiar nombre**.
- **Conectar**, **Desconectar** y **Actualizar**.
- **Probar**, **Duplicar** y **Eliminar**.
- **Importar datos...**, **Buscar en la base de datos...** y **Comparar/Migrar**.
- **Vacuum de la base de datos**, cuando la base de datos lo ofrece.
- **Filtro...**: elige qué conexiones aparecen en el panel. Las conexiones abiertas siguen visibles.
- **Borrar filtros**: quita el filtro.

## Actualizar el árbol {#atualizar-arvore}
<!-- covers: refreshConnection, refreshTables -->

Con el foco en el panel, {key:refreshConnection} vuelve a leer la conexión seleccionada. En la carpeta **Tablas**, {key:refreshTables} o el elemento **Actualizar** vuelve a leer las tablas.

## Grupos {#grupos}

Los grupos organizan las conexiones. El clic derecho en un grupo o en un área vacía del panel ofrece:

- **Crear un grupo**
- **Cambiar nombre** y **Eliminar grupo**
- **Gestionar los grupos**, que enumera los grupos con la cantidad de conexiones
- **Filtro...** y **Borrar filtros**, para elegir qué grupos aparecen

Para mover una conexión, arrástrela hasta el grupo deseado. El grupo también se puede indicar en la pestaña **Avanzado** de la conexión.

## La carpeta Tablas {#pasta-tabelas}

En el clic derecho de la carpeta **Tablas**:

- **Editor SQL**
- **Crear tabla nueva...**
- **Ver todas las tablas**
- **Filtro...**: marque las tablas que deben aparecer; la elección se aplica mientras la sesión esté abierta
- **Borrar filtros**
- **Ver modelo** (consulte [Modelado](#modelagem))
- **Importar datos...** y **Transferir tablas...**
- **Actualizar**

Cuando hay un filtro, la carpeta muestra un icono y el recuento, como (3 de 5).

Las demás carpetas tienen menús parecidos, con **Crear un índice nuevo**, **Crear una vista nueva** y otros elementos según el tipo.

## El menú de una tabla {#menu-tabela}

El clic derecho en una tabla ofrece:

- **Añadir a favoritos** (consulte [Favoritos](#favoritos))
- **Abrir datos**: muestra las filas en la cuadrícula. Hacer doble clic en una tabla, vista o colección hace lo mismo.
- **Generar SQL**, con **SELECT**, **INSERT**, **UPDATE**, **DELETE**, **MERGE** y **DDL**. El texto va al editor; no se ejecuta nada.
- **Editar...**, con **Columnas**, **Claves**, **Claves externas**, **Referencias**, **Índices** y **Desencadenadores** (consulte [Pantalla de tabla](#tela-tabela))
- **Ver modelo**, **Exportar datos...**, **Importar datos...**, **Generar datos ficticios...**, **Comparar datos con...** y **Transferir tablas...**
- **Copiar**, **Pegar**, **Cambiar nombre**, **Vaciar tabla**, **Eliminar tabla** y **Vacuum de tabla**

En las columnas está **Ver columna**. En las vistas, **Eliminar vista**. Algunos objetos ofrecen **Editar definición**, **Modificar secuencia**, **Actualizar datos de la vista** y **Eliminar objeto**. Los elementos que la base de datos no admite no aparecen.

## Favoritos, marcadores y proyecto en el panel {#painel-projeto}

La pestaña **Proyecto** del panel de navegación muestra el proyecto abierto, sus archivos, favoritos y marcadores. Consulte [Proyectos y Git](#projetos).

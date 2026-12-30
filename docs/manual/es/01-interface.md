# La ventana de la aplicación {#interface}

![La ventana principal](shot:main-window)

La ventana tiene, de arriba abajo: la barra de menús, la barra de herramientas principal, el panel de navegación a la izquierda, el área central con pestañas, la barra de contexto y la barra de estado.

## Menús {#menus}

Los menús son:

- **Archivo**: conexiones y scripts, guardar, cerrar pestaña, actualizar, preferencias y salir.
- **Proyecto**: proyectos, favoritos, marcadores, Git y GitHub.
- **Base de datos**: crear, editar, conectar, ver sesiones y desconectar.
- **Editor SQL**: plantillas de código, ejecutar, explicar plan, transacciones y pestañas del editor.
- **Herramientas**: alertas, auditoría, copia de seguridad, comparar, consultas, historial, IA, modelo, supervisión, búsqueda, transferencia, generación de datos y UUID.
- **Editar**: deshacer, rehacer, cortar, copiar, pegar y seleccionar todo.
- **Navegar**: atrás, adelante e **Ir a** cualquier página.
- **Ventana**: mostrar u ocultar partes de la ventana y pantalla completa.
- **Ayuda**: manual, atajos de teclado, búsqueda de actualizaciones y acerca de.

> En **Archivo**, los elementos **Importar datos…** y **Exportar datos…** todavía están desactivados, igual que **Ayuda** › **Buscar actualizaciones**. Para importar y exportar, use los menús del árbol y la cuadrícula de resultados (consulte [Importar y exportar](#importar-exportar)).

## Barra de herramientas y barras de estado {#barras}

La barra de herramientas principal tiene botones con sugerencia para las acciones más usadas: **Nueva conexión…**, **Conectar…**, **Nuevo editor SQL**, **Abrir script…**, **Guardar**, **Ejecutar**, **Cancelar ejecución**, **Atrás**, **Adelante**, **Actualizar**, accesos directos a algunas páginas y **Preferencias**.

La barra de contexto muestra la sesión activa y una etiqueta de color con el entorno de la conexión (por ejemplo, verde en desarrollo y roja en producción). Mientras se ejecuta una instrucción, muestra una barra de progreso.

La barra de estado muestra el estado (**Listo** o **Sin editor activo**), la línea y la columna del cursor, el tamaño de la selección, si la conexión es **Permite escritura** o **Solo lectura**, el tipo de base de datos y la codificación del archivo. Cuando hay alertas disparadas, también lo avisa (consulte [Alertas](#alertas)).

## Panel de navegación {#painel-navegacao}

El panel de la izquierda tiene las pestañas **Conexiones** y **Proyecto**. Arrastre el separador para cambiar el ancho. El botón de flecha del panel lo oculta (**Ocultar el panel de conexiones**) y la flecha del borde lo recupera (**Mostrar el panel de conexiones**).

## Pestañas y navegación {#navegacao}
<!-- covers: back, forward, closePage, refresh -->

Cada página (un editor de sesión, el historial, la copia de seguridad, etcétera) se abre como una pestaña en el área central. Una pestaña en la que no ha hecho clic ni ha escrito se cierra sola al abrir otra. Las sesiones nunca se cierran solas.

- **Navegar** › **Atrás** ({key:back}) y **Adelante** ({key:forward}) recorren el historial de páginas.
- **Navegar** › **Ir a** enumera todas las páginas.
- **Archivo** › **Cerrar pestaña** cierra la pestaña actual. La × del título de la pestaña hace lo mismo.
- **Archivo** › **Actualizar** vuelve a leer el contenido de la página actual.

## Ventana {#janela}
<!-- covers: showNavigator, showToolbar, showStatusBar, fullScreen, exit -->

En el menú **Ventana** puede marcar o desmarcar **Panel de navegación**, **Barras de herramientas** y **Barra de estado**, y activar la **Pantalla completa** ({key:fullScreen}). La elección se guarda y se aplica en la siguiente apertura.

Para cerrar la aplicación, use **Archivo** › **Salir** ({key:exit}).

## Editar {#editar}
<!-- covers: undo, redo, cut, copy, paste, selectAll -->

Los elementos del menú **Editar** actúan sobre el editor SQL o el cuadro de texto en uso:

- **Deshacer** ({key:undo}) y **Rehacer** ({key:redo}).
- **Cortar** ({key:cut}), **Copiar** ({key:copy}) y **Pegar** ({key:paste}).
- **Seleccionar todo** ({key:selectAll}).

Estas teclas son fijas y no se pueden cambiar.

## Mensajes y progreso {#mensagens}

El resultado de una acción (guardado, eliminado, exportado, error) aparece en una ventana con un icono. Las validaciones de formulario, el recuento de filas y el progreso se quedan en la propia página. Las operaciones largas muestran una barra de progreso, muchas veces con un botón para cancelar.

## Acerca de la aplicación {#sobre}
<!-- covers: about -->

**Ayuda** › **Acerca de** muestra la versión, el desarrollador, la licencia (**Leer la licencia**) y enlaces al sitio web y a GitHub.

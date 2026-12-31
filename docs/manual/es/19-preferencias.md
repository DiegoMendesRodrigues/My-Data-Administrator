# Preferencias, atajos y carpeta de datos {#preferencias}

## Preferencias {#janela-preferencias}
<!-- covers: preferences -->

**Archivo** › **Preferencias** abre una ventana propia.

![La ventana de preferencias](shot:preferences)

- **Tema**: **Seguir el sistema**, **Claro** u **Oscuro**.
- **Idioma**: **Seguir el sistema**, **Português (Brasil)**, **Português (Portugal)**, **English**, **Español**, **Deutsch** o **Français**. Se aplica al volver a abrir.
- **Elementos visibles**: panel, barras de herramientas y barra de estado.
- **Carpeta de datos** (consulte más abajo).
- **Plantillas de código...** abre la ventana de plantillas.
- **Claves de servidores SSH de confianza**: enumera las claves; **Quitar clave** permite confiar en una nueva.

El tema, el idioma y la carpeta solo se aplican después de **Guardar**. **Cancelar** descarta.

## Carpeta de datos {#pasta-dados}

Es donde están la base de datos local de la aplicación, los registros y las copias de seguridad. La predeterminada es `%LOCALAPPDATA%\MyDataAdministrator` en Windows y `~/.local/share/MyDataAdministrator` en Linux.

Al elegir otra carpeta, la base de datos local se copia en ella en la siguiente apertura; la antigua no se borra. La carpeta nueva no puede estar dentro de la actual. Si ya contiene una base de datos de la aplicación, se usará esa (sus conexiones actuales no aparecerán en ella). Si la carpeta no se encuentra al abrir, la aplicación no crea nada y ofrece **Usar la carpeta predeterminada**. La variable de entorno `MDA_DATA_DIR` prevalece sobre la elección.

Las contraseñas no están en esa carpeta: están en el almacén de credenciales del sistema. Los registros no anotan contraseñas.

## Cifrado de la base de datos local {#banco-cifrado}

La base de datos local de la aplicación (conexiones, historial, borradores y auditoría) está cifrada. La clave se guarda solo en el almacén de contraseñas del sistema. La primera vez que se abre esta versión, la base existente se convierte. **Copie antes la carpeta de datos** si no quiere depender solo de la conversión. Sin almacén disponible, la base queda sin cifrar y la barra de estado lo avisa. Si la clave se pierde, la aplicación no borra nada y ofrece empezar una base nueva, conservando la anterior.

## Versiones nuevas {#atualizacoes}
<!-- covers: checkUpdates -->

**Ayuda** › **Buscar actualizaciones** consulta la versión actual publicada en el sitio web de My Data Administrator y responde en una ventana: **Actualizado**, cuando ya usa la versión actual, o **Nueva versión**, con el botón **Descargar la nueva versión**, que abre el sitio web. La aplicación no descarga ni instala nada. Si la consulta falla, el aviso aparece en la barra de estado. La consulta automática, una vez al día, está desactivada y se activa en **Preferencias**; solo avisa en la barra de estado.

## Atajos de teclado {#atalhos}
<!-- covers: shortcuts -->

**Ayuda** › **Atajos de teclado** enumera todas las funciones, por área.

![La ventana de atajos de teclado](shot:shortcuts)

- **Cambiar**: pulse la nueva combinación (Esc cancela).
- **Quitar**: elimina el atajo.
- **Restaurar valores predeterminados**: vuelve al original.

Se admiten las teclas F1 a F24 (solas o con Mayús) y Ctrl o Alt con otra tecla que el editor no use. Si la combinación ya existe, la aplicación pregunta si debe sustituirla. Los atajos marcados como **Fijo** pertenecen al editor, al diagrama o al sistema. Varias funciones no tienen tecla predeterminada; puede elegir una. En Linux, el método de entrada (IBus) puede capturar algunas teclas, como la de generar UUID.

## Limitaciones conocidas {#limitacoes-conhecidas}

La accesibilidad del editor SQL con lectores de pantalla es limitada (no informa de la línea, el carácter ni la selección). Varias funciones no se han verificado en todas las bases de datos y sistemas; pruébelas en una base de datos desechable antes de usarlas en producción.

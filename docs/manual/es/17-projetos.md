# Proyectos, favoritos, marcadores, Git y GitHub {#projetos}

Un proyecto es una carpeta suya con scripts, modelos y documentos. El archivo `mda-project.json` guarda referencias a las conexiones por alias, sin dirección, usuario ni contraseña.

## Crear y abrir un proyecto {#criar-projeto}
<!-- covers: newProject, openProject, closeProject, showProject -->

- **Proyecto** › **Nuevo proyecto**: indique el **Nombre del proyecto** y la **Carpeta del proyecto**. Se crean `mda-project.json`, las carpetas `Scripts`, `Modelos` y `Documentos`, el `.gitignore` y el `.gitattributes`.
- **Proyecto** › **Abrir carpeta como proyecto** abre una carpeta existente.
- **Proyecto** › **Cerrar proyecto** cierra el proyecto actual.
- **Proyecto** › **Mostrar el panel Proyecto** ({key:showProject}) abre la pestaña **Proyecto** del panel.

En el panel están **Nuevo script**, **Nueva carpeta**, **Abrir**, **Cambiar nombre**, **Duplicar**, **Eliminar** y **Copiar ruta relativa**. Eliminar un archivo que no está en ningún commit no se puede deshacer. **Quitar de la lista** olvida el proyecto sin borrar la carpeta.

Los scripts se abren y se editan aunque no haya conexión. Para vincular el proyecto a una conexión suya, use **Añadir conexión...** y **Definir conexión...**. El alias se publica con el proyecto: no use nombres de servidores. Los enlaces simbólicos no se abren.

## Favoritos {#favoritos}
<!-- covers: addFavorite -->

Seleccione una tabla, vista o colección y use **Proyecto** › **Añadir a favoritos** ({key:addFavorite}), o el elemento del menú del árbol. Los favoritos aparecen en el panel Proyecto y se pueden organizar en carpetas. Quedan solo en este equipo.

## Marcadores {#marcadores}
<!-- covers: toggleBookmark, nextBookmark, previousBookmark -->

Los marcadores guardan líneas de un script guardado del proyecto. Use **Alternar marcador** ({key:toggleBookmark}), **Marcador siguiente** ({key:nextBookmark}) y **Marcador anterior** ({key:previousBookmark}), o haga clic junto a la línea.

## Git {#git}
<!-- covers: pageGit, gitCommit, gitFetch, gitPull, gitPush -->

La aplicación usa el Git instalado en el equipo (versión 2.34 o posterior). Si no lo encuentra, indique la **Carpeta del programa Git**. Abra la página en **Proyecto** › **Git** ({key:pageGit}).

- **Iniciar repositorio Git** crea un repositorio en la carpeta del proyecto.
- En **Cambios**, use **Preparar** o **Preparar todo** para llevarlos a **Preparados**; **Quitar** los saca. **Descartar** pierde los cambios, previa confirmación.
- **Diferencias** muestra lo que cambió e **Historial** los commits, con **Restaurar esta versión**.
- Escriba **Qué cambió** y haga el commit (**Proyecto** › **Git: Commit**). **Commit y enviar** hace las dos cosas.
- **Proyecto** › **Obtener**, **Recibir** y **Enviar** sincronizan con el remoto. El remoto es https o SSH, sin contraseña en la dirección (**Añadir remoto**).
- En **Ramas**, cree, cambie, fusione o elimine (solo las ya fusionadas). En caso de conflictos, elija **Usar mi versión** o **Usar la versión recibida**, **Marcar como resuelto** y **Concluir la fusión**, o **Anular la fusión**.

Antes de publicar, la aplicación busca contraseñas, credenciales y datos en los archivos y pide confirmación; esta comprobación reduce los descuidos, pero no lo garantiza. No fuerza envíos ni hace rebase, no ejecuta hooks y nunca pide su contraseña: use Git Credential Manager o el agente SSH. Si la configuración del repositorio ordena ejecutar programas, el Git del proyecto queda desactivado hasta que use **Confiar en la configuración** (solo si la ha creado usted).

## Clonar un repositorio {#clonar}
<!-- covers: cloneRepository -->

**Proyecto** › **Clonar repositorio**: indique la **Dirección del repositorio** y una **Carpeta de destino** nueva o vacía, revise el resumen y haga clic en **Escribir archivos**. El repositorio se abre como proyecto.

## GitHub {#github}
<!-- covers: pageGitHub -->

**Proyecto** › **GitHub** conecta su cuenta con un **Token de acceso personal de GitHub**, guardado en el almacén de credenciales del sistema. El token sirve solo para la API: clonar y enviar usan sus credenciales de Git o SSH.

Puede enumerar y filtrar repositorios, **Crear repositorio**, **Cambiar nombre**, guardar la descripción, cambiar la rama predeterminada, **Hacer privado** o **Hacer público**, **Archivar**, **Eliminar repositorio** (escribiendo el nombre completo) y **Vincular al proyecto abierto**. Cada cambio pide confirmación. **Quitar cuenta** borra el token; revóquelo también en el sitio web. Esta parte todavía no se ha probado contra el GitHub real.

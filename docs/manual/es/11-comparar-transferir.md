# Comparar, sincronizar y transferir {#comparar-transferir}

Estas pantallas llevan estructura y datos de una base de datos a otra. Sirven para las relacionales, y cada una muestra lo que va a hacer antes de actuar.

## Comparar estructuras {#comparar-estrutura}
<!-- covers: pageCompare -->

**Herramientas** › **Comparar**, pestaña **Estructura** (o **Comparar/Migrar** en el menú de la conexión).

![La comparación de esquemas](shot:compare-schema)

1. En **Estructura deseada**, elija una conexión abierta o **Abrir modelo…**.
2. En **Estructura actual**, elija la conexión que se va a actualizar.
3. Si quiere, marque **Conservar las tablas que solo existen en la estructura actual**.
4. Haga clic en **Comparar**.

El resultado separa **Diferencias**, **Incompatibilidades** y **No verificable**, marca lo que es **Destructivo** y muestra el **Script propuesto (vista previa)**. Puede usar **Exportar…**.

Para aplicarlo, haga clic en **Aplicar a la conexión actual…**, revise el resumen y use **Confirmar y ejecutar**. Si la base de datos cambió desde la comparación, hay que comparar de nuevo. Donde hay transacciones para la estructura, un error lo deshace todo; en MySQL, MariaDB y otras, los pasos anteriores quedan aplicados, y la aplicación lo avisa. Las conexiones de solo lectura se bloquean. El **Historial de sincronizaciones** enumera las aplicaciones. Db2 y Aurora DSQL no aplican scripts de sincronización.

**Copiar datos** lleva las filas a tablas vacías del destino; al marcar **Sustituir los datos del destino** se borran los datos existentes, después de mostrar lo que se borrará y pedir confirmación.

## Comparar datos {#comparar-dados}

Use la pestaña **Datos** de la página **Comparar**, o **Comparar datos con...** en el menú de la tabla.

1. Elija origen, destino y las tablas.
2. Elija la **Clave** y, si quiere, ignore columnas o marque **Ignorar los espacios al final de los textos**, **Un texto vacío es igual a NULL**, **Precisión de fecha** y **Decimales**.
3. Haga clic en **Comparar datos**. El resultado muestra **Iguales**, **Distintas**, **Solo en el origen** y **Solo en el destino**, y se puede guardar como informe.

Para alinear el destino, en **Sincronizar destino** marque **Insertar lo que solo existe en el origen**, **Modificar las filas distintas** y/o **Eliminar lo que solo existe en el destino** (desmarcado al principio) y haga clic en **Sincronizar**. Todo se ejecuta en una transacción. La tabla necesita una clave primaria o única no nula, y hay límites de tamaño (millones de filas y 100.000 cambios).

## Transferir una tabla {#transferir}
<!-- covers: pageTransfer -->

**Herramientas** › **Transferir** copia las filas de una tabla a otra, en otra base de datos.

![La transferencia de tablas](shot:transfer)

1. Abra las dos conexiones.
2. En el modo **Una tabla**, elija **Origen**, **Destino**, **Tabla de origen** y **Tabla de destino**. La tabla de destino debe existir.
3. Haga clic en **Analizar** y revise filas y columnas.
4. Si el destino ya tiene filas, elija entre omitir las que ya existen, vaciar antes el destino o copiarlas todas.
5. Haga clic en **Confirmar y copiar**.

Donde hay transacciones, un error lo deshace todo. Sin ellas, la aplicación avisa de que las filas ya grabadas permanecen.

## Transferir varias tablas {#transferir-lote}

En el modo **Varias tablas** (o **Transferir tablas...** en el menú de la tabla o de la carpeta), marque las **Tablas del origen**, elija la acción de cada una (**Automático**, **Crear**, **Usar existente vacía** u **Omitir**) y analice. La aplicación muestra el plan de soluciones (lo que se adaptará o no se volverá a crear) y los **Comandos que se ejecutarán**. Confirme una vez. Al final, guarde el informe (**Guardar informe TXT**, **Guardar CSV** o **Guardar XLSX**).

Si una transferencia se interrumpe, la página enumera las tablas que pueden haber quedado atrás; no se borra nada automáticamente. Las columnas espaciales no se copian.

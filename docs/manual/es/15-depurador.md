# Depurador de PL/pgSQL {#depurador}

En PostgreSQL usted ejecuta una función o un procedimiento PL/pgSQL paso a paso. Todo se ejecuta en una transacción que se deshace al terminar, salvo que decida conservarla.

## Iniciar {#iniciar-depuracao}

1. En el explorador, haga clic derecho en la función y elija **Depurar...**.
2. Rellene los argumentos (o **Usar el predeterminado**).
3. Elija **Iniciar paso a paso** o **Iniciar hasta el punto de interrupción**.

## Controlar la ejecución {#controlar-depuracao}
<!-- covers: debugContinue, debugStep, debugStop -->

- **Continuar** ({key:debugContinue}): hasta el siguiente punto de interrupción
- **Avanzar** ({key:debugStep}): una instrucción
- **Detener y deshacer** ({key:debugStop})
- **Pausar**: interrumpe una ejecución larga

Marque puntos de interrupción en las líneas. El panel **Variables** muestra los valores actuales y **Resultado** lo que devuelve la rutina. Al terminar, detenga para deshacer o use **Conservar los cambios**, que pide confirmación.

## Límites {#limites-depuracao}

- Mientras está detenida, la depuración retiene bloqueos.
- No entra en las rutinas llamadas.
- No depura rutinas `SECURITY DEFINER`, con `COMMIT` o `ROLLBACK`, funciones de desencadenador, otros lenguajes ni réplicas.
- Hace falta el privilegio `TEMP`. Sin la extensión `pldebugger` y un superusuario, ejecuta una copia temporal de la rutina.
- Las acciones externas (como las secuencias) pueden no deshacerse; la pantalla avisa cuando lo detecta.
- En producción pide confirmación; las conexiones de solo lectura no depuran.

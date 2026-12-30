# PL/pgSQL debugger {#depurador}

In PostgreSQL you execute a PL/pgSQL function or procedure step by step. Everything runs in a transaction that is rolled back at the end, unless you choose to keep it.

## Start {#iniciar-depuracao}

1. In the explorer, right-click the function and choose **Debug...**.
2. Fill in the arguments (or **Use default**).
3. Choose **Start stepping** or **Start to breakpoint**.

## Control the execution {#controlar-depuracao}
<!-- covers: debugContinue, debugStep, debugStop -->

- **Continue** ({key:debugContinue}): up to the next breakpoint
- **Step** ({key:debugStep}): one statement
- **Stop and undo** ({key:debugStop})
- **Pause**: interrupts a long execution

Set breakpoints on the lines. The **Variables** panel shows the current values and **Result** what the routine returns. When finished, stop to undo or use **Keep changes**, which asks for confirmation.

## Limits {#limites-depuracao}

- While stopped, the debugging holds locks.
- It does not step into called routines.
- It does not debug `SECURITY DEFINER` routines, routines with `COMMIT` or `ROLLBACK`, trigger functions, other languages or replicas.
- The `TEMP` privilege is required. Without the `pldebugger` extension and a superuser, a temporary copy of the routine is run.
- External actions (such as sequences) may not be undone; the screen warns you when it notices.
- In production it asks for confirmation; read-only connections do not debug.

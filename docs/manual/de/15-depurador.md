# PL/pgSQL-Debugger {#depurador}

In PostgreSQL führen Sie eine PL/pgSQL-Funktion oder -Prozedur Schritt für Schritt aus. Alles läuft in einer Transaktion, die am Ende rückgängig gemacht wird, sofern Sie nichts anderes wählen.

## Starten {#iniciar-depuracao}

1. Klicken Sie im Explorer mit der rechten Maustaste auf die Funktion und wählen Sie **Debuggen...**.
2. Geben Sie die Argumente ein (oder **Standard verwenden**).
3. Wählen Sie **Im Einzelschritt starten** oder **Bis zum Haltepunkt starten**.

## Die Ausführung steuern {#controlar-depuracao}
<!-- covers: debugContinue, debugStep, debugStop -->

- **Fortsetzen** ({key:debugContinue}): bis zum nächsten Haltepunkt
- **Schritt** ({key:debugStep}): eine Anweisung
- **Stoppen und verwerfen** ({key:debugStop})
- **Anhalten**: unterbricht eine lange Ausführung

Setzen Sie Haltepunkte in den Zeilen. Der Bereich **Variablen** zeigt die aktuellen Werte und **Ergebnis** das, was die Routine zurückgibt. Zum Abschluss stoppen Sie, um alles rückgängig zu machen, oder verwenden **Änderungen behalten**, was eine Bestätigung verlangt.

## Einschränkungen {#limites-depuracao}

- Solange sie angehalten ist, hält die Debugsitzung Sperren.
- Aufgerufene Routinen werden nicht betreten.
- Nicht debuggt werden Routinen mit `SECURITY DEFINER` oder mit `COMMIT` bzw. `ROLLBACK`, Triggerfunktionen, andere Sprachen und Replikate.
- Die Berechtigung `TEMP` ist erforderlich. Ohne die Erweiterung `pldebugger` und einen Superuser läuft eine temporäre Kopie der Routine.
- Externe Aktionen (etwa Sequenzen) werden möglicherweise nicht rückgängig gemacht; der Bildschirm weist darauf hin, wenn er es bemerkt.
- In der Produktion wird eine Bestätigung verlangt; schreibgeschützte Verbindungen debuggen nicht.

# SQL-Editor {#editor-sql}

Im SQL-Editor schreiben Sie Befehle und führen sie in einer Sitzung aus. Er bietet Syntaxhervorhebung, mehrere Tabs und die Ergebnisse unter dem Text.

![Der SQL-Editor mit einem Ergebnis](shot:editor-results)

## Einen Editor öffnen {#abrir-editor}
<!-- covers: newScript -->

Verwenden Sie **SQL-Editor** › **Neuer SQL-Editor** ({key:newScript}), die Schaltfläche **+** neben den Tabs oder den Eintrag **SQL-Editor** im Menü der Verbindung. Ohne offene Verbindung führt die Anwendung zur Liste der Verbindungen.

## Befehle ausführen {#executar}
<!-- covers: execute, executeScript, executeNewResult, cancelExecution -->

Beispiel mit der Demodatenbank:

```sql
SELECT k.name, k.stadt, b.datum, b.summe
  FROM kunden k
  JOIN bestellungen b ON b.kunde_id = k.id
 ORDER BY b.summe DESC;
```

- **Ausführen** ({key:execute}) führt die Auswahl aus oder, ohne Auswahl, die Anweisung, in der der Cursor steht.
- **Skript ausführen** ({key:executeScript}) führt die Auswahl oder den gesamten Text aus.
- Im Kontextmenü des Editors öffnet **Ausführen** › **SQL-Abfrage in neuem Tab** ({key:executeNewResult}) das Ergebnis in einem separaten Ergebnis und behält die vorherigen bei.
- **Ausführung abbrechen** ({key:cancelExecution}) unterbricht den laufenden Befehl.

Die Anweisungen eines Skripts laufen nacheinander in derselben Sitzung. Die Ausführung stoppt beim ersten Fehler und öffnet nicht von selbst eine Transaktion. Jede Anweisung erzeugt ein Ergebnis (**Ergebnis 1**, **Ergebnis 2**...) oder eine Anzahl betroffener Zeilen. Jedes Ergebnis zeigt höchstens die ersten Zeilen und weist darauf hin, wenn es mehr gibt.

Eine Sitzung führt immer nur einen Vorgang gleichzeitig aus: Während ein Tab etwas ausführt, können die anderen nichts ausführen.

Befehle, die Daten in der Produktion ändern oder etwas löschen, verlangen vorher eine Bestätigung. Siehe [Bestätigungen](#confirmacoes).

## Tabs und Dateien {#abas-arquivos}
<!-- covers: openScript, save, saveAs, closeEditorTab, nextTab, previousTab -->

Jeder Tab hat eigenen Text, eigene Datei, Ergebnisse und Status.

- **Skript öffnen…** ({key:openScript}) öffnet eine `.sql`-Datei.
- **Speichern** ({key:save}) und **Speichern unter…** ({key:saveAs}) speichern den Text.
- **Tab schließen** im Editor ({key:closeEditorTab}); bei Änderungen fragt die Anwendung, ob sie gespeichert oder verworfen werden sollen.
- **Nächster Editor-Tab** ({key:nextTab}) und **Vorheriger Editor-Tab** ({key:previousTab}).

Dateien werden in UTF-8 gelesen und geschrieben, wobei BOM und Zeilenumbrüche erhalten bleiben. Eine Datei, die kein gültiges UTF-8 ist, wird mit einem Hinweis als Latin-1 gelesen und so gespeichert.

## Kontextmenü des Editors {#menu-editor}
<!-- covers: renameScript, revertScript, importScript, exportScript -->

Klicken Sie mit der rechten Maustaste in den Text. Das Menü enthält **Ausführen**, **Plan erklären**, **Datei**, **Format** und **SQL-Assistent** sowie Ausschneiden, Kopieren, Einfügen und **Alles auswählen**.

Im Untermenü **Datei**:

- **SQL-Skript umbenennen** ({key:renameScript})
- **Zurücksetzen**: verwirft die Änderungen und kehrt nach Bestätigung zum gespeicherten Text zurück
- **SQL-Skript importieren** ({key:importScript})
- **SQL-Skript exportieren**

## Den Text formatieren {#formatar}
<!-- covers: formatSql, upperCase, lowerCase, removeSpaces, trimStart, trimEnd, commentLines, uncommentLines, editorSelectAll -->

Im Untermenü **Format** (gilt für die Auswahl):

- **SQL formatieren** ({key:formatSql}): ordnet Wörter und Leerzeichen
- **In Großbuchstaben** ({key:upperCase}) und **In Kleinbuchstaben** ({key:lowerCase})
- **Leerzeichen entfernen**, **Führende Leerzeichen entfernen** und **Nachgestellte Leerzeichen entfernen**
- **Zeile auskommentieren** und **Kommentar in SQL umwandeln**

**Alles auswählen** ({key:editorSelectAll}) markiert den gesamten Text.

## Suchen und Ersetzen {#localizar}
<!-- covers: find, findNext, findPrevious -->

{key:find} öffnet den Suchbereich. {key:findNext} springt zum nächsten und {key:findPrevious} zum vorherigen Treffer. Im Bereich können Sie **Groß-/Kleinschreibung beachten**, **Nur ganze Wörter**, **Reguläre Ausdrücke verwenden** und ersetzen.

## Mehrere Cursor und Spaltenauswahl {#cursores}
<!-- covers: addNextOccurrence, selectAllOccurrences, addCursorClick, columnSelection -->

- **Nächstes Vorkommen auswählen** ({key:addNextOccurrence}) des markierten Wortes.
- **Alle Vorkommen auswählen** ({key:selectAllOccurrences}).
- {key:addCursorClick} fügt einen Cursor hinzu; Esc kehrt zu einem einzigen zurück.
- **Spaltenauswahl** ({key:columnSelection}) oder Ziehen mit der Maus bei gedrückter Alt-Taste.

## Autovervollständigung {#autocompletar}
<!-- covers: complete -->

Drücken Sie {key:complete}, um Vorschläge zu sehen: Wörter des Dialekts, Tabellen und nach `tabelle.` Spalten. Innerhalb von Zeichenfolgen in Anführungszeichen oder Kommentaren gibt es keine Vorschläge.

## Codevorlagen {#modelos-codigo}
<!-- covers: codeSnippets -->

Eine Codevorlage schreibt aus einer Abkürzung einen fertigen Befehl. Geben Sie die Abkürzung ein und drücken Sie Tab, oder verwenden Sie den Vorschlag. Die mitgelieferten sind: `sel`, `selw`, `cnt`, `grp`, `jn`, `lj`, `ins`, `upd`, `del` und `ct`. Die Felder der Vorlage durchlaufen Sie mit Tab. Die Vorlage schreibt nur Text, sie führt nie etwas aus.

![Das Fenster der Codevorlagen](shot:snippets)

Öffnen Sie das Fenster über **SQL-Editor** › **Codevorlagen...** (auch in den Einstellungen). Dort stehen **Neu**, **Duplizieren**, **Speichern**, **Löschen**, **Importieren...** und **Exportieren...** (JSON-Datei) zur Verfügung. Im Feld **Befehl** verwenden Sie `${name}` für ein Feld und `${cursor}` für die Endposition. Die mitgelieferten Vorlagen können deaktiviert (**Im Editor anbieten**) oder dupliziert, aber nicht geändert werden. Speichern Sie darin keine Passwörter: Der Text bleibt unverschlüsselt.

## Parameter und Variablen {#parametros}

Ein Skript kann beim Ausführen nach Werten fragen:

```sql
SELECT * FROM bestellungen WHERE kunde_id = :kunde AND summe > :minimum;
SELECT * FROM ${tabelle};
```

`:name` ist ein Parameter, der getrennt vom SQL gesendet wird. `${name}` ist ein Textstück, das vor der Ausführung in das SQL geschrieben wird, ohne Schutz vor Injection. Das Fenster **Skriptwerte** fragt die Werte ab, zeigt unter **Auszuführendes SQL** den fertigen Text und speichert nichts: Die Werte bleiben nur im Arbeitsspeicher. ODBC-Verbindungen akzeptieren `:name` nicht.

## Entwürfe und große Dokumente {#rascunhos}

Im Verlaufsmodus **Vollständiger Text** speichert die Anwendung die Tabs jeder Verbindung und stellt sie wieder her, wenn Sie die Sitzung erneut öffnen. Texte mit Passwörtern werden nicht gespeichert.

Sehr große Dokumente werden mit einem Hinweis ohne Syntaxhervorhebung geöffnet. Eine riesige Zeile macht den Editor schreibgeschützt; die Schaltfläche **In Zeilen umbrechen** hilft.

## UUID erzeugen {#uuid}
<!-- covers: generateUuid -->

**Extras** › **UUID erzeugen** ({key:generateUuid}) schreibt eine Kennung in das Feld, den Editor oder die Zelle, in der Sie gerade waren; gibt es kein Ziel, wird sie in die Zwischenablage kopiert.

## Zwischen den Bereichen wechseln {#regioes}
<!-- covers: nextRegion, previousRegion -->

{key:nextRegion} bewegt den Fokus vom Explorer zum Editor und zu den Ergebnissen; {key:previousRegion} geht zurück. Das ist nützlich, wenn Sie mit der Tastatur arbeiten.

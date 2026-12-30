# Importieren und Exportieren {#importar-exportar}

Sie bringen Daten aus einer Tabelle oder Abfrage in eine Datei und eine Datei in eine Tabelle. Das funktioniert bei relationalen Datenbanken (ODBC kann nur exportieren).

## Exportieren {#exportar}

Es gibt drei Wege: **Daten exportieren** in der Fußzeile der Tabellenansicht, **Daten exportieren...** im Menü der Zelle oder im Menü der Tabelle.

![Der Datenexport](shot:export-panel)

1. Passen Sie bei Bedarf die **Exportoptionen** an.
2. Klicken Sie auf **Daten exportieren** und wählen Sie Namen und Format der Datei.
3. Verfolgen Sie den Fortschritt; **Abbrechen** unterbricht ihn.

Die Formate sind **CSV**, **TSV**, **JSON**, **JSON Lines** (ein Objekt je Zeile), **Excel (XLSX)** und **SQL-Skript (INSERT)**.

Die Optionen sind **Kopfzeile** (Spaltennamen), **UTF-8-BOM (Excel)** und **Formeln schützen** (verhindert, dass Texte in einer Tabellenkalkulation zu Formeln werden).

Der Export liest die gesamte Tabelle (mit dem Filter und der Sortierung der Tabellenansicht), nicht nur die Seite. Beim Exportieren des Ergebnisses einer Abfrage wird der Befehl erneut ausgeführt. XLSX ist auf 1.048.575 Zeilen begrenzt, und die Anwendung weist darauf hin, wenn sie Werte abschneidet oder umwandelt.

## Importieren {#importar}

Verwenden Sie **Daten importieren...** im Menü einer Tabelle, des Ordners **Tabellen** oder der Verbindung. Der Assistent **Datenübertragung** wird geöffnet.

![Der Importassistent](shot:import-panel)

1. **Importquelle**: Wählen Sie das **Quellformat**: CSV, TSV, XLSX, JSON oder JSONL.
2. **Eingabedatei**: Wählen Sie die Datei. Stellen Sie **Die erste Zeile ist die Kopfzeile**, **Latin-1-Kodierung (statt UTF-8)** und das Trennzeichen ein.
3. **Tabellenzuordnung**: Wählen Sie **Vorhandene Tabelle** oder **Neue Tabelle** und verknüpfen Sie jede Spalte der Tabelle mit einer Spalte der Datei. Prüfen Sie bei einer neuen Tabelle die vorgeschlagenen Typen und den Primärschlüssel.
4. **Einstellungen zum Laden der Daten**: Wählen Sie bei XLSX das **Tabellenblatt**; aktivieren Sie bei Bedarf **Ein leeres Feld in einer Textspalte wird zu NULL**.
5. **Bestätigung**: Prüfen Sie die Zusammenfassung und klicken Sie auf **Importieren**.

Mit **Weiter** und **Zurück** wechseln Sie zwischen den Schritten.

Gültige Zeilen werden eingefügt und bleiben in der Datenbank, auch wenn andere fehlschlagen. Wird dieselbe Datei erneut importiert, können Zeilen doppelt vorkommen. Am Ende zeigt die Anwendung, wie viele Zeilen eingefügt wurden und welche nicht, und Sie können den Bericht als TXT, CSV oder XLSX speichern.

Zum Üben exportieren Sie die Tabelle `produkte` als CSV und importieren sie in eine neue Tabelle namens `produkte_kopie`.

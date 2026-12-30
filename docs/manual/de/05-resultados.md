# Ergebnisse und Tabellenansicht {#resultados}

Die Ergebnisse erscheinen unter dem Editor und auch, wenn Sie bei einer Tabelle **Daten öffnen** verwenden. Die Zeile des Ergebnisses zeigt den Befehl, der es erzeugt hat.

## Drei Ansichten {#visoes}

Die Tabs links wechseln zwischen:

- **Tabelle**: Zeilen und Spalten
- **Text**: das Ergebnis als Text
- **Datensatz**: eine Zeile nach der anderen, Feld für Feld (schreibgeschützt)

Die Tabellenansicht zeigt die Zeilennummer und ein Symbol für den Typ jeder Spalte.

## Navigieren und kopieren {#navegar-grade}
<!-- covers: refreshResult -->

In der Fußzeile finden Sie **Aktualisieren** ({key:refreshResult}), **Erste Zeile**, **Vorherige Zeile**, **Nächste Zeile**, **Letzte Zeile**, **Daten exportieren** und die **Größe der Ergebnismenge** (standardmäßig 200). Bei einer geöffneten Tabelle liest **Nächste Zeile** am Ende der Seite die folgende Seite.

Zum Kopieren markieren Sie die Zelle oder mehrere Zeilen und drücken Ctrl+C.

Das Kontextmenü einer Zelle bietet **Kopieren**, **Einfügen**, **Filtern**, **Filter löschen**, **Sortieren** (**Aufsteigend** oder **Absteigend**), **Bearbeiten**, **Wert speichern unter...**, **Daten exportieren...**, **Gruppieren und berechnen...**, **Karte**, **Diagramm...** und **Aktualisieren**.

## Die Daten einer Tabelle öffnen {#abrir-dados}

![Die Daten einer Tabelle](shot:table-data)

**Daten öffnen** (oder ein Doppelklick auf die Tabelle) zeigt eine Seite mit Zeilen. Sortieren Sie durch Klick auf die Spaltenüberschrift: Die Sortierung erfolgt in der Datenbank über die gesamte Tabelle. Ohne Primärschlüssel und Sortierung kann sich die Reihenfolge zwischen den Seiten ändern.

Schlägt das Lesen fehl, zeigt der Bereich den Grund und die Schaltfläche **Erneut versuchen**.

## Filtern und sortieren {#filtros}

Mit **Filter anpassen** öffnen Sie das Fenster **Sortierung und Filter des Ergebnisses**.

![Das Filterfenster](shot:table-filter)

Für jede Spalte legen Sie **Sichtbar**, **Fixiert** (scrollt nicht seitwärts), **Sortierung** (**Aufsteigend** oder **Absteigend**), **Kriterium** und **Wert** fest. Es gibt ein Feld **Spalte nach Name suchen**. Die Kriterien sind: **ist gleich**, **ist ungleich**, **enthält**, **beginnt mit**, **kleiner als**, **kleiner oder gleich**, **größer als**, **größer oder gleich**, **ist null** und **ist nicht null**. Klicken Sie auf **Anwenden**.

Bei einer geöffneten Tabelle gilt der Filter in der Datenbank für die gesamte Tabelle. Bei einem Ergebnis des Editors gilt er nur für die bereits geladenen Zeilen und führt den Befehl nicht erneut aus. Das Fenster gibt an, welcher Fall vorliegt.

**Alle Filter entfernen** kehrt zum Ausgangszustand zurück.

## Bereich Wert {#painel-valor}
<!-- covers: saveValue -->

Rechts befindet sich der Bereich **Wert** mit dem Inhalt der markierten Zelle. Er erkennt und zeigt **Text**, **JSON**, **XML**, **Hexadezimal**, **Bild** (mit **Vergrößern**, **Verkleinern** und **Einpassen**) und **Dokument**. Dokumente wie PDF und Office werden nicht angezeigt: Speichern Sie sie und öffnen Sie sie in einem anderen Programm.

Die Schaltfläche **Wert speichern unter...** schreibt den Inhalt in eine Datei. Sehr große Bilder (über 20 MB oder 50 Megapixel) können nur gespeichert werden. Für teilweise gelesene Werte verwenden Sie **Ganzen Wert laden** (bis 16 MiB). Bei bearbeitbaren Binärspalten gibt es **Durch den Inhalt einer Datei ersetzen…**.

## Gruppieren und berechnen {#agrupar}
<!-- covers: gridGroup -->

**Gruppieren und berechnen...** (in der Fußzeile oder im Menü der Zelle) summiert Daten und fasst sie zusammen, ohne dass Sie SQL schreiben.

1. Wählen Sie unter **Berechnen über** die geladenen Zeilen, die markierten, die **Ganze Tabelle** oder die **Ganze Abfrage (wird erneut ausgeführt)**.
2. Markieren Sie unter **Gruppieren nach** die Spalten.
3. Wählen Sie die **Berechnungen**: **Anzahl**, **Unterschiedliche**, **Nullwerte**, **Summe**, **Durchschnitt**, **Minimum** und **Maximum**.
4. Klicken Sie auf **Berechnen**. Das Ergebnis wird in einem neuen Tab geöffnet.

Um die Summe je Stadt zu erfahren, öffnen Sie `vw_bestellungen_je_kunde`, gruppieren nach `stadt` und summieren `summe`. Der Bildschirm weist darauf hin, wenn das Ergebnis abgeschnitten oder angenähert ist.

## Diagramme {#graficos}
<!-- covers: gridChart -->

Die Ansicht **Diagramm** (oder **Diagramm...** im Menü) zeichnet die geladenen Zeilen. Wählen Sie den **Diagrammtyp** (**Balken**, **Linien**, **Streudiagramm** oder **Kreis**), die **Kategorien (X-Achse)** und die **Werte (Reihen)**. Die **Tabelle zum Diagramm** dient zum Ablesen der Zahlen, und es gibt **PNG speichern...**.

![Ein Balkendiagramm](shot:chart)

Das Kreisdiagramm verwendet nur eine Reihe und akzeptiert keine negativen Werte; das Streudiagramm verlangt Zahlen auf der X-Achse.

## Karte {#mapa}
<!-- covers: gridMap -->

Hat das Ergebnis eine räumliche Spalte oder Spalten mit Breiten- und Längengrad, zeichnet die Ansicht **Karte** die Punkte und Formen. Die Karte funktioniert ohne Internet, mit Umrissen von Natural Earth, und erlaubt **PNG speichern**. Unter **Ebene** wählen Sie **Längen- und Breitengrad** oder **Ebene Fläche**. Es gibt eine Grenze für die Anzahl und Komplexität der Formen, die auf dem Bildschirm angegeben wird.

Räumliche Spalten sind schreibgeschützt. DuckDB, Oracle, Db2 und Firebird zeichnen keine Geometrien.

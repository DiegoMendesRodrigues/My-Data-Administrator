# Datenbank durchsuchen und Daten erzeugen {#busca-gerador}

Zwei Werkzeuge für relationale Datenbanken (die Suche auch für MongoDB).

## Datenbank durchsuchen {#buscar}
<!-- covers: searchDatabase -->

**Extras** › **Datenbank durchsuchen...** (oder das Menü der Verbindung oder der Datenbank) sucht in der gesamten Datenbank. Die Suche verwendet eine eigene Sitzung, liest nur und speichert weder den Suchbegriff noch die Fundstellen.

![Die Suche in der Datenbank](shot:search)

Tab **Objekte**: Geben Sie den **Suchtext** ein und klicken Sie auf **Suchen**. Durchsucht werden die Namen von Tabellen, Spalten, Views, Routinen, Indizes und Triggern; aktivieren Sie **Auch den Text der Definitionen durchsuchen**, um den Inhalt mit einzubeziehen. Doppelklick oder Enter findet das Objekt im Explorer.

Tab **Daten**: sucht den Text in den Zeilen. Wählen Sie das **Schema**, aktivieren Sie bei Bedarf das Einbeziehen von Zahlen, Datumswerten und UUIDs, klicken Sie auf **Anzeigen, was gelesen wird** und dann auf **Suche starten**. Ein Doppelklick öffnet die Tabelle, gefiltert nach der gefundenen Spalte.

Beispiel: Die Suche nach `Nordwind` auf dem Tab Daten der Demodatenbank findet den Kunden Buchhandlung Nordwind.

Die Suche unterscheidet nicht zwischen Groß- und Kleinschreibung. Es gibt Grenzen (je Tabelle, insgesamt und zeitlich); was ausgelassen wurde, erscheint unter **Nicht durchsucht**. In der Produktion liest die Suche ganze Tabellen und kann den Server belasten. In MongoDB werden nur die Felder einer Stichprobe durchsucht.

## Testdaten erzeugen {#gerador}
<!-- covers: generateData -->

**Testdaten erzeugen...** (Menü **Extras** oder Menü der Tabelle) fügt erfundene Zeilen ein, die für Tests nützlich sind. Es wird nur eingefügt, nie geändert oder gelöscht.

![Der Testdatengenerator](shot:data-generator)

1. **Tabellen und Anzahl**: Legen Sie die **Zeilen** und den **Startwert** fest (derselbe Startwert erzeugt dieselben Daten). Referenzierte Tabellen werden automatisch einbezogen.
2. **Generatoren**: Wählen Sie für jede Spalte Name, E-Mail, Stadt, Postleitzahl (CEP), Zahl, Datum, Werteliste, **Auslassen** und andere; legen Sie den Anteil **Nullwerte (%)** fest.
3. **Vorschau**: Es wird nichts geschrieben.
4. **Bestätigung**: Klicken Sie auf **Zeilen schreiben** oder **Nicht schreiben**.
5. **Bericht**: kann gespeichert werden.

Verwenden Sie **Weiter**, **Zurück** und **Schließen**. Die erzeugten CPF- und CNPJ-Nummern (brasilianische Steuernummern) sind absichtlich ungültig; Telefonnummern können wirklich existieren. `CHECK`-Einschränkungen werden nicht ausgewertet, und die Datenbank kann Zeilen ablehnen. Schreibgeschützte Verbindungen schreiben nicht, und in der Produktion ist die Warnung deutlich. Ein späteres Rückgängigmachen ist nicht möglich.

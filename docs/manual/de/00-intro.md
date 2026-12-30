# Willkommen bei My Data Administrator {#introducao}

My Data Administrator ist eine Desktopanwendung für die Arbeit mit Datenbanken. Damit verbinden Sie sich mit einer Datenbank, erkunden die Tabellen, schreiben SQL-Befehle und führen sie aus, ändern Daten, importieren und exportieren Dateien, zeichnen das Diagramm der Tabellen, überwachen den Server und vieles mehr.

Die Anwendung ist quelloffen (Lizenz Apache 2.0) und läuft unter Windows 11 und Linux (Debian, MX Linux, Ubuntu, Linux Mint, Pop!_OS, Zorin OS und Fedora). Sie arbeitet ausschließlich auf Ihrem Computer: Es gibt weder einen zentralen Server noch ein verpflichtendes Konto.

Dieses Handbuch richtet sich an alle, die die Anwendung noch nie verwendet haben.

## Das Fenster des Handbuchs {#janela-manual}
<!-- covers: userManual -->

Öffnen Sie das Handbuch über **Hilfe** › **Benutzerhandbuch** ({key:userManual}). Es erscheint in einem eigenen Fenster in der Sprache der Oberfläche.

- Links listet **Inhalt** Kapitel und Abschnitte auf. Klicken Sie auf einen Eintrag, um dorthin zu gelangen.
- Das Feld **Im Handbuch suchen (Ctrl+F)** unten durchsucht das gesamte Handbuch, ohne zwischen Groß- und Kleinschreibung oder Akzenten zu unterscheiden. Mit **Zurück** und **Weiter** (oder F3) springen Sie von Fundstelle zu Fundstelle.
- Als Verknüpfung hervorgehobene Texte führen zu einem anderen Abschnitt.
- **Schließen** schließt das Fenster.

## So lesen Sie dieses Handbuch {#como-ler}

- Namen von Menüs, Schaltflächen und Optionen sind fett gedruckt, zum Beispiel **Datei** › **Einstellungen**.
- Die angezeigten Tasten sind die in Ihrer Anwendung eingestellten. Wenn Sie eine Tastenkombination ändern, zeigt das Handbuch die neue Taste.
- Die Beispiele verwenden eine SQLite-Demodatenbank, die weiter unten beschrieben wird.
- Nicht jede Funktion gibt es in jeder Datenbank. Was Ihre Datenbank nicht anbietet, ist deaktiviert, ausgeblendet oder wird auf dem Bildschirm erläutert. Der [Anhang](#apendice) fasst zusammen, was jede Datenbank erlaubt.

## Erste Schritte {#primeiros-passos}

1. Öffnen Sie die Anwendung. Das Fenster öffnet sich maximiert, mit leerem mittlerem Bereich.
2. Erstellen Sie eine Verbindung über **Datenbank** › **Neue Verbindung…**. Siehe [Verbindungen](#conexoes).
3. Erweitern Sie links im Bereich **Verbindungen** die Verbindung, um die Objekte der Datenbank zu sehen.
4. Öffnen Sie einen SQL-Editor und führen Sie einen Befehl aus. Siehe [SQL-Editor](#editor-sql).

## Die Demodatenbank {#banco-demo}

Die Beispiele verwenden eine kleine Datenbank eines erfundenen Ladens mit diesen Tabellen:

- `kunden` (id, name, stadt, erstellt_am)
- `produkte` (id, name, preis, bestand)
- `bestellungen` (id, kunde_id, datum, summe)
- `bestellpositionen` (bestellung_id, produkt_id, menge, preis)

Außerdem gibt es die View `vw_bestellungen_je_kunde` und zwei Indizes. Das vollständige Skript steht in der Datei `demo.sql`, die diesem Handbuch beiliegt.

So erstellen Sie die Datenbank:

1. Wählen Sie **Datenbank** › **Neue SQLite-Datenbank…** und legen Sie fest, wo die Datei gespeichert werden soll.
2. Speichern Sie die Verbindung, die die Anwendung für die neue Datenbank öffnet, unter einem beliebigen Namen (zum Beispiel Laden).
3. Öffnen Sie in dieser Verbindung einen SQL-Editor, fügen Sie den Inhalt von `demo.sql` ein und führen Sie das ganze Skript mit {key:executeScript} aus.
4. Aktualisieren Sie den Baum, um die Tabellen zu sehen.

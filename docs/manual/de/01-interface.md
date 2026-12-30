# Das Anwendungsfenster {#interface}

![Das Hauptfenster](shot:main-window)

Das Fenster besteht von oben nach unten aus der Menüleiste, der Hauptsymbolleiste, dem Navigationsbereich links, dem mittleren Bereich mit Tabs, der Kontextleiste und der Statusleiste.

## Menüs {#menus}

Es gibt folgende Menüs:

- **Datei**: Verbindungen und Skripte, speichern, Tab schließen, aktualisieren, Einstellungen und beenden.
- **Projekt**: Projekte, Favoriten, Lesezeichen, Git und GitHub.
- **Datenbank**: Verbindungen erstellen, bearbeiten, verbinden, Sitzungen anzeigen und trennen.
- **SQL-Editor**: Codevorlagen, ausführen, Plan erklären, Transaktionen und Editor-Tabs.
- **Extras**: Warnungen, Audit, Sicherung, Vergleich, Abfragen, Verlauf, KI, Modell, Überwachung, Suche, Übertragung, Datenerzeugung und UUID.
- **Bearbeiten**: rückgängig, wiederholen, ausschneiden, kopieren, einfügen und alles auswählen.
- **Navigieren**: zurück, vorwärts und **Gehe zu** einer beliebigen Seite.
- **Fenster**: Teile des Fensters ein- oder ausblenden und Vollbild.
- **Hilfe**: Handbuch, Tastenkombinationen, Suche nach Updates und Info.

> Im Menü **Datei** sind die Einträge **Daten importieren…** und **Daten exportieren…** noch deaktiviert, ebenso **Hilfe** › **Nach Updates suchen**. Zum Importieren und Exportieren verwenden Sie die Menüs des Baums und die Ergebnistabelle (siehe [Importieren und Exportieren](#importar-exportar)).

## Symbolleiste und Statusleisten {#barras}

Die Hauptsymbolleiste enthält Schaltflächen mit QuickInfo für die häufigsten Aktionen: **Neue Verbindung…**, **Verbinden…**, **Neuer SQL-Editor**, **Skript öffnen…**, **Speichern**, **Ausführen**, **Ausführung abbrechen**, **Zurück**, **Vorwärts**, **Aktualisieren**, Verknüpfungen zu einigen Seiten und **Einstellungen**.

Die Kontextleiste zeigt die aktive Sitzung und ein farbiges Etikett mit der Umgebung der Verbindung (zum Beispiel Grün für Entwicklung und Rot für Produktion). Während ein Befehl läuft, zeigt sie einen Fortschrittsbalken.

Die Statusleiste zeigt den Zustand (**Bereit** oder **Kein aktiver Editor**), Zeile und Spalte des Cursors, die Größe der Auswahl, ob die Verbindung **Beschreibbar** oder **Schreibgeschützt** ist, den Datenbanktyp und die Kodierung der Datei. Wenn Warnungen ausgelöst sind, weist sie auch darauf hin (siehe [Warnungen](#alertas)).

## Navigationsbereich {#painel-navegacao}

Der Bereich links hat die Tabs **Verbindungen** und **Projekt**. Ziehen Sie die Trennlinie, um die Breite zu ändern. Die Pfeilschaltfläche im Bereich blendet ihn aus (**Verbindungsbereich ausblenden**), und der Pfeil am Rand holt ihn zurück (**Verbindungsbereich einblenden**).

## Tabs und Navigation {#navegacao}
<!-- covers: back, forward, closePage, refresh -->

Jede Seite (der Editor einer Sitzung, der Verlauf, die Sicherung und so weiter) wird als Tab im mittleren Bereich geöffnet. Ein Tab, in dem Sie weder geklickt noch getippt haben, schließt sich von selbst, wenn ein anderer geöffnet wird. Sitzungen schließen sich nie von selbst.

- **Navigieren** › **Zurück** ({key:back}) und **Vorwärts** ({key:forward}) blättern durch den Seitenverlauf.
- **Navigieren** › **Gehe zu** listet alle Seiten auf.
- **Datei** › **Tab schließen** schließt den aktuellen Tab. Das × im Titel des Tabs bewirkt dasselbe.
- **Datei** › **Aktualisieren** liest den Inhalt der aktuellen Seite neu ein.

## Fenster {#janela}
<!-- covers: showNavigator, showToolbar, showStatusBar, fullScreen, exit -->

Im Menü **Fenster** aktivieren oder deaktivieren Sie **Navigationsbereich**, **Symbolleisten** und **Statusleiste** und schalten den **Vollbild**-Modus ein ({key:fullScreen}). Die Wahl wird gespeichert und gilt beim nächsten Start.

Zum Beenden der Anwendung wählen Sie **Datei** › **Beenden** ({key:exit}).

## Bearbeiten {#editar}
<!-- covers: undo, redo, cut, copy, paste, selectAll -->

Die Einträge im Menü **Bearbeiten** wirken auf den SQL-Editor oder das gerade verwendete Textfeld:

- **Rückgängig** ({key:undo}) und **Wiederholen** ({key:redo}).
- **Ausschneiden** ({key:cut}), **Kopieren** ({key:copy}) und **Einfügen** ({key:paste}).
- **Alles auswählen** ({key:selectAll}).

Diese Tasten sind fest und können nicht geändert werden.

## Meldungen und Fortschritt {#mensagens}

Das Ergebnis einer Aktion (gespeichert, gelöscht, exportiert, fehlgeschlagen) erscheint in einem Fenster mit einem Symbol. Formularprüfungen, Zeilenzahlen und Fortschritt bleiben auf der Seite selbst. Lange Vorgänge zeigen einen Fortschrittsbalken, oft mit einer Schaltfläche zum Abbrechen.

## Über die Anwendung {#sobre}
<!-- covers: about -->

**Hilfe** › **Info** zeigt die Version, den Entwickler, die Lizenz (**Lizenz lesen**) und Links zur Website und zu GitHub.

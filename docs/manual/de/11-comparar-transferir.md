# Vergleichen, synchronisieren und übertragen {#comparar-transferir}

Diese Masken bringen Struktur und Daten von einer Datenbank in eine andere. Sie gelten für relationale Datenbanken, und jede zeigt, was sie tun wird, bevor sie handelt.

## Strukturen vergleichen {#comparar-estrutura}
<!-- covers: pageCompare -->

**Extras** › **Vergleichen**, Tab **Struktur** (oder **Vergleichen/Migrieren** im Menü der Verbindung).

![Der Schemavergleich](shot:compare-schema)

1. Wählen Sie unter **Gewünschte Struktur** eine offene Verbindung oder **Modell öffnen…**.
2. Wählen Sie unter **Aktuelle Struktur** die Verbindung, die aktualisiert werden soll.
3. Aktivieren Sie bei Bedarf **Tabellen behalten, die nur in der aktuellen Struktur vorhanden sind**.
4. Klicken Sie auf **Vergleichen**.

Das Ergebnis trennt **Unterschiede**, **Inkompatibilitäten** und **Nicht überprüfbar**, kennzeichnet, was **Destruktiv** ist, und zeigt den Abschnitt **Vorgeschlagenes Skript (Vorschau)**. Sie können **Exportieren…** verwenden.

Zum Anwenden klicken Sie auf **Auf die aktuelle Verbindung anwenden…**, prüfen die Zusammenfassung und verwenden **Bestätigen und ausführen**. Hat sich die Datenbank seit dem Vergleich geändert, müssen Sie erneut vergleichen. Wo es Transaktionen für Strukturänderungen gibt, macht ein Fehler alles rückgängig; in MySQL, MariaDB und anderen bleiben die vorherigen Schritte angewendet, und die Anwendung weist darauf hin. Schreibgeschützte Verbindungen sind blockiert. Der **Synchronisierungsverlauf** listet die Anwendungen auf. Db2 und Aurora DSQL wenden keine Synchronisierungsskripte an.

**Daten kopieren** bringt die Zeilen in leere Tabellen des Ziels; die Option **Daten des Ziels ersetzen** löscht die vorhandenen Daten, nachdem angezeigt wurde, was gelöscht wird, und nach Bestätigung.

## Daten vergleichen {#comparar-dados}

Verwenden Sie den Tab **Daten** der Seite **Vergleichen** oder **Daten vergleichen mit...** im Menü der Tabelle.

1. Wählen Sie Quelle, Ziel und die Tabellen.
2. Wählen Sie den **Schlüssel** und ignorieren Sie bei Bedarf Spalten oder aktivieren Sie **Nachgestellte Leerzeichen ignorieren**, **Leerer Text entspricht NULL**, **Datumsgenauigkeit** und **Nachkommastellen**.
3. Klicken Sie auf **Daten vergleichen**. Das Ergebnis zeigt **Gleich**, **Unterschiedlich**, **Nur in der Quelle** und **Nur im Ziel** und kann als Bericht gespeichert werden.

Um das Ziel anzugleichen, aktivieren Sie unter **Ziel synchronisieren** die Optionen **Einfügen, was nur in der Quelle vorhanden ist**, **Unterschiedliche Zeilen aktualisieren** und/oder **Löschen, was nur im Ziel vorhanden ist** (anfangs deaktiviert) und klicken Sie auf **Synchronisieren**. Alles läuft in einer Transaktion. Die Tabelle braucht einen Primärschlüssel oder einen eindeutigen Schlüssel ohne Nullwerte, und es gibt Größengrenzen (Millionen von Zeilen und 100.000 Änderungen).

## Eine Tabelle übertragen {#transferir}
<!-- covers: pageTransfer -->

**Extras** › **Übertragen** kopiert die Zeilen einer Tabelle in eine andere, in einer anderen Datenbank.

![Die Übertragung von Tabellen](shot:transfer)

1. Öffnen Sie beide Verbindungen.
2. Wählen Sie im Modus **Eine Tabelle** die **Quelle**, das **Ziel**, die **Quelltabelle** und die **Zieltabelle**. Die Zieltabelle muss vorhanden sein.
3. Klicken Sie auf **Analysieren** und prüfen Sie Zeilen und Spalten.
4. Hat das Ziel bereits Zeilen, wählen Sie, ob vorhandene übersprungen, das Ziel vorher geleert oder alle kopiert werden sollen.
5. Klicken Sie auf **Bestätigen und kopieren**.

Wo es Transaktionen gibt, macht ein Fehler alles rückgängig. Ohne Transaktion weist die Anwendung darauf hin, dass die bereits geschriebenen Zeilen bleiben.

## Mehrere Tabellen übertragen {#transferir-lote}

Im Modus **Mehrere Tabellen** (oder über **Tabellen übertragen...** im Menü der Tabelle oder des Ordners) markieren Sie die **Tabellen der Quelle**, wählen für jede die Aktion (**Automatisch**, **Erstellen**, **Vorhandene leere verwenden** oder **Ignorieren**) und analysieren. Die Anwendung zeigt den Lösungsplan (was angepasst oder nicht neu erstellt wird) und die Liste **Auszuführende Befehle**. Sie bestätigen einmal. Am Ende speichern Sie den Bericht (**TXT-Bericht speichern**, **CSV speichern** oder **XLSX speichern**).

Wird eine Übertragung unterbrochen, listet die Seite die Tabellen auf, die zurückgeblieben sein können; nichts wird von selbst gelöscht. Räumliche Spalten werden nicht kopiert.

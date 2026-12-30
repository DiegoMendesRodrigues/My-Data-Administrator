# Daten bearbeiten und Transaktionen {#edicao-dados}

Sie ändern Daten in der Tabellenansicht einer geöffneten Tabelle, ohne SQL zu schreiben. Ohne Ihre Anforderung wird nichts gespeichert.

## Wann die Tabellenansicht bearbeitbar ist {#quando-editar}

Die Zeile wird über den Primärschlüssel identifiziert oder, falls es keinen gibt, über einen eindeutigen Index ohne Nullwerte. Schreibgeschützt sind:

- Tabellen ohne Schlüssel
- Views
- Verbindungen, die als **Schreibgeschützt** markiert sind

Das Ergebnis eines im Editor eingegebenen `SELECT` wird nicht direkt bearbeitet: Öffnen Sie die Tabelle mit **Daten öffnen**.

## Eine Zelle ändern {#editar-celula}
<!-- covers: editCell -->

1. Doppelklicken Sie auf die Zelle, drücken Sie {key:editCell} oder verwenden Sie **Zelle bearbeiten**. Der Wert wird in den Bereich **Wert** übernommen.
2. Ändern Sie den Wert. Enter übernimmt, Esc macht rückgängig.
3. Klicken Sie in der Fußzeile auf **Speichern** (oder auf **Abbrechen**, um zu verwerfen).

**Auf NULL setzen** speichert leer. Zahlen und Datumswerte verwenden das ISO-Format, zum Beispiel `1234.50` und `2026-12-20T08:30:00`. Datumsangaben im Format Tag/Monat werden abgelehnt. Binärwerte bis 8 KiB werden hexadezimal bearbeitet.

Das Ändern einer Schlüsselspalte verlangt eine Bestätigung, weil dabei auch andere Tabellen geändert werden können (oder das Speichern abgelehnt werden kann).

## Zeilen hinzufügen, duplizieren und löschen {#linhas}

In der Fußzeile: **Zeile hinzufügen**, **Zeile duplizieren** und **Zeile löschen**. In einer neuen Zeile verwendet ein leeres Feld den Standardwert der Spalte.

![Das Formular einer Zeile](shot:row-edit)

Das Formular der Zeile hat **Änderungen speichern**, was sofort speichert (in der Produktion wird dennoch eine Bestätigung verlangt). Löschen öffnet ein Fenster mit der Rückfrage; nach der Bestätigung wird diese Zeile gelöscht.

## Mehrere Zellen einfügen {#colar-celulas}

Kopieren Sie einen Block aus einer Tabellenkalkulation, markieren Sie die erste Zelle und verwenden Sie **Einfügen** (oder Ctrl+V). Es gilt alles oder nichts: Kann eine Spalte nicht bearbeitet werden, wird nichts eingefügt. Die Zeilen kommen in die Liste **Ausstehende Änderungen**, damit Sie sie prüfen können.

Bei ausstehenden Änderungen sind Blättern, Sortieren, Filtern und Schließen gesperrt, bis Sie speichern oder verwerfen.

## So funktioniert das Speichern {#gravacao}

Beim Speichern schreibt die Anwendung alles in einer Transaktion. Jeder Befehl muss genau eine Zeile betreffen. Hat jemand anderes die Zeile geändert oder entfernt, nachdem Sie sie gelesen haben, wird nichts gespeichert: Aktualisieren Sie und wiederholen Sie die Änderung.

Bricht die Verbindung genau beim Speichern ab, weist die Anwendung darauf hin, dass das Ergebnis nicht bekannt sein kann. Prüfen Sie die Daten, bevor Sie es erneut versuchen.

## Manuelle Transaktion {#transacao}
<!-- covers: toggleAutoCommit, commitTransaction, rollbackTransaction -->

Standardmäßig ist **Auto-Commit** eingeschaltet: Jeder Befehl wird sofort festgeschrieben. So fassen Sie mehrere Befehle zusammen:

1. Schalten Sie **Auto-Commit** aus (in der Leiste des Editors oder über **SQL-Editor** › **Auto-Commit umschalten**).
2. Wählen Sie bei Bedarf die **Isolationsstufe** (Standard ist die des Servers).
3. Führen Sie Ihre Befehle aus.
4. Klicken Sie auf **Commit**, um zu speichern, oder auf **Rollback**, um zu verwerfen (auch unter **SQL-Editor** › **Transaktion bestätigen** und **Transaktion zurückrollen**).

```sql
UPDATE produkte SET bestand = bestand - 2 WHERE id = 3;
INSERT INTO bestellpositionen (bestellung_id, produkt_id, menge, preis) VALUES (20, 3, 2, 32.00);
```

Der Bildschirm zeigt, wie viele Änderungen offen sind und seit wann, weil die Transaktion Sperren auf dem Server halten kann. Beim Schließen der Sitzung wählen Sie **Commit und schließen** oder **Rollback und schließen**. Verwenden Sie bei ausgeschaltetem Auto-Commit die Schaltflächen und nicht ein eingegebenes `COMMIT`. Manche Server schreiben die Transaktion beim Ausführen bestimmter Befehle selbst fest (etwa bei Strukturbefehlen in MySQL); die Anwendung weist darauf hin.

Solange eine Transaktion offen ist, werden Aktionen abgelehnt, die außerhalb des Editors schreiben.

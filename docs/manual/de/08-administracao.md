# Verwaltung und Datenbankobjekte {#administracao}

Erstellen, ändern und löschen Sie Tabellen, Indizes und andere Objekte, ohne SQL zu schreiben. Jede Aktion zeigt den Befehl, bevor er läuft, und verlangt eine Bestätigung.

## Eine Tabelle erstellen {#tela-tabela}
<!-- covers: newTable -->

Wählen Sie im Kontextmenü des Ordners **Tabellen** den Eintrag **Neue Tabelle erstellen...** ({key:newTable}).

![Die Maske für eine neue Tabelle](shot:admin-create-table)

Oben stehen der **Tabellenname:**, die **Tabellenbeschreibung:** (nicht jede Datenbank speichert sie) und, falls vorhanden, der Typ. Die Tabs sind:

- **Spalten**: **Spaltenname**, **Datentyp**, **Länge**, **Nicht null**, **Automatisch hochzählen**, **Primärschlüssel**, **Standard** und **Beschreibung**
- **Schlüssel**: zusammengesetzte eindeutige Schlüssel und `CHECK`-Einschränkungen
- **Fremdschlüssel**: Spalten, **Zieltabelle**, Zielspalten, **Beim Löschen** und **Beim Aktualisieren**
- **Indizes**: Name, Spalten und **Eindeutig**
- **Referenzen**: Schlüssel anderer Tabellen, die auf diese verweisen
- **Trigger**: öffnet eine Vorlage im Editor
- **DDL**: der Befehl, der beim Ausfüllen aktualisiert wird
- **Virtuell**: Elemente, die es nur in der Anwendung gibt und die beim Schließen des Tabs nicht gespeichert werden

Klicken Sie auf **Speichern**, prüfen Sie den Befehl und verwenden Sie **Bestätigen und erstellen**. **Zurücksetzen** verwirft Ihre Änderungen. Bricht die Erstellung unterwegs ab, teilt die Anwendung mit, wie viele Schritte angewendet wurden.

## Eine Tabelle ändern {#alterar-tabela}

Im Menü der Tabelle öffnet **Bearbeiten...** dieselbe Maske auf dem gewählten Tab. Prüfen Sie beim Speichern die Befehle und verwenden Sie **Bestätigen und ausführen**. In manchen Fällen lehnt die Maske Änderungen ab, bei denen Informationen verloren gingen (zum Beispiel ein partieller Index), und verweist auf den SQL-Editor.

Datenbanken, die die Maske nicht unterstützen, zeigen einen Hinweis. Firebird erlaubt kein Umbenennen von Tabellen, und in SQLite sind manche Spaltenänderungen nicht möglich.

## Tabellen kopieren und einfügen {#copiar-tabela}
<!-- covers: copyTable, pasteTable -->

Markieren Sie die Tabelle und drücken Sie {key:copyTable}; markieren Sie das Ziel und drücken Sie {key:pasteTable} (oder **Kopieren** und **Einfügen** im Menü). Das Fenster **Tabelle einfügen** hat das Feld **Name der neuen Tabelle**, erlaubt **Auch die Daten kopieren** und zeigt den Befehl unter **Befehl prüfen**. Fremdschlüssel werden nicht kopiert.

## Umbenennen, leeren und löschen {#renomear-excluir}
<!-- covers: renameTable, dropTable -->

- **Umbenennen** ({key:renameTable}): Views und Prozeduren, die die Tabelle verwenden, werden nicht angepasst.
- **Tabelle leeren**: löscht die Zeilen und behält die Tabelle. In SQLite und Firebird ist es ein `DELETE`, das Trigger auslöst.
- **Tabelle löschen** ({key:dropTable}): löscht die Tabelle und die Daten.

Alle drei zeigen das Fenster mit dem Abschnitt **Auszuführendes Skript** und verlangen **Ausführen**. In einem schreibgeschützten Profil ist die Aktion blockiert. In MySQL und anderen schreibt die Datenbank die Anweisung sofort fest: Sie kann nicht rückgängig gemacht werden.

## Schemas, Views und andere Objekte {#outros-objetos}
<!-- covers: createSchema, dropSchema, dropView, dropObject, refreshView, alterSequence, editDefinition -->

Je nach Datenbank bietet das Menü:

- **Neues Schema** und **Schema löschen**
- **View löschen** und **Objekt löschen**
- **Daten der View aktualisieren** (materialisierte View; wer sie liest, wartet bis zum Ende)
- **Sequenz ändern**: Schrittweite, Minimum, Maximum, Cache, nächster Wert und Zyklus
- **Definition bearbeiten**: öffnet den Text des Objekts im Editor

Zum Erstellen verwenden Sie in den Ordnern die Einträge **Neue Sequenz**, **Neue Funktion** oder **Neue Prozedur**. Überladene Routinen (gleicher Name) müssen im Editor geändert werden.

## Vacuum {#vacuum}

**Vacuum der Tabelle** und **Vacuum der Datenbank** gibt es in PostgreSQL und DuckDB; in SQLite nur für die Datenbank. In DuckDB werden nur die Statistiken aktualisiert.

## Ordner des Servers {#pastas-servidor}

Unter der Verbindung können **Datenbanken**, **Systeminformationen** und **Verwalten** erscheinen. Doppelklicken Sie auf einen Eintrag (oder verwenden Sie **Eigenschaften**), um die Details und die Definition zu sehen. **Neu...** im Menü des Ordners erstellt das Objekt, wenn die Datenbank es erlaubt; **Skriptvorschau** zeigt den Befehl, und **Bestätigen und ausführen** führt ihn aus. Manche Befehle können nur kopiert (**Befehl kopieren**) und auf dem Server ausgeführt werden.

**Verwalten** › **Aufgaben** speichert ein Skript oder einen Sicherungspfad. Eine Aufgabe läuft nur, wenn Sie sie öffnen; es gibt keinen Zeitplan.

Zum Erstellen einer Datenbank verwenden Sie **Neue Datenbank...** (oder den Ordner **Datenbanken**), sofern vorhanden.

## Benutzer und Berechtigungen {#usuarios}

Der Ordner **Sicherheit** mit **Benutzer** und **Rollen** erscheint dort, wo die Datenbank es anbietet (PostgreSQL, SQL Server, MySQL, MariaDB, Oracle, Firebird und andere). Verwenden Sie **Neuer Benutzer...** oder **Neue Rolle...** im Menü des Ordners, oder doppelklicken Sie auf einen Eintrag.

Die Maske hat **Allgemein**, **Mitglied von**, **Mitglieder** und **Berechtigungen**. Jedes Feld hat eine Erläuterung. Der Ablauf ist:

1. Füllen Sie die Felder aus und klicken Sie auf **Speichern**. Die Anwendung zeigt das SQL unter **Ausstehende Änderungen**, mit verborgenem Passwort.
2. Prüfen Sie es unter **SQL anzeigen**.
3. Klicken Sie auf **Anwenden** oder auf **Verwerfen**.

Um eine Berechtigung zu erteilen, wählen Sie unter **Berechtigung gewähren** die Berechtigung und das Objekt; um sie zu entziehen, markieren Sie die Zeile und klicken Sie auf **Ausgewählte entziehen**. Ein Fehler zwischen den Befehlen kann die Änderung unvollständig hinterlassen. Die Anwendung warnt, wenn Sie Ihren eigenen Zugriff, `PUBLIC` oder den letzten Superuser ändern. Wenn Sie das Passwort der eigenen Verbindung ändern, fragt sie, ob das gespeicherte Passwort aktualisiert werden soll.

Die Gruppe `PUBLIC` ist schreibgeschützt. SQLite und DuckDB haben keine Benutzer.

# Der Objekt-Explorer {#explorador}

Der Bereich **Verbindungen** ist ein Baum: Gruppen, Verbindungen und innerhalb jeder offenen Verbindung die Objekte der Datenbank. Eine verbundene Verbindung ist mit einem grünen Punkt gekennzeichnet. Das Erweitern einer geschlossenen Verbindung stellt die Verbindung her.

![Der geöffnete Verbindungsbaum](shot:explorer-tree)

## Was im Baum erscheint {#arvore}

Je nach Datenbank sehen Sie Ordner wie **Tabellen**, **Views**, **Materialisierte Views**, **Sammlungen**, **Indizes**, **Funktionen**, **Prozeduren**, **Sequenzen**, **Trigger**, **Synonyme**, **Pakete**, **Datentypen** und **Fremdtabellen**. Manche Datenbanken ordnen alles unter **Schemas** an. Innerhalb einer Tabelle gibt es **Spalten**, **Schlüssel**, **Fremdschlüssel**, **Indizes** und **Trigger**.

In PostgreSQL und SQL Server können Sie über den Ordner **Datenbanken** weitere Datenbanken des Servers öffnen. Jede geöffnete Datenbank ist eine eigene Sitzung.

Sehr lange Listen zeigen nur die ersten Objekte und weisen darauf hin. Ein leerer Ordner kann bedeuten, dass der Benutzer keine Berechtigung hat, die Objekte zu sehen.

## Aktionen an der Verbindung {#menu-conexao}

Klicken Sie mit der rechten Maustaste auf eine Verbindung:

- **SQL-Editor**: öffnet den Editor in der Sitzung. Ein Doppelklick auf eine verbundene Verbindung bewirkt dasselbe.
- **Neue Verbindung…**, **Verbindung bearbeiten...** und **Umbenennen**.
- **Verbinden**, **Trennen** und **Aktualisieren**.
- **Testen**, **Duplizieren** und **Löschen**.
- **Daten importieren...**, **Datenbank durchsuchen...** und **Vergleichen/Migrieren**.
- **Vacuum der Datenbank**, sofern die Datenbank es anbietet.
- **Filter...**: legt fest, welche Verbindungen im Bereich erscheinen. Offene Verbindungen bleiben sichtbar.
- **Filter löschen**: entfernt den Filter.

## Den Baum aktualisieren {#atualizar-arvore}
<!-- covers: refreshConnection, refreshTables -->

Liegt der Fokus auf dem Bereich, liest {key:refreshConnection} die markierte Verbindung neu ein. Im Ordner **Tabellen** liest {key:refreshTables} oder der Eintrag **Aktualisieren** die Tabellen neu ein.

## Gruppen {#grupos}

Gruppen ordnen die Verbindungen. Ein Rechtsklick auf eine Gruppe oder auf eine freie Stelle des Bereichs bietet:

- **Gruppe erstellen**
- **Umbenennen** und **Gruppe löschen**
- **Gruppen verwalten**: listet die Gruppen mit der Anzahl ihrer Verbindungen auf
- **Filter...** und **Filter löschen**, um festzulegen, welche Gruppen erscheinen

Um eine Verbindung zu verschieben, ziehen Sie sie auf die gewünschte Gruppe. Die Gruppe kann auch auf dem Tab **Erweitert** der Verbindung angegeben werden.

## Der Ordner Tabellen {#pasta-tabelas}

Im Kontextmenü des Ordners **Tabellen**:

- **SQL-Editor**
- **Neue Tabelle erstellen...**
- **Alle Tabellen anzeigen**
- **Filter...**: Markieren Sie die Tabellen, die erscheinen sollen; die Wahl gilt, solange die Sitzung offen ist
- **Filter löschen**
- **Modell anzeigen** (siehe [Modellierung](#modelagem))
- **Daten importieren...** und **Tabellen übertragen...**
- **Aktualisieren**

Ist ein Filter gesetzt, zeigt der Ordner ein Symbol und die Anzahl, etwa (3 von 5).

Die anderen Ordner haben ähnliche Menüs mit **Neuen Index erstellen**, **Neue View erstellen** und weiteren Einträgen je nach Typ.

## Das Menü einer Tabelle {#menu-tabela}

Das Kontextmenü einer Tabelle enthält:

- **Zu Favoriten hinzufügen** (siehe [Favoriten](#favoritos))
- **Daten öffnen**: zeigt die Zeilen in der Tabellenansicht. Ein Doppelklick auf eine Tabelle, View oder Sammlung bewirkt dasselbe.
- **SQL erzeugen** mit **SELECT**, **INSERT**, **UPDATE**, **DELETE**, **MERGE** und **DDL**. Der Text wird in den Editor geschrieben; nichts wird ausgeführt.
- **Bearbeiten...** mit **Spalten**, **Schlüssel**, **Fremdschlüssel**, **Referenzen**, **Indizes** und **Trigger** (siehe [Tabellenmaske](#tela-tabela))
- **Modell anzeigen**, **Daten exportieren...**, **Daten importieren...**, **Testdaten erzeugen...**, **Daten vergleichen mit...** und **Tabellen übertragen...**
- **Kopieren**, **Einfügen**, **Umbenennen**, **Tabelle leeren**, **Tabelle löschen** und **Vacuum der Tabelle**

Bei Spalten gibt es **Spalte anzeigen**. Bei Views gibt es **View löschen**. Manche Objekte bieten **Definition bearbeiten**, **Sequenz ändern**, **Daten der View aktualisieren** und **Objekt löschen**. Einträge, die die Datenbank nicht unterstützt, erscheinen nicht.

## Favoriten, Lesezeichen und Projekt im Bereich {#painel-projeto}

Der Tab **Projekt** im Navigationsbereich zeigt das geöffnete Projekt, seine Dateien, Favoriten und Lesezeichen. Siehe [Projekte und Git](#projetos).

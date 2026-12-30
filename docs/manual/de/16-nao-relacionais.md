# Nicht relationale Datenbanken {#nao-relacionais}

MongoDB, FerretDB, CouchDB, Couchbase, Azure Cosmos DB, DynamoDB, Cassandra, Redis und Valkey haben einen **schreibgeschützten** Editor und eigene Fenster zum Ändern, jeweils ein Element nach dem anderen.

## Abfragen {#consultar-nosql}

In MongoDB, FerretDB und CouchDB ist der Befehl ein JSON:

```json
{"find":"bestellungen","database":"laden","filter":{"summe":{"$gt":100}},"sort":{"summe":-1},"limit":100}
{"countDocuments":"bestellungen","filter":{}}
```

In Redis und Valkey:

```json
{"scan":"benutzer:*","limit":100}
{"read":"benutzer:1"}
{"info":"memory"}
```

In Cassandra eine CQL-Anweisung `SELECT`. In Couchbase SQL++ `SELECT`. In DynamoDB PartiQL `SELECT`. In Cosmos DB ein `SELECT` der NoSQL-API:

```sql
SELECT * FROM "bestellungen" WHERE "id" = 'b1';
```

Jede Ausführung akzeptiert nur einen Befehl, und alles, was schreibt, wird abgelehnt. In DynamoDB durchsucht eine Abfrage ohne Partitionsschlüssel die gesamte Tabelle und kann Kosten verursachen.

## Erkunden und Daten öffnen {#explorar-nosql}

Die angezeigten Felder stammen aus einer Stichprobe von Dokumenten, daher kann ein seltenes Feld fehlen. **Daten öffnen** blättert durch die Dokumente oder Schlüssel; in Redis ist die Liste nach Schlüssel sortiert und wird nicht nach Spalten sortiert. In diesen Datenbanken gibt es weder Export noch Import noch Transaktionen. Diagramme, Gruppierung, der Bereich Wert und die Karte arbeiten mit den geladenen Zeilen.

## Dokumente bearbeiten {#editar-documentos}

Im Menü der Zelle (oder der Sammlung): **Dokument bearbeiten...**, **Neues Dokument...**, **Dokument duplizieren...** und **Dokument löschen...**. Das Fenster liest das Element vom Server, Sie verwenden **Änderungen prüfen** und danach **Schreiben**. Hat sich das Element seit dem Lesen geändert, wird nichts geschrieben: Verwenden Sie **Neu lesen**. Views, Zeitreihen, sehr große Dokumente und unveränderliche Schlüssel sind schreibgeschützt oder können nur gelöscht werden. Jede Aktion wird bestätigt, nur einmal gesendet und bei schreibgeschützten Verbindungen blockiert.

## Schlüssel in Redis und Valkey bearbeiten {#editar-chaves}

Im Menü: **Neuer Schlüssel...**, **Schlüssel bearbeiten...**, **Ablaufzeit festlegen...** und **Schlüssel löschen...**. Unterstützt werden Text, Hash, Liste, Menge, sortierte Menge und Stream. Die aktuelle Ablaufzeit bleibt erhalten. Werte, die kein UTF-8-Text sind, werden hexadezimal bearbeitet; beim Umbenennen wird nie ein anderer Schlüssel überschrieben. **Leeren...** an der logischen Datenbank löscht alle Schlüssel dieser Datenbank und verlangt eine Bestätigung.

## Datenbanken, Sammlungen und Indizes {#estruturas-nosql}

Je nach Datenbank bietet das Menü des Baums **Neue Datenbank...**, **Datenbank löschen...**, **Neue Sammlung...**, **Sammlung oder View löschen...**, **Sammlung umbenennen...**, **Neuer Index...**, **Index löschen...**, **Neue View...**, **View bearbeiten...**, **Validator...**, **Neuer Scope...**, **Neuer Keyspace...**, **Neue Tabelle...**, **Neuer Container...** und **Struktur ändern...**. Definitionen werden in JSON geschrieben; manche laufen auf dem Server, können länger dauern oder vom Anbieter berechnet werden (der Bildschirm weist darauf hin).

## Benutzer {#usuarios-nosql}

Wo die Datenbank es erlaubt (MongoDB, FerretDB, Redis, Valkey, CouchDB, Couchbase und Cassandra), erstellt der Ordner **Sicherheit** Benutzer und Berechtigungen, immer mit Vorschau. In Redis gehen die Änderungen beim Neustart des Servers verloren, wenn Sie sie dort nicht speichern. DynamoDB und Cosmos DB verwenden die Identitäten der Cloud.

# Anhang: Was jede Datenbank erlaubt {#apendice}

Übersicht über die Fähigkeiten. „Vollständig“ bedeutet Daten abfragen, erkunden, öffnen und bearbeiten, importieren, exportieren, Tabellen verwalten und modellieren. Einschränkungen je Datenbank stehen beim jeweiligen Eintrag. Mehrere davon wurden noch nicht auf echten Servern überprüft.

## Relationale und eingebettete Datenbanken {#apendice-relacionais}

- **SQLite**: vollständig. Keine Benutzer und Sitzungen; das Leeren verwendet `DELETE`; die Schemasynchronisierung ändert weder Spalten noch Einschränkungen. Sicherung als Kopie.
- **DuckDB**: vollständig. Datei, `:memory:` oder Server. Keine Benutzer und keine Überwachung; zeichnet keine Geometrien; das Umbenennen einer Tabelle schlägt fehl, wenn etwas von ihr abhängt.
- **PostgreSQL**: vollständig, dazu Debugger, Sitzungen, Metriken, Warnungen, Sicherung und Benutzer.
- **SQL Server**: vollständig, Sitzungen, Metriken, Warnungen, Sicherung auf dem Server und Benutzer. Die Synchronisierung ändert keine Standardwerte.
- **MySQL und MariaDB**: vollständig, Sitzungen, Metriken, Warnungen, Sicherung und Benutzer. Strukturänderungen haben keine Transaktion.
- **Oracle**: vollständig, mit einer Zeile je Einfügung. Keine Überwachung, keine Sicherung und keine Karte.
- **Firebird**: vollständig, ohne Umbenennen von Tabellen und ohne Überwachung; Sicherung nur mit `gbak`.
- **IBM Db2**: Abfragen, Explorer, Bearbeitung, Import, Export, Modell und Übertragung in vorhandene Tabellen. Kein Strukturvergleich, keine Suche, Karte, Sicherung oder Überwachung. Benötigt den IBM-Treiber.
- **ODBC**: abfragen, Tabellen und Views erkunden, Daten öffnen und exportieren. Keine Bearbeitung, kein Import, keine Verwaltung oder Überwachung; kein Tunnel.

## Verwaltete Dienste {#apendice-gerenciados}

- **Amazon Aurora PostgreSQL, Google AlloyDB, Cloud SQL für PostgreSQL**: wie PostgreSQL, ohne Debugger; Cloud-Identität verfügbar.
- **Amazon Aurora MySQL, Cloud SQL für MySQL**: wie MySQL.
- **Amazon Aurora DSQL**: nur AWS-Identität; ohne Fremdschlüssel, Synchronisierung und Überwachung; Grenzen je Transaktion.
- **Azure SQL Database**: wie SQL Server, eine Datenbank je Verbindung, keine Sicherung.
- **Azure SQL Managed Instance, Cloud SQL für SQL Server**: wie SQL Server, mit den Grenzen des Anbieters.
- **SingleStore**: wie MySQL, ohne Überwachung und Sicherung; Fremdschlüssel werden nicht durchgesetzt. Nie gegen einen echten Server getestet.

## Nicht relationale Datenbanken {#apendice-nao-relacionais}

Bei allen ist der Editor schreibgeschützt, und es gibt weder Export, Import, Transaktion, Modell noch Übertragung.

- **MongoDB**: Dokumente bearbeiten, Sammlungen, Datenbanken, Indizes, Views, Validator und Benutzer; Suche; Sicherung mit `mongodump`.
- **FerretDB**: wie MongoDB, ohne Bearbeitung von Dokumenten, Views, Validatoren und Sicherung.
- **CouchDB, Couchbase, Cosmos DB, DynamoDB, Cassandra**: Bearbeitung eines Elements nach dem anderen und Verwaltung von Containern und Indizes, je nach Datenbank. Keine Sicherung. Benutzer in CouchDB, Couchbase und Cassandra.
- **Redis und Valkey**: Schlüssel bearbeiten, logische Datenbank leeren, Benutzer und Sicherung mit `redis-cli`.

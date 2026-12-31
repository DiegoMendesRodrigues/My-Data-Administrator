# Verbindungen {#conexoes}

Eine Verbindung speichert, was die Anwendung braucht, um eine Datenbank zu erreichen: Typ, Adresse, Benutzer und Optionen. Das Passwort liegt im Tresor des Betriebssystems (Anmeldeinformationsverwaltung unter Windows, Secret Service unter Linux), niemals in der lokalen Datenbank der Anwendung oder in den Protokollen.

> Unter Linux wird der Tresor über das Programm `secret-tool` aus dem Paket `libsecret-tools` angesprochen. Ohne dieses Programm können Verbindungen mit Passwort nicht gespeichert werden.

## Eine Verbindung erstellen {#nova-conexao}
<!-- covers: newConnection -->

1. Wählen Sie **Datenbank** › **Neue Verbindung…** ({key:newConnection}).
2. Wählen Sie unter **Wählen Sie den Datenbanktyp** die Datenbank und klicken Sie auf **Weiter**.
3. Füllen Sie die Daten aus.
4. Klicken Sie zur Kontrolle auf **Testen**. Der Test speichert nichts.
5. Klicken Sie auf **Fertigstellen**, um zu speichern, oder auf **Abbrechen**.

![Auswahl des Datenbanktyps](shot:connection-type)

Zu den verfügbaren Typen gehören SQLite, DuckDB, PostgreSQL, SQL Server, MySQL, MariaDB, Oracle, Firebird, IBM Db2, ODBC, MongoDB, FerretDB, CouchDB, Couchbase, Azure Cosmos DB, Redis, Valkey, Cassandra, Amazon DynamoDB und verwaltete Dienste von Amazon, Google, Microsoft und SingleStore.

Die Schaltfläche **Zurück** führt zur Auswahl des Typs zurück (nur bei neuen Verbindungen). Der Typ einer gespeicherten Verbindung kann nicht geändert werden.

## Die Felder der Verbindung {#campos-conexao}

![Daten der Verbindung](shot:connection-settings)

Auf dem Tab **Allgemein**:

- **Name**: wie die Verbindung im Bereich angezeigt wird.
- **Authentifizierung**: **Keine Authentifizierung**, **Benutzername und Passwort**, **Integriert** oder **Externe Identität**, je nach Datenbank.
- **Hostname (FQDN)** und **Port** für Serverdatenbanken. Ein leerer Port verwendet den Standardport, der als Hinweis angezeigt wird.
- **Datei** für SQLite und DuckDB, mit der Schaltfläche **Durchsuchen...**.
- **Datenbank (optional)**: die Anfangsdatenbank. Bei Redis und Valkey ist es die **Datenbanknummer (optional)** von 0 bis 255.
- **Benutzer** und **Passwort**. Lassen Sie beim Bearbeiten das Passwort leer, um das gespeicherte beizubehalten, oder aktivieren Sie **Gespeichertes Passwort entfernen**. Wenn Sie den Server, den Benutzer oder den Weg dorthin (Tunnel, Proxy oder Treiberoptionen) ändern, wird das gespeicherte Passwort nicht verwendet, auch nicht zum Testen: Geben Sie es erneut ein.

Auf dem Tab **Erweitert** befinden sich die **Umgebung**, die **Gruppe (optional)**, die Option **Schreibgeschützt** und **TLS erzwingen**. Die Umgebung kann **Lokal**, **Entwicklung**, **Test**, **Staging**, **Produktion**, **Cloud** oder **Sonstige** sein. Bei **Produktion** verlangt die Anwendung mehr Bestätigungen (siehe [Sicherheit](#seguranca)).

Der Tab **Treibereigenschaften** erscheint nur, wenn die Datenbank eigene Optionen hat. Beispiele: `aws_profile` und `region` (AWS-Identität), `tenant` (Microsoft Entra ID), `client_path` (Ordner des IBM-Clients für Db2) und `query_port` (Couchbase). Passwörter gehören nie in diese Optionen.

> SQLite und DuckDB erstellen beim Verbinden nie eine Datei: Ein falscher Pfad führt zu einem Fehler. Wie Sie eine neue Datenbank erstellen, steht weiter unten.

## Eine SQLite- oder DuckDB-Datenbank erstellen {#novo-banco-arquivo}
<!-- covers: newSqlite, newDuckDb -->

Verwenden Sie **Datenbank** › **Neue SQLite-Datenbank…** oder **Neue DuckDB-Datenbank…**. Wählen Sie die Datei; die Anwendung erstellt die Datenbank, und Sie speichern die Verbindung, um sie zu verwenden. Eine bereits vorhandene Datei wird nie überschrieben.

Bei DuckDB öffnet die Adresse `:memory:` eine Datenbank, die nur im Arbeitsspeicher liegt. Das ist nützlich, um CSV-, Parquet- und JSON-Dateien abzufragen:

```sql
SELECT * FROM 'verkaeufe.csv';
```

## Zertifikate (SSL) {#ssl}

Der Tab **SSL**, sofern vorhanden, enthält den **SSL-Modus** und je nach Datenbank **CA-Zertifikat**, **Serverzertifikat**, **Clientzertifikat** und **Privater Clientschlüssel**. Die Dateien sind im PEM-Format und optional, und der Schlüssel darf kein Passwort haben. Die Anwendung speichert nur den Pfad. Wenn Sie einen Modus wählen, der den Server nicht vollständig prüft, erscheint eine Warnung. Bei DuckDB auf einem Server verwendet die Verbindung zu einem anderen Computer immer TLS; **TLS erzwingen** prüft auch das Zertifikat.

## SSH-Tunnel und Proxy {#tunel-ssh}

Über den Tab **SSH/Proxy** erreichen Sie die Datenbank auf einem Umweg. Wählen Sie unter **Verbindung** die Option **Direkt**, **SSH-Tunnel** oder **SOCKS5-Proxy**.

Beim SSH-Tunnel geben Sie **SSH-Server**, **Port**, **Benutzer** und die **SSH-Authentifizierung** an (**Passwort** oder **Privater Schlüssel**, mit **Schlüsseldatei** und **Kennphrase des Schlüssels**). Auch der Weg zum SSH-Server kann über einen Proxy führen (**Proxy zum SSH-Server**). Ein HTTP-Proxy erhält Benutzer und Passwort unverschlüsselt, und der Bildschirm weist darauf hin.

Bei der ersten Verbindung zeigt die Anwendung den Fingerabdruck des Schlüssels des SSH-Servers. Prüfen Sie ihn beim Administrator, bevor Sie auf **Schlüssel vertrauen** klicken. Ändert sich der Schlüssel später, wird die Verbindung abgelehnt; ist der Wechsel berechtigt, entfernen Sie den alten Schlüssel in den [Einstellungen](#preferencias).

> Azure SQL, Cassandra, SQLite, DuckDB und ODBC unterstützen weder Tunnel noch Proxy. Dokumentdatenbanken, CouchDB, Cosmos DB und DynamoDB verwenden den SOCKS5-Proxy (direkt oder über den Tunnel). Solange die Verbindung offen ist, können andere Programme des Computers den lokalen Port des Tunnels verwenden.

## Cloud-Identität {#identidade-nuvem}

Einige Dienste akzeptieren **Externe Identität**: AWS IAM, Microsoft Entra ID oder Google IAM. Die Anwendung fordert bei jedem Öffnen ein kurzlebiges Token an und nutzt dabei die Anmeldedaten, die der Computer bereits hat (zum Beispiel `aws sso login` oder `az login`). Es wird kein Token gespeichert. Aktivieren Sie **TLS erzwingen**. Bei Entra ID und Google wird das Token nur an die offiziellen Adressen des Dienstes gesendet: Verwenden Sie den DNS-Namen, den der Anbieter dem Server gibt, keine IP-Adresse und keinen eigenen Namen.

## ODBC und Db2 {#odbc-db2}

Bei **ODBC** wählen Sie die **Datenquelle** als `DSN=name` oder `DRIVER=name` (der Bildschirm zeigt die Liste **Gefundene Datenquellen und Treiber**) und den **SQL-Dialekt des Servers**. Zusätzliche Attribute gehören in die Option `attributes`, ohne Passwörter. ODBC bietet Abfragen, Navigation und Export, aber keine Bearbeitung.

Bei **Db2** ist der IBM-Treiber nicht in der Anwendung enthalten. Installieren Sie den IBM Data Server Driver und geben Sie bei Bedarf den Ordner in `client_path` an.

## Die Seite Verbinden {#pagina-conectar}
<!-- covers: connect -->

**Datenbank** › **Verbinden…** ({key:connect}) öffnet die Liste der Verbindungen. Filtern Sie nach Name, Gruppe, Konnektor oder Adresse. Für jede Verbindung können Sie **Sitzung öffnen**, **Neue Sitzung**, **Testen**, **Bearbeiten**, **Duplizieren** oder **Löschen**.

- **Sitzung öffnen** zeigt die vorhandene Sitzung an, falls es schon eine gibt. Mit **Neue Sitzung** öffnen Sie eine weitere.
- **Duplizieren** kopiert die Verbindung (und das Passwort) und hängt an den Namen „(Kopie)“ an.
- **Löschen** verlangt eine Bestätigung und entfernt die Verbindung und das gespeicherte Passwort. Das lässt sich nicht rückgängig machen, und eine Verbindung mit offener Sitzung kann nicht gelöscht werden.

## Bearbeiten und trennen {#editar-conexao}
<!-- covers: editConnection, disconnect -->

Markieren Sie die Verbindung im Bereich und wählen Sie **Datenbank** › **Verbindung bearbeiten...** ({key:editConnection}). Im Kontextmenü (rechte Maustaste) finden Sie außerdem **Umbenennen**.

**Datenbank** › **Trennen** schließt die aktuelle Sitzung. Gibt es nicht gespeicherte Skripte oder eine offene Transaktion, fragt die Anwendung vorher nach.

## Abgebrochene Sitzungen {#reconexao}

Auf Servern geöffnete Sitzungen werden am Leben gehalten und neu geöffnet, wenn die Verbindung abbricht. Die Anwendung weist darauf hin: Variablen, die mit `USE` gewählte Datenbank und temporäre Tabellen werden auf den Standard zurückgesetzt. Ein Befehl wird nie von selbst wiederholt. Bricht die Verbindung bei offener Transaktion ab, macht der Server sie rückgängig, und Sie müssen sie erneut ausführen. Db2 und DuckDB kennen diese Wiederverbindung nicht.

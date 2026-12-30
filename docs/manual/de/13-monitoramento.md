# Überwachung: Sitzungen, Abfragen und Warnungen {#monitoramento}

Diese Seiten funktionieren mit PostgreSQL, SQL Server, MySQL und MariaDB (und darauf aufbauenden Diensten, mit Einschränkungen bei den Berechtigungen). Die Daten kommen vom Server selbst.

## Sitzungen und Sperren {#sessoes}
<!-- covers: sessions -->

**Datenbank** › **Sitzungen** ({key:sessions}) zeigt, wer mit dem Server verbunden ist und wer wen blockiert.

- Klicken Sie auf **Aktualisieren** oder aktivieren Sie **Alle 5 s aktualisieren**.
- Die Tabelle **Offene Sitzungen** zeigt Benutzer, Datenbank, Herkunft, Zustand, Dauer, Wartezustand und Befehl.
- **Sperrwartezeiten** zeigt den Sperrbaum (**Als Liste anzeigen** wechselt die Ansicht).
- **Sitzung beenden** verlangt eine Bestätigung (**Trotzdem beenden** oder **Beibehalten**) und wird im Audit festgehalten. Die Sitzung der Anwendung selbst ist gekennzeichnet und kann nicht beendet werden.

Darf der Benutzer die Sperren nicht lesen, bleibt die Liste der Sitzungen bestehen, und der Bildschirm erläutert den Grund.

## Metriken {#metricas}
<!-- covers: pageMetrics -->

**Extras** › **Überwachung** zeigt Diagramme zu offenen Verbindungen, aktiven Sitzungen, Transaktionen pro Sekunde, Cache-Trefferquote und Größe der Datenbanken. Wählen Sie die Verbindung und den **Zeitraum** (von 15 Minuten bis 7 Tagen). Fahren Sie mit der Maus darüber, um den Wert zu einem Zeitpunkt zu sehen.

Die Erfassung erfolgt alle 30 Sekunden, solange die Verbindung offen ist (oder verwenden Sie **Jetzt erfassen**). Die Daten bleiben nur auf diesem Computer, 7 Tage lang.

## Abfragen, Pläne und Indizes {#consultas}
<!-- covers: pageQueries -->

**Extras** › **Abfragen** hilft herauszufinden, was die Datenbank langsam macht.

![Die Seite für Abfragen und Pläne](shot:queries-plan)

- **Aufwendigste**: Klicken Sie auf **Laden**. Die Zahlen werden vom Server aufsummiert. In PostgreSQL ist die Erweiterung `pg_stat_statements` erforderlich, in MySQL und MariaDB das `performance_schema`.
- **Plan**: Geben Sie eine Anweisung ein und klicken Sie auf **Plan anzeigen**. Die Anweisung wird nicht ausgeführt.
- **Indizes**: Hinweise auf möglicherweise fehlende oder überflüssige Indizes.

## Den Plan im Editor erklären {#explicar-plano}
<!-- covers: explainPlan -->

Im Editor öffnet **Plan erklären** ({key:explainPlan}), verfügbar im Menü **SQL-Editor**, in der Seitenleiste des Editors und im Kontextmenü, den Tab **Plan** mit den Schritten als Baum, dem teuersten Schritt und dem **Originaltext**. Es funktioniert in PostgreSQL, SQL Server, MySQL, MariaDB, SQLite und DuckDB.

```sql
SELECT * FROM bestellungen WHERE kunde_id = 1;
```

Auf dem Tab des Plans:

- **Grafik**: zeigt die Schritte als Kästen.
- **Originalplan kopieren**.
- **Zum Vergleich merken** und **Mit gemerktem vergleichen**: Vergleichen Sie vor und nach dem Erstellen eines Index.
- **Ausführen und messen** (Lesezugriffe, außer in SQLite): fragt vorher nach, führt wirklich aus und macht die Transaktion rückgängig. Auswirkungen außerhalb davon werden nicht rückgängig gemacht, und in der Produktion ist die Warnung deutlich.

## Warnungen {#alertas}
<!-- covers: pageAlerts -->

**Extras** › **Warnungen** informiert Sie, wenn ein Messwert den Grenzwert überschreitet.

1. Wählen Sie die Verbindung, die **Metrik**, die **Bedingung** (**größer als** oder **kleiner als**), den **Grenzwert** und das **Zeitfenster (Minuten)**.
2. Klicken Sie auf **Regel erstellen**.

Jede Regel kann ein- oder ausgeschaltet, mit **1 Std. stummschalten** stummgeschaltet oder gelöscht werden. Ausgelöste Warnungen erscheinen in der Statusleiste, wo Sie sie verwerfen können. Der **Verlauf** zeigt, wann sie ausgelöst wurden und wieder normal waren. Die Auswertung läuft nur, wenn die Anwendung geöffnet und die Verbindung aktiv ist; es wird nichts per E-Mail gesendet.

# Sicherheit: Bestätigungen, Schreibschutz, Audit und Verlauf {#seguranca}

Die Anwendung hilft, Versehen zu vermeiden. Über Berechtigungen entscheidet letztlich immer die Datenbank: Verwenden Sie für die Produktion einen Benutzer mit möglichst wenigen Rechten.

## Bestätigungen {#confirmacoes}

Vor der Ausführung analysiert die Anwendung den Befehl:

- `DROP`, `TRUNCATE`, `DELETE` oder `UPDATE` ohne `WHERE` sowie `ALTER ... DROP` verlangen in jeder Umgebung eine Bestätigung.
- Bei Verbindungen der Umgebung **Produktion** verlangen auch Befehle eine Bestätigung, die Daten oder Struktur ändern, administrative Befehle und solche, die nicht eingeordnet werden konnten.
- Lesende Zugriffe laufen ohne Rückfrage.

```sql
DELETE FROM bestellpositionen;
```

![Die Bestätigungsabfrage](shot:confirmation)

Oben im Tab erscheint ein Hinweis. Klicken Sie auf **Trotzdem ausführen** oder auf **Abbrechen**. Die Bestätigung gilt einmal, für kurze Zeit und nur für genau diesen Text; wenn Sie abbrechen, wird nichts an den Server gesendet.

## Schreibschutz {#somente-leitura}

Aktivieren Sie **Schreibgeschützt** auf dem Tab **Erweitert** der Verbindung. Die Anwendung blockiert alles, was kein Lesezugriff ist, und jede Datenbank wendet zusätzlich ihren eigenen Schutz an. Bei ODBC besteht der Schutz nur aus der Analyse des Befehls.

## Audit {#auditoria}
<!-- covers: pageAudit -->

**Extras** › **Audit** zeichnet auf, was die Datenbanken geändert hat oder zu ändern versucht hat: Vorgänge, Blockierungen und Bestätigungen. Lesende Zugriffe werden nicht erfasst. Der SQL-Text und die Werte werden nie gespeichert, nur ein Prüfcode.

![Die Seite Audit](shot:audit)

Filtern Sie nach Verbindung und Ergebnis. Die Liste enthält **Datum und Uhrzeit**, **Verbindung**, **Vorgang**, **Ziel**, **Ergebnis** und **Details**, mit 50 Einträgen je Seite (**Vorherige** und **Nächste**).

Unter **Audit-Protokoll** schalten Sie **Audit-Ereignisse aufzeichnen** ein oder aus und legen die Werte **Aufbewahrung (Tage)** und **Maximale Ereignisse** fest (Standard: eingeschaltet, 7 Tage, 1.500). Außerdem gibt es eine Schaltfläche zum Leeren, mit Bestätigung.

## Befehlsverlauf {#historico}
<!-- covers: pageHistory -->

**Extras** › **Verlauf** zeigt, was Sie ausgeführt haben, ob erfolgreich, fehlgeschlagen, abgebrochen oder blockiert.

![Der Befehlsverlauf](shot:history)

- Filtern Sie nach **Verbindung**.
- **Im Editor öffnen** fügt den Text dem Editor einer offenen Sitzung der Verbindung hinzu, ohne ihn auszuführen.
- **Löschen** entfernt einen Eintrag; **Verlauf leeren** entfernt alles, mit Bestätigung.

Unter **Verlaufseinstellungen** wählen Sie den **Modus**:

- **Vollständiger Text** (Standard): speichert den Text, außer dem, was Passwörter zu enthalten scheint.
- **Nur Metadaten**: speichert Datum, Dauer, Ergebnis und einen Code des Befehls.
- **Aus**: speichert nichts, und die Entwürfe des Editors werden nicht gespeichert.

Legen Sie außerdem die Werte **Aufbewahrung (Tage)** und **Maximale Einträge** fest (Standard: 90 Tage und 10.000) und klicken Sie auf **Einstellungen speichern**. Sehr lange Texte werden gekürzt. Der Verlauf bleibt nur auf Ihrem Computer.

# Sicherung und Wiederherstellung {#backup}

Die Seite **Sicherung** erstellt Sicherungen und stellt sie wieder her.

## Eine Sicherung erstellen {#fazer-backup}
<!-- covers: pageBackup -->

**Extras** › **Sicherung**.

![Die Seite Sicherung](shot:backup)

1. Wählen Sie die Verbindung. Der Bildschirm zeigt den Datenbanktyp.
2. Klicken Sie auf **Sichern...** und wählen Sie die Datei oder den Ordner.
3. Prüfen Sie die Bestätigung; **Auszuführenden Befehl anzeigen** zeigt, was laufen wird.
4. Klicken Sie auf **Bestätigen**.

Der **Verlauf** listet auf, was ausgeführt wurde. Bei SQL Server ist der Pfad der des Serverrechners und wird eingetippt.

## Wiederherstellen {#restaurar}

**Aus Datei wiederherstellen...** ersetzt die aktuellen Daten, kann andere Sitzungen trennen und lässt sich nicht rückgängig machen. Der Bildschirm verlangt eine Bestätigung und warnt, wenn es eine Produktionsverbindung ist. Schreibgeschützte Verbindungen blockieren Sicherung und Wiederherstellung.

## Was jede Datenbank bietet {#backup-bancos}

- SQL Server: die Befehle `BACKUP` und `RESTORE` des Servers selbst.
- SQLite: konsistente Kopie mit `VACUUM INTO` (das Ziel darf noch nicht existieren).
- DuckDB: `EXPORT` und `IMPORT DATABASE` in einen Ordner.
- PostgreSQL: `pg_dump` und `pg_restore`.
- MySQL und MariaDB: `mysqldump` und `mariadb-dump`.
- Firebird (`gbak`), MongoDB (`mongodump`), Redis und Valkey (`redis-cli`): nur Sicherung.
- Oracle, Db2, Cluster, vom Anbieter verwaltete Dienste und alle übrigen: keine Sicherung durch die Anwendung; der Bildschirm erläutert den Grund.

## Programme der Datenbank {#programas-backup}

Wenn die Sicherung ein Programm verwendet, sucht die Anwendung es auf dem Computer. Wird es nicht gefunden, verwenden Sie **Programmordner wählen** oder unter Windows **Werkzeuge herunterladen**: Der Bildschirm zeigt Name, Größe und Lizenz und verlangt eine Bestätigung; die Datei wird geprüft und im Datenordner abgelegt, ohne etwas in Windows zu installieren. Die Programme verwenden nicht in allen Fällen Tunnel oder Proxy, und der Bildschirm lehnt ab, wenn die verlangte Verschlüsselung nicht gewährleistet werden kann. Die Sicherung mit Programmen wurde unter Windows und mit TLS noch nicht überprüft; testen Sie die Wiederherstellung, bevor Sie sich darauf verlassen.

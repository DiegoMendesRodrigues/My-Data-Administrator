# Modellierung und ER-Diagramm {#modelagem}

Die Seite **Modell** zeigt die Struktur einer Datenbank: Tabellen, Spalten, Schlüssel, Fremdschlüssel, Indizes und Einschränkungen. In der Datenbank wird nichts geändert. Das gilt für relationale Datenbanken.

## Die Struktur einlesen {#ler-estrutura}
<!-- covers: pageModel -->

1. Öffnen Sie eine Verbindung.
2. Gehen Sie zu **Extras** › **Modell** (oder **Modell anzeigen** im Menü einer Tabelle oder des Ordners **Tabellen**).
3. Wählen Sie die **Offene Verbindung** und bei Bedarf das **Schema (optional)**.
4. Klicken Sie auf **Struktur einlesen**.

![Der Baum der Struktur](shot:model-tree)

Die **Warnungen beim Einlesen** nennen, was nicht in das Modell übernommen wurde. **Modell speichern...** schreibt eine Datei `.mdamodel.json` ohne Adresse und Passwort; **Modell öffnen...** öffnet sie später wieder, auch ohne Verbindung.

## ER-Diagramm {#diagrama}
<!-- covers: zoomIn, zoomOut, zoomReset, pan -->

Die Ansicht **Diagramm** zeichnet die Tabellen und Beziehungen.

![Das Beziehungsdiagramm](shot:model-diagram)

- Ziehen Sie zum Verschieben oder verwenden Sie die Pfeiltasten ({key:pan}).
- Das Mausrad, {key:zoomIn} und {key:zoomOut} steuern den Zoom; {key:zoomReset} passt an den Bildschirm an.
- Klicken Sie auf eine Tabelle, um sie zu markieren; der Baum folgt und ist die Alternative für Tastatur und Screenreader.
- **Vollbild** vergrößert das Diagramm; Esc beendet den Modus.
- **PNG exportieren**, **SVG exportieren** und **PDF exportieren** speichern die Zeichnung.

## DDL erzeugen {#gerar-ddl}

Wählen Sie unter **DDL erzeugen für** die Datenbank und klicken Sie auf **DDL erzeugen**. Die Vorschau wird nicht ausgeführt. Beim Konvertieren für eine andere Datenbank kennzeichnet die Anwendung, was keine Entsprechung hat, als **Inkompatibel** oder **Warnung**.

## Datenwörterbuch {#dicionario}

Auf der Seite Modell erzeugt **Wörterbuch (Markdown)** oder **Wörterbuch (HTML)** ohne KI ein Dokument mit Tabellen, Spalten, Schlüsseln, Indizes und Einschränkungen.

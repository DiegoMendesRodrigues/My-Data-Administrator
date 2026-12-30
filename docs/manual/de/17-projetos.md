# Projekte, Favoriten, Lesezeichen, Git und GitHub {#projetos}

Ein Projekt ist ein Ordner von Ihnen mit Skripten, Modellen und Dokumenten. Die Datei `mda-project.json` speichert Verweise auf Verbindungen über Aliasnamen, ohne Adresse, Benutzer oder Passwort.

## Ein Projekt erstellen und öffnen {#criar-projeto}
<!-- covers: newProject, openProject, closeProject, showProject -->

- **Projekt** › **Neues Projekt**: Füllen Sie **Projektname** und **Projektordner** aus. Erstellt werden die Datei `mda-project.json`, die Ordner `Scripts`, `Modelos` und `Documentos`, die `.gitignore` und die `.gitattributes`.
- **Projekt** › **Ordner als Projekt öffnen** öffnet einen vorhandenen Ordner.
- **Projekt** › **Projekt schließen** schließt das aktuelle Projekt.
- **Projekt** › **Bereich Projekt anzeigen** ({key:showProject}) öffnet im Navigationsbereich den Tab **Projekt**.

Im Bereich gibt es **Neues Skript**, **Neuer Ordner**, **Öffnen**, **Umbenennen**, **Duplizieren**, **Löschen** und **Relativen Pfad kopieren**. Das Löschen einer Datei, die in keinem Commit ist, kann nicht rückgängig gemacht werden. **Aus der Liste entfernen** vergisst das Projekt, ohne den Ordner zu löschen.

Skripte lassen sich auch ohne Verbindung öffnen und bearbeiten. Um das Projekt mit einer Ihrer Verbindungen zu verknüpfen, verwenden Sie **Verbindung hinzufügen...** und **Verbindung festlegen...**. Der Aliasname wird mit dem Projekt veröffentlicht: Verwenden Sie keine Servernamen. Symbolische Links werden nicht geöffnet.

## Favoriten {#favoritos}
<!-- covers: addFavorite -->

Markieren Sie eine Tabelle, View oder Sammlung und verwenden Sie **Projekt** › **Zu Favoriten hinzufügen** ({key:addFavorite}) oder den Eintrag im Menü des Baums. Favoriten erscheinen im Bereich Projekt und lassen sich in Ordnern organisieren. Sie bleiben nur auf diesem Computer.

## Lesezeichen {#marcadores}
<!-- covers: toggleBookmark, nextBookmark, previousBookmark -->

Lesezeichen merken sich Zeilen eines gespeicherten Skripts des Projekts. Verwenden Sie **Lesezeichen umschalten** ({key:toggleBookmark}), **Nächstes Lesezeichen** ({key:nextBookmark}) und **Vorheriges Lesezeichen** ({key:previousBookmark}), oder klicken Sie neben die Zeile.

## Git {#git}
<!-- covers: pageGit, gitCommit, gitFetch, gitPull, gitPush -->

Die Anwendung verwendet das auf dem Computer installierte Git (Version 2.34 oder neuer). Wird es nicht gefunden, geben Sie den **Ordner des Git-Programms** an. Öffnen Sie die Seite über **Projekt** › **Git** ({key:pageGit}).

- **Git-Repository erstellen** erstellt ein Repository im Projektordner.
- Unter **Änderungen** verwenden Sie **Stagen** oder **Alle stagen**, um Dateien **In der Stage** abzulegen; **Aus Stage entfernen** nimmt sie heraus. **Verwerfen** verwirft die Änderungen nach Bestätigung endgültig.
- **Unterschiede** zeigt, was geändert wurde, und **Verlauf** die Commits, mit **Diese Version wiederherstellen**.
- Schreiben Sie unter **Was wurde geändert** eine Beschreibung und erstellen Sie den Commit (**Projekt** › **Git: Commit**). **Commit und Push** erledigt beides.
- **Projekt** › **Fetch**, **Pull** und **Push** synchronisieren mit dem Remote. Das Remote verwendet https oder SSH, ohne Passwort in der Adresse (**Remote hinzufügen**).
- Unter **Branches** erstellen, wechseln, mergen oder löschen Sie Branches (nur bereits gemergte). Bei Konflikten wählen Sie **Meine Version verwenden** oder **Empfangene Version verwenden**, **Als gelöst markieren** und **Merge abschließen**, oder **Merge abbrechen**.

Vor dem Veröffentlichen sucht die Anwendung in den Dateien nach Passwörtern, Anmeldedaten und Daten und verlangt eine Bestätigung; diese Prüfung verringert Fehler, garantiert aber nichts. Sie erzwingt keinen Push, führt kein Rebase aus, führt keine Hooks aus und fragt nie nach Ihrem Passwort: Verwenden Sie den Git Credential Manager oder den SSH-Agenten. Weist die Konfiguration des Repositorys an, Programme auszuführen, bleibt Git für das Projekt deaktiviert, bis Sie **Konfiguration vertrauen** verwenden (nur, wenn Sie die Konfiguration selbst erstellt haben).

## Ein Repository klonen {#clonar}
<!-- covers: cloneRepository -->

**Projekt** › **Repository klonen**: Geben Sie die **Adresse des Repositorys** und einen neuen oder leeren **Zielordner** an, prüfen Sie die Zusammenfassung und klicken Sie auf **Dateien schreiben**. Das Repository wird als Projekt geöffnet.

## GitHub {#github}
<!-- covers: pageGitHub -->

**Projekt** › **GitHub** verbindet Ihr Konto über das Feld **Persönliches Zugriffstoken für GitHub**; das Token im Tresor des Systems gespeichert wird. Das Token dient nur für die API: Klonen und Push verwenden Ihre Git- oder SSH-Anmeldedaten.

Sie können Repositorys auflisten und filtern, **Repository erstellen**, **Umbenennen**, die Beschreibung speichern, den Standardbranch ändern, **Privat machen** oder **Öffentlich machen**, **Archivieren**, **Repository löschen** (durch Eingabe des vollständigen Namens) und **Mit offenem Projekt verknüpfen**. Jede Änderung verlangt eine Bestätigung. **Konto entfernen** löscht das Token; widerrufen Sie es auch auf der Website. Dieser Teil wurde noch nicht gegen das echte GitHub getestet.

# Einstellungen, Tastenkombinationen und Datenordner {#preferencias}

## Einstellungen {#janela-preferencias}
<!-- covers: preferences -->

**Datei** › **Einstellungen** öffnet ein eigenes Fenster.

![Das Fenster Einstellungen](shot:preferences)

- **Design**: **Wie System**, **Hell** oder **Dunkel**.
- **Sprache**: **Wie System**, **Português (Brasil)**, **Português (Portugal)**, **English**, **Español**, **Deutsch** oder **Français**. Gilt nach dem erneuten Öffnen.
- **Sichtbare Elemente**: Bereich, Symbolleisten und Statusleiste.
- **Datenordner** (siehe unten).
- **Codevorlagen...** öffnet das Fenster der Vorlagen.
- **Vertrauenswürdige SSH-Serverschlüssel**: listet die Schlüssel auf; mit **Schlüssel entfernen** können Sie einem neuen vertrauen.

Design, Sprache und Ordner gelten erst nach **Speichern**. **Abbrechen** verwirft.

## Datenordner {#pasta-dados}

Hier liegen die lokale Datenbank der Anwendung, die Protokolle und die Sicherungskopien. Standard ist `%LOCALAPPDATA%\MyDataAdministrator` unter Windows und `~/.local/share/MyDataAdministrator` unter Linux.

Wenn Sie einen anderen Ordner wählen, wird die lokale Datenbank beim nächsten Start dorthin kopiert; der alte Ordner wird nicht gelöscht. Der neue Ordner darf nicht innerhalb des aktuellen liegen. Enthält er bereits eine Datenbank der Anwendung, wird diese verwendet (Ihre aktuellen Verbindungen erscheinen dort nicht). Wird der Ordner beim Start nicht gefunden, erstellt die Anwendung nichts und bietet **Standardordner verwenden** an. Die Umgebungsvariable `MDA_DATA_DIR` hat Vorrang vor der Wahl.

Passwörter liegen nicht in diesem Ordner: Sie befinden sich im Tresor des Systems. Die Protokolle erfassen keine Passwörter.

## Verschlüsselung der lokalen Datenbank {#banco-cifrado}

Die lokale Datenbank der Anwendung (Verbindungen, Verlauf, Entwürfe und Protokoll) ist verschlüsselt. Der Schlüssel liegt nur im Kennwortspeicher des Systems. Beim ersten Start dieser Version wird die vorhandene Datenbank umgewandelt. **Kopieren Sie vorher den Datenordner**, wenn Sie sich nicht allein auf die Umwandlung verlassen wollen. Ohne Kennwortspeicher bleibt die Datenbank unverschlüsselt, und die Statusleiste weist darauf hin. Geht der Schlüssel verloren, löscht die Anwendung nichts und bietet an, eine neue Datenbank zu beginnen; die alte bleibt erhalten.

## Neue Versionen {#atualizacoes}
<!-- covers: checkUpdates -->

**Hilfe** › **Nach Updates suchen** liest die aktuelle Version, die auf der Website von My Data Administrator veröffentlicht ist, und antwortet in einem Fenster: **Aktuell**, wenn Sie bereits die aktuelle Version verwenden, oder **Neue Version** mit der Schaltfläche **Neue Version herunterladen**, die die Website öffnet. Die Anwendung lädt und installiert nichts. Schlägt die Abfrage fehl, steht das in der Statusleiste. Die automatische Suche einmal am Tag ist ausgeschaltet und wird in den **Einstellungen** eingeschaltet; sie meldet sich nur in der Statusleiste.

## Tastenkombinationen {#atalhos}
<!-- covers: shortcuts -->

**Hilfe** › **Tastenkombinationen** listet alle Funktionen nach Bereichen auf.

![Das Fenster der Tastenkombinationen](shot:shortcuts)

- **Ändern**: Drücken Sie die neue Kombination (Esc bricht ab).
- **Entfernen**: entfernt die Tastenkombination.
- **Standard wiederherstellen**: stellt das Original wieder her.

Zulässig sind die Tasten F1 bis F24 (allein oder mit Shift) sowie Ctrl oder Alt mit einer anderen Taste, die der Editor nicht verwendet. Gibt es die Kombination bereits, fragt die Anwendung, ob sie ersetzt werden soll. Als **Fest** gekennzeichnete Kombinationen gehören dem Editor, dem Diagramm oder dem System. Viele Funktionen haben keine Standardtaste; Sie können eine festlegen. Unter Linux kann die Eingabemethode (IBus) einige Tasten abfangen, etwa die zum Erzeugen einer UUID.

## Bekannte Einschränkungen {#limitacoes-conhecidas}

Die Barrierefreiheit des SQL-Editors mit Screenreadern ist eingeschränkt (Zeile, Zeichen und Auswahl werden nicht mitgeteilt). Viele Funktionen wurden nicht auf allen Datenbanken und Systemen überprüft; testen Sie sie in einer entbehrlichen Datenbank, bevor Sie sie in der Produktion verwenden.

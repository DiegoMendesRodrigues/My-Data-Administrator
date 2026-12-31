# Preferences, shortcuts and data folder {#preferencias}

## Preferences {#janela-preferencias}
<!-- covers: preferences -->

**File** › **Preferences** opens its own window.

![The preferences window](shot:preferences)

- **Theme**: **Follow the system**, **Light** or **Dark**.
- **Language**: **Follow the system**, **Português (Brasil)**, **Português (Portugal)**, **English**, **Español**, **Deutsch** or **Français**. Applies when you reopen the application.
- **Visible elements**: panel, toolbars and status bar.
- **Data folder** (see below).
- **Code templates...** opens the templates window.
- **Trusted SSH server keys**: lists the keys; **Remove key** lets you trust a new one.

Theme, language and folder only take effect after **Save**. **Cancel** discards.

## Data folder {#pasta-dados}

It is where the local database of the application, the logs and the backups are kept. The default is `%LOCALAPPDATA%\MyDataAdministrator` on Windows and `~/.local/share/MyDataAdministrator` on Linux.

When you choose another folder, the local database is copied to it the next time you open the application; the old one is not erased. The new folder cannot be inside the current one. If it already has a database of the application, that one is used (your current connections will not appear in it). If the folder is not found at startup, the application creates nothing and offers **Use the default folder**. The environment variable `MDA_DATA_DIR` overrides the choice.

Passwords are not kept in this folder: they are in the system vault. The logs do not record passwords.

## Encryption of the local database {#banco-cifrado}

The local database of the application (connections, history, drafts and audit) is encrypted. The key is kept only in the secret store of the system. The first time this version opens, the existing database is converted. **Copy the data folder first** if you do not want to rely on the conversion alone. Without a secret store the database stays unencrypted and the status bar says so. If the key is lost, the application deletes nothing and offers to start a new database, keeping the old one.

## New versions {#atualizacoes}
<!-- covers: checkUpdates -->

**Help** › **Check for updates** reads the current version published on the My Data Administrator website and answers in a window: **Up to date**, when you already use the current version, or **New version**, with the **Download the new version** button, which opens the website. The application downloads and installs nothing. If the check fails, the status bar says so. The automatic check, once a day, is off by default and is turned on in **Preferences**; it only tells you in the status bar.

## Keyboard shortcuts {#atalhos}
<!-- covers: shortcuts -->

**Help** › **Keyboard shortcuts** lists all the functions, by area.

![The keyboard shortcuts window](shot:shortcuts)

- **Change**: press the new combination (Esc cancels).
- **Remove**: removes the shortcut.
- **Restore defaults**: goes back to the original.

The accepted keys are F1 to F24 (alone or with Shift) and Ctrl or Alt with another key that the editor does not use. If the combination already exists, the application asks whether to replace it. Shortcuts marked as **Fixed** belong to the editor, the diagram or the system. Several functions have no default key; you can choose one. On Linux, the input method (IBus) may capture some keys, such as the one that generates a UUID.

## Known limitations {#limitacoes-conhecidas}

The accessibility of the SQL editor with screen readers is limited (it does not report line, character and selection). Several functions have not been verified on all databases and systems; test on a disposable database before using it in production.

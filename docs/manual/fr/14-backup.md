# Sauvegarde et restauration {#backup}

La page **Sauvegarde** effectue des copies de sécurité et des restaurations.

## Faire une sauvegarde {#fazer-backup}
<!-- covers: pageBackup -->

**Outils** › **Sauvegarde**.

![La page de sauvegarde](shot:backup)

1. Choisissez la connexion. L'écran indique le type de la base.
2. Cliquez sur **Sauvegarder...** et choisissez le fichier ou le dossier.
3. Vérifiez la confirmation ; **Voir la commande qui sera exécutée** montre ce qui va s'exécuter.
4. Cliquez sur **Confirmer**.

L'**Historique** liste ce qui a été fait. Avec SQL Server, le chemin est celui de la machine du serveur, et il se saisit à la main.

## Restaurer {#restaurar}

**Restaurer depuis un fichier...** remplace les données actuelles, peut déconnecter d'autres sessions et est irréversible. L'écran demande une confirmation et avertit quand la connexion est de production. Les connexions en lecture seule bloquent la sauvegarde et la restauration.

## Ce que chaque base propose {#backup-bancos}

- SQL Server : commandes `BACKUP` et `RESTORE` du serveur lui-même.
- SQLite : copie cohérente par `VACUUM INTO` (la destination ne doit pas exister).
- DuckDB : `EXPORT` et `IMPORT DATABASE`, dans un dossier.
- PostgreSQL : `pg_dump` et `pg_restore`.
- MySQL et MariaDB : `mysqldump` et `mariadb-dump`.
- Firebird (`gbak`), MongoDB (`mongodump`), Redis et Valkey (`redis-cli`) : sauvegarde uniquement.
- Oracle, Db2, clusters, services administrés par le fournisseur et les autres : pas de sauvegarde par l'application ; l'écran en explique la raison.

## Programmes de la base {#programas-backup}

Quand la sauvegarde utilise un programme, l'application le cherche sur l'ordinateur. Si elle ne le trouve pas, utilisez **Indiquer le dossier des programmes** ou, sous Windows, **Télécharger les outils** : l'écran affiche le nom, la taille et la licence et demande une confirmation ; le fichier est vérifié et conservé dans le dossier de données, sans rien installer dans Windows. Les programmes n'utilisent pas le tunnel ni le proxy dans tous les cas, et l'écran refuse quand ils ne peuvent pas garantir le chiffrement exigé. La sauvegarde par programmes n'a pas encore été vérifiée sous Windows ni avec TLS ; testez la restauration avant de vous y fier.

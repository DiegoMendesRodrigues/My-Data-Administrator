# Annexe : ce que chaque base permet {#apendice}

Résumé des capacités. « Complet » signifie interroger, explorer, ouvrir et modifier les données, importer, exporter, administrer les tables et modéliser. Les limitations propres à chaque base figurent dans chaque élément. Plusieurs d'entre elles n'ont pas encore été vérifiées sur des serveurs réels.

## Relationnelles et embarquées {#apendice-relacionais}

- **SQLite** : complet. Sans utilisateurs ni sessions ; le vidage utilise `DELETE` ; la synchronisation de schéma ne modifie ni les colonnes ni les contraintes. Sauvegarde par copie.
- **DuckDB** : complet. Fichier, `:memory:` ou serveur. Sans utilisateurs ni supervision ; ne dessine pas les géométries ; le renommage d'une table échoue si quelque chose en dépend.
- **PostgreSQL** : complet, avec en plus le débogueur, les sessions, les métriques, les alertes, la sauvegarde et les utilisateurs.
- **SQL Server** : complet, sessions, métriques, alertes, sauvegarde sur le serveur et utilisateurs. La synchronisation ne modifie pas les valeurs par défaut.
- **MySQL et MariaDB** : complet, sessions, métriques, alertes, sauvegarde et utilisateurs. La structure n'a pas de transaction.
- **Oracle** : complet, avec une ligne par insertion. Sans supervision, sauvegarde ni carte.
- **Firebird** : complet, sans renommage de table et sans supervision ; sauvegarde uniquement avec `gbak`.
- **IBM Db2** : requêtes, explorateur, modification, importation, exportation, modèle et transfert vers des tables existantes. Sans comparaison de structure, recherche, carte, sauvegarde ni supervision. Nécessite le pilote d'IBM.
- **ODBC** : interroger, explorer les tables et les vues, ouvrir les données et exporter. Sans modification, importation, administration ni supervision ; sans tunnel.

## Services gérés {#apendice-gerenciados}

- **Amazon Aurora PostgreSQL, Google AlloyDB, Cloud SQL pour PostgreSQL** : comme PostgreSQL, sans débogueur ; identité du cloud disponible.
- **Amazon Aurora MySQL, Cloud SQL pour MySQL** : comme MySQL.
- **Amazon Aurora DSQL** : identité AWS uniquement ; sans clés étrangères, synchronisation ni supervision ; limites par transaction.
- **Azure SQL Database** : comme SQL Server, une base par connexion, sans sauvegarde.
- **Azure SQL Managed Instance, Cloud SQL pour SQL Server** : comme SQL Server, avec les limites du fournisseur.
- **SingleStore** : comme MySQL, sans supervision ni sauvegarde ; les clés étrangères ne sont pas appliquées. Jamais testé avec un serveur réel.

## Non relationnelles {#apendice-nao-relacionais}

Pour toutes, l'éditeur est en lecture seule, et il n'y a ni exportation, ni importation, ni transaction, ni modèle, ni transfert.

- **MongoDB** : modification de documents, collections, bases, index, vues, validateur et utilisateurs ; recherche ; sauvegarde avec `mongodump`.
- **FerretDB** : comme MongoDB, sans modification de documents, vues, validateurs ni sauvegarde.
- **CouchDB, Couchbase, Cosmos DB, DynamoDB, Cassandra** : modification d'un élément à la fois et administration des conteneurs et des index, selon la base. Sans sauvegarde. Utilisateurs dans CouchDB, Couchbase et Cassandra.
- **Redis et Valkey** : modifier des clés, vider une base logique, utilisateurs et sauvegarde avec `redis-cli`.

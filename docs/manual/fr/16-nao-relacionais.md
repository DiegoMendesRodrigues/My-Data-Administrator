# Bases non relationnelles {#nao-relacionais}

MongoDB, FerretDB, CouchDB, Couchbase, Azure Cosmos DB, DynamoDB, Cassandra, Redis et Valkey disposent d'un éditeur en **lecture seule** et de fenêtres spécifiques pour modifier, un élément à la fois.

## Comment interroger {#consultar-nosql}

Dans MongoDB, FerretDB et CouchDB, la commande est un JSON :

```json
{"find":"commandes","database":"boutique","filter":{"total":{"$gt":100}},"sort":{"total":-1},"limit":100}
{"countDocuments":"commandes","filter":{}}
```

Dans Redis et Valkey :

```json
{"scan":"user:*","limit":100}
{"read":"user:1"}
{"info":"memory"}
```

Dans Cassandra, une instruction CQL `SELECT`. Dans Couchbase, SQL++ `SELECT`. Dans DynamoDB, PartiQL `SELECT`. Dans Cosmos DB, un `SELECT` de l'API NoSQL :

```sql
SELECT * FROM "commandes" WHERE "id" = 'p1';
```

Chaque exécution n'accepte qu'une seule commande, et tout ce qui écrit est refusé. Dans DynamoDB, une requête sans clé de partition parcourt la table entière et peut engendrer des coûts.

## Explorer et ouvrir les données {#explorar-nosql}

Les champs affichés proviennent d'un échantillon de documents, un champ rare peut donc manquer. **Ouvrir les données** pagine les documents ou les clés ; dans Redis, la liste est triée par clé et ne se trie pas par colonne. Ces bases n'offrent ni exportation, ni importation, ni transactions. Les graphiques, le regroupement, le panneau Valeur et la carte fonctionnent sur les lignes chargées.

## Modifier des documents {#editar-documentos}

Dans le menu de la cellule (ou de la collection) : **Modifier le document...**, **Nouveau document...**, **Dupliquer le document...** et **Supprimer le document...**. La fenêtre lit l'élément sur le serveur, vous utilisez **Vérifier les modifications** puis **Écrire**. Si l'élément a changé depuis la lecture, rien n'est écrit : utilisez **Relire**. Les vues, les séries temporelles, les documents très volumineux et les clés qui ne changent pas sont en lecture seule ou peuvent seulement être supprimés. Chaque action est confirmée, envoyée une seule fois et bloquée sur les connexions en lecture seule.

## Modifier des clés Redis et Valkey {#editar-chaves}

Dans le menu : **Nouvelle clé...**, **Modifier la clé...**, **Définir l'expiration...** et **Supprimer la clé...**. Sont pris en charge : texte, hash, liste, ensemble, ensemble trié et stream. L'expiration actuelle est préservée. Les valeurs qui ne sont pas du texte UTF-8 se modifient en hexadécimal ; le renommage n'écrase jamais une autre clé. **Vider...** sur la base logique supprime toutes les clés de cette base et demande une confirmation.

## Bases, collections et index {#estruturas-nosql}

Selon la base, le menu de l'arborescence propose **Nouvelle base...**, **Supprimer la base...**, **Nouvelle collection...**, **Supprimer la collection ou la vue...**, **Renommer la collection...**, **Nouvel index...**, **Supprimer l'index...**, **Nouvelle vue...**, **Modifier la vue...**, **Validateur...**, **Nouveau scope...**, **Nouveau keyspace...**, **Nouvelle table...**, **Nouveau container...** et **Modifier la structure...**. Les définitions s'écrivent en JSON ; certaines s'exécutent sur le serveur, peuvent être longues ou facturées par le fournisseur (l'écran vous avertit).

## Utilisateurs {#usuarios-nosql}

Là où la base le permet (MongoDB, FerretDB, Redis, Valkey, CouchDB, Couchbase et Cassandra), le dossier **Sécurité** crée des utilisateurs et des autorisations, toujours avec un aperçu. Dans Redis, les changements disparaissent au redémarrage du serveur si vous ne les enregistrez pas sur celui-ci. DynamoDB et Cosmos DB utilisent les identités du cloud.

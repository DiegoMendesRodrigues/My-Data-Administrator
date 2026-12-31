# Connexions {#conexoes}

Une connexion conserve ce dont l'application a besoin pour atteindre une base : type, adresse, utilisateur et options. Le mot de passe est conservé dans le coffre du système d'exploitation (Gestionnaire d'informations d'identification sous Windows ; Secret Service sous Linux), jamais dans la base locale de l'application ni dans les journaux.

> Sous Linux, le coffre est utilisé via le programme `secret-tool`, du paquet `libsecret-tools`. Sans lui, les connexions avec mot de passe ne peuvent pas être enregistrées.

## Créer une connexion {#nova-conexao}
<!-- covers: newConnection -->

1. Choisissez **Base de données** › **Nouvelle connexion…** ({key:newConnection}).
2. Dans **Choisissez le type de base de données**, choisissez la base et cliquez sur **Suivant**.
3. Renseignez les informations.
4. Cliquez sur **Tester** pour vérifier. Le test n'enregistre rien.
5. Cliquez sur **Terminer** pour enregistrer, ou sur **Annuler**.

![Choix du type de base](shot:connection-type)

Les types disponibles comprennent SQLite, DuckDB, PostgreSQL, SQL Server, MySQL, MariaDB, Oracle, Firebird, IBM Db2, ODBC, MongoDB, FerretDB, CouchDB, Couchbase, Azure Cosmos DB, Redis, Valkey, Cassandra, Amazon DynamoDB et des services gérés d'Amazon, Google, Microsoft et SingleStore.

Le bouton **Retour** revient au choix du type (uniquement pour les nouvelles connexions). Le type d'une connexion enregistrée ne peut pas être changé.

## Les champs de la connexion {#campos-conexao}

![Informations de la connexion](shot:connection-settings)

Dans l'onglet **Principal** :

- **Nom** : la façon dont la connexion apparaît dans le panneau.
- **Authentification** : **Sans authentification**, **Utilisateur et mot de passe**, **Intégrée** ou **Identité externe**, selon la base.
- **Nom d'hôte (FQDN)** et **Port**, pour les bases sur serveur. Un port vide utilise le port par défaut, affiché en indication.
- **Fichier**, pour SQLite et DuckDB, avec le bouton **Parcourir...**.
- **Base de données (facultatif)** : la base initiale. Pour Redis et Valkey, c'est le **Numéro de base (facultatif)**, de 0 à 255.
- **Nom d'utilisateur** et **Mot de passe**. Lors d'une modification, laissez le mot de passe vide pour conserver celui qui est enregistré, ou cochez **Supprimer le mot de passe enregistré**. Si vous changez le serveur, l'utilisateur ou le chemin vers celui-ci (tunnel, proxy ou options du pilote), le mot de passe enregistré n'est pas utilisé, même pour tester : saisissez-le à nouveau.

L'onglet **Avancé** contient l'**Environnement**, le **Groupe (facultatif)**, l'option **Lecture seule** et **Exiger TLS**. L'environnement peut être **Local**, **Développement**, **Test**, **Préproduction**, **Production**, **Cloud** ou **Autre**. En **Production**, l'application demande davantage de confirmations (voir [Sécurité](#seguranca)).

L'onglet **Propriétés du pilote** n'apparaît que lorsque la base a ses propres options. Exemples : `aws_profile` et `region` (identité AWS), `tenant` (Microsoft Entra ID), `client_path` (dossier du client IBM pour Db2) et `query_port` (Couchbase). Les mots de passe ne vont jamais dans ces options.

> SQLite et DuckDB ne créent jamais de fichier à la connexion : un chemin erroné provoque une erreur. Pour créer une nouvelle base, voir ci-dessous.

## Créer une base SQLite ou DuckDB {#novo-banco-arquivo}
<!-- covers: newSqlite, newDuckDb -->

Utilisez **Base de données** › **Nouvelle base SQLite…** ou **Nouvelle base DuckDB…**. Choisissez le fichier ; l'application crée la base et vous enregistrez la connexion pour l'utiliser. Un fichier existant n'est jamais écrasé.

Dans DuckDB, l'adresse `:memory:` ouvre une base uniquement en mémoire, utile pour interroger des fichiers CSV, Parquet et JSON :

```sql
SELECT * FROM 'ventes.csv';
```

## Certificats (SSL) {#ssl}

L'onglet **SSL**, lorsqu'il existe, contient le **Mode SSL** et, selon la base, **Certificat CA**, **Certificat du serveur**, **Certificat client** et **Clé privée du client**. Les fichiers sont au format PEM, facultatifs, et la clé ne peut pas être protégée par un mot de passe. L'application ne conserve que le chemin. Si vous choisissez un mode qui ne valide pas complètement le serveur, un avertissement apparaît. Avec DuckDB sur un serveur, la connexion à un autre ordinateur utilise toujours TLS ; **Exiger TLS** vérifie aussi le certificat.

## Tunnel SSH et proxy {#tunel-ssh}

L'onglet **SSH/Proxy** permet d'atteindre la base par un chemin intermédiaire. Dans **Connexion**, choisissez **Directe**, **Tunnel SSH** ou **Proxy SOCKS5**.

Pour le tunnel SSH, indiquez le **Serveur SSH**, le **Port**, l'**Utilisateur** et l'**Authentification SSH** (**Mot de passe** ou **Clé privée**, avec **Fichier de clé** et **Phrase secrète de la clé**). Il est également possible de passer par un proxy pour atteindre le serveur SSH (**Proxy pour atteindre SSH**). Le proxy HTTP reçoit l'utilisateur et le mot de passe sans chiffrement, et l'écran vous en avertit.

À la première connexion, l'application affiche l'empreinte de la clé du serveur SSH. Vérifiez-la auprès de l'administrateur avant de cliquer sur **Faire confiance à la clé**. Si la clé change ensuite, la connexion est refusée ; si le changement est légitime, supprimez l'ancienne clé dans les [Préférences](#preferencias).

> Azure SQL, Cassandra, SQLite, DuckDB et ODBC n'acceptent ni tunnel ni proxy. Les bases de documents, CouchDB, Cosmos DB et DynamoDB utilisent le proxy SOCKS5 (direct ou par-dessus le tunnel). Tant que la connexion est ouverte, d'autres programmes de l'ordinateur peuvent utiliser le port local du tunnel.

## Identité du cloud {#identidade-nuvem}

Certains services acceptent l'**Identité externe** : AWS IAM, Microsoft Entra ID ou Google IAM. L'application demande un jeton de courte durée à chaque ouverture, à l'aide des informations d'identification déjà présentes sur l'ordinateur (par exemple, `aws sso login` ou `az login`). Aucun jeton n'est enregistré. Activez **Exiger TLS**. Avec Entra ID et Google, le jeton n'est envoyé qu'aux adresses officielles du service : utilisez le nom DNS que le fournisseur donne au serveur, et non une adresse IP ou un nom personnalisé.

## ODBC et Db2 {#odbc-db2}

Avec **ODBC**, choisissez la **Source de données** sous la forme `DSN=nom` ou `DRIVER=nom` (l'écran liste les **Sources et pilotes trouvés**) et le **Dialecte SQL du serveur**. Les attributs supplémentaires vont dans l'option `attributes`, sans mots de passe. ODBC offre l'interrogation, la navigation et l'exportation, sans modification.

Avec **Db2**, le pilote d'IBM n'est pas fourni avec l'application. Installez IBM Data Server Driver et, si nécessaire, indiquez le dossier dans `client_path`.

## La page Connecter {#pagina-conectar}
<!-- covers: connect -->

**Base de données** › **Connecter…** ({key:connect}) ouvre la liste des connexions. Filtrez par nom, groupe, connecteur ou adresse. Pour chaque connexion, vous pouvez **Ouvrir la session**, **Nouvelle session**, **Tester**, **Modifier**, **Dupliquer** ou **Supprimer**.

- **Ouvrir la session** affiche la session existante, s'il y en a déjà une. Utilisez **Nouvelle session** pour en ouvrir une autre.
- **Dupliquer** copie la connexion (et le mot de passe) avec le nom suivi de « (copie) ».
- **Supprimer** demande une confirmation et efface la connexion et le mot de passe enregistré. Cette action est irréversible, et une connexion avec une session ouverte ne peut pas être supprimée.

## Modifier et déconnecter {#editar-conexao}
<!-- covers: editConnection, disconnect -->

Sélectionnez la connexion dans le panneau et utilisez **Base de données** › **Modifier la connexion...** ({key:editConnection}). Le menu du clic droit propose également **Renommer**.

**Base de données** › **Déconnecter** ferme la session courante. S'il y a des scripts non enregistrés ou une transaction ouverte, l'application vous interroge d'abord.

## Sessions interrompues {#reconexao}

Les sessions ouvertes sur des serveurs sont maintenues actives et rouvertes quand la connexion est coupée. L'application vous en avertit : les variables, la base choisie avec `USE` et les tables temporaires reviennent à leur état par défaut. Une commande n'est jamais répétée d'elle-même. Si la coupure survient alors qu'une transaction est ouverte, le serveur l'annule et vous devez l'exécuter à nouveau. Db2 et DuckDB ne disposent pas de cette reconnexion.

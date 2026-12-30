# L'explorateur d'objets {#explorador}

Le panneau **Connexions** est une arborescence : groupes, connexions et, dans chaque connexion ouverte, les objets de la base. Une connexion établie est marquée d'un point vert. Développer une connexion fermée la connecte.

![L'arborescence des connexions ouverte](shot:explorer-tree)

## Ce qui apparaît dans l'arborescence {#arvore}

Selon la base, vous voyez des dossiers comme **Tables**, **Vues**, **Vues matérialisées**, **Collections**, **Index**, **Fonctions**, **Procédures**, **Séquences**, **Déclencheurs**, **Synonymes**, **Packages**, **Types de données** et **Tables étrangères**. Certaines bases organisent le tout dans des **Schémas**. Dans une table, on trouve **Colonnes**, **Clés**, **Clés étrangères**, **Index** et **Déclencheurs**.

Dans PostgreSQL et SQL Server, le dossier **Bases de données** permet d'ouvrir d'autres bases du serveur. Chaque base ouverte est une session à part.

Les listes très longues n'affichent que les premiers objets et le signalent. Un dossier vide peut signifier que l'utilisateur n'a pas l'autorisation de voir les objets.

## Actions sur la connexion {#menu-conexao}

Cliquez avec le bouton droit sur une connexion pour :

- **Éditeur SQL** : ouvre l'éditeur sur la session. Un double-clic sur une connexion établie fait de même.
- **Nouvelle connexion…**, **Modifier la connexion...** et **Renommer**.
- **Connecter**, **Déconnecter** et **Actualiser**.
- **Tester**, **Dupliquer** et **Supprimer**.
- **Importer des données...**, **Rechercher dans la base...** et **Comparer/Migrer**.
- **Vacuum de la base de données**, lorsque la base le propose.
- **Filtre...** : choisit les connexions affichées dans le panneau. Les connexions ouvertes restent visibles.
- **Effacer les filtres** : supprime le filtre.

## Actualiser l'arborescence {#atualizar-arvore}
<!-- covers: refreshConnection, refreshTables -->

Avec le focus sur le panneau, {key:refreshConnection} relit la connexion sélectionnée. Sur le dossier **Tables**, {key:refreshTables} ou l'élément **Actualiser** relit les tables.

## Groupes {#grupos}

Les groupes organisent les connexions. Le clic droit sur un groupe ou sur une zone vide du panneau propose :

- **Créer un groupe**
- **Renommer** et **Supprimer le groupe**
- **Gérer les groupes**, qui liste les groupes avec leur nombre de connexions
- **Filtre...** et **Effacer les filtres**, pour choisir les groupes affichés

Pour déplacer une connexion, faites-la glisser jusqu'au groupe voulu. Le groupe peut aussi être indiqué dans l'onglet **Avancé** de la connexion.

## Le dossier Tables {#pasta-tabelas}

Au clic droit sur le dossier **Tables** :

- **Éditeur SQL**
- **Créer une nouvelle table...**
- **Afficher toutes les tables**
- **Filtre...** : cochez les tables à afficher ; le choix vaut tant que la session est ouverte
- **Effacer les filtres**
- **Afficher le modèle** (voir [Modélisation](#modelagem))
- **Importer des données...** et **Transférer des tables...**
- **Actualiser**

Lorsqu'un filtre est actif, le dossier affiche une icône et le décompte, par exemple (3 sur 5).

Les autres dossiers ont des menus similaires, avec **Créer un nouvel index**, **Créer une nouvelle vue** et d'autres éléments selon le type.

## Le menu d'une table {#menu-tabela}

Le clic droit sur une table propose :

- **Ajouter aux favoris** (voir [Favoris](#favoritos))
- **Ouvrir les données** : affiche les lignes dans la grille. Un double-clic sur une table, une vue ou une collection fait de même.
- **Générer du SQL**, avec **SELECT**, **INSERT**, **UPDATE**, **DELETE**, **MERGE** et **DDL**. Le texte va dans l'éditeur ; rien n'est exécuté.
- **Modifier...**, avec **Colonnes**, **Clés**, **Clés étrangères**, **Références**, **Index** et **Déclencheurs** (voir [Écran de table](#tela-tabela))
- **Afficher le modèle**, **Exporter des données...**, **Importer des données...**, **Générer des données fictives...**, **Comparer les données avec...** et **Transférer des tables...**
- **Copier**, **Coller**, **Renommer**, **Vider la table**, **Supprimer la table** et **Vacuum de table**

Sur les colonnes, il y a **Afficher la colonne**. Sur les vues, **Supprimer la vue**. Certains objets proposent **Modifier la définition**, **Modifier la séquence**, **Actualiser les données de la vue** et **Supprimer l'objet**. Les éléments que la base ne prend pas en charge n'apparaissent pas.

## Favoris, signets et projet dans le panneau {#painel-projeto}

L'onglet **Projet** du panneau de navigation affiche le projet ouvert, ses fichiers, ses favoris et ses signets. Voir [Projets et Git](#projetos).

# Bienvenue dans My Data Administrator {#introducao}

My Data Administrator est une application de bureau pour travailler avec des bases de données. Elle vous permet de vous connecter à une base, d'explorer les tables, d'écrire et d'exécuter des commandes SQL, de modifier des données, d'importer et d'exporter des fichiers, de dessiner le diagramme des tables, de surveiller le serveur et bien plus encore.

L'application est open source (licence Apache 2.0) et fonctionne sous Windows 11 et sous Linux (Debian, MX Linux, Ubuntu, Linux Mint, Pop!_OS, Zorin OS et Fedora). Elle fonctionne uniquement sur votre ordinateur : il n'y a ni serveur central ni compte obligatoire.

Ce manuel s'adresse à ceux qui n'ont jamais utilisé l'application.

## La fenêtre du manuel {#janela-manual}
<!-- covers: userManual -->

Ouvrez le manuel avec **Aide** › **Manuel de l'utilisateur** ({key:userManual}). Il s'affiche dans sa propre fenêtre, dans la langue de l'interface.

- À gauche, le **Sommaire** liste les chapitres et les sections. Cliquez sur un élément pour vous y rendre.
- Le champ **Rechercher dans le manuel (Ctrl+F)**, en bas, cherche dans tout le manuel, sans tenir compte des majuscules ni des accents. Utilisez **Précédent** et **Suivant** (ou F3) pour parcourir les occurrences.
- Les textes mis en évidence comme liens mènent à une autre section.
- **Fermer** ferme la fenêtre.

## Comment lire ce manuel {#como-ler}

- Les noms de menus, de boutons et d'options apparaissent en gras, comme **Fichier** › **Préférences**.
- Les touches affichées sont celles configurées dans votre application. Si vous changez un raccourci, le manuel affiche la nouvelle touche.
- Les exemples utilisent une base SQLite de démonstration, décrite plus loin.
- Toutes les fonctions n'existent pas dans toutes les bases. Ce que votre base n'offre pas est désactivé, masqué ou accompagné d'une explication à l'écran. L'[annexe](#apendice) résume ce que chaque base permet.

## Premiers pas {#primeiros-passos}

1. Ouvrez l'application. La fenêtre s'ouvre agrandie, avec la zone centrale vide.
2. Créez une connexion avec **Base de données** › **Nouvelle connexion…**. Voir [Connexions](#conexoes).
3. Dans le panneau **Connexions**, à gauche, développez la connexion pour voir les objets de la base.
4. Ouvrez un éditeur SQL et exécutez une commande. Voir [Éditeur SQL](#editor-sql).

## La base de démonstration {#banco-demo}

Les exemples utilisent une petite base d'une boutique fictive, avec ces tables :

- `clients` (id, nom, ville, cree_le)
- `produits` (id, nom, prix, stock)
- `commandes` (id, client_id, date, total)
- `lignes_commande` (commande_id, produit_id, quantite, prix)

Il y a aussi la vue `vw_commandes_par_client` et deux index. Le script complet se trouve dans le fichier `demo.sql`, fourni avec ce manuel.

Pour créer la base :

1. Utilisez **Base de données** › **Nouvelle base SQLite…** et choisissez où enregistrer le fichier.
2. Enregistrez la connexion que l'application ouvre pour la nouvelle base, sous le nom de votre choix (par exemple, Boutique).
3. Ouvrez un éditeur SQL sur cette connexion, collez le contenu de `demo.sql` et exécutez le script entier avec {key:executeScript}.
4. Actualisez l'arborescence pour voir les tables.

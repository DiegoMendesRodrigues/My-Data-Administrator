# Projets, favoris, signets, Git et GitHub {#projetos}

Un projet est un dossier à vous contenant des scripts, des modèles et des documents. Le fichier `mda-project.json` conserve les références aux connexions par alias, sans adresse, utilisateur ni mot de passe.

## Créer et ouvrir un projet {#criar-projeto}
<!-- covers: newProject, openProject, closeProject, showProject -->

- **Projet** › **Nouveau projet** : indiquez le **Nom du projet** et le **Dossier du projet**. Sont créés le `mda-project.json`, les dossiers `Scripts`, `Modelos` et `Documentos`, le `.gitignore` et le `.gitattributes`.
- **Projet** › **Ouvrir un dossier comme projet** ouvre un dossier existant.
- **Projet** › **Fermer le projet** ferme le projet courant.
- **Projet** › **Afficher le panneau Projet** ({key:showProject}) ouvre l'onglet **Projet** dans le panneau.

Le panneau propose **Nouveau script**, **Nouveau dossier**, **Ouvrir**, **Renommer**, **Dupliquer**, **Supprimer** et **Copier le chemin relatif**. La suppression d'un fichier absent de tout commit est irréversible. **Retirer de la liste** oublie le projet sans supprimer le dossier.

Les scripts s'ouvrent et se modifient même sans connexion. Pour lier le projet à l'une de vos connexions, utilisez **Ajouter une connexion...** et **Définir la connexion...**. L'alias est publié avec le projet : n'utilisez pas de noms de serveurs. Les liens symboliques ne sont pas ouverts.

## Favoris {#favoritos}
<!-- covers: addFavorite -->

Sélectionnez une table, une vue ou une collection et utilisez **Projet** › **Ajouter aux favoris** ({key:addFavorite}), ou l'élément du menu de l'arborescence. Les favoris apparaissent dans le panneau Projet et peuvent être organisés en dossiers. Ils restent uniquement sur cet ordinateur.

## Signets {#marcadores}
<!-- covers: toggleBookmark, nextBookmark, previousBookmark -->

Les signets mémorisent des lignes d'un script enregistré du projet. Utilisez **Activer/désactiver le signet** ({key:toggleBookmark}), **Signet suivant** ({key:nextBookmark}) et **Signet précédent** ({key:previousBookmark}), ou cliquez à côté de la ligne.

## Git {#git}
<!-- covers: pageGit, gitCommit, gitFetch, gitPull, gitPush -->

L'application utilise le Git installé sur l'ordinateur (version 2.34 ou plus récente). S'il est introuvable, indiquez le **Dossier du programme Git**. Ouvrez la page avec **Projet** › **Git** ({key:pageGit}).

- **Créer un dépôt Git** crée un dépôt dans le dossier du projet.
- Dans **Modifications**, utilisez **Indexer** ou **Tout indexer** pour faire passer les fichiers dans **Indexé** ; **Désindexer** les retire. **Abandonner** fait perdre les modifications, après confirmation.
- **Différences** montre ce qui a changé et **Historique** les commits, avec **Restaurer cette version**.
- Saisissez **Ce qui a changé** et faites le commit (**Projet** › **Git: Commit**). **Commit et pousser** fait les deux.
- **Projet** › **Récupérer**, **Tirer** et **Pousser** synchronisent avec le dépôt distant. Le dépôt distant est en https ou SSH, sans mot de passe dans l'adresse (**Ajouter un dépôt distant**).
- Dans **Branches**, créez, changez, fusionnez ou supprimez (uniquement celles déjà fusionnées). En cas de conflits, choisissez **Utiliser ma version** ou **Utiliser la version reçue**, **Marquer comme résolu** et **Terminer la fusion**, ou **Abandonner la fusion**.

Avant de publier, l'application recherche dans les fichiers des mots de passe, des identifiants et des données et demande une confirmation ; cette vérification réduit les erreurs, mais ne garantit rien. Elle ne force pas les envois et ne fait pas de rebase, n'exécute pas les hooks et ne demande jamais votre mot de passe : utilisez Git Credential Manager ou l'agent SSH. Si la configuration du dépôt ordonne d'exécuter des programmes, le Git du projet reste désactivé, jusqu'à ce que vous utilisiez **Faire confiance à la configuration** (uniquement si vous l'avez créée vous-même).

## Cloner un dépôt {#clonar}
<!-- covers: cloneRepository -->

**Projet** › **Cloner un dépôt** : indiquez l'**Adresse du dépôt** et un **Dossier de destination** nouveau ou vide, vérifiez le résumé et cliquez sur **Écrire les fichiers**. Le dépôt est ouvert comme projet.

## GitHub {#github}
<!-- covers: pageGitHub -->

**Projet** › **GitHub** connecte votre compte avec un **Jeton d'accès personnel GitHub**, conservé dans le coffre du système. Le jeton ne sert qu'à l'API : le clonage et l'envoi utilisent vos identifiants Git ou SSH.

Vous pouvez lister et filtrer les dépôts, **Créer le dépôt**, **Renommer**, enregistrer la description, changer la branche par défaut, **Rendre privé** ou **Rendre public**, **Archiver**, **Supprimer le dépôt** (en saisissant le nom complet) et **Lier au projet ouvert**. Chaque modification demande une confirmation. **Retirer le compte** supprime le jeton ; révoquez-le aussi sur le site. Cette partie n'a pas encore été testée avec le GitHub réel.

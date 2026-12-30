# La fenêtre de l'application {#interface}

![La fenêtre principale](shot:main-window)

La fenêtre comporte, de haut en bas : la barre de menus, la barre d'outils principale, le panneau de navigation à gauche, la zone centrale avec des onglets, la barre de contexte et la barre d'état.

## Menus {#menus}

Les menus sont :

- **Fichier** : connexions et scripts, enregistrer, fermer l'onglet, actualiser, préférences et quitter.
- **Projet** : projets, favoris, signets, Git et GitHub.
- **Base de données** : créer, modifier, connecter, voir les sessions et déconnecter.
- **Éditeur SQL** : modèles de code, exécuter, expliquer le plan, transactions et onglets de l'éditeur.
- **Outils** : alertes, audit, sauvegarde, comparer, requêtes, historique, IA, modèle, supervision, recherche, transfert, génération de données et UUID.
- **Édition** : annuler, rétablir, couper, copier, coller et tout sélectionner.
- **Navigation** : précédent, suivant et **Atteindre** n'importe quelle page.
- **Fenêtre** : afficher ou masquer des parties de la fenêtre, et plein écran.
- **Aide** : manuel, raccourcis clavier, recherche de mises à jour et à propos.

> Dans **Fichier**, les éléments **Importer des données…** et **Exporter des données…** sont encore désactivés, tout comme **Aide** › **Rechercher des mises à jour**. Pour importer et exporter, utilisez les menus de l'arborescence et la grille de résultats (voir [Importer et exporter](#importar-exportar)).

## Barre d'outils et barres d'état {#barras}

La barre d'outils principale comporte des boutons avec info-bulle pour les actions les plus courantes : **Nouvelle connexion…**, **Connecter…**, **Nouvel éditeur SQL**, **Ouvrir un script…**, **Enregistrer**, **Exécuter**, **Annuler l'exécution**, **Précédent**, **Suivant**, **Actualiser**, des raccourcis vers certaines pages et **Préférences**.

La barre de contexte affiche la session active et une étiquette colorée indiquant l'environnement de la connexion (par exemple, verte en développement et rouge en production). Pendant qu'une commande s'exécute, elle affiche une barre de progression.

La barre d'état affiche l'état (**Prêt** ou **Aucun éditeur actif**), la ligne et la colonne du curseur, la taille de la sélection, si la connexion est **Modifiable** ou en **Lecture seule**, le type de base et l'encodage du fichier. Quand des alertes se sont déclenchées, elle le signale aussi (voir [Alertes](#alertas)).

## Panneau de navigation {#painel-navegacao}

Le panneau de gauche comporte les onglets **Connexions** et **Projet**. Faites glisser la séparation pour changer la largeur. Le bouton fléché du panneau le masque (**Masquer le panneau des connexions**) et la flèche au bord le fait revenir (**Afficher le panneau des connexions**).

## Onglets et navigation {#navegacao}
<!-- covers: back, forward, closePage, refresh -->

Chaque page (un éditeur de session, l'historique, la sauvegarde, etc.) s'ouvre comme un onglet dans la zone centrale. Un onglet dans lequel vous n'avez ni cliqué ni saisi se ferme tout seul quand un autre est ouvert. Les sessions ne se ferment jamais toutes seules.

- **Navigation** › **Précédent** ({key:back}) et **Suivant** ({key:forward}) parcourent l'historique des pages.
- **Navigation** › **Atteindre** liste toutes les pages.
- **Fichier** › **Fermer l'onglet** ferme l'onglet courant. Le × dans le titre de l'onglet fait de même.
- **Fichier** › **Actualiser** relit le contenu de la page courante.

## Fenêtre {#janela}
<!-- covers: showNavigator, showToolbar, showStatusBar, fullScreen, exit -->

Dans le menu **Fenêtre**, vous cochez ou décochez **Panneau de navigation**, **Barres d'outils** et **Barre d'état**, et vous activez le **Plein écran** ({key:fullScreen}). Le choix est enregistré et s'applique à la prochaine ouverture.

Pour fermer l'application, utilisez **Fichier** › **Quitter** ({key:exit}).

## Édition {#editar}
<!-- covers: undo, redo, cut, copy, paste, selectAll -->

Les éléments du menu **Édition** agissent sur l'éditeur SQL ou la zone de texte en cours d'utilisation :

- **Annuler** ({key:undo}) et **Rétablir** ({key:redo}).
- **Couper** ({key:cut}), **Copier** ({key:copy}) et **Coller** ({key:paste}).
- **Tout sélectionner** ({key:selectAll}).

Ces touches sont fixes et ne peuvent pas être changées.

## Messages et progression {#mensagens}

Le résultat d'une action (enregistrement, suppression, exportation, échec) apparaît dans une fenêtre avec une icône. Les validations de formulaire, le nombre de lignes et la progression restent sur la page elle-même. Les opérations longues affichent une barre de progression, souvent avec un bouton pour annuler.

## À propos de l'application {#sobre}
<!-- covers: about -->

**Aide** › **À propos** affiche la version, le développeur, la licence (**Lire la licence**) et des liens vers le site web et GitHub.

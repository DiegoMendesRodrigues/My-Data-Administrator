# Préférences, raccourcis et dossier de données {#preferencias}

## Préférences {#janela-preferencias}
<!-- covers: preferences -->

**Fichier** › **Préférences** ouvre une fenêtre dédiée.

![La fenêtre des préférences](shot:preferences)

- **Thème** : **Suivre le système**, **Clair** ou **Sombre**.
- **Langue** : **Suivre le système**, **Português (Brasil)**, **Português (Portugal)**, **English**, **Español**, **Deutsch** ou **Français**. S'applique à la réouverture.
- **Éléments visibles** : panneau, barres d'outils et barre d'état.
- **Dossier de données** (voir ci-dessous).
- **Modèles de code...** ouvre la fenêtre des modèles.
- **Clés de serveurs SSH approuvées** : liste les clés ; **Supprimer la clé** permet de faire confiance à une nouvelle.

Le thème, la langue et le dossier ne s'appliquent qu'après **Enregistrer**. **Annuler** abandonne.

## Dossier de données {#pasta-dados}

C'est là que se trouvent la base locale de l'application, les journaux et les sauvegardes. Par défaut, il s'agit de `%LOCALAPPDATA%\MyDataAdministrator` sous Windows et de `~/.local/share/MyDataAdministrator` sous Linux.

Quand vous choisissez un autre dossier, la base locale y est copiée à la prochaine ouverture ; l'ancienne n'est pas supprimée. Le nouveau dossier ne peut pas se trouver à l'intérieur de l'actuel. S'il contient déjà une base de l'application, c'est elle qui sera utilisée (vos connexions actuelles n'y apparaîtront pas). Si le dossier est introuvable à l'ouverture, l'application ne crée rien et propose **Utiliser le dossier par défaut**. La variable d'environnement `MDA_DATA_DIR` l'emporte sur le choix.

Les mots de passe ne sont pas dans ce dossier : ils sont dans le coffre du système. Les journaux n'enregistrent pas les mots de passe.

## Chiffrement de la base locale {#banco-cifrado}

La base locale de l’application (connexions, historique, brouillons et audit) est chiffrée. La clé se trouve uniquement dans le coffre de mots de passe du système. Au premier lancement de cette version, la base existante est convertie. **Copiez d’abord le dossier de données** si vous ne voulez pas compter sur la seule conversion. Sans coffre disponible, la base reste non chiffrée et la barre d’état le signale. Si la clé est perdue, l’application ne supprime rien et propose de commencer une nouvelle base en conservant l’ancienne.

## Nouvelles versions {#atualizacoes}
<!-- covers: checkUpdates -->

**Aide** › **Rechercher des mises à jour** consulte la version actuelle publiée sur le site web de My Data Administrator et répond dans une fenêtre : **À jour**, si vous utilisez déjà la version actuelle, ou **Nouvelle version**, avec le bouton **Télécharger la nouvelle version**, qui ouvre le site web. L’application ne télécharge et n’installe rien. Si la consultation échoue, la barre d’état l’indique. La recherche automatique, une fois par jour, est désactivée et s’active dans les **Préférences** ; elle ne prévient que dans la barre d’état.

## Raccourcis clavier {#atalhos}
<!-- covers: shortcuts -->

**Aide** › **Raccourcis clavier** liste toutes les fonctions, par zone.

![La fenêtre des raccourcis clavier](shot:shortcuts)

- **Modifier** : appuyez sur la nouvelle combinaison (Échap annule).
- **Retirer** : supprime le raccourci.
- **Rétablir les valeurs par défaut** : revient à l'état d'origine.

Sont acceptées les touches F1 à F24 (seules ou avec Maj) et Ctrl ou Alt avec une autre touche que l'éditeur n'utilise pas. Si la combinaison existe déjà, l'application demande s'il faut la remplacer. Les raccourcis marqués **Fixe** appartiennent à l'éditeur, au diagramme ou au système. Plusieurs fonctions n'ont pas de touche par défaut ; vous pouvez en choisir une. Sous Linux, la méthode de saisie (IBus) peut intercepter certaines touches, comme celle de la génération d'UUID.

## Limitations connues {#limitacoes-conhecidas}

L'accessibilité de l'éditeur SQL avec les lecteurs d'écran est limitée (il n'indique pas la ligne, le caractère ni la sélection). Plusieurs fonctions n'ont pas été vérifiées sur toutes les bases et tous les systèmes ; testez sur une base jetable avant de les utiliser en production.

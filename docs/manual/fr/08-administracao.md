# Administration et objets de la base {#administracao}

Créer, modifier et supprimer des tables, des index et d'autres objets, sans écrire de SQL. Chaque action affiche la commande avant de l'exécuter et exige une confirmation.

## Créer une table {#tela-tabela}
<!-- covers: newTable -->

Au clic droit sur le dossier **Tables**, choisissez **Créer une nouvelle table...** ({key:newTable}).

![L'écran de nouvelle table](shot:admin-create-table)

En haut se trouvent le **Nom de la table**, la **Description de la table** (toutes les bases ne la conservent pas) et, le cas échéant, le type. Les onglets sont :

- **Colonnes** : **Nom de la colonne**, **Type de données**, **Longueur**, **Non nul**, **Incrémentation automatique**, **Clé primaire**, **Par défaut** et **Description**
- **Clés** : clés uniques composées et contraintes `CHECK`
- **Clés étrangères** : colonnes, **Table cible**, colonnes cibles, **À la suppression** et **À la mise à jour**
- **Index** : nom, colonnes et **Unique**
- **Références** : clés d'autres tables qui pointent vers celle-ci
- **Déclencheurs** : ouvre un modèle dans l'éditeur
- **DDL** : la commande, mise à jour pendant que vous remplissez
- **Virtuel** : éléments qui n'existent que dans l'application et ne sont pas conservés à la fermeture de l'onglet

Cliquez sur **Enregistrer**, vérifiez la commande et utilisez **Confirmer et créer**. **Restaurer** abandonne ce que vous avez changé. Si la création s'arrête en cours de route, l'application indique combien d'étapes ont été appliquées.

## Modifier une table {#alterar-tabela}

Dans le menu de la table, **Modifier...** ouvre le même écran à l'onglet choisi. Lors de l'enregistrement, vérifiez les commandes et utilisez **Confirmer et exécuter**. Dans certains cas, l'écran refuse des changements qui feraient perdre des informations (par exemple, un index partiel) et demande de passer par l'éditeur SQL.

Les bases qui ne prennent pas en charge l'écran affichent l'avertissement. Firebird ne permet pas de renommer les tables, et dans SQLite certaines modifications de colonne ne sont pas possibles.

## Copier et coller une table {#copiar-tabela}
<!-- covers: copyTable, pasteTable -->

Sélectionnez la table et utilisez {key:copyTable} ; sélectionnez la destination et utilisez {key:pasteTable} (ou **Copier** et **Coller** dans le menu). La fenêtre **Coller la table** demande le **Nom de la nouvelle table**, permet **Copier aussi les données** et affiche la commande dans **Vérifier la commande**. Les clés étrangères ne sont pas copiées.

## Renommer, vider et supprimer {#renomear-excluir}
<!-- covers: renameTable, dropTable -->

- **Renommer** ({key:renameTable}) : ne met pas à jour les vues et les procédures qui utilisent la table.
- **Vider la table** : efface les lignes et conserve la table. Dans SQLite et Firebird, c'est un `DELETE`, qui déclenche les déclencheurs.
- **Supprimer la table** ({key:dropTable}) : supprime la table et les données.

Les trois affichent la fenêtre avec le **Script qui sera exécuté** et demandent **Exécuter**. Avec un profil en lecture seule, l'action est bloquée. Dans MySQL et d'autres, la base valide l'instruction immédiatement : impossible de revenir en arrière.

## Schémas, vues et autres objets {#outros-objetos}
<!-- covers: createSchema, dropSchema, dropView, dropObject, refreshView, alterSequence, editDefinition -->

Selon la base, le menu propose :

- **Nouveau schéma** et **Supprimer le schéma**
- **Supprimer la vue** et **Supprimer l'objet**
- **Actualiser les données de la vue** (vue matérialisée ; ceux qui la lisent attendent la fin)
- **Modifier la séquence** : incrément, minimum, maximum, cache, valeur suivante et cycle
- **Modifier la définition** : ouvre le texte de l'objet dans l'éditeur

Pour créer, utilisez les éléments **Nouvelle séquence**, **Nouvelle fonction** ou **Nouvelle procédure** des dossiers. Les routines surchargées (même nom) doivent être modifiées via l'éditeur.

## Vacuum {#vacuum}

**Vacuum de table** et **Vacuum de la base de données** existent dans PostgreSQL et DuckDB ; dans SQLite, seulement celui de la base. Dans DuckDB, il ne met à jour que les statistiques.

## Dossiers du serveur {#pastas-servidor}

Sous la connexion peuvent apparaître **Bases de données**, **Informations système** et **Administrer**. Double-cliquez sur un élément (ou utilisez **Propriétés**) pour voir les détails et la définition. **Nouveau...** dans le menu du dossier crée l'objet quand la base le permet ; **Voir le script** affiche la commande et **Confirmer et exécuter** l'exécute. Certaines commandes peuvent seulement être copiées (**Copier la commande**) et exécutées sur le serveur.

**Administrer** › **Tâches** conserve un script ou un chemin de sauvegarde. Une tâche ne s'exécute que lorsque vous l'ouvrez ; il n'y a pas de planification.

Pour créer une base, utilisez **Nouvelle base...** (ou le dossier **Bases de données**), lorsqu'elle existe.

## Utilisateurs et autorisations {#usuarios}

Le dossier **Sécurité**, avec **Utilisateurs** et **Rôles**, apparaît là où la base le propose (PostgreSQL, SQL Server, MySQL, MariaDB, Oracle, Firebird et d'autres). Utilisez **Nouvel utilisateur...** ou **Nouveau rôle...** dans le menu du dossier, ou double-cliquez sur un élément.

L'écran comporte **Général**, **Membre de**, **Membres** et **Privilèges**. Chaque champ est accompagné d'une explication. Le déroulement est le suivant :

1. Remplissez les champs et cliquez sur **Enregistrer**. L'application affiche le SQL dans **Modifications en attente**, avec le mot de passe masqué.
2. Vérifiez avec **Voir le SQL**.
3. Cliquez sur **Appliquer**, ou sur **Abandonner**.

Pour accorder, choisissez le privilège et l'objet dans **Accorder une autorisation** ; pour retirer, sélectionnez la ligne et cliquez sur **Révoquer la sélection**. Pendant l'exécution des commandes, un échec en cours de route peut laisser le changement partiel. L'application vous alerte si vous modifiez votre propre accès, le `PUBLIC` ou le dernier superutilisateur. Si vous changez le mot de passe de la connexion elle-même, elle demande s'il faut mettre à jour le mot de passe enregistré.

Le groupe `PUBLIC` est en lecture seule. SQLite et DuckDB n'ont pas d'utilisateurs.

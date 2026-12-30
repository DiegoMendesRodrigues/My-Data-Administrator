# Comparer, synchroniser et transférer {#comparar-transferir}

Ces écrans transportent la structure et les données d'une base vers une autre. Ils valent pour les bases relationnelles, et chacun montre ce qu'il va faire avant d'agir.

## Comparer les structures {#comparar-estrutura}
<!-- covers: pageCompare -->

**Outils** › **Comparer**, onglet **Structure** (ou **Comparer/Migrer** dans le menu de la connexion).

![La comparaison de schémas](shot:compare-schema)

1. Dans **Structure souhaitée**, choisissez une connexion ouverte ou **Ouvrir un modèle…**.
2. Dans **Structure actuelle**, choisissez la connexion qui sera mise à jour.
3. Si vous le souhaitez, cochez **Conserver les tables qui n'existent que dans la structure actuelle**.
4. Cliquez sur **Comparer**.

Le résultat sépare les **Différences**, les **Incompatibilités** et le **Non vérifiable**, signale ce qui est **Destructif** et affiche le **Script proposé (aperçu)**. Vous pouvez utiliser **Exporter…**.

Pour appliquer, cliquez sur **Appliquer à la connexion actuelle…**, vérifiez le résumé et utilisez **Confirmer et exécuter**. Si la base a changé depuis la comparaison, il faut comparer à nouveau. Là où il existe une transaction pour la structure, un échec annule tout ; dans MySQL, MariaDB et d'autres, les étapes précédentes restent appliquées, et l'application vous en avertit. Les connexions en lecture seule sont bloquées. L'**Historique des synchronisations** liste les applications. Db2 et Aurora DSQL n'appliquent pas de scripts de synchronisation.

**Copier les données** transporte les lignes vers des tables vides de la cible ; cocher **Remplacer les données de la cible** efface les données existantes, après avoir montré ce qui sera effacé et demandé une confirmation.

## Comparer les données {#comparar-dados}

Utilisez l'onglet **Données** de la page **Comparer**, ou **Comparer les données avec...** dans le menu de la table.

1. Choisissez la source, la cible et les tables.
2. Choisissez la **Clé** et, si vous le souhaitez, ignorez des colonnes ou cochez **Ignorer les espaces de fin**, **Un texte vide équivaut à NULL**, **Précision des dates** et **Décimales**.
3. Cliquez sur **Comparer les données**. Le résultat affiche **Identiques**, **Différentes**, **Uniquement dans la source** et **Uniquement dans la cible**, et peut être enregistré comme rapport.

Pour aligner la cible, dans **Synchroniser la cible**, cochez **Insérer ce qui n'existe que dans la source**, **Mettre à jour les lignes différentes** et/ou **Supprimer ce qui n'existe que dans la cible** (décoché au départ) et cliquez sur **Synchroniser**. Tout s'exécute dans une transaction. La table a besoin d'une clé primaire ou unique non nulle, et il existe des limites de taille (des millions de lignes et 100 000 modifications).

## Transférer une table {#transferir}
<!-- covers: pageTransfer -->

**Outils** › **Transférer** copie les lignes d'une table vers une autre, dans une autre base.

![Le transfert de tables](shot:transfer)

1. Ouvrez les deux connexions.
2. En mode **Une table**, choisissez **Source**, **Cible**, **Table source** et **Table cible**. La table cible doit exister.
3. Cliquez sur **Analyser** et vérifiez les lignes et les colonnes.
4. Si la cible contient déjà des lignes, choisissez entre ignorer celles qui existent déjà, vider d'abord la cible ou tout copier.
5. Cliquez sur **Confirmer et copier**.

Là où il existe une transaction, un échec annule tout. Sans elle, l'application vous avertit que les lignes déjà écrites restent.

## Transférer plusieurs tables {#transferir-lote}

En mode **Plusieurs tables** (ou **Transférer des tables...** dans le menu de la table ou du dossier), cochez les **Tables de la source**, choisissez l'action de chacune (**Automatique**, **Créer**, **Utiliser l'existante vide** ou **Ignorer**) et analysez. L'application affiche le plan de solutions (ce qui sera adapté ou non recréé) et les **Commandes qui seront exécutées**. Confirmez une seule fois. À la fin, enregistrez le rapport (**Enregistrer le rapport TXT**, **Enregistrer en CSV** ou **Enregistrer en XLSX**).

Si un transfert est interrompu, la page liste les tables qui ont pu rester en arrière ; rien n'est supprimé automatiquement. Les colonnes spatiales ne sont pas copiées.

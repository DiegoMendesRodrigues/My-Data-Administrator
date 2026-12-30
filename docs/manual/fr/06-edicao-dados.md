# Modifier les données et transactions {#edicao-dados}

Vous modifiez les données dans la grille d'une table ouverte, sans écrire de SQL. Rien n'est écrit sans que vous le demandiez.

## Quand la grille est modifiable {#quando-editar}

La ligne est identifiée par la clé primaire ou, à défaut, par un index unique sans valeurs nulles. Sont en lecture seule :

- les tables sans clé
- les vues
- les connexions marquées en **Lecture seule**

Le résultat d'un `SELECT` saisi dans l'éditeur n'est pas modifiable directement : ouvrez la table avec **Ouvrir les données**.

## Modifier une cellule {#editar-celula}
<!-- covers: editCell -->

1. Double-cliquez sur la cellule, appuyez sur {key:editCell} ou utilisez **Modifier la cellule**. La valeur va dans le panneau **Valeur**.
2. Modifiez la valeur. Entrée l'applique, Échap l'annule.
3. Cliquez sur **Enregistrer** en bas (ou sur **Annuler** pour abandonner).

**Définir NULL** enregistre une valeur vide. Les nombres et les dates utilisent le format ISO, par exemple `1234.50` et `2026-12-20T08:30:00`. Les dates au format jour/mois sont refusées. Les binaires jusqu'à 8 Kio se modifient en hexadécimal.

Modifier une colonne de clé demande une confirmation, car d'autres tables peuvent être modifiées en même temps (ou l'enregistrement peut être refusé).

## Ajouter, dupliquer et supprimer des lignes {#linhas}

En bas : **Ajouter une ligne**, **Dupliquer la ligne** et **Supprimer la ligne**. Dans une nouvelle ligne, un champ vide utilise la valeur par défaut de la colonne.

![Le formulaire d'une ligne](shot:row-edit)

Le formulaire de la ligne propose **Enregistrer les modifications**, qui écrit immédiatement (en production, une confirmation est encore demandée). La suppression ouvre une fenêtre avec la question ; une fois confirmée, elle efface cette ligne.

## Coller plusieurs cellules {#colar-celulas}

Copiez un bloc depuis un tableur, sélectionnez la première cellule et utilisez **Coller** (ou Ctrl+V). C'est tout ou rien : si une colonne ne peut pas être modifiée, rien n'est collé. Les lignes entrent dans la liste des **Modifications en attente** pour que vous puissiez les vérifier.

Tant qu'il y a des modifications en attente, la pagination, le tri, les filtres et la fermeture sont bloqués jusqu'à ce que vous enregistriez ou ignoriez.

## Comment fonctionne l'enregistrement {#gravacao}

À l'enregistrement, l'application écrit tout dans une transaction. Chaque commande doit affecter exactement une ligne. Si quelqu'un d'autre a modifié ou supprimé la ligne après que vous l'avez lue, rien n'est écrit : actualisez et recommencez.

Si la connexion est coupée au moment précis de l'écriture, l'application vous avertit que le résultat est impossible à connaître. Vérifiez les données avant de réessayer.

## Transaction manuelle {#transacao}
<!-- covers: toggleAutoCommit, commitTransaction, rollbackTransaction -->

Par défaut, la **Validation automatique** est activée : chaque commande est validée immédiatement. Pour regrouper plusieurs commandes :

1. Désactivez la **Validation automatique** (dans la barre de l'éditeur, ou avec **Éditeur SQL** › **Activer/désactiver la validation automatique**).
2. Si vous le souhaitez, choisissez le **Niveau d'isolation** (celui du serveur par défaut).
3. Exécutez vos commandes.
4. Cliquez sur **Valider (Commit)** pour écrire, ou sur **Annuler (Rollback)** pour abandonner (également avec **Éditeur SQL** › **Valider la transaction** et **Annuler la transaction**).

```sql
UPDATE produits SET stock = stock - 2 WHERE id = 3;
INSERT INTO lignes_commande (commande_id, produit_id, quantite, prix) VALUES (20, 3, 2, 32.00);
```

L'écran indique combien de modifications sont ouvertes et depuis combien de temps, car la transaction peut retenir des verrous sur le serveur. À la fermeture de la session, choisissez **Valider et fermer** ou **Annuler et fermer**. Avec la validation automatique désactivée, utilisez les boutons, et non un `COMMIT` saisi. Certains serveurs valident d'eux-mêmes la transaction en exécutant certaines commandes (comme les commandes de structure dans MySQL) ; l'application vous en avertit.

Tant qu'une transaction est ouverte, les actions qui écrivent en dehors de l'éditeur sont refusées.

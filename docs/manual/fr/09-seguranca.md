# Sécurité : confirmations, lecture seule, audit et historique {#seguranca}

L'application aide à éviter les accidents. L'autorisation finale appartient toujours à la base : en production, utilisez un utilisateur disposant du minimum d'autorisations.

## Confirmations {#confirmacoes}

Avant d'exécuter, l'application analyse la commande :

- `DROP`, `TRUNCATE`, `DELETE` ou `UPDATE` sans `WHERE` et `ALTER ... DROP` demandent une confirmation dans tous les environnements.
- Sur les connexions de **Production**, les commandes qui modifient des données ou la structure, les commandes administratives et celles qui n'ont pas pu être classées demandent aussi une confirmation.
- Les lectures passent directement.

```sql
DELETE FROM lignes_commande;
```

![La demande de confirmation](shot:confirmation)

Un avertissement apparaît en haut de l'onglet. Cliquez sur **Exécuter quand même** ou sur **Annuler**. La confirmation vaut une seule fois, pendant peu de temps et uniquement pour ce texte ; si vous annulez, rien n'est envoyé au serveur.

## Lecture seule {#somente-leitura}

Cochez **Lecture seule** dans l'onglet **Avancé** de la connexion. L'application bloque tout ce qui n'est pas une lecture, et chaque base applique aussi sa propre protection. Avec ODBC, la protection se limite à l'analyse de la commande.

## Audit {#auditoria}
<!-- covers: pageAudit -->

**Outils** › **Audit** enregistre ce qui a modifié, ou tenté de modifier, les bases : opérations, blocages et confirmations. Les lectures n'y figurent pas. Le texte SQL et les valeurs ne sont jamais conservés, seulement un code de vérification.

![La page d'audit](shot:audit)

Filtrez par connexion et par résultat. La liste présente **Date et heure**, **Connexion**, **Opération**, **Cible**, **Résultat** et **Détails**, avec 50 enregistrements par page (**Précédente** et **Suivante**).

Dans **Journal d'audit**, vous activez ou désactivez **Enregistrer les événements d'audit** et définissez la **Conservation (jours)** et le **Nombre maximal d'événements** (par défaut : activé, 7 jours, 1 500). Il y a également le bouton d'effacement, avec confirmation.

## Historique des commandes {#historico}
<!-- covers: pageHistory -->

**Outils** › **Historique** affiche ce que vous avez exécuté, avec succès, échec, annulation ou blocage.

![L'historique des commandes](shot:history)

- Filtrez par **Connexion**.
- **Ouvrir dans l'éditeur** ajoute le texte à l'éditeur d'une session ouverte de la connexion, sans l'exécuter.
- **Supprimer** efface une entrée ; **Effacer l'historique** efface tout, avec confirmation.

Dans **Paramètres de l'historique**, choisissez le **Mode** :

- **Texte complet** (par défaut) : enregistre le texte, sauf ce qui semble contenir des mots de passe.
- **Métadonnées uniquement** : enregistre la date, la durée, le résultat et un code de la commande.
- **Désactivé** : n'enregistre rien, et les brouillons de l'éditeur ne sont pas enregistrés.

Définissez aussi la **Conservation (jours)** et le **Nombre maximal d'entrées** (par défaut : 90 jours et 10 000) et cliquez sur **Enregistrer les paramètres**. Les textes très longs sont tronqués. L'historique reste uniquement sur votre ordinateur.

# Supervision : sessions, requêtes et alertes {#monitoramento}

Ces pages fonctionnent avec PostgreSQL, SQL Server, MySQL et MariaDB (et les services qui en sont dérivés, avec des limites d'autorisation). Les données proviennent du serveur lui-même.

## Sessions et blocages {#sessoes}
<!-- covers: sessions -->

**Base de données** › **Sessions** ({key:sessions}) montre qui est connecté au serveur et qui bloque qui.

- Cliquez sur **Actualiser**, ou cochez **Actualiser toutes les 5 s**.
- Le tableau **Sessions ouvertes** montre l'utilisateur, la base, l'origine, l'état, la durée, l'attente et l'instruction.
- **Attentes sur verrou** montre l'arborescence des blocages (**Afficher sous forme de liste** change la vue).
- **Mettre fin à la session** demande une confirmation (**Terminer quand même** ou **Conserver**) et figure dans l'audit. La session de l'application elle-même est signalée et ne peut pas être terminée.

Si l'utilisateur ne peut pas lire les blocages, la liste des sessions reste affichée et l'écran en explique la raison.

## Métriques {#metricas}
<!-- covers: pageMetrics -->

**Outils** › **Supervision** affiche des graphiques des connexions ouvertes, des sessions actives, des transactions par seconde, du taux de succès du cache et de la taille des bases. Choisissez la connexion et la **Période** (de 15 minutes à 7 jours). Passez la souris pour voir la valeur à un instant donné.

La collecte a lieu toutes les 30 secondes tant que la connexion est ouverte (ou utilisez **Collecter maintenant**). Les données restent uniquement sur cet ordinateur, pendant 7 jours.

## Requêtes, plans et index {#consultas}
<!-- covers: pageQueries -->

**Outils** › **Requêtes** aide à découvrir ce qui ralentit la base.

![La page des requêtes et des plans](shot:queries-plan)

- **Les plus coûteuses** : cliquez sur **Charger**. Les nombres sont cumulés par le serveur. PostgreSQL requiert l'extension `pg_stat_statements` ; MySQL et MariaDB, le `performance_schema`.
- **Plan** : écrivez une instruction et cliquez sur **Afficher le plan**. L'instruction n'est pas exécutée.
- **Index** : indications sur les index qui pourraient manquer ou être superflus.

## Expliquer le plan dans l'éditeur {#explicar-plano}
<!-- covers: explainPlan -->

Dans l'éditeur, **Expliquer le plan** ({key:explainPlan}), disponible dans le menu **Éditeur SQL**, dans la barre latérale de l'éditeur et dans le menu contextuel, ouvre l'onglet **Plan** avec les étapes en arborescence, l'étape la plus coûteuse et le **Texte d'origine**. Cela fonctionne avec PostgreSQL, SQL Server, MySQL, MariaDB, SQLite et DuckDB.

```sql
SELECT * FROM commandes WHERE client_id = 1;
```

Dans l'onglet du plan :

- **Graphique** : montre les étapes sous forme de boîtes.
- **Copier le plan d'origine**.
- **Garder pour comparer** et **Comparer avec le plan gardé** : comparez avant et après la création d'un index.
- **Exécuter et mesurer** (lectures, sauf avec SQLite) : demande d'abord, exécute réellement et annule la transaction. Les effets en dehors de celle-ci ne sont pas annulés, et en production l'avertissement est appuyé.

## Alertes {#alertas}
<!-- covers: pageAlerts -->

**Outils** › **Alertes** prévient quand une mesure dépasse le seuil.

1. Choisissez la connexion, la **Métrique**, la **Condition** (**supérieur à** ou **inférieur à**), le **Seuil** et la **Fenêtre (minutes)**.
2. Cliquez sur **Ajouter une règle**.

Chaque règle peut être activée, désactivée, mise en sourdine (**Mettre en sourdine 1 h**) ou supprimée. Les alertes déclenchées apparaissent dans la barre d'état, où vous pouvez les écarter. L'**Historique** montre quand elles se sont déclenchées et sont revenues à la normale. L'évaluation ne s'exécute que lorsque l'application est ouverte et la connexion active ; rien n'est envoyé par e-mail.

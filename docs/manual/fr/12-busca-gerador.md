# Rechercher dans la base et générer des données {#busca-gerador}

Deux outils pour les bases relationnelles (la recherche fonctionne aussi avec MongoDB).

## Rechercher dans la base {#buscar}
<!-- covers: searchDatabase -->

**Outils** › **Rechercher dans la base...** (ou le menu de la connexion ou de la base) cherche dans toute la base. La recherche utilise sa propre session, ne fait que lire et n'enregistre ni le terme ni les extraits.

![La recherche dans la base](shot:search)

Onglet **Objets** : saisissez le **Texte à rechercher** et cliquez sur **Rechercher**. Il cherche les noms de tables, colonnes, vues, routines, index et déclencheurs ; cochez **Chercher aussi dans le texte des définitions** pour examiner le contenu. Un double-clic, ou Entrée, localise l'objet dans l'explorateur.

Onglet **Données** : cherche le texte dans les lignes. Choisissez le **Schéma**, cochez si vous souhaitez inclure les nombres, les dates et les UUID, cliquez sur **Voir ce qui sera lu** puis sur **Lancer la recherche**. Un double-clic ouvre la table filtrée sur la colonne trouvée.

Exemple : chercher `Vent` dans l'onglet Données de la base de démonstration trouve le client Librairie Vent du Sud.

La recherche ne distingue pas les majuscules des minuscules. Il existe des limites (par table, au total et de durée) ; ce qui a été laissé de côté apparaît dans **Non parcourus**. En production, la recherche lit des tables entières et peut peser sur le serveur. Dans MongoDB, seuls les champs d'un échantillon sont parcourus.

## Générer des données fictives {#gerador}
<!-- covers: generateData -->

**Générer des données fictives...** (menu **Outils** ou de la table) insère des lignes inventées, utiles pour les tests. L'outil ne fait qu'insérer, il ne modifie ni ne supprime jamais.

![Le générateur de données fictives](shot:data-generator)

1. **Tables et quantité** : définissez les **Lignes** et la **Graine** (la même graine produit les mêmes données). Les tables référencées sont incluses automatiquement.
2. **Générateurs** : pour chaque colonne, choisissez nom, e-mail, ville, code postal, nombre, date, liste de valeurs, **Ne pas remplir** et d'autres ; définissez le pourcentage de **Nuls (%)**.
3. **Aperçu** : rien n'est écrit.
4. **Confirmation** : cliquez sur **Écrire les lignes** ou sur **Ne pas écrire**.
5. **Rapport** : peut être enregistré.

Utilisez **Suivant**, **Retour** et **Fermer**. Les CPF et CNPJ (identifiants brésiliens) générés sont volontairement invalides ; les numéros de téléphone peuvent exister réellement. Les contraintes `CHECK` ne sont pas interprétées et la base peut refuser des lignes. Les connexions en lecture seule n'écrivent pas, et en production l'avertissement est appuyé. Il est impossible de revenir en arrière ensuite.

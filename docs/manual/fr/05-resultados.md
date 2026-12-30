# Résultats et grille {#resultados}

Les résultats apparaissent sous l'éditeur et aussi quand vous utilisez **Ouvrir les données** sur une table. La ligne du résultat indique la commande qui l'a produit.

## Trois vues {#visoes}

Les onglets à gauche permettent de basculer entre :

- **Grille** : lignes et colonnes
- **Texte** : le résultat sous forme de texte
- **Enregistrement** : une ligne à la fois, champ par champ (lecture seule)

La grille affiche le numéro de ligne et une icône indiquant le type de chaque colonne.

## Parcourir et copier {#navegar-grade}
<!-- covers: refreshResult -->

En bas se trouvent **Actualiser** ({key:refreshResult}), **Première ligne**, **Ligne précédente**, **Ligne suivante**, **Dernière ligne**, **Exporter les données** et la **Taille du jeu de résultats** (200 par défaut). Sur une table ouverte, **Ligne suivante** à la fin de la page lit la page suivante.

Pour copier, sélectionnez la cellule ou plusieurs lignes et utilisez Ctrl+C.

Le menu du clic droit d'une cellule propose **Copier**, **Coller**, **Filtrer**, **Effacer les filtres**, **Trier** (**Par ordre croissant** ou **Par ordre décroissant**), **Modifier**, **Enregistrer la valeur sous...**, **Exporter des données...**, **Grouper et calculer...**, **Carte**, **Graphique...** et **Actualiser**.

## Ouvrir les données d'une table {#abrir-dados}

![Les données d'une table](shot:table-data)

**Ouvrir les données** (ou un double-clic sur la table) affiche une page de lignes. Triez en cliquant sur l'en-tête : le tri est effectué dans la base, sur la table entière. Sans clé primaire ni tri, l'ordre peut changer d'une page à l'autre.

Si la lecture échoue, la zone affiche la raison et le bouton **Réessayer**.

## Filtrer et trier {#filtros}

Utilisez **Personnaliser les filtres** pour ouvrir la fenêtre **Tri et filtre du résultat**.

![La fenêtre des filtres](shot:table-filter)

Pour chaque colonne, vous définissez **Visible**, **Épinglée** (ne défile pas horizontalement), **Ordre** (**Croissant** ou **Décroissant**), **Critère** et **Valeur**. Un champ **Rechercher une colonne par nom** est disponible. Les critères sont : **est égal à**, **est différent de**, **contient**, **commence par**, **inférieur à**, **inférieur ou égal à**, **supérieur à**, **supérieur ou égal à**, **est nul** et **n'est pas nul**. Cliquez sur **Appliquer**.

Sur une table ouverte, le filtre s'applique dans la base, à la table entière. Sur un résultat de l'éditeur, il ne porte que sur les lignes déjà chargées et ne réexécute pas la commande. La fenêtre indique le cas qui s'applique.

**Supprimer tous les filtres** revient à l'état initial.

## Panneau Valeur {#painel-valor}
<!-- covers: saveValue -->

À droite se trouve le panneau **Valeur**, avec le contenu de la cellule sélectionnée. Il reconnaît et affiche **Texte**, **JSON**, **XML**, **Hexadécimal**, **Image** (avec **Zoom avant**, **Zoom arrière** et **Ajuster**) et **Document**. Les documents comme PDF et Office ne sont pas affichés : enregistrez-les et ouvrez-les avec un autre programme.

Le bouton **Enregistrer la valeur sous...** écrit le contenu dans un fichier. Les images très volumineuses (plus de 20 Mo ou 50 mégapixels) peuvent seulement être enregistrées. Pour les valeurs lues en partie, utilisez **Charger la valeur complète** (jusqu'à 16 Mio). Dans les colonnes binaires modifiables, il y a **Remplacer par le contenu d'un fichier…**.

## Grouper et calculer {#agrupar}
<!-- covers: gridGroup -->

**Grouper et calculer...** (en bas ou dans le menu de la cellule) additionne et résume les données sans écrire de SQL.

1. Dans **Calculer sur**, choisissez les lignes chargées, les lignes sélectionnées, la **Table entière** ou la **Requête entière (réexécutée)**.
2. Dans **Grouper par**, cochez les colonnes.
3. Choisissez les **Calculs** : **Nombre**, **Distincts**, **Nuls**, **Somme**, **Moyenne**, **Minimum** et **Maximum**.
4. Cliquez sur **Calculer**. Le résultat s'ouvre dans un nouvel onglet.

Pour connaître le total par ville, ouvrez `vw_commandes_par_client`, groupez par `ville` et additionnez `total`. L'écran signale quand le résultat est tronqué ou approximatif.

## Graphiques {#graficos}
<!-- covers: gridChart -->

La vue **Graphique** (ou **Graphique...** dans le menu) dessine les lignes chargées. Choisissez le **Type de graphique** (**Barres**, **Courbes**, **Nuage de points** ou **Secteurs**), les **Catégories (axe X)** et les **Valeurs (séries)**. Il y a le **Tableau du graphique**, pour lire les nombres, et **Enregistrer en PNG...**.

![Un graphique à barres](shot:chart)

Le graphique en secteurs utilise une seule série et n'accepte pas les valeurs négatives ; le nuage de points exige des nombres sur l'axe X.

## Carte {#mapa}
<!-- covers: gridMap -->

Quand le résultat contient une colonne spatiale, ou des colonnes de latitude et de longitude, la vue **Carte** dessine les points et les formes. La carte fonctionne sans Internet, avec les contours de Natural Earth, et permet **Enregistrer en PNG**. Dans **Couche**, vous choisissez **Longitude et latitude** ou **Plan**. Il existe une limite de formes et de complexité, indiquée à l'écran.

Les colonnes spatiales sont en lecture seule. DuckDB, Oracle, Db2 et Firebird ne dessinent pas les géométries.

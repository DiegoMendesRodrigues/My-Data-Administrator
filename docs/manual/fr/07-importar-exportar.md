# Importer et exporter {#importar-exportar}

Vous transférez les données d'une table ou d'une requête vers un fichier, et vous chargez un fichier dans une table. Cela fonctionne avec les bases relationnelles (ODBC ne fait qu'exporter).

## Exporter {#exportar}

Il y a trois chemins : **Exporter les données** en bas de la grille, **Exporter des données...** dans le menu de la cellule ou dans le menu de la table.

![L'exportation de données](shot:export-panel)

1. Ajustez les **Options d'exportation**, si vous le souhaitez.
2. Cliquez sur **Exporter les données** et choisissez le nom et le format du fichier.
3. Suivez la progression ; **Annuler** l'interrompt.

Les formats sont **CSV**, **TSV**, **JSON**, **JSON Lines** (un objet par ligne), **Excel (XLSX)** et **Script SQL (INSERT)**.

Les options sont **En-tête** (noms des colonnes), **BOM UTF-8 (Excel)** et **Protéger les formules** (évite que des textes deviennent des formules dans un tableur).

L'exportation lit la table entière (avec le filtre et l'ordre de la grille), pas seulement la page. Exporter le résultat d'une requête exécute à nouveau la commande. XLSX est limité à 1 048 575 lignes, et l'application vous avertit quand elle tronque ou convertit une valeur.

## Importer {#importar}

Utilisez **Importer des données...** dans le menu d'une table, du dossier **Tables** ou de la connexion. L'assistant **Transfert de données** s'ouvre.

![L'assistant d'importation](shot:import-panel)

1. **Source de l'importation** : choisissez le **Format source** : CSV, TSV, XLSX, JSON ou JSONL.
2. **Fichier d'entrée** : choisissez le fichier. Ajustez **La première ligne est l'en-tête**, **Encodage Latin-1 (au lieu d'UTF-8)** et le délimiteur.
3. **Correspondance des tables** : choisissez **Table existante** ou **Nouvelle table** et associez chaque colonne de la table à une colonne du fichier. Pour une nouvelle table, vérifiez les types suggérés et la clé primaire.
4. **Paramètres de chargement des données** : en XLSX, choisissez la **Feuille** ; cochez, si vous le souhaitez, **Un champ vide dans une colonne de texte devient NULL**.
5. **Confirmation** : vérifiez le résumé et cliquez sur **Importer**.

Utilisez **Suivant** et **Retour** pour passer d'une étape à l'autre.

Les lignes valides sont insérées et restent dans la base même si d'autres échouent. Importer à nouveau le même fichier peut dupliquer des lignes. À la fin, l'application indique combien sont entrées et lesquelles ne sont pas entrées, et vous pouvez enregistrer le rapport en TXT, CSV ou XLSX.

Pour vous exercer, exportez la table `produits` en CSV et importez-la dans une nouvelle table nommée `produits_copie`.

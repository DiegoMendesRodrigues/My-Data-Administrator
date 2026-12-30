# Modélisation et diagramme ER {#modelagem}

La page **Modèle** montre la structure d'une base : tables, colonnes, clés, clés étrangères, index et contraintes. Rien n'est modifié dans la base. Elle vaut pour les bases relationnelles.

## Lire la structure {#ler-estrutura}
<!-- covers: pageModel -->

1. Ouvrez une connexion.
2. Allez dans **Outils** › **Modèle** (ou **Afficher le modèle** dans le menu d'une table ou du dossier **Tables**).
3. Choisissez la **Connexion ouverte** et, si vous le souhaitez, le **Schéma (facultatif)**.
4. Cliquez sur **Lire la structure**.

![L'arborescence de la structure](shot:model-tree)

Les **Avertissements de lecture** indiquent ce qui n'est pas entré dans le modèle. **Enregistrer le modèle...** écrit un fichier `.mdamodel.json` sans adresse ni mot de passe ; **Ouvrir un modèle...** le rouvre plus tard, même sans connexion.

## Diagramme ER {#diagrama}
<!-- covers: zoomIn, zoomOut, zoomReset, pan -->

La vue **Diagramme** dessine les tables et les relations.

![Le diagramme des relations](shot:model-diagram)

- Faites glisser pour vous déplacer, ou utilisez les flèches ({key:pan}).
- La molette de la souris, {key:zoomIn} et {key:zoomOut} contrôlent le zoom ; {key:zoomReset} ajuste à l'écran.
- Cliquez sur une table pour la sélectionner ; l'arborescence suit et constitue l'alternative pour le clavier et le lecteur d'écran.
- **Plein écran** agrandit le diagramme ; Échap en sort.
- **Exporter en PNG**, **Exporter en SVG** et **Exporter en PDF** enregistrent le dessin.

## Générer le DDL {#gerar-ddl}

Choisissez la base dans **Générer le DDL pour** et cliquez sur **Générer le DDL**. L'aperçu n'est pas exécuté. Lors de la conversion vers une autre base, l'application signale ce qui n'a pas d'équivalent comme **Incompatible** ou **Avertissement**.

## Dictionnaire de données {#dicionario}

Sur la page Modèle, **Dictionnaire (Markdown)** ou **Dictionnaire (HTML)** génère un document avec les tables, colonnes, clés, index et contraintes, sans recourir à l'IA.

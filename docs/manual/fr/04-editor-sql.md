# Éditeur SQL {#editor-sql}

L'éditeur SQL est la zone où vous écrivez et exécutez des commandes dans une session. Il offre la coloration syntaxique, plusieurs onglets et les résultats sous le texte.

![L'éditeur SQL avec un résultat](shot:editor-results)

## Ouvrir un éditeur {#abrir-editor}
<!-- covers: newScript -->

Utilisez **Éditeur SQL** › **Nouvel éditeur SQL** ({key:newScript}), le bouton **+** à côté des onglets ou l'élément **Éditeur SQL** du menu de la connexion. Sans connexion ouverte, l'application vous mène à la liste des connexions.

## Exécuter des commandes {#executar}
<!-- covers: execute, executeScript, executeNewResult, cancelExecution -->

Exemple avec la base de démonstration :

```sql
SELECT c.nom, c.ville, o.date, o.total
  FROM clients c
  JOIN commandes o ON o.client_id = c.id
 ORDER BY o.total DESC;
```

- **Exécuter** ({key:execute}) exécute la sélection ou, sans sélection, l'instruction où se trouve le curseur.
- **Exécuter le script** ({key:executeScript}) exécute la sélection ou tout le texte.
- Dans le menu contextuel de l'éditeur, **Exécuter** › **Requête SQL dans un nouvel onglet** ({key:executeNewResult}) ouvre le résultat dans un résultat séparé, en conservant les précédents.
- **Annuler l'exécution** ({key:cancelExecution}) interrompt la commande en cours.

Les instructions d'un script s'exécutent une à une, dans la même session. L'exécution s'arrête au premier échec et n'ouvre pas de transaction d'elle-même. Chaque instruction produit un résultat (**Résultat 1**, **Résultat 2**...) ou un nombre de lignes affectées. Chaque résultat affiche au maximum les premières lignes et signale quand il y en a davantage.

Une session exécute une opération à la fois : pendant qu'un onglet exécute, les autres ne le peuvent pas.

Les commandes qui modifient des données en production ou qui suppriment quelque chose demandent d'abord une confirmation. Voir [Confirmations](#confirmacoes).

## Onglets et fichiers {#abas-arquivos}
<!-- covers: openScript, save, saveAs, closeEditorTab, nextTab, previousTab -->

Chaque onglet a son texte, son fichier, ses résultats et son état.

- **Ouvrir un script…** ({key:openScript}) ouvre un fichier `.sql`.
- **Enregistrer** ({key:save}) et **Enregistrer sous…** ({key:saveAs}) écrivent le texte.
- **Fermer l'onglet** de l'éditeur ({key:closeEditorTab}) ; s'il y a des modifications, l'application demande s'il faut les enregistrer ou les ignorer.
- **Onglet suivant de l'éditeur** ({key:nextTab}) et **Onglet précédent de l'éditeur** ({key:previousTab}).

Les fichiers sont lus et écrits en UTF-8, en préservant le BOM et les fins de ligne. Un fichier qui n'est pas en UTF-8 valide est lu en Latin-1, avec un avertissement, et enregistré ainsi.

## Menu contextuel de l'éditeur {#menu-editor}
<!-- covers: renameScript, revertScript, importScript, exportScript -->

Cliquez avec le bouton droit sur le texte. Le menu propose **Exécuter**, **Expliquer le plan**, **Fichier**, **Format** et **Assistant SQL**, ainsi que couper, copier, coller et **Tout sélectionner**.

Dans le sous-menu **Fichier** :

- **Renommer le script SQL** ({key:renameScript})
- **Restaurer** : abandonne les modifications et revient au texte enregistré, après confirmation
- **Importer un script SQL** ({key:importScript})
- **Exporter le script SQL**

## Mettre en forme le texte {#formatar}
<!-- covers: formatSql, upperCase, lowerCase, removeSpaces, trimStart, trimEnd, commentLines, uncommentLines, editorSelectAll -->

Dans le sous-menu **Format** (s'applique à la sélection) :

- **Formater le SQL** ({key:formatSql}) : réorganise les mots et les espaces
- **En majuscules** ({key:upperCase}) et **En minuscules** ({key:lowerCase})
- **Supprimer les espaces**, **Supprimer les espaces de début** et **Supprimer les espaces de fin**
- **Mettre la ligne en commentaire** et **Décommenter en SQL**

**Tout sélectionner** ({key:editorSelectAll}) sélectionne tout le texte.

## Rechercher et remplacer {#localizar}
<!-- covers: find, findNext, findPrevious -->

{key:find} ouvre le panneau de recherche. {key:findNext} va à l'occurrence suivante et {key:findPrevious} à la précédente. Le panneau permet **Respecter la casse**, **Mots entiers**, **Utiliser des expressions régulières** et de remplacer.

## Curseurs multiples et sélection en colonne {#cursores}
<!-- covers: addNextOccurrence, selectAllOccurrences, addCursorClick, columnSelection -->

- **Sélectionner l'occurrence suivante** ({key:addNextOccurrence}) du mot sélectionné.
- **Sélectionner toutes les occurrences** ({key:selectAllOccurrences}).
- {key:addCursorClick} ajoute un curseur ; Échap revient à un seul.
- **Sélection en colonne** ({key:columnSelection}), ou Alt en faisant glisser la souris.

## Saisie semi-automatique {#autocompletar}
<!-- covers: complete -->

Appuyez sur {key:complete} pour voir des suggestions : mots du dialecte, tables et, après `table.`, colonnes. Il n'y a pas de suggestions à l'intérieur de textes entre guillemets ou de commentaires.

## Modèles de code {#modelos-codigo}
<!-- covers: codeSnippets -->

Un modèle de code écrit une commande prête à l'emploi à partir d'une abréviation. Saisissez l'abréviation et appuyez sur Tab, ou utilisez la suggestion. Les modèles prédéfinis sont : `sel`, `selw`, `cnt`, `grp`, `jn`, `lj`, `ins`, `upd`, `del` et `ct`. Les champs du modèle se parcourent avec Tab. Le modèle ne fait qu'écrire du texte, il n'exécute jamais rien.

![La fenêtre des modèles de code](shot:snippets)

Ouvrez la fenêtre avec **Éditeur SQL** › **Modèles de code...** (également dans les Préférences). Elle permet **Nouveau**, **Dupliquer**, **Enregistrer**, **Supprimer**, **Importer...** et **Exporter...** (fichier JSON). Dans le champ **Commande**, utilisez `${nom}` pour un champ et `${cursor}` pour la position finale. Les modèles prédéfinis peuvent être désactivés (**Proposer dans l'éditeur**) ou dupliqués, mais pas modifiés. N'y conservez pas de mots de passe : le texte n'est pas chiffré.

## Paramètres et variables {#parametros}

Un script peut demander des valeurs au moment de l'exécution :

```sql
SELECT * FROM commandes WHERE client_id = :client AND total > :minimum;
SELECT * FROM ${table};
```

`:nom` est un paramètre, envoyé séparément du SQL. `${nom}` est un fragment de texte écrit dans le SQL avant l'exécution, sans protection contre l'injection. La fenêtre **Valeurs du script** demande les valeurs, affiche le **SQL qui sera exécuté** et n'enregistre rien : les valeurs restent uniquement en mémoire. Les connexions ODBC n'acceptent pas `:nom`.

## Brouillons et grands documents {#rascunhos}

En mode d'historique **Texte complet**, l'application conserve les onglets de chaque connexion et les restaure quand vous rouvrez la session. Les textes contenant des mots de passe ne sont pas conservés.

Les documents très volumineux s'ouvrent sans coloration, avec un avertissement. Une ligne gigantesque met l'éditeur en lecture seule ; le bouton **Découper en lignes** aide.

## Générer un UUID {#uuid}
<!-- covers: generateUuid -->

**Outils** › **Générer un UUID** ({key:generateUuid}) écrit un identifiant dans le champ, l'éditeur ou la cellule où vous vous trouviez ; à défaut, il le copie dans le presse-papiers.

## Passer d'une zone à l'autre {#regioes}
<!-- covers: nextRegion, previousRegion -->

{key:nextRegion} déplace le focus de l'explorateur vers l'éditeur et les résultats ; {key:previousRegion} revient en arrière. C'est utile pour travailler au clavier.

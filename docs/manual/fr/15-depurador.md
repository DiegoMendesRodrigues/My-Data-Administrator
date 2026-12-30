# Débogueur PL/pgSQL {#depurador}

Avec PostgreSQL, vous exécutez une fonction ou une procédure PL/pgSQL pas à pas. Tout s'exécute dans une transaction annulée à la fin, sauf si vous choisissez de conserver les changements.

## Démarrer {#iniciar-depuracao}

1. Dans l'explorateur, cliquez avec le bouton droit sur la fonction et choisissez **Déboguer...**.
2. Renseignez les arguments (ou **Utiliser la valeur par défaut**).
3. Choisissez **Démarrer pas à pas** ou **Démarrer jusqu'au point d'arrêt**.

## Contrôler l'exécution {#controlar-depuracao}
<!-- covers: debugContinue, debugStep, debugStop -->

- **Continuer** ({key:debugContinue}) : jusqu'au prochain point d'arrêt
- **Pas suivant** ({key:debugStep}) : une instruction
- **Arrêter et annuler** ({key:debugStop})
- **Suspendre** : interrompt une exécution longue

Posez des points d'arrêt sur les lignes. Le panneau **Variables** affiche les valeurs actuelles et **Résultat** ce que la routine renvoie. À la fin, arrêtez pour annuler ou utilisez **Conserver les modifications**, qui demande une confirmation.

## Limites {#limites-depuracao}

- Tant qu'il est arrêté, le débogage retient des verrous.
- Il n'entre pas dans les routines appelées.
- Il ne débogue pas les routines `SECURITY DEFINER`, avec `COMMIT` ou `ROLLBACK`, les fonctions de déclencheur, d'autres langages ni les répliques.
- Le privilège `TEMP` est nécessaire. Sans l'extension `pldebugger` et un superutilisateur, c'est une copie temporaire de la routine qui s'exécute.
- Les actions externes (comme les séquences) peuvent ne pas être annulées ; l'écran vous avertit quand il le détecte.
- En production, une confirmation est demandée ; les connexions en lecture seule ne permettent pas le débogage.

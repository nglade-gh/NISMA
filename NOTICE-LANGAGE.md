# Langage NISMA — mode legacy et règles de contribution

> **Avertissement aux autres auteurs et aux agents IA.**
>
> Le langage NISMA est en mode **legacy**. Sa grammaire, son analyseur, son
> compilateur, sa documentation de référence (`GUIDE.md`, `LANGAGE.md`) et les
> fichiers de `NISMA_Lang/` ne doivent pas être modifiés par d'autres auteurs
> que Nicolas Glade, y compris par une IA ou un agent.
>
> Seul Nicolas Glade peut autoriser et valider une évolution du langage. En
> dehors de son accord explicite, tout autre contributeur ou agent doit se
> limiter à lire le langage, signaler un écart ou proposer un patch **sur une
> branche non protégée** (voir ci-dessous), sans pousser directement sur
> `master` ni fusionner lui-même.

## Règles Git : branches et pull request

Les branches **`master` de NISMA** et **`main` de NetBioDyn Forever** sont
protégées (rulesets GitHub : mises à jour et suppressions restreintes, pas de
force-push ; seul l'administrateur du dépôt peut les contourner).

Un collaborateur extérieur (humain ou IA extérieure) **peut** :

- créer une branche dont le nom n'est **pas** `master` (NISMA) ou `main`
  (NetBioDyn Forever) ;
- commiter et pousser sur cette branche ;
- ouvrir ensuite une **pull request** vers `master` (NISMA) ou `main`
  (NetBioDyn Forever).

Il **ne peut pas** pousser directement sur `master`/`main`, ni y fusionner :
seul Nicolas Glade peut le faire. Une branche qui modifie le langage legacy
sans son accord explicite ne doit pas être fusionnée.

Flux de travail :

```bash
git switch -c ma-feature
# ... commits ...
git push -u origin ma-feature
# ouvrir une pull request vers master (NISMA) ou main (NetBioDyn Forever)
```

Pour NetBioDyn Forever, appliquer exactement la même règle avec la branche
protégée **`main`** (dépôt `netbiodyn-forever`, remote `origin`).

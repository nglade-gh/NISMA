# 6. Variables globales et matrices

Une règle décrit ce qui se passe **dans une cellule**. Certains paramètres, eux, valent
pour toute la simulation : un seuil que l'on modifie en cours de route, un drapeau
d'activation, une matrice de rotation, une étiquette. NISMA les déclare dans la section
`# variables`, les lit avec `get(P, nom)` et les modifie avec `set(P, nom, valeur)`.

## Le script

```ni
# declare
model "Variables et matrices" description "Seuil global et matrice de rotation"
grid 30 30
seed 5
property rotation matrix2 [[1, 0], [0, 1]]
agent Proie [Lime] with rotation ((0, 1), (-1, 0))
agent Predateur [Crimson] mob 0.5

# variables
variable seuil double 2.5
variable actif bool true
variable etiquette string "cellule"
variable cible vector2 (4, 5)
variable orientation matrix2 ((0, -1), (1, 0))
variable repere matrix3 [[1, 0, 0], [0, 1, 0], [0, 0, 1]]

# modifiers
every 5 steps: set(P, seuil, get(P, seuil) + 0.5)
when get(P, seuil) > 3 everywhere: set(P, actif, false)
when get(P, actif) is true everywhere: pause

# model
## croissance
Proie spawns when finds Proie >= 2 and get(P, seuil) > 1
Proie dies when get(P, actif) is true

## mutation
Proie -> Predateur when get(P, seuil) > 2 ; set(P, seuil, 0)

# start
10 Proie random
```

## Ce que chaque ligne veut dire

`# variables` vient juste après `# declare` et avant `# measures`. Chaque ligne
`variable NOM TYPE VALEUR` crée une variable globale. Les types sont `uint`, `int`,
`bool`, `double`, `positiveDouble`, `string`, `vector2`, `vector3`, `matrix2` et
`matrix3`.

- une chaîne s'écrit entre guillemets : `variable etiquette string "cellule"` ;
- un vecteur accepte `[a, b]` ou `(a, b)` : `variable cible vector2 (4, 5)` ;
- une matrice accepte `[[a, b], [c, d]]` ou `((a, b), (c, d))` :
  `variable orientation matrix2 ((0, -1), (1, 0))`.

`get(P, seuil) > 1` lit la variable dans une condition ; `get(P, actif)` seul teste son
valeur booléenne. `set(P, seuil, get(P, seuil) + 0.5)` écrit une nouvelle valeur : ici le
seuil augmente de 0,5 tous les cinq pas, puis le modificateur suivant éteint le drapeau
`actif`, ce qui arrête la simulation au pas suivant.

Les propriétés d'agent peuvent aussi être typées matrices ou vecteurs :
`property rotation matrix2 [[1, 0], [0, 1]]`, puis `with rotation ((0, 1), (-1, 0))`.
Dans les formules, les opérations `+`, `-`, `*`, `transpose(m)`, `det(m)` et `inverse(m)`
sont celles du moteur NetBioDyn.

## À toi

1. Colle le script dans l'éditeur et compile avec `Ctrl+Entrée`.
2. Regarde l'onglet **Résumé** : deux agents, trois comportements, trois modificateurs,
   dix variables globales.
3. Change `variable seuil double 2.5` en `5` : la croissance est bloquée plus longtemps.
4. Remplace `((0, -1), (1, 0))` par `((0, 1), (-1, 0))` : la matrice change de sens.
5. Déclare `variable taille uint 3` puis écris `set(P, taille, 2)` dans un modificateur :
   la valeur doit rester un entier non signé.

## Erreurs fréquentes

- **Variable non déclarée** : `get(P, inconnu)` ou `set(P, inconnu, 1)` est refusé ; le
  message rappelle qu'il faut la déclarer dans `# variables`.
- **Nom réservé** : `P` ne peut pas être un nom de variable ; c'est l'espace de noms.
- **Matrice mal formée** : `[[1, 2], [3, 4], [5, 6]]` pour une `matrix2` est refusé ; une
  matrice 2×2 a deux lignes de deux nombres.
- **Chaîne sans guillemets** : `variable etiquette string cellule` est refusé ; écrire
  `"cellule"`.

## Ce qu'il faut retenir

- `# variables` déclare des valeurs globales typées, lues par `get(P, nom)` et écrites par
  `set(P, nom, valeur)`.
- Les matrices et les vecteurs sont aussi des propriétés d'agent (`property`, `with`).
- Les valeurs sont vérifiées à la compilation ; une variable remise à zéro par un
  rembobinage reprend sa valeur initiale.

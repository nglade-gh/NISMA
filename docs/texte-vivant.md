# Texte vivant — « Joyeux Noël » en champ réaction-diffusion

`NetBioDyn_Models/Projects/Texte_vivant/texte_vivant.ni` (généré par `NISMA/scripts/gen_texte_vivant.py`) produit
`NetBioDyn_Models/Projects/Texte_vivant/Texte_vivant.nbd2` : un champ continu où le texte **« Joyeux Noël »** reste
lisible en permanence tout en présentant des **fluctuations internes visibles** (ondes et
variations de luminosité dans les traits des lettres).

## Principe

Trois champs sur une grille 200 × 31 :

| Champ | Rôle |
|---|---|
| `Texte` (id 0, affiché) | activité $U$ du Brusselator, visible dans le masque, 0 hors du masque |
| `Mot` (id 1) | masque statique du texte (pixels 5×7, échelle 3, 1134 cellules) |
| `V` (id 2) | inhibiteur $V$ du Brusselator |

Deux systèmes d'équations :

1. **Masque** (`edp`, `dt 1`) : `initial Mot` contient le bitmap du texte sous forme de runs
   `(y == … && (x >= … && x <= …))`, puis `d(Mot)/dt = 0` : le masque ne bouge jamais.
2. **Brusselator confiné** (`edp`, `dt 0.2`, 2 sous-pas) sur `Texte` et `V` :

$$
\begin{aligned}
\frac{\partial U}{\partial t} &= 0.03\,\nabla^2 U
  + M\,\bigl(a(x,y) - 3.5\,U + 10\,U^2 V\bigr) - (1-M)\,3U, \\
\frac{\partial V}{\partial t} &= 0.01\,\nabla^2 V
  + M\,\bigl(0.25\,U - U^2 V\bigr) - (1-M)\,3V,
\end{aligned}
$$

avec $M = \text{Mot}$ et $a(x,y) = 0.65 + 0.04\sin(0.25x + 0.2y)$. Les lettres sont donc un
milieu oscillant de Brusselator (Prigogine & Lefever, *J. Chem. Phys.* **48**, 1695, 1968)
en régime supercritique ($b = 2.5 > 1 + a^2$) ; le terme de puits $(1-M)3U$ garde le fond
noir. La modulation spatiale de $a$ décale les phases et casse la synchronisation : des
ondes et motifs internes parcourent chaque lettre sans effacer sa forme.

## Paramètres retenus

- constantes de Brusselator : $a = 0.65$, $b = 2.5$ (soit $b+1 = 3.5$ et $0.1b = 0.25$ avec
  l'inhibiteur mis à l'échelle $v = 10V$ pour rester dans $[0,1]$) ;
- diffusion : $D_U = 0.03$, $D_V = 0.01$ (faible, pour que les traits de 3 cases restent
  dynamiques) ; puits hors masque : $-3U$, $-3V$ ;
- conditions initiales dans le masque : $U = 0.65 + 0.05\sin(0.4x + 0.3y)$,
  $V = 0.385 + 0.03\cos(0.4x + 0.3y)$ ;
- pas : `dt 0.2`, 2 sous-pas par pas de simulation ; Euler explicite stable
  ($D_U\,dt = 0.006$).

Pour changer le texte : modifier `TEXT` (et au besoin `SCALE`) dans
`NISMA/scripts/gen_texte_vivant.py`, relancer le générateur puis compiler avec
`NISMA_Lang`.

## Vérification dans le moteur NF (24 décembre 2026)

Test JVM éphémère sur `NetBioDyn_Models/Projects/Texte_vivant/Texte_vivant.nbd2` (supprimé après contrôle) :

- diagnostic du modèle : vide ;
- 220 pas : le masque garde ses 1134 cellules ; moyenne lumineuse **à l'intérieur du texte
  entre 0.340 et 0.672** (fluctuation temporelle visible de 0.33), **fond hors texte
  ≤ 0.0012** ; la valeur minimale d'une cellule du texte reste **0.221** (aucune lettre ne
  disparaît) ; écart-type spatial maximal dans le texte **0.330** ; changement moyen par
  pas encore **0.0077** au pas 220 (activité non éteinte) ;
- contrôle de structure : `NISMA_Lang/tests/verify_texte_vivant.py` (OK) ;
- aperçu au pas 100 : « Joyeux Noël » lisible, variations internes nettes.

## Limites

- Le texte reste à sa place : ce sont les fluctuations internes (et non la translation des
  lettres) qui l'animent. Un déplacement global demanderait une advection supplémentaire
  (à ajouter dans le taux avec `gradx`/`grady`).
- Le rendu est pixélisé (police 5×7 à l'échelle 3) ; la lisibilité vient du contraste
  texte/fond et non d'une police vectorielle.
- L'affichage normal teinte le champ `Texte` proportionnellement à sa valeur ; activer
  **Render** (palette) ou augmenter l'opacité met les fluctuations en évidence.


## Variante auto-entretenue sans masque figé (`Texte_vivant_auto.nbd2`)

`NetBioDyn_Models/Projects/Texte_vivant_auto/texte_vivant_auto.ni` (généré par `scripts/gen_texte_vivant_auto.py`) est
la variante où le support n'est **plus figé** : `Mot` évolue par une réaction-diffusion
bistable auto-entretenue

$$
\frac{\partial M}{\partial t} = 0.02\,\nabla^2 M
  + M(1-M)(M-0.42),
$$

initialisée par le masque de « Joyeux Noël ». Les états 0 et 1 sont deux phases stables ;
le texte se maintient par sa propre dynamique et **se répare** : une cellule retirée du
masque est recombée (0 → 0,997 en 200 pas). Le champ affiché `Texte` reste le Brusselator
oscillant confiné dans le support `Mot` (mêmes paramètres que la version masquée).

Vérification dans le moteur NF (test JVM éphémère supprimé) :

- 300 pas : aire du support **exactement 1134** cellules, IoU avec le masque initial ≥ **1.0**
  à chaque pas (la forme ne dérive pas) ; moyenne lumineuse dans le texte **0.261–0.644**,
  fond **≤ 0.0026** ; valeur minimale dans une cellule du texte **0.175** ; écart-type
  spatial maximal **0.263** ; changement moyen encore **0.00235/pas** au pas 300 ;
- test de cicatrisation : retrait d'une cellule du support au pas 1 → **0.997** après 200 pas ;
- structure : `NISMA_Lang/tests/verify_texte_vivant_auto.py` (OK) ; aperçu au pas 100 lisible.

### Ce que donne le noyau Lenia seul sur le texte

Le noyau `lenia` de NF (croissance gaussienne/polynôme, rayons 4 à 8, plusieurs μ, σ,
β = 1) a été essayé sur le masque binaire du texte (scan JVM éphémère, 96 jeux de paramètres,
80 pas) : le meilleur compromis plafonne autour d'un **IoU ≈ 0,40** avec 15–20 % du fond
occupé — les lettres se dissolvent en amas et halos, car une créature de Lenia est un motif
compact (Orbium, etc.) et non un réseau de traits arbitraires. C'est pourquoi la variante
auto-entretenue utilise un support bistable réaction-diffusion (qui conserve et répare la
forme) plutôt qu'un noyau Lenia pur.


## Version sans masque ni agent (`Texte_sans_masque.nbd2`)

`NetBioDyn_Models/Projects/Texte_sans_masque/texte_sans_masque.ni` (généré par `scripts/gen_texte_sans_masque.py`)
répond à la contrainte « ni masque, ni agent » : il n'y a **que deux champs**
(`Texte`, affiché, et `V`, inhibiteur), tous deux dynamiques, et **aucun agent placé**
(aucun type d'agent n'est déclaré et toutes les cases sont à −1). Un seul système EDP :

$$
\begin{aligned}
\frac{\partial U}{\partial t} &= 0.008\,\nabla^2 U
  + \frac{0.65\,U^2}{U^2 + 0.08^2} - 3.5\,U + 10\,U^2 V, \\
\frac{\partial V}{\partial t} &= 0.005\,\nabla^2 V + 0.25\,U - U^2 V.
\end{aligned}
$$

C'est un Brusselator dont le terme d'apport constant $a$ est remplacé par une autocatalyse
seuillée $a\,U^2/(U^2+K^2)$ : l'état $U=V=0$ est **stable** (le fond reste noir) tandis
que la phase haute est un **cycle limite** ($a=0.65$, $b=2.5>1+a^2$, $K=0.08$). Le texte
initial n'est donc plus soutenu par un masque : il est lui-même un **domaine oscillant
localisé** qui se maintient et fluctue par sa propre réaction-diffusion.

Vérification moteur NF (test JVM éphémère supprimé) :

- diagnostic vide ; 300 pas ; 0 agent sur la grille ; un seul système EDP à deux champs ;
- moyenne dans le texte **0.274–0.615**, fond **≤ 3·10⁻⁴**, écart-type spatial max
  **0.380**, changement moyen **0.0127/pas** encore au pas 300 ;
- à 300 pas : aire 1018 / 1134 cellules initiales (89,8 %) et IoU **0.898** avec le texte
  de départ ; aperçu au pas 100 : « Joyeux Noël » lisible avec variations internes ;
- structure : `verify_texte_sans_masque.py` (OK).

Limites : le domaine oscille mais ne se déplace pas globalement ; une cellule effacée
ponctuellement n'est pas recolonisée (seuil d'autocatalyse trop haut pour la diffusion
seule), contrairement à la variante à support bistable ; l'aire perd environ 10 % en
300 pas (léger amincissement des traits).


## Version avec amorçage puis relâche (`Texte_amorce.nbd2`)

`NetBioDyn_Models/Projects/Texte_amorce/texte_amorce.ni` (généré par `scripts/gen_texte_amorce.py`) sépare le
**forçage initial** de la **dynamique autonome**. Quatre champs sans agent : `Texte` et `V`
(Brusselator affiché), `Mot` (support) et `Amorce` (pochoir temporaire).

- **Premiers pas** : `Mot` démarre à 0,5 partout (aucune forme). Pendant `step < 40`,
  `d(Mot)/dt` reçoit le terme de forçage `8*(Amorce - Mot)` qui écrit le texte, tandis que
  `Amorce` porte le pochoir initial.
- **Relâche** : dès le pas 40, le terme de forçage s'éteint
  (`((step < 40) ? … : 0)`) et l'équation du pochoir le vide (`d(Amorce)/dt = -2*Amorce`).
  Il ne reste alors aucun masque actif : `Mot` est maintenu par sa propre réaction-diffusion
  bistable `0.02*laplacian(Mot) + Mot(1-Mot)(Mot-0.42)`, et le Brusselator `Texte/V` continue
  d'osciller à l'intérieur des lettres (`Mot` module réaction et puits extérieur).

Vérification moteur NF (test JVM éphémère supprimé) :

- au pas 1, `Mot` vaut encore 0,5 partout ; le forçage écrit le texte (moyenne intérieure
  0,997, extérieure < 0,001 dès le pas 2) ;
- au pas 40 puis au pas 300 : aire du support **1134/1134** et IoU **1,0** avec le texte ;
- pochoir résiduel après le pas 50 : **≤ 1,3·10⁻⁵** (il a disparu) ;
- Brusselator toujours actif au pas 300 : moyenne dans le texte 0,277–0,334, fond
  ≤ 0,0026, écart-type spatial max 0,232, changement moyen 0,00248/pas ; aperçu lisible ;
- structure : `verify_texte_amorce.py` (OK).

Le maintien repose sur une règle locale de voisinage (laplacien 3×3 + croissance bistable),
du même esprit qu'un noyau de CA continu, et non sur un noyau Lenia : un balayage Lenia sur
les traits du texte les dissout (IoU max ≈ 0,40).

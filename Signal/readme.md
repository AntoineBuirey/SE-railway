
# Informations

## Plusieurs états pour chaque signal :

nom | description | feux | action automatique | action manuelle
--- | --- | --- | --- | ---
sémaphore | canton suivant occupé | 1 feu rouge | arrêt | arrêt ou marche à vue, max 10 m/s
avertissement | signal suivant fermé | 1 feu jaune | nouvelle vitesse max à appliquer | nouvelle vitesse max à appliquer
voie libre | signal suivant ouvert | 1 feu vert | (nouvelle) vitesse max à appliquer | (nouvelle) vitesse max à appliquer

## état d'un signal défini par :

- si prochain canton occupé : sémaphore
- si prochain signal fermé : avertissement
- si prochain signal ouvert : voie libre

## Tableau des vitesses

environnement | limitation de vitesse (m/s) | limitation de vitesse (km/h)
--- | --- | ---
gare / garage / dépôt   | 10 m/s |  36 km/h
&nbsp;                  | 20 m/s |  72 km/h
&nbsp;                  | 30 m/s | 108 km/h
&nbsp;                  | 40 m/s | 144 km/h
&nbsp;                  | 50 m/s | 180 km/h
pont / tunnel / pnv     | 60 m/s | 216 km/h
&nbsp;                  | 70 m/s | 252 km/h
&nbsp;                  | 80 m/s | 288 km/h
voies standard          | 90 m/s | 324 km/h


## Exigences

- distance entre les signaux : $d$ m
- accélération de freinage du train : $a$ m/s²
- vitesse maximale du canton : $v$ m/s


## Formules


### Signification des lettres utilisées dans les formules :

lettre | signification | valeur par défaut & unité
--- | --- | ---
$a_t$ | décélération du train | m/s²
$p_t$ | puissance de freinage du train | N
$m_t$ | masse du train | kg
$v_t$ | vitesse maximum du train | m/s
&nbsp; | &nbsp; | &nbsp;
$v_c$ | vitesse maximale du canton | m/s
$l_c$ | longueur du canton | m
&nbsp; | &nbsp; | &nbsp;
$v_s$ | vitesse maximale du canton suivant | m/s
&nbsp; | &nbsp; | &nbsp;
$M$ | constante de sécurité | 0.8
$D_{max}$ | distance maximale autorisé pour freinage (doit pouvoir s'arrêter en moins que $D_{max}$) | 500 m


### Calculs

signification | formule
--- | ---
décélération | $a_t = M * \frac{2p_t}{m_t}$
vitesse maximale au signal | $v_c = \sqrt{v_s^2 + 2 * a_t * l_c}$
vitesse maximal du train | $v_t = \sqrt{2 * a_t * D_{max}}$

# Fonctionnement


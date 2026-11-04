---
name: "Cloudex, le site"
description: "La piste de relais : le monde est le témoin, un seul coureur le tient, et la piste (l’adresse) ne bouge pas."
colors:
  tartan: "#ad4129"
  tartan-fonce: "#8c331f"
  pelouse: "#2f6b3c"
  peinture: "#f4f1ea"
  peinture-2: "#f9e1d6"
  peinture-2-pelouse: "#dcebdc"
  filet-peint: "rgba(244, 241, 234, .55)"
  zone: "#f2c12e"
  temoin: "#f0682a"
  temoin-ombre: "#b8471a"
  temoin-reflet: "#f7a57f"
  papier: "#f7f4ec"
  papier-filet: "#ddd6c8"
  encre: "#141210"
  encre-2: "#5b544b"
  tableau: "#141210"
  tableau-filet: "#2e2a26"
  tableau-cadre: "#34302b"
  tableau-texte: "#f4f1ea"
  tableau-2: "#a39b8f"
  epingle: "#b9b2a6"
  epingle-bord: "#77706a"
  tribune: "#1c1a17"
  tribune-texte: "#b0a99e"
  ruban: "#121110"
typography:
  display:
    fontFamily: "Archivo, 'Segoe UI', system-ui, sans-serif"
    fontSize: "clamp(46px, 6.3vw, 96px)"
    fontWeight: 860
    lineHeight: 0.94
    letterSpacing: "-0.005em"
    fontVariation: "'wdth' 70"
  headline:
    fontFamily: "Archivo, 'Segoe UI', system-ui, sans-serif"
    fontSize: "clamp(40px, 5vw, 72px)"
    fontWeight: 860
    lineHeight: 0.94
    letterSpacing: "-0.005em"
    fontVariation: "'wdth' 70"
  numero-couloir:
    fontFamily: "Archivo, 'Segoe UI', system-ui, sans-serif"
    fontSize: "clamp(64px, 8vw, 120px)"
    fontWeight: 900
    lineHeight: 1
    fontVariation: "'wdth' 70"
  etat-tableau:
    fontFamily: "Archivo, 'Segoe UI', system-ui, sans-serif"
    fontSize: "36px"
    fontWeight: 820
    lineHeight: "40px"
    fontVariation: "'wdth' 70"
  title:
    fontFamily: "Archivo, 'Segoe UI', system-ui, sans-serif"
    fontSize: "24px"
    fontWeight: 700
    lineHeight: "30px"
  question:
    fontFamily: "Archivo, 'Segoe UI', system-ui, sans-serif"
    fontSize: "20px"
    fontWeight: 700
    lineHeight: "28px"
  body-lead:
    fontFamily: "Archivo, 'Segoe UI', system-ui, sans-serif"
    fontSize: "19px"
    fontWeight: 400
    lineHeight: 1.55
    fontFeature: "'tnum'"
  body:
    fontFamily: "Archivo, 'Segoe UI', system-ui, sans-serif"
    fontSize: "18px"
    fontWeight: 400
    lineHeight: 1.55
    fontFeature: "'tnum'"
  label:
    fontFamily: "Archivo, 'Segoe UI', system-ui, sans-serif"
    fontSize: "16px"
    fontWeight: 600
    lineHeight: 1.55
  small:
    fontFamily: "Archivo, 'Segoe UI', system-ui, sans-serif"
    fontSize: "15px"
    fontWeight: 400
    lineHeight: 1.55
  code-saisi:
    fontFamily: "Archivo, 'Segoe UI', system-ui, sans-serif"
    fontSize: "26px"
    fontWeight: 800
    letterSpacing: "0.08em"
    fontVariation: "'wdth' 70"
  dymo:
    fontFamily: "Archivo, 'Segoe UI', system-ui, sans-serif"
    fontSize: "18px"
    fontWeight: 800
    lineHeight: "24px"
    fontVariation: "'wdth' 125"
rounded:
  feuille: "2px"
  bouton: "3px"
  tableau: "5px"
  temoin: "12px"
spacing:
  xs: "8px"
  sm: "12px"
  md: "16px"
  lg: "24px"
  xl: "32px"
  xxl: "48px"
  marge: "clamp(16px, 6.5vw, 96px)"
  section: "clamp(80px, 11vw, 144px)"
components:
  bouton:
    backgroundColor: "{colors.peinture}"
    textColor: "{colors.encre}"
    typography: "{typography.label}"
    rounded: "{rounded.bouton}"
    padding: "14px 24px"
  bouton-survol:
    backgroundColor: "{colors.zone}"
    textColor: "{colors.encre}"
  bouton-occupe:
    backgroundColor: "{colors.peinture-2}"
    textColor: "{colors.encre}"
  champ-code:
    backgroundColor: "{colors.papier}"
    textColor: "{colors.encre}"
    typography: "{typography.code-saisi}"
    rounded: "{rounded.bouton}"
    padding: "0 18px"
    height: "56px"
  tableau:
    backgroundColor: "{colors.tableau}"
    textColor: "{colors.tableau-texte}"
    rounded: "{rounded.tableau}"
    padding: "14px 18px 16px"
  feuille:
    backgroundColor: "{colors.papier}"
    textColor: "{colors.encre}"
    rounded: "{rounded.feuille}"
    padding: "clamp(24px, 4vw, 48px)"
  dymo:
    backgroundColor: "{colors.ruban}"
    textColor: "{colors.peinture}"
    typography: "{typography.dymo}"
    padding: "3px 10px"
  pied-de-page:
    backgroundColor: "{colors.tribune}"
    textColor: "{colors.tableau-2}"
    typography: "{typography.small}"
    padding: "32px {spacing.marge}"
---

# Design System: Cloudex, le site

Ce document décrit la landing page publique de Cloudex (`site/index.html`, servie à cloudex.exemple.com). C’est une entité à part : l’appli Windows a sa propre direction (« le tableau à clés », `DESIGN.md` à la racine). Les deux partagent le nom, le logo (porte-clés orange et étiquette Dymo) et l’environnement de couleurs (orange de la clé, jaune, encre sombre et blanc cassé chauds), mais pas les jetons ni les composants. Ne rien reprendre de l’appli au-delà de cela, et ne rien reporter d’ici vers l’appli.

## Overview

**Creative North Star: "La piste de relais"**

Le monde est le témoin d’un relais. Un seul coureur le tient à la fois, il se passe dans la zone jaune, et la piste, c’est-à-dire l’adresse, ne bouge pas. Toute la page est un stade d’athlétisme vu de près : un tartan rouge brique grenu en fond, des lignes de couloir blanc cassé peintes, des numéros de couloir peints en grand, une zone de relais jaune, des dossards en papier épinglés, une pelouse verte, un tableau d’affichage noir et une feuille de départ punaisée. Chaque bloc est un objet de ce stade, jamais une carte d’interface générique.

La densité est celle d’une page de présentation : de grandes respirations entre sections (`section`, 80 à 144 px), un texte courant large et posé, des titres peints très étroits et très gras qui occupent la place. Le mouvement est rare et narratif : une seule séquence, le passage du témoin dans la première vue, rejouable par le visiteur. Le reste de la page est statique.

La direction refuse le site de jeu sombre à capture d’écran, gros bouton et trois cartes. Rien n’est montré de l’appli elle-même : le produit se raconte par la métaphore du relais, par un tableau d’affichage de démonstration et par la feuille de départ des jeux.

**Key Characteristics:**
- Fond tartan rouge brique avec grain SVG, pelouse verte pour la bande des sauvegardes et des questions.
- Séparations par lignes peintes pleine largeur (5 px, 9 px pour les bordures de la pelouse), pas par des cartes.
- Archivo étroit (largeur 70 %) et très gras pour tout ce qui serait peint ; Archivo normal pour le texte.
- Objets posés (dossards, témoin, tableau, feuille, champ, étiquette) : seuls à porter une ombre, teintée brique.
- Une seule animation : le relais de la première vue, coupée par `prefers-reduced-motion`.

## Colors

Une palette de matières de stade : tartan, peinture blanc cassé, pelouse, jaune de zone, orange du témoin, papier, encre et tableau noir.

### Primary
- **Tartan brique** (tartan) : fond de toute la page, toujours avec le grain (`--grain`). C’est la piste : le texte courant y est en Peinture, le secondaire en Peinture rosée. `tartan-fonce` ne sert qu’à la gouttière de la barre de défilement et à la couleur de thème du navigateur (`theme-color` reprend `tartan`).
- **Peinture** (peinture) : les lignes de couloir, les bordures, les titres peints, le texte principal, le fond du bouton. Même valeur que `tableau-texte` et que la lettre de l’étiquette Dymo.

### Secondary
- **Pelouse** (pelouse) : la bande intérieure de la piste, qui porte les sections « Rien ne se perd » et « Questions », bordée de deux lignes Peinture de 9 px, avec le grain. Son texte secondaire passe en Peinture vert pâle (`peinture-2-pelouse`), jamais en Peinture rosée.
- **Zone de relais** (zone) : le jaune de ce qui compte maintenant.

### Tertiary
- **Témoin orange** (temoin) et son ombre (temoin-ombre) : le témoin (le monde) et le logo. C’est la couleur du porte-clés `principal` de l’appli : le lien entre les deux entités.
- **Reflet du témoin** (temoin-reflet) : le trait de lumière sur le témoin, rien d’autre.

### Neutral
- **Papier** (papier) et **filet papier** (papier-filet) : fond de la feuille de départ et du champ du code, filets entre les lignes de la feuille.
- **Encre** (encre) et **encre secondaire** (encre-2) : texte sur papier ; noms sur les dossards, en-têtes de colonnes, note de la feuille.
- **Tableau** (tableau), **cadre** (tableau-cadre), **filet du tableau** (tableau-filet), **texte secondaire du tableau** (tableau-2) : le tableau d’affichage et ses lignes.
- **Peinture rosée** (peinture-2) : texte secondaire sur le tartan (paragraphes d’introduction, faits courts, aide du formulaire), soulignement des liens au repos, fond du bouton occupé. Contraste mesuré sur le tartan : 4,7:1.
- **Filet peint** (filet-peint) : les filets de 2 px entre les faits, les questions et les étapes d’installation, sur tartan comme sur pelouse.
- **Épingle** (epingle, epingle-bord) : les épingles des dossards et de la feuille.
- **Tribune** (tribune) : fond du pied de page.
- **Texte de tribune** (tribune-texte) : le texte du pied de page.
- **Ruban** (ruban) : le ruban noir de l’étiquette Dymo du logo, valeur partagée avec l’appli.

### Named Rules
**The Stade Rule.** Toute couleur est une matière du stade. Une nouvelle couleur doit nommer l’objet du stade qu’elle peint ; sinon elle n’entre pas.

**The Zone jaune Rule.** Le jaune dit « ici, maintenant » : la zone de relais (à 30 % d’opacité), l’état du tableau, « la même » devant l’adresse, les heures de passage, l’anneau de focus, la sélection de texte et le survol du bouton. Jamais en aplat de fond ni en texte courant.

**The Seul témoin Rule.** L’orange n’appartient qu’au témoin, au logo et au curseur du champ du code. Le bouton principal est Peinture, pas orange.

## Typography

**Display Font:** Archivo variable (largeur 62 à 125 %, graisse 400 à 900, Google Fonts), avec Segoe UI puis system-ui
**Body Font:** Archivo, largeur normale
**Label/Mono Font:** pas de police distincte ; chiffres tabulaires sur tout le corps (`font-variant-numeric: tabular-nums`)

**Character:** Une seule famille, tirée dans deux directions : étroite et noire pour la peinture de la piste, large pour l’étiquette du logo, normale pour tout ce qu’on lit.

### Hierarchy
- **Display** (860, `clamp(46px, 6.3vw, 96px)`, 0,94, largeur 70 %) : le titre de la première vue, sur trois lignes, 11 caractères de large au plus (12 sous 1 099 px), `text-wrap: balance`.
- **Headline** (860, `clamp(40px, 5vw, 72px)`, 0,94, largeur 70 %) : les titres de section, en Peinture, ou en Encre sur la feuille.
- **Numéro de couloir** (900, `clamp(64px, 8vw, 120px)`, largeur 70 %) : les numéros 1 à 4 du relais ; dans le virage SVG, 64 px ; numéros d’étape d’installation à 30 px ; chiffres des dossards à 66 px.
- **État du tableau** (820, 36/40 px, largeur 70 %, jaune) : l’état courant du relais.
- **Title** (700, 24/30 px ; 20/26 px sous 760 px) : les phrases de tête de chaque couloir.
- **Question** (700, 20/28 px) : les questions.
- **Body** (400, 18 px, 1,55 ; 17 px sous 760 px) : texte courant, 30 à 46 em de large selon le bloc ; l’introduction de la première vue passe à 19 px.
- **Label** (600 à 700, 16 à 18 px) : menu (600, 16 px), libellé du champ (700, 16 px), bouton (700, 18/24 px).
- **Small** (15 px ; 14 px pour l’en-tête du tableau) : lignes du tableau, en-têtes de la feuille, pied de page.

### Named Rules
**The Peinture Rule.** La largeur 70 % et les graisses 820 à 900 sont réservées à ce qui serait peint ou affiché sur un stade : titres, numéros de couloir et d’étape, chiffres des dossards, état du tableau, code saisi. Un texte qu’on lit en phrase reste en largeur normale, 400 à 700.

**The Étiquette Rule.** La largeur 125 % n’appartient qu’à l’étiquette Dymo du logo.

**The Bas-de-casse Rule.** Aucun libellé, bouton ni lien en capitales ou espacé. Le seul texte en capitales est le code d’invitation saisi, parce que c’est un code (`letter-spacing: .08em`, format XXXX-XXXX-XXXX).

## Layout

Une colonne alignée à gauche sur une marge fluide (`marge`, 16 à 96 px), des sections séparées par `section` (80 à 144 px). Les couloirs du relais et la ligne d’arrivée vont d’un bord à l’autre : ce sont des lignes de piste, pas des blocs centrés. Les mesures de lecture sont plafonnées en em (30 em pour l’introduction, 34 à 46 em ailleurs) ; la feuille de départ plafonne à 1 080 px, les questions à 900 px, le formulaire à 600 px.

Rythme d’écarts observé : 8, 12, 16, 24, 28, 32, 40 et 48 px. Écart titre de section → contenu : 32 px dans la feuille, 40 px pour les questions et le formulaire, 48 px pour les couloirs et les deux colonnes des sauvegardes.

### Points de rupture
- **Au-dessus de 1 099 px** : première vue plein écran (`max(100svh, 640px)`). Le virage SVG remplit le fond et entre par le bas à droite ; le script calcule son `viewBox` (`cadrer`), calé en bas à droite, à l’échelle qui couvre la vue comme `slice`, sauf si le dossard de Kenzo sorti du couloir passait alors à moins de 32 px sous le tableau d’affichage (écran large et peu haut) : l’échelle descend juste assez. Le tableau d’affichage flotte en haut à droite (340 px, `right: marge + 8vw`). Sauvegardes en deux colonnes : tableau (520 px au plus) et faits.
- **Jusqu’à 1 099 px** : la première vue s’empile : texte, puis le virage en bloc (`clamp(300px, 52vw, 460px)` de haut, cadré de plus près par le script : `viewBox 780 470 660 430` en `meet`, qui garde entiers les deux dossards, la zone et les quatre numéros à toute largeur), puis le tableau (420 px au plus). Écart du menu à 20 px.
- **Jusqu’à 760 px** : corps à 17 px ; le menu passe sous le logo sur toute la largeur ; une seule colonne pour les sauvegardes ; la feuille de départ perd son en-tête et chaque jeu devient un bloc dont les cellules sont précédées de leur titre (« Pour rejoindre : … ») ; trait de la ligne d’arrivée à 10 px.
- **Jusqu’à 560 px** : logo et « Télécharger » sur une seule ligne, les autres liens du menu disparaissent (les sections se suivent au défilement).

## Elevation & Depth

La piste est plate : tartan, lignes, couloirs, pelouse, questions et faits n’ont aucune ombre. Seuls les objets physiquement posés sur la piste en portent une, et toujours teintée brique (rgba(60, 14, 4) ou rgba(50, 10, 2)), jamais noire neutre, sauf l’étiquette Dymo, qui garde l’ombre noire du logo de l’appli.

### Shadow Vocabulary
- **Tableau** (`box-shadow: 0 14px 30px rgba(50, 10, 2, .35), 0 2px 5px rgba(50, 10, 2, .3)`) : le tableau d’affichage, dans la première vue et dans les sauvegardes.
- **Feuille** (`box-shadow: 0 16px 34px rgba(60, 14, 4, .32), 0 2px 4px rgba(60, 14, 4, .25)`) : la feuille de départ punaisée.
- **Dossard** (`filter: drop-shadow(0 3px 3px rgba(60, 14, 4, .45))`) : les dossards du virage ; le témoin porte une ombre décalée de 3 px en rgba(60, 14, 4, .4).
- **Champ** (`box-shadow: 0 3px 4px rgba(60, 14, 4, .35)`) : le champ papier du code.
- **Étiquette** (`box-shadow: 0 1px 2px rgba(0, 0, 0, .5)`) : l’étiquette Dymo.

### Named Rules
**The Posé sur la piste Rule.** Une ombre veut dire « objet posé » : papier, tableau, témoin. Ce qui est peint au sol n’a jamais d’ombre, et aucune ombre ne sert au survol.

## Shapes

Des angles presque droits : 2 px pour la feuille de papier, 3 px pour le bouton, le champ et les dossards, 5 px pour le tableau d’affichage (cadre de 6 px). Le témoin est la seule forme arrondie (pilule de 24 px de haut, bouts plus foncés). Les épingles sont des ronds de 7 à 9 px avec un bord gris foncé, aux quatre coins des dossards et aux deux coins hauts de la feuille.

Les lignes font la structure : 5 px Peinture pour les couloirs et la ligne d’arrivée, 9 px pour la bordure de la pelouse, 2 px Filet peint entre les éléments d’une liste, 1 px pour les lignes du tableau et de la feuille. La ligne d’arrivée est un trait vertical Peinture de 14 px (10 px sous 760 px) qui coupe quatre couloirs.

## Components

### Bouton
Un rectangle de peinture blanc cassé, franc et silencieux.
- **Shape :** angles de 3 px.
- **Primary :** fond Peinture, texte Encre, 700, 18/24 px, 14 × 24 px de marge interne ; 56 px de haut à côté du champ.
- **Hover / Focus :** un seul effet, le fond passe au jaune Zone (0,15 s, couleur de fond seulement). Focus : anneau jaune de 3 px décalé de 3 px, commun à tout élément.
- **Occupé :** pendant la vérification, fond Peinture rosée et curseur `progress` ; pendant le relais, `aria-disabled` et curseur `progress`. Le texte dit l’état (« Vérification… », « Téléchargement… »).
- Il n’y a qu’un style de bouton. L’action secondaire est un **lien** : 600, souligné de 2 px décalé de 6 px, soulignement Peinture rosée qui passe en Peinture au survol.

### Menu
Liens texte 600 à 16 px (15 px sous 760 px), sans icône, soulignés seulement au survol (2 px, décalage 6 px). En-tête posé en absolu sur la première vue, sans fond. Sous 560 px, seul « Télécharger » reste.

### Étiquette Dymo (logo)
Le porte-clés de l’appli (24 × 33 px) suivi d’une étiquette Dymo : ruban noir, lettres Peinture, Archivo 800 à largeur 125 %, 18/24 px, marge 3 × 10 px, ombre noire légère. Même logo en tête et en pied de page, lien vers le haut de page.

### Tableau d’affichage
Le tableau noir du stade, avec un cadre gris de 6 px et des angles de 5 px. En-tête de 14 px en texte secondaire (titre à gauche, « Démonstration » à droite) sur un filet de 1 px. Dans la première vue : un état en grand (jaune, peint, 36/40 px, hauteur réservée de 40 px pour ne rien décaler), puis des lignes terme/valeur de 15 px séparées par des filets de 1 px, valeur en 600 alignée à droite. Le compteur « En ligne depuis » tourne réellement chaque seconde (« 1 h 12 min 08 s », espaces insécables). Dans les sauvegardes, la variante « Temps de passage » liste des heures jaunes en 700 sur une colonne de 64 px. Toujours étiqueté « Démonstration » : les données sont fictives.

### Dossards
Rectangles de papier de 140 × 112 px (angles de 3 px), quatre épingles, nom en 600 à 19 px Encre secondaire, numéro peint 900 à 66 px. « Kenzo 92 » pour l’hôte, « Vous 27 » pour le visiteur, posés dans le même couloir du virage, de part et d’autre de la zone jaune.

### Couloirs du relais
Une liste ordonnée dont chaque élément est un couloir : filet Peinture de 5 px en haut (et en bas du dernier), colonne de numéro de `clamp(64px, 11vw, 168px)` fermée par un trait vertical de 5 px, puis une phrase de tête (Title) et un paragraphe en Peinture rosée. Hauteur minimale de 168 px au-dessus de 760 px. Le contenu de chaque couloir commence par ce qui arrive au visiteur, au vouvoiement.

### Feuille de départ
Une feuille de papier punaisée par deux épingles, angles de 2 px, ombre Feuille, marge interne fluide (24 à 48 px). Titre peint en Encre. Tableau à trois colonnes (jeu, pour rejoindre, ce qui voyage) : en-têtes 700 à 15 px en Encre secondaire sur un trait Encre de 2 px, lignes séparées par le filet papier, nom du jeu en 700. Une note finale sous un trait Encre de 2 px. Sous 760 px, chaque ligne devient un bloc et chaque cellule est précédée de son titre de colonne.

### Questions et faits
Listes sans puce, séparées par des filets peints de 2 px, sans cartes. Questions : terme 700 à 20/28 px, réponse 6 px dessous, 42 em au plus. Faits des sauvegardes : début de phrase en gras Peinture, suite en texte secondaire de la pelouse.

### Champ du code d’invitation
- **Style :** papier sur tartan, sans bord, angles de 3 px, 56 px de haut, ombre Champ. Saisie peinte (800, largeur 70 %, 26 px, espacée de 0,08 em, en capitales), curseur orange. Mise en forme XXXX-XXXX-XXXX pendant la saisie en fin de champ. Libellé visible au-dessus (700, 16 px), bouton à droite, qui passe dessous quand la place manque.
- **Focus :** l’anneau jaune commun ; le jaune reste réservé au focus.
- **Erreur :** dite dans la ligne d’aide sous le champ, en Peinture et en 700 (au repos, l’aide est en Peinture rosée), avec `aria-invalid`. Pas de couleur d’erreur rouge sur un fond déjà rouge brique. Ligne d’aide de hauteur réservée (26 px).

### Étapes d’installation
Révélées après le téléchargement, avec le focus : liste numérotée (numéro peint 900 à 30 px dans une colonne de 40 px), filets peints de 2 px, 34 em au plus. L’aide au-dessus annonce « Cloudex.zip est téléchargé. Pour l’installer : ».

### Ligne d’arrivée
Clôt la page avant le pied : quatre couloirs vides de `clamp(44px, 5vw, 64px)` séparés par des lignes de 5 px, coupés par une ligne d’arrivée verticale de 14 px placée à `clamp(48px, 16vw, 260px)` du bord droit. Décorative (`aria-hidden`).

### Pied de page
Fond Tribune, logo à gauche, une seule phrase de fait à droite, 15 px.

### Séquence du relais
La seule animation de la page, dans la première vue, rejouable par « Passer le relais » puis « Revoir le passage ».
- 0 ms : le tableau affiche « Arrêt chez Kenzo », le compteur s’arrête (« Serveur : hors ligne »).
- 700 ms : « Monde envoyé au cloud » ; le témoin court 1 700 ms le long du couloir 3 (de 243° à 223° sur l’ellipse, accélération et freinage cubiques) en laissant une trace orange à 55 % d’opacité.
- 1 500 ms : « Démarrage chez vous ».
- 2 500 ms : « Chez vous » ; le dossard de Kenzo sort du couloir (800 ms, sortie quartique), « la même » apparaît en jaune devant l’adresse (0,4 s, `cubic-bezier(.16, 1, .3, 1)`), le compteur repart de zéro, le bouton devient « Revoir le passage ».
- Un premier passage se lance tout seul, une fois, 1,6 s après que le virage est visible à 40 %, sauf si le visiteur a déjà cliqué.
- **Mouvement réduit :** pas de passage automatique, défilement instantané, et le clic pose directement l’état final (témoin arrivé, trace pleine, dossard sorti, « Chez vous ») sans aucune interpolation.

## Do's and Don'ts

### Do:
- **Do** faire de chaque nouveau bloc un objet du stade (couloir, tableau, feuille, dossard, pelouse) avec les jetons existants, avant d’envisager une forme nouvelle.
- **Do** séparer par des lignes peintes (5 px pour une structure de piste, 2 px Filet peint dans une liste) plutôt que par des cartes.
- **Do** garder le jaune Zone pour l’état courant, le focus, la sélection et le seul survol du bouton.
- **Do** écrire au vouvoiement, en phrases courtes et factuelles, avec la typographie française : espace fine insécable avant « : ; ? ! », espaces insécables dans les guillemets « … », apostrophe typographique, « … » plutôt que trois points, « 1 h 12 min 08 s » avec des espaces insécables.
- **Do** dire les erreurs et les attentes en texte dans la ligne d’aide, qui garde sa hauteur pour que rien ne bouge.
- **Do** étiqueter « Démonstration » toute donnée fictive, avec une adresse d’exemple (`survie.example.com`) ; les seuls noms réels sont « Kenzo » et « Vous ».
- **Do** couper toute nouvelle animation sous `prefers-reduced-motion` en posant directement l’état final.
- **Do** placer ce qui est peint dans le virage par le calcul, pas à l’œil : les numéros de couloir sont sur une même ligne en travers de la piste (θ = 214°), l’encre de chaque chiffre centrée sur le milieu de son couloir, le haut du chiffre dans le sens du couloir (44 à 47°) ; mesurer l’encre (boîte des pixels peints) avant de déplacer un chiffre.
- **Do** donner `data-reserve` (son plus long libellé) à un bouton dont le texte change (« Passer le relais » puis « Revoir le passage », « Vérification… ») : il garde sa largeur et rien ne bouge à côté.

### Don't:
- **Don't** reprendre les jetons ou les composants de l’appli (« le tableau à clés ») : seuls le nom, le logo et l’environnement de couleurs se partagent.
- **Don't** poser de sous-titre ou de phrase d’accroche sous un titre de section ; le paragraphe sous un titre doit expliquer, pas accrocher.
- **Don't** mettre en capitales ou espacer un libellé, un bouton ou un lien ; ajouter « → » au texte d’un bouton ; mettre une icône devant les liens du menu.
- **Don't** utiliser de numéro décoratif (« 01 », « 02 ») : un chiffre n’apparaît que s’il est un numéro de couloir, un dossard ou une étape réellement ordonnée, sans zéro devant.
- **Don't** empiler les effets au survol : un seul effet (fond jaune pour le bouton, soulignement pour les liens), et seulement sur ce qui est cliquable.
- **Don't** ajouter d’ombre à ce qui est peint au sol, ni d’ombre noire neutre à un objet posé.
- **Don't** utiliser de point d’exclamation, de tiret cadratin, de ton marketing ou complice, ni de métadonnées « A · B · C ».
- **Don't** ajouter d’encarts de remplissage (statistiques décoratives, badges, raccourcis qui répètent le menu).

---
name: "Cloudex"
description: "Le tableau à clés : chaque serveur a son porte-clés, et l’appli dit qui l’a."
colors:
  cle-orange: "#f0682a"
  cle-bleu: "#4a8af0"
  cle-vert: "#2d9b5a"
  cle-jaune: "#f2c12e"
  cle-rose: "#e8659b"
  cle-violet: "#9b7cf0"
  cle-sarcelle: "#2fb3b3"
  encre: "#141210"
  mur: "#2b2926"
  tableau: "#242220"
  puits: "#1d1b19"
  survol: "#322f2b"
  choisi: "#3a3632"
  filet: "#3d3934"
  bord: "#5e5850"
  texte: "#f4f1ea"
  texte-2: "#b0a99e"
  texte-3: "#8f887e"
  ruban: "#121110"
  lettre: "#f4f1ea"
  ok: "#6cc28a"
  attente: "#f0b43c"
  erreur: "#ff7b6b"
  danger: "#c9372c"
  danger-presse: "#b02f25"
  attente-bord: "#6b5626"
  console: "#ddd8ce"
  info: "#9ec3f0"
  mc-panneau: "#c6c6c6"
  mc-case: "#8b8b8b"
typography:
  dymo:
    fontFamily: "Archivo, 'Segoe UI', sans-serif"
    fontSize: "24px"
    fontWeight: 800
    lineHeight: "28px"
    fontVariation: "'wdth' 125"
  dymo-petit:
    fontFamily: "Archivo, 'Segoe UI', sans-serif"
    fontSize: "12px"
    fontWeight: 800
    lineHeight: "16px"
    fontVariation: "'wdth' 125"
  headline:
    fontFamily: "'Segoe UI Variable Text', 'Segoe UI', system-ui, sans-serif"
    fontSize: "18px"
    fontWeight: 600
    lineHeight: "24px"
  title:
    fontFamily: "'Segoe UI Variable Text', 'Segoe UI', system-ui, sans-serif"
    fontSize: "14px"
    fontWeight: 600
    lineHeight: "20px"
  body:
    fontFamily: "'Segoe UI Variable Text', 'Segoe UI', system-ui, sans-serif"
    fontSize: "14px"
    fontWeight: 400
    lineHeight: "20px"
    fontFeature: "'tnum' 1"
  label:
    fontFamily: "'Segoe UI Variable Text', 'Segoe UI', system-ui, sans-serif"
    fontSize: "12px"
    fontWeight: 400
    lineHeight: "16px"
  mono:
    fontFamily: "'Cascadia Mono', Consolas, monospace"
    fontSize: "14px"
    fontWeight: 400
    lineHeight: "20px"
  console:
    fontFamily: "'Cascadia Mono', Consolas, monospace"
    fontSize: "12px"
    fontWeight: 400
    lineHeight: "20px"
  code-acces:
    fontFamily: "'Cascadia Mono', Consolas, monospace"
    fontSize: "16px"
    fontWeight: 400
    letterSpacing: "0.08em"
  pixel:
    fontFamily: "'Pixelify Sans', 'Segoe UI', sans-serif"
    fontSize: "14px"
    fontWeight: 400
    lineHeight: "18px"
rounded:
  pixel: "2px"
  petit: "3px"
  r: "4px"
  fenetre: "8px"
spacing:
  "4": "4px"
  "8": "8px"
  "12": "12px"
  "16": "16px"
  "24": "24px"
components:
  bouton:
    backgroundColor: "transparent"
    textColor: "{colors.texte}"
    rounded: "{rounded.r}"
    padding: "0 16px"
    height: "32px"
  bouton-survol:
    backgroundColor: "{colors.survol}"
  bouton-presse:
    backgroundColor: "{colors.choisi}"
  bouton-principal:
    backgroundColor: "{colors.cle-orange}"
    textColor: "{colors.encre}"
    rounded: "{rounded.r}"
    padding: "0 16px"
    height: "32px"
  bouton-principal-inactif:
    backgroundColor: "{colors.choisi}"
    textColor: "{colors.texte-2}"
  bouton-danger:
    backgroundColor: "{colors.danger}"
    textColor: "#ffffff"
    rounded: "{rounded.r}"
    padding: "0 16px"
    height: "32px"
  bouton-danger-survol:
    backgroundColor: "{colors.danger-presse}"
  bouton-petit:
    rounded: "{rounded.r}"
    padding: "0 12px"
    height: "28px"
    typography: "{typography.label}"
  champ:
    backgroundColor: "{colors.puits}"
    textColor: "{colors.texte}"
    rounded: "{rounded.r}"
    padding: "0 12px"
    height: "32px"
  champ-code:
    backgroundColor: "{colors.puits}"
    textColor: "{colors.texte}"
    typography: "{typography.code-acces}"
    rounded: "{rounded.r}"
    height: "40px"
  dymo:
    backgroundColor: "{colors.ruban}"
    textColor: "{colors.lettre}"
    typography: "{typography.dymo}"
    padding: "4px 12px"
  dymo-petit:
    backgroundColor: "{colors.ruban}"
    textColor: "{colors.lettre}"
    typography: "{typography.dymo-petit}"
    padding: "2px 8px"
  ligne-serveur:
    backgroundColor: "transparent"
    rounded: "{rounded.r}"
    padding: "8px"
  ligne-serveur-actuelle:
    backgroundColor: "{colors.choisi}"
  onglet:
    textColor: "{colors.texte-2}"
    height: "40px"
    typography: "{typography.title}"
  onglet-actif:
    textColor: "{colors.texte}"
  alerte:
    backgroundColor: "{colors.tableau}"
    rounded: "{rounded.r}"
    padding: "8px 16px"
  console:
    backgroundColor: "{colors.puits}"
    typography: "{typography.console}"
    rounded: "{rounded.r}"
    padding: "12px 16px"
  fenetre:
    backgroundColor: "{colors.tableau}"
    rounded: "{rounded.fenetre}"
    padding: "24px"
    width: "460px"
  pied:
    backgroundColor: "{colors.tableau}"
    textColor: "{colors.texte-2}"
    typography: "{typography.label}"
    padding: "8px 24px"
  inventaire-mc:
    backgroundColor: "{colors.mc-panneau}"
    rounded: "{rounded.petit}"
    padding: "8px 10px 10px"
  case-mc:
    backgroundColor: "{colors.mc-case}"
    size: "36px"
---

# Design System: Cloudex

## Overview

**Creative North Star: "Le tableau à clés"**

Héberger, c’est avoir la clé. L’appli est un tableau à clés accroché dans l’entrée d’une bande de potes : un mur gris chaud et sombre, des filets fins, un porte-clés en plastique teinté par serveur, plein quand quelqu’un a la clé (il héberge), en contour quand elle est au tableau. Le nom du serveur affiché et « qui a la clé » sont imprimés sur du ruban Dymo noir à lettres blanc cassé ; ce sont les deux seuls endroits où l’interface élève la voix.

Tout le reste est un outil sobre et dense, à la manière d’une appli Windows soignée : Segoe UI Variable, boutons de 32 px au rayon de 4 px, lignes séparées par des filets plutôt que des cartes empilées, une seule action principale par écran, dans la couleur du porte-clés du serveur affiché. L’appli refuse le lanceur gris à accent bleu, les cartes empilées et le thème qui change avec le jeu : le jeu d’un serveur se montre par son image, ses objets, ses lieux et ses personnages, jamais en repeignant l’appli.

Le jeu entre tel qu’il est là où il est montré : l’inventaire de Minecraft est dessiné comme en jeu (panneau gris clair, cases creusées, police pixel, infobulle violette), la carte et les personnages de Sons of the Forest sont ceux du jeu. Ces vues gardent leurs propres couleurs ; elles ne débordent jamais sur le cadre de l’appli.

**Key Characteristics:**
- Mur gris chaud sombre, un seul thème (`color-scheme: dark`), aucune variante par jeu.
- Une couleur de clé par serveur, posée sur la variable `--cle` par le script ; elle seule colore l’action principale et les marques de sélection.
- Deux étiquettes Dymo au plus par écran (nom du serveur, qui a la clé), réimprimées quand elles changent.
- Rangs à filets fins plutôt que cartes ; profondeur par tons du mur, ombre réservée à ce qui flotte.
- Adresses, ports, codes et console en Cascadia Mono ; une adresse se copie d’un clic.
- Mouvement court et fonctionnel ; tout se coupe sous `prefers-reduced-motion`.

## Colors

Un mur gris chaud à cinq tons, du texte blanc cassé à trois niveaux, sept couleurs de porte-clés en plastique teinté et quatre couleurs d’état.

### Primary
- **Porte-clés orange** (cle-orange) : la couleur de clé par défaut et celle de « principal » (Survie Lagon), toujours. Le script pose sur `:root` la variable `--cle` d’après le serveur affiché ; elle colore le bouton principal, le soulignement de l’onglet actif, la bordure d’un champ qui a le focus (champs, `.suffixe`), la case cochée, le choix du jeu retenu à la création, la barre de progression, l’étape en cours, la ligne de commande tapée dans la console, la sélection de texte et le porte-clés de l’en-tête.
- **Les autres porte-clés** (cle-bleu, cle-vert, cle-jaune, cle-rose, cle-violet, cle-sarcelle) : `COULEURS_CLE`, dans cet ordre après l’orange. `couleurCle` donne à chaque serveur de la liste la couleur tirée de son identifiant (hachage modulo 7), ou la suivante libre si un autre l’a déjà ; « principal » est placé en premier et garde l’orange. Dans la liste, chaque porte-clés porte sa couleur par `--c`.
- **Encre** (encre) : le texte posé sur une couleur de clé (bouton principal, coche). Toujours foncé : il reste lisible sur les sept couleurs, du jaune au violet.

### Neutral
- **Mur** (mur) : fond de la zone du serveur et de l’accueil.
- **Tableau** (tableau) : un ton plus bas, pour la liste des serveurs, le pied, les alertes et les fenêtres.
- **Puits** (puits) : le creux, pour ce qu’on remplit ou lit en continu (champs, console, barres de progression, cases d’objets).
- **Survol** (survol) et **Choisi** (choisi) : survol d’une ligne ou d’un bouton, puis ligne actuelle, bouton pressé, bouton principal inactif, toast et infobulle.
- **Filet** (filet) : traits de séparation des rangs, des onglets, du pied, de la barre latérale ; bord des bandeaux et de la console.
- **Bord** (bord) : contour des contrôles (boutons, champs, coches, étiquettes) et soulignement des liens au repos.
- **Texte** (texte), **Texte 2** (texte-2), **Texte 3** (texte-3) : texte principal ; texte secondaire (sous-lignes, aide, pied, onglets inactifs) ; texte éteint (désactivé, horodatage de la console, étapes à venir).
- **Ruban** (ruban) et **Lettre** (lettre) : le ruban Dymo et ses lettres.

### États
- **Ok** (ok) : en ligne, étape faite, bouton « Copié », point de l’alerte réussie.
- **Attente** (attente) : ambre des états transitoires (démarrage, synchro, réservé), avertissements de la console, point des alertes, aide « attention ».
- **Erreur** (erreur) : texte d’erreur, étape ratée, rang et bouton « Supprimer le serveur ».
- **Danger** (danger, danger-presse) : fond du seul bouton destructif (confirmer une suppression), texte blanc.
- **Bord d’attente** (attente-bord) : cadre ambre éteint d’un choix qui a des conséquences (reprendre l’adresse d’un autre serveur).
- **Console** (console) et **Info** (info) : texte du serveur dans la console ; lignes de playit, et le bleu des bulles de Minecraft.

### Couleurs du jeu
- **Panneau et case de Minecraft** (mc-panneau, mc-case) : l’inventaire dessiné comme en jeu, avec ses biseaux blancs et gris foncé. Les couleurs de rareté et de texte de l’infobulle `.bulle.mc` (#ffff55, #55ffff, #ff55ff, #aaaaaa…) sont celles du jeu et ne servent nulle part ailleurs. Les teintes des jauges, de la silhouette et de la carte de Sons of the Forest restent dans ses vues.

### Named Rules
**The Une Clé, Une Couleur Rule.** Une seule couleur saturée par écran dans le cadre de l’appli : celle du porte-clés du serveur affiché. Elle marque l’action principale et ce qui est choisi, jamais une décoration. Les autres couleurs de clé n’apparaissent que dans leurs porte-clés de la liste.

**The Principal Reste Orange Rule.** « principal » a toujours l’orange ; les autres serveurs prennent leur couleur par `couleurCle`, jamais à la main.

**The Encre Foncée Rule.** Ce qui est posé sur une couleur de clé s’écrit en encre foncée ; le survol éclaircit la couleur (86 % mêlée de blanc) plutôt que de l’assombrir, pour que l’encre reste lisible.

## Typography

**Display Font:** Archivo, en largeur 125 et graisse 800 (avec Segoe UI)
**Body Font:** Segoe UI Variable Text (avec Segoe UI, system-ui)
**Label/Mono Font:** Cascadia Mono (avec Consolas) ; Pixelify Sans pour ce qui vient de Minecraft

**Character:** l’interface parle en Segoe, la police de la maison sous Windows, posée et lisible ; le Dymo en Archivo large et lourd est la seule voix forte, comme un ruban embossé ; la mono dit « ceci se copie ».

### Hierarchy
- **Dymo** (800, 24px, 28px ; 18px/24px sous 760 px) : le nom du serveur affiché et le titre de l’accueil, sur ruban noir.
- **Dymo petit** (800, 12px, 16px) : « La clé est chez toi », « La clé est chez … », « Clé réservée à … ».
- **Headline** (600, 18px, 24px) : titre des fenêtres, nom du joueur dans sa fiche, chiffres des statistiques.
- **Title** (600, 14px, 20px) : titres de section (« Pour se connecter », « Console »), noms dans les listes, onglets, boutons.
- **Body** (400, 14px, 20px) : tout le texte courant, chiffres tabulaires partout.
- **Label** (400, 12px, 16px) : sous-lignes, aide, pied, détail de l’état, petits boutons.
- **Mono** (400, 14px, 20px) : adresses et ports ; 12px/20px dans la console et la ligne de commande.
- **Code d’accès** (mono 16px, interlettrage 0,08 em, en capitales) : le champ du code, et le code affiché à la fin d’une création (20px). C’est une donnée au format du code, pas un libellé.
- **Pixel** (Pixelify Sans 14px/18px ; 15px pour le titre de l’infobulle) : titres de l’inventaire de Minecraft et titre de l’infobulle d’objet, rien d’autre.

### Named Rules
**The Deux Rubans Rule.** L’Archivo large n’existe que sur le ruban Dymo, et le ruban ne porte que deux choses : le nom du serveur (ou celui de l’appli à l’accueil) et qui a la clé. Ni bouton, ni titre de section, ni badge en Dymo.

**The Quatre Tailles Rule.** L’interface ne connaît que quatre tailles (12, 14, 18, 24 px). Les tailles hors échelle (11px, 13px, 16px…) ne servent qu’aux vues du jeu et au code d’accès.

**The Pas de Capitales Espacées Rule.** Libellés, boutons et titres restent en casse normale, sans interlettrage. Seul le code d’accès, une donnée en capitales, est espacé.

## Layout

Deux colonnes sur toute la hauteur : la liste des serveurs à gauche (240 px, fond tableau, filet à droite) et la zone du serveur à droite. La liste empile ses lignes (écart de 4 px) et garde en bas « Ajouter un serveur », « Créer un serveur » (admin seulement) et « Toi : pseudo », sous un filet.

La zone du serveur est une colonne : en-tête (image du jeu 64 px, rubans, ligne d’état avec sa preuve, actions calées à droite), progression, bandeaux, onglets, contenu, pied. Sur grande fenêtre, elle garde une largeur utile de `--largeur` (1000 px ; 1048 px avec ses marges de 24 px) calée à gauche, pour que les boutons Copier restent près de l’adresse ; le pied, collé en bas, arrête aussi son texte à cette largeur (marge droite calculée). Le contenu défile d’un bloc quand la fenêtre est trop basse ; sinon la console (ou le journal d’une partie de Sons of the Forest) prend toute la hauteur qui reste, 104 px au moins.

Les sections du contenu sont séparées de 24 px, leurs titres de 8 px. L’onglet Serveur se range par usage : « Pour se connecter » en colonnes égales dans un cadre à filet (une par façon de jouer : PC, téléphone, consoles), les joueurs connectés sur une ligne, la console, puis « Gérer le serveur », replié (réglages, code d’accès, fichiers, et pour l’admin l’adresse et la suppression), en rangs à filets (152 px de libellé, valeur, boutons). Étapes « Pour jouer » numérotées pour Sons of the Forest. L’onglet Joueurs met la liste des joueurs (200 px) à côté de la fiche.

Échelle d’espacement : 4, 8, 12, 16, 24 px. Marges de la zone : 24 px (16 px en étroit).

**Passage étroit (sous 760 px, jusqu’à 560 × 560)** : la liste des serveurs passe en bande horizontale défilante au-dessus (lignes de 220 px au plus, titre « Serveurs » caché, boutons du bas en ligne), l’image du jeu descend à 40 px, le Dymo à 18 px, les marges à 16 px, le pied n’est plus collé, les colonnes d’accès et les rangs passent sur une colonne, la liste des joueurs passe au-dessus de la fiche et les grilles de la création sur une colonne.

**The Largeur Calée Rule.** Rien dans la zone du serveur ne s’étire au-delà de `--largeur` ; tout est calé à gauche, pied compris.

## Elevation & Depth

Plat par défaut. La profondeur vient des tons du mur : le tableau est un cran plus bas que le mur, le puits encore un cran plus bas pour ce qui se remplit (champs, console, barres, cases). Les rangs sont séparés par des filets, pas par des surfaces. Seuls les éléments qui flottent au-dessus de la page portent une ombre.

### Shadow Vocabulary
- **Ombre de flottement** (`box-shadow: 0 12px 32px rgba(0, 0, 0, .45), 0 2px 6px rgba(0, 0, 0, .3)`, `--ombre`) : fenêtres, toast, infobulle.
- **Ruban** (`box-shadow: 0 1px 2px rgba(0, 0, 0, .5)`) : le ruban Dymo, à peine décollé du mur.
- **Voile** (`rgba(12, 11, 10, .62)`) : derrière une fenêtre.
- **Biseaux du jeu** (`inset 2px 2px 0 #fff, inset -2px -2px 0 #555, 0 0 0 2px #000` pour le panneau, `inset 2px 2px 0 #373737, inset -2px -2px 0 #fff` pour la case) : l’inventaire de Minecraft seulement, comme en jeu.

**The Ombre Pour Ce Qui Flotte Rule.** Une ombre dit « ceci est au-dessus de la page » (fenêtre, toast, infobulle). Ni carte, ni bouton, ni survol n’en prennent.

## Shapes

Des coins à peine adoucis : 4 px (`--r`) pour tout ce qui se clique ou se remplit (boutons, champs, lignes, alertes, console, cases), 8 px (`--r-fenetre`) pour les fenêtres seulement, 3 px pour les petites étiquettes et les coches, 2 px pour les images en pixel art (image du jeu, têtes de joueurs) et le ruban de progression. Le ruban Dymo garde des coins vifs, comme un ruban coupé. Les ronds sont réservés aux marques (point des alertes, numéro des étapes, pastille « en ligne »). Le porte-clés est la seule silhouette propre à l’appli : une plaque à pointe percée d’un trou (14 × 22 px), pleine ou en contour de 1,5 px, en pointillé quand l’état n’est pas connu.

## Components

### Boutons
Un seul gabarit, net et posé.
- **Shape:** 32 px de haut, coins de 4 px, contour d’un trait de bord, texte 600 de 14 px, 16 px de marge.
- **Primary:** fond et contour dans la couleur de clé, texte en encre. Un seul par écran (« Démarrer chez moi », « Arrêter », « J’ai fini », « Rejoindre », « Créer »). Inactif : fond choisi, texte secondaire.
- **Hover / Focus:** un seul effet, le fond (survol, puis choisi à la pression) ; le principal s’éclaircit (86 % mêlé de blanc) et s’assombrit à peine à la pression. Focus : anneau de 2 px en blanc cassé, collé au bord.
- **Danger:** fond rouge, texte blanc ; seulement pour confirmer une destruction, dans une fenêtre.
- **Petit:** 28 px, texte de 12 px (« Actualiser », « Retirer l’adresse »).
- **Copié:** après une copie, contour et texte en vert le temps du retour.
- **Occupé:** une roue de 14 px tourne devant le texte pendant l’action.
- **Lien:** pour une action dans du texte (pseudo, port à copier) : texte 600, soulignement couleur bord, qui prend la couleur du texte au survol.
- **Rouge:** « Supprimer le serveur », dans « Gérer le serveur » : bouton à contour, texte rouge erreur ; le fond rouge reste à la confirmation.
- **Valeur à copier:** l’adresse elle-même est le bouton : fond survol au passage, « Copier » posé sur sa fin, « Copié » en vert après le clic.

### Champs
- **Style:** 32 px, fond puits, contour bord, coins de 4 px ; listes déroulantes à chevron dessiné, zones de texte en mono 12 px.
- **Focus:** le contour passe à la couleur de clé, sans anneau ni lueur.
- **Error / Disabled:** aide de 12 px sous le champ, rouge en erreur, ambre en attention ; désactivé : texte éteint, contour filet.
- **Code d’accès:** 40 px, mono 16 px en capitales espacées.
- **Suffixe:** un champ et son suffixe (« .exemple.com ») dans un seul cadre, focus sur le cadre.
- **Coche:** 16 px, coins de 3 px ; cochée, fond couleur de clé et coche en encre.

### Lignes de la liste des serveurs
Le porte-clés, puis le nom (600) et une sous-ligne (qui l’a, ou son état ; ambre pendant un état transitoire). 8 px de marge, coins de 4 px ; survol sur le fond, ligne actuelle sur fond choisi, sans contour. Une ligne bloquée (on héberge ailleurs) n’est pas cliquable.

### Porte-clés
Plein quand quelqu’un a la clé, en contour quand elle est au tableau, en pointillé à 60 % quand l’état n’est pas encore reçu ou que le cloud ne répond pas. Il apparaît devant chaque serveur de la liste, et dans l’en-tête entre les deux rubans.

### Logo
Le porte-clés orange de l’appli, penché de 12°, dont le trou est devenu la lentille d’un Pokédex (cerne noir, verre bleu, reflet), avec un nuage blanc cassé imprimé dessous. Dans la page, il n’apparaît que sur l’accueil, 56 px de haut, cadré au plus près pour que son bord gauche tombe sur celui de l’étiquette « Cloudex ». L’icône de l’exe reprend le même dessin (`app/src/icone.ps1`) : droite et simplifiée de 20 à 32 px, posée case par case à 16 px. Ses couleurs sont fixes : il ne prend jamais la couleur de clé du serveur affiché.

### Étiquette Dymo
Ruban noir, lettres blanc cassé en Archivo large 800, 4 × 12 px de marge (2 × 8 px en petit), coins vifs, coupée par des points de suspension si elle déborde. Quand son texte change, elle est réimprimée : elle sort de la pince de gauche à droite (`clip-path`, 0,32 s).

### Rangs
Les informations se lisent en rangs séparés par des filets, sans fond : ceux de « Gérer le serveur » (libellé, valeur, boutons à droite) ; les joueurs connectés, à la suite sur une ligne (tête de 24 px, nom souligné au survol, plateforme en petit) ; les étapes de Sons of the Forest, numérotées dans un rond, cochées en vert quand c’est fait.

### Alertes et bandeaux
Fond tableau, filet, coins de 4 px, un point de 8 px qui dit l’état (ambre par défaut, vert en succès, gris en info) et ses boutons à droite. Pas de fond teinté de l’état. Le toast flotte en bas au centre, fond choisi, sans couleur d’état.

### Onglets
Texte 600, 40 px de haut (32 px pour les sous-onglets de la fiche), séparés de 24 px sur un filet ; l’actif passe en texte principal avec un trait de 2 px dans la couleur de clé.

### Console
Fond puits, filet, coins de 4 px, mono 12/20, défilement libre, texte sélectionnable. Horodatage éteint, messages de l’appli en texte principal, playit en bleu pâle, commande tapée dans la couleur de clé, avertissements ambre, erreurs rouges. La ligne de commande dessous : un champ mono et « Envoyer ».

### Fenêtres
Fond tableau, filet, coins de 8 px, ombre de flottement, 24 px de marge, 460 px de large (640 px pour la création), titre de 18 px, boutons calés à droite. Elles entrent en montant de 6 px (0,2 s). La création d’un serveur range ses réglages en groupes séparés par des filets (repliables), choisit le jeu par deux tuiles à image dont la retenue prend un contour couleur de clé, puis suit ses étapes (point, roue, coche verte, échec en rouge) et finit sur le code à copier.

### Onglet Joueurs
Liste des joueurs à gauche (tête de 32 px, pastille verte en ligne, ligne actuelle sur fond choisi), fiche à droite : corps du skin en pixel art dans une case puits, nom, état, cœurs, faim et niveau dessinés avec les images du jeu, lieux en mono. L’inventaire de Minecraft est dessiné comme en jeu : panneau gris clair à biseaux, cases creusées de 36 px, titres en Pixelify Sans, nombre d’objets en blanc ombré, barre d’usure ; un objet enchanté porte le reflet violet qui glisse, découpé à la forme de l’icône ; le coffre de l’Ender reste flouté. L’infobulle d’un objet Minecraft est celle du jeu (fond violet presque noir, double bord, couleurs de rareté) ; ailleurs, l’infobulle est celle de l’interface. Statistiques et progrès en grilles à filets ; progrès avec les cadres du jeu.

### Vues Sons of the Forest
Même cadre que Minecraft, mêmes composants ; seuls changent l’image du jeu (sapins dans la brume), les étapes « Pour jouer » à la place des accès, et dans l’onglet Joueurs : silhouette du personnage en SVG avec armure par emplacement, inventaire en cases de l’interface (puits, 40 px), jauges à barres arrondies, « La partie » (capture, compagnons, avancement) et la carte de l’île, déplaçable, dont le fond est désaturé.

## Do's and Don'ts

### Do:
- **Do** écrire chaque couleur, taille, rayon et ombre avec les variables de `:root` ; la couleur d’accent passe toujours par `--cle`.
- **Do** garder une seule action principale par écran, en bouton couleur de clé, les autres en contour.
- **Do** marquer la sélection par le fond (lignes, joueurs) ou par le contour (tuile du jeu), jamais les deux.
- **Do** montrer le jeu par son image, ses objets, ses lieux et ses personnages, dans ses propres vues.
- **Do** dessiner l’inventaire de Minecraft comme en jeu (biseaux, Pixelify Sans, reflet d’enchantement).
- **Do** écrire en français, en tutoyant, en phrases courtes : « Entre le code d’accès que t’a donné l’admin du serveur. »
- **Do** respecter la typographie française dans l’interface : apostrophe ’, espace insécable avant « : ; ? ! » et à l’intérieur des guillemets, « … » plutôt que « … ».
- **Do** garder les transitions à 0,12 s sur le fond, la couleur ou le contour, et la courbe `--sortie` pour ce qui entre ; tout s’arrête sous `prefers-reduced-motion`.

### Don't:
- **Don't** repeindre l’appli selon le jeu : plus de thème par jeu, ni police, ni fond, ni filtre propres à un jeu dans le cadre.
- **Don't** mettre de sous-titre d’accroche sous un titre, ni de ton marketing, ni de point d’exclamation.
- **Don't** écrire libellés et boutons en capitales ou avec un interlettrage.
- **Don't** utiliser le ruban Dymo pour autre chose que le nom du serveur et qui a la clé.
- **Don't** poser de lueur, de verre (flou d’arrière-plan) ni de dégradé décoratif ; le seul dégradé répété est le reflet d’enchantement des objets de Minecraft, fidèle au jeu.
- **Don't** empiler les effets au survol : un seul (le fond, ou le soulignement d’un lien), et seulement sur ce qui se clique.
- **Don't** empiler des cartes : les informations se rangent en rangs à filets.
- **Don't** teinter le fond d’une alerte ou d’un toast de la couleur de son état.
- **Don't** faire sortir les couleurs et les ombres dures du jeu (biseaux, texte ombré, couleurs de rareté) des vues du jeu.

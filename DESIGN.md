---
name: "Cloudex"
description: "Le tableau à clés : chaque serveur a son porte-clés, et l'écran dit qui l'a."
---

# Identité visuelle de Cloudex

Vaut pour le site (`site/`, l'écran que montre la fenêtre) et pour l'interface locale (`app/ui/index.html`, le
secours). Ce qui est propre au site est dans `site/DESIGN.md`. Les valeurs sont dans le code
(`site/commun.html` pour tout le site, `:root` de l'interface locale) ; ici, quand s'en servir. `--texte-2` et
`--texte-3` sont plus clairs sur le site exprès.

## Changer un écran

- Mise en page qui change à l'œil : montrer des variantes (prototypes cliquables et captures, PC et téléphone) avant de
  mettre en ligne.
- Un écran, un texte ou un ordre du PC change : `node app/src/tests/parcours.mjs . --avant origin/main`, puis regarder
  ses images, l'écran changé et la planche autour : ce qui devait changer avec, ce qui n'est pas clair. Le corriger ou
  le dire dans la PR.
- Un texte ou un identifiant de l'accueil, de la création ou des boutons se change aussi dans
  `app/src/tests/essai-windows.mjs`.

## Le tableau à clés

Héberger, c'est avoir la clé. L'écran est un tableau à clés accroché dans l'entrée d'une bande de potes : un mur
gris chaud et sombre, des filets, un porte-clés en plastique teinté par serveur, plein quand quelqu'un héberge, en
contour quand la clé est au tableau, en pointillé quand l'état n'est pas connu. Tout le reste est un outil sobre et
dense, à la manière d'une appli Windows soignée.

## Couleurs

- Un seul thème, sombre. Trois tons de fond : `--mur` (la zone d'un serveur, les listes), `--tableau` (un cran plus bas : listes, alertes,
  fenêtres), `--puits` (le creux : fond des pages du site, et ce qu'on remplit ou lit en continu, champs, console, barres).
- Une seule couleur vive par écran, `--cle`, celle du porte-clés du serveur affiché : l'action principale et ce qui
  est choisi, jamais une décoration. Les couleurs des autres serveurs ne se voient que sur leurs porte-clés.
- « principal » garde l'orange ; les autres prennent leur couleur par `couleurCle`, jamais à la main.
- Sur une couleur de clé, le texte est foncé (`--encre`) et le survol éclaircit : il reste lisible sur les sept.
- États : vert en ligne ou réussi, ambre en attente, rouge clair pour un texte d'erreur. Dans l'interface
  locale, le fond rouge (`--danger`) ne sert qu'à confirmer une destruction. Ni alerte ni toast au fond teinté par son état.

## Ruban et textes

- Le ruban Dymo (Archivo large et lourd sur noir) est la seule voix forte : nom du serveur ou titre de l'écran, qui
  a la clé, onglet actif de l'interface locale. Ni bouton, ni titre de section, ni badge en Dymo.
- Segoe UI pour l'interface (Archivo sur la landing), Cascadia Mono pour ce qui se copie (adresse, port, code) et la console, Pixelify Sans
  seulement pour ce qui est dessiné comme en jeu.
- Casse normale, sans interlettrage ; seul le code d'accès, une donnée, est en capitales espacées.
- Tutoiement, phrases courtes, ni accroche sous un titre, ni ton marketing, ni point d'exclamation. Typographie
  française : apostrophe ’, espace insécable avant « : ; ? ! » et dans les guillemets, le caractère … et non trois points.

## Formes et profondeur

- Coins de 4 px pour ce qui se clique ou se remplit, 8 px pour les fenêtres et les grandes tuiles ; le ruban garde des coins vifs.
- Plat : la profondeur vient des tons du mur. Une ombre dit « au-dessus de la page » (fenêtre, toast, infobulle) :
  ni carte, ni bouton, ni survol n'en prennent. Ni lueur, ni flou, ni dégradé décoratif.
- Des rangs séparés par des filets de 2 px plutôt que des cartes empilées.

## Composants

- Icônes en SVG et composants maison (`verif-interface.mjs`). Peu de texte, pas de doublons ; graisse normale hors du ruban.
- Une seule action principale par écran, en couleur de clé ; les autres boutons en contour.
- Survol : un seul effet (le fond, ou le soulignement d'un lien), et seulement sur ce qui se clique.
- Sélection : par le fond ou par le contour, jamais les deux. Onglet actif : ni soulignement ni barre colorée.
- Mouvement court et utile ; tout s'arrête sous `prefers-reduced-motion`.

## Le jeu

- Un maximum d'images à la place du texte : tout objet, jeu ou service nommé a son image du jeu ou son logo officiel,
  jamais une icône générique.
- Un jeu se montre par son image, ses objets, ses lieux et ses personnages, dans ses propres vues, jamais en
  repeignant l'écran : ses couleurs, biseaux et ombres dures n'en sortent pas.
- L'inventaire, les infobulles et la ligne du serveur de Minecraft sont dessinés comme en jeu, relevés sur le vrai
  client, jamais de mémoire.

## Logo

Ses couleurs sont fixes : il ne prend jamais celle du serveur affiché. L'icône de l'exe (`app/src/icone.ps1`) est
redessinée pour les petites tailles, case par case à 16 px : ne pas la réduire depuis la grande.

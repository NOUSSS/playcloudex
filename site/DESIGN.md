---
name: "Cloudex, le site"
description: "La landing va droit au but : ce qu'est Cloudex, le téléchargement, ce qu'il fait. Direction de l'appli (le tableau à clés)."
---

# Le site de Cloudex (https://cloudex.exemple.com)

Refait le 12/12/2026 à la demande de nouss : l'ancienne landing (« la piste de relais »,
virage d'athlétisme, témoin, dossards) n'allait pas droit au but et la métaphore du relais
ne lui plaisait pas. On ne la reprend pas, ni le mot « relais » dans les textes.

## Direction

La même que l'appli et que les pages des serveurs (`serveur.html`) : « le tableau à clés »,
règles et couleurs dans le `DESIGN.md` de la racine.

- Fond `--puits` (#1d1b19), cartes `--tableau`, filets `--filet`, texte `--texte` / `--texte-2`.
- Une clé de couleur par serveur ; l'orange (`--cle`, #f0682a, celle du serveur principal)
  porte l'action : bouton principal, mot fort du titre, chiffres des étapes.
- Logo : le porte-clés et l'étiquette Dymo « Cloudex » (Archivo à 125 % de largeur sur ruban).
- Titres en Archivo serré (72 %, graisse 860) ; texte en Archivo normal. Pixelify Sans
  seulement pour ce qui est dessiné comme en jeu (nombres d'objets, niveau).
- Traits de 2 px partout (bordures, filets, icônes). Jamais de barre colorée arrondie
  sous un onglet actif : l'onglet actif a seulement le fond `--survol`.
- Le jeu se montre comme en jeu : têtes de joueurs, cœurs, cuisses, barre d'objets dessinés
  en pixels (SVG fait par le script de la page, `dessiner`), pas en chiffres.

## Contenu, dans l'ordre

1. Première vue : ce qu'est Cloudex en une phrase, le champ du code d'invitation et
   « Télécharger Cloudex » (le formulaire `#acces`, lien gardé par `serveur.html`), et
   l'appli redessinée en HTML (liste des serveurs avec leurs clés, serveur en ligne).
2. Comment ça marche : trois étapes (télécharger, code du serveur, jouer).
3. Ce que fait Cloudex : six atouts d'une ligne, sans icône.
4. Chaque serveur a sa page : une phrase, le tableau de bord redessiné (tuiles,
   joueurs, fiche avec HUD et barre d'objets), lien vers une vraie page.
5. Questions, puis un dernier appel vers le champ du code.

Les exemples (Survie, Tom, Kenzo, Maé, Lina) sont inventés : aucun vrai pseudo ni vraie
adresse de serveur dans les maquettes.

## Contraintes

- Une seule page, sans dépendance hors Google Fonts ; CSP du Worker : images `'self'` et
  `data:`, plus mc-heads.net pour les têtes du menu « Mes serveurs » seulement. Les maquettes
  gardent leurs têtes dessinées (joueurs inventés).
- Menu « Mes serveurs » (barre du haut, choix B de nouss, 16/12/2026) : les serveurs où la
  connexion du visiteur est reconnue ; caché si la liste est vide. Même bloc dans `serveur.html`.
- Pas de défilement horizontal sur téléphone (vérifier `scrollWidth` à 390 px).
- Tutoiement, comme dans l'appli.
- Peu de texte (demande de nouss, 12/12/2026, passe faite avec le guide unslop-ui) :
  une phrase sous le titre, une ligne par étape ou atout, pas d'icône décorative ni de
  liste qui redit ce que montre la maquette, pas de sous-titre réflexe.
- `apercu.jpg` : première vue capturée en 1200 × 630 (Playwright, échelle 1), à refaire
  après un changement visible de cette vue.

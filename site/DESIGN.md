---
name: "Cloudex, le site"
description: "Ce qui est propre au site ; l'identité commune est dans le DESIGN.md de la racine."
---

# Le site de Cloudex

Direction, couleurs et composants : `DESIGN.md` à la racine. Ici, seulement ce que le site ajoute.

- Couleurs, polices et boutons : `commun.html`, pour toutes les pages. Un bouton qui ne convient pas devient une variante là-bas,
  utile à plusieurs écrans, jamais un style dans la page.
- Tester à 390 px de large : pas de défilement horizontal (comparer `scrollWidth`).
- Fond `--puits` et cartes `--tableau` ; l'accueil (`liste.html`) est sur `--mur`.
- Traits de 2 px partout (bordures, filets, icônes). Onglet actif : seulement le fond `--survol`.
- Le jeu se montre comme en jeu : têtes de joueurs, cœurs, cuisses, barre d'objets en pixels, pas en chiffres.
- Images : celles que la CSP de `worker.js` permet à la page. Une nouvelle source s'y ajoute, pour cette page seule.
- Menu « Mes serveurs » : les serveurs où la connexion du visiteur est reconnue, caché si la liste est vide. Son bloc
  est copié dans `index.html` et `serveur.html` : changer les deux.
- Exemples et maquettes : joueurs et serveurs inventés, ni vrai pseudo, ni vraie adresse.

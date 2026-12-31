---
paths:
  - ".github/workflows/**"
  - "**/*.ps1"
  - "app/src/mettre-en-ligne.mjs"
  - "reglages.exemple.json"
---

# Compiler, publier, mettre en ligne

## L'appli

- Compiler : `app/src/compiler.ps1` (`-Sortie` pour une copie de test). Marche aussi sous Linux avec les mêmes scripts
  (`pwsh`, .NET 8, mono pour publier), même exe Windows.
- Publier chez tous les joueurs : fait tout seul à chaque fusion sur main qui touche l'appli
  (`publier-appli.yml`, aussi lançable à la main) ; sur le PC de l'admin : `compiler.ps1 -Publier`.
  Un nouveau `app/src/pvp/PVP.jar` compte : il part sur tous les serveurs PvP.
- Appli, site, Workers et plugin PvP se publient même quand quelqu'un héberge : son appli attend la fin.
- Version à télécharger, pour les installations guidées (Releases du dépôt, Java compris) : `version.yml` ;
  seulement un essai sur une PR.
- Essai complet de la vraie appli sous Windows (`essai-windows.yml`) : avant chaque version à télécharger, jamais sur
  une PR. Son compte Cloudflare est vidé à chaque passage : jamais celui de l'admin.
- Paquet pour les potes, sans secret : `app/src/paquet.ps1`.
- `core.autocrlf` à false avant de cloner : réglage de chaque PC, que le dépôt n'impose pas. Sinon git réécrit les
  fins de ligne, et certains fichiers sont publiés chez les joueurs.

## Les Workers et le site

- `node app/src/mettre-en-ligne.mjs <worker>`, par le connecteur Cloudflare, sans jeton (n'en demander aucun).
  `.wasm`, images, très gros changement : `deployer.ps1`, sur le PC de l'admin.
- Ordre : `cloudex-commun`, `cloudex-serveurs`, `cloudex-mcp` ; `cloudex-rapports` et `cloudex-serveurs` avant l'appli.
- Relire `/etat` dans la minute (401 sans code : bon). En 5xx, ou l'hôte disparu, remettre la version d'avant
  (`--retour`). Un Worker neuf doit marcher avec l'état écrit par l'ancien, et l'ancien avec le sien : on peut
  revenir en arrière en pleine partie.

Après toute publication, relire la version en ligne avant de dire que c'est publié.

## Réglages et machines

- Compte Cloudflare, zone, domaine et site de l'installation : `reglages.json` à la racine (hors git, modèle
  `reglages.exemple.json`), lu par les scripts (`app/src/reglages.ps1`) ; l'appli les reçoit du Worker (`/etat`, `Instance`).
- Machines des workflows : celles de GitHub, jetables. Ce dépôt est public : n'y enregistrer aucun runner à soi, une
  PR d'inconnu peut le choisir quel que soit le workflow de main.
- Installation depuis le code : `docs/installation-manuelle.md`. `README.md` est la vitrine : court, noms inventés, ni
  forker ni « payant ».

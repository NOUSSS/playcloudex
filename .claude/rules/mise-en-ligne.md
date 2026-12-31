---
paths:
  - ".github/workflows/**"
  - "**/*.ps1"
  - "app/src/mettre-en-ligne.mjs"
  - "reglages.exemple.json"
---

# Compiler, publier, mettre en ligne

- Compiler : `app/src/compiler.ps1` (`-Sortie` pour une copie de test), aussi sous Linux (`pwsh`, .NET 8, mono pour publier).
- L'appli se publie à chaque fusion sur main qui la touche (`publier-appli.yml`), même quand quelqu'un héberge : son appli
  attend la fin. Version à télécharger : `version.yml`, après `essai-windows.yml`.
- `essai-windows.yml` vide son compte Cloudflare à chaque passage : jamais celui de l'admin.
- `core.autocrlf` à false avant de cloner, sinon git réécrit les fins de ligne de fichiers publiés chez les joueurs.
- Workers et site : `node app/src/mettre-en-ligne.mjs <worker>`, par le connecteur Cloudflare, sans jeton (n'en demander
  aucun). `.wasm`, images, très gros changement : `deployer.ps1`, sur le PC de l'admin.
- Ordre : `cloudex-commun`, `cloudex-serveurs`, `cloudex-mcp` ; `cloudex-rapports` et `cloudex-serveurs` avant l'appli.
- Relire `/etat` dans la minute (401 sans code : bon). En 5xx, ou l'hôte disparu, remettre la version d'avant (`--retour`),
  même en pleine partie : l'ancien Worker doit donc marcher avec l'état écrit par le neuf, et l'inverse.
- Après toute publication, relire la version en ligne avant de dire que c'est publié.
- Workflows : seulement les machines jetables de GitHub. Dépôt public : une PR d'inconnu pourrait choisir un runner à soi.

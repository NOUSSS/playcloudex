# Données relevées, à refaire après une mise à jour d'un jeu

Usage et sortie de chaque script : son en-tête. Redéployer ensuite le site, ou `cloudex-serveurs` pour `gen-donnees.py`.

- Minecraft, recherche de l'Utilitaire : `releve-minecraft.py`, qui lit les fichiers du jeu chez Mojang ; ce qu'ils ne
  disent pas est écrit à la main dans sa liste `MAIN` et dans `descriptions-minecraft.json`.
- Minecraft, enchantements et enclume (`E`, `INCOMPATIBLES`, `SUR` dans `site/utilitaire.html`) : à la main, d'après
  `data/minecraft/enchantment` et ses tags chez mcasset ; règles de Java, Bedrock compris.
- Palworld : `releve-paldb.py` et `releve-carte-palworld.py` pour l'Utilitaire, `gen-donnees.py` pour les fiches
  (paldb.cc, pas les fichiers du jeu).

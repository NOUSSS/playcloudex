# Site (cloudex.exemple.com)

Règles visuelles : `site/DESIGN.md`. Mise en ligne : `site/deployer.ps1` ; redéployer le site ne
touche pas aux serveurs.

- Aperçu des liens d'un serveur (Discord…) : titre et description fixes (jeu, adresse), toujours en
  `noindex`. Ni image, ni couleur, ni état en direct : un aperçu n'est jamais remis à jour dans un
  message (choix de nouss).
- `apercu.jpg` (image des liens de la landing) est la première vue en 1200 × 630 : la refaire après
  un changement visible de cette vue.
- `code-invitation.txt` est un secret hors dépôt ; `deployer.ps1` le tire au sort s'il manque.
- `X-Cloudex-Hote` et `X-Forwarded-For` ne sont crus que venant des IP du VPS (`VPS_RELAIS`).
- La page d'un serveur ne se laisse afficher que dans l'appli (`frame-ancestors
  https://appli.survie`) ; `?appli` adapte sa barre du haut.
- Images relayées (mcasset, mc-heads, paldb, tuiles) : gardées en cache, avec leur propre limite
  d'appels (`LIMITE_IMAGES`) ; la page réessaie une image refusée.
- Fiche d'un joueur : tout à la suite, sans onglets, avec la date de la sauvegarde du monde : elle
  n'est pas en direct (choix de nouss).
- Repères : saisis sur la page avec le code du serveur (gardé dans le navigateur) ; rien dans
  l'appli.
- `/utilitaire` : la même page pour tous, sans donnée de serveur ; l'appli l'affiche au clic sur le
  livre du rail (`?jeu=palworld` pour un serveur Palworld). Essai : `relais-site.mjs` la sert du dépôt.
  Enchantements et enclume : table `E`, `INCOMPATIBLES` et `SUR` relevées dans les fichiers du jeu
  (`data/minecraft/enchantment` et ses tags chez mcasset) ; règles de l'enclume de Java, celles du
  serveur, Bedrock compris. Les relever à nouveau après une mise à jour du jeu.
  Recherche (Minecraft) : `site/utilitaire-minecraft.json` relevé dans les fichiers du jeu chez Mojang
  (`site/outils/releve-minecraft.py`, version en tête) ; ce que les tables de butin ne disent pas est
  dans sa liste `MAIN` ; ce que fait un objet pas évident, dans `outils/descriptions-minecraft.json`
  (écrit à la main). À relancer après une mise à jour du jeu.
  Données Palworld = relevé de paldb.cc (`site/outils/releve-paldb.py`, `releve-carte-palworld.py`),
  pas les fichiers du jeu : relancer les deux après une mise à jour du jeu, puis redéployer le site.
- Vérifier sur téléphone et PC : pas de défilement horizontal sur téléphone.

<p align="center">
  <img src=".github/images/banniere.webp" alt="Cloudex, le serveur de jeu qui passe de PC en PC" width="100%">
</p>

<img src=".github/images/cloudflare.svg" alt="" width="20" height="20">&nbsp; **Tes données chez toi** : sur vos PC et ton propre compte Cloudflare.<br>
<img src=".github/images/windows.svg" alt="" width="20" height="20">&nbsp; **La puissance de vos PC** : le plus costaud du groupe peut prendre la main.<br>
<img src=".github/images/perle.png" alt="" width="20" height="20">&nbsp; **Chacun son tour** : Tom arrête, Kenzo reprend le même monde.

<p align="center">
  <a href="https://github.com/NOUSSS/playcloudex/releases/latest/download/Cloudex.zip"><img src=".github/images/telecharger.webp" alt="Télécharger pour Windows" height="46"></a>
  &nbsp;
  <a href="https://playcloudex.com"><img src=".github/images/site.webp" alt="playcloudex.com" height="46"></a>
</p>

<p align="center">Windows 10 et 11</p>

<p align="center">
  <img src=".github/images/accueil.webp" alt="La page d'un serveur : qui est en ligne, les joueurs, les classements" width="100%">
</p>

## Comment ça marche

1. Tom joue : le serveur tourne sur son PC.
2. Tom arrête : le monde part sur ton compte Cloudflare.
3. Kenzo lance le même monde, à la même adresse.

Pour jouer, tes potes entrent l'adresse dans le jeu. Seuls ceux qui veulent héberger installent Cloudex.

## La puissance de vos PC

Le serveur tourne sur le PC de celui qui joue. Plus il est costaud, plus ça va vite : le meilleur PC du groupe peut prendre la main,
le monde le suit.

## Tes données restent chez toi

Tes mondes, tes joueurs et tes sauvegardes sont sur vos PC et sur ton propre compte Cloudflare. Cloudex n'a pas de serveur à
lui. Nous ne voyons ni tes mondes ni tes joueurs. Le code est ouvert, tu peux vérifier.

La page d'un serveur se partage par un lien. Elle montre les joueurs et la carte, jamais l'adresse à un inconnu.

## Un site pour ton groupe

Cloudex le crée tout seul à l'installation, sur ton domaine si tu en as un. Chaque serveur y a sa page, et tout se gère de là,
depuis ton PC ou ton téléphone, sans ouvrir un seul fichier.

<table>
  <tr>
    <td width="50%"><img src=".github/images/reglages-minecraft.webp" alt="Les réglages d'un serveur Minecraft"><br>Ton logo, ta description et tes règles : difficulté, mode de jeu, distance de vue, PvP, monstres.</td>
    <td width="50%"><img src=".github/images/reglages-palworld.webp" alt="Les réglages d'un serveur Palworld"><br>Palworld se règle aussi : expérience, chances de capture, éclosion des œufs, Pals mélangés.</td>
  </tr>
  <tr>
    <td width="50%"><img src=".github/images/mods.webp" alt="Le catalogue de mods"><br>Plugins et mods depuis Modrinth, avec Paper, Fabric ou NeoForge. Ou un mode fun dès la création, comme Manhunt ou Death Swap.</td>
    <td width="50%"><img src=".github/images/sauvegardes.webp" alt="Les sauvegardes d'un monde"><br>Le monde part dans le cloud toutes les 2 minutes. Reviens à une version d'avant quand tu veux.</td>
  </tr>
  <tr>
    <td width="50%"><img src=".github/images/carte-minecraft.webp" alt="La carte d'un monde Minecraft"><br>La carte, les joueurs et leurs repères. Java et Bedrock sur le même monde.</td>
    <td width="50%"><img src=".github/images/carte-palworld.webp" alt="La carte d'un monde Palworld"><br>Les bases et les Pals de chacun. Commence un monde neuf, ou ramène ta partie en coop.</td>
  </tr>
</table>

Pour lancer le serveur depuis ton téléphone, laisse Cloudex ouvert sur ton PC. Tu peux aussi relier Claude, ChatGPT ou un autre
agent IA pour lui poser des questions sur ton monde.

## Tes potes sur console aussi

<img src=".github/images/consoles.webp" alt="Ajouter le compte du serveur en ami dans Minecraft, puis le rejoindre" width="100%">

Sur PlayStation, Xbox et Switch, ils ajoutent le compte du serveur en ami dans Minecraft et le rejoignent. Pas besoin de
BedrockTogether ni de téléphone. Tu l'actives une fois, depuis la page de ton serveur Minecraft (Paper, avec Bedrock).

Il faut l'abonnement en ligne de la console, et un compte Microsoft à part pour le serveur : l'outil qui le relie à Xbox
([MCXboxBroadcast](https://github.com/MCXboxBroadcast/Broadcaster)) n'est pas officiel.

## Un serveur PvP tout prêt

<img src=".github/images/pvp.webp" alt="Le lobby du serveur PvP, et les 28 jeux" width="100%">

28 jeux Minecraft avec leurs cartes, comme Bridge, Bedwars, Skywars ou Murder, et un classement entre potes. Donne-lui un nom,
et ça joue.

## Installer

1. [Télécharge Cloudex.zip](https://github.com/NOUSSS/playcloudex/releases/latest/download/Cloudex.zip), ouvre-le et lance `Cloudex.exe`, dedans.
   Si Windows affiche « Windows a protégé votre ordinateur » : Informations complémentaires, puis Exécuter quand même.
2. Choisis « Créer mes serveurs » et connecte ton compte Cloudflare. Rien à copier.
3. Crée ton serveur, puis envoie son lien d'invitation à tes potes.

Un pote t'a invité ? Clique sur son lien d'invitation : tu arrives sur la page de son serveur.

## C'est vraiment gratuit ?

Oui, Cloudex ne se paie pas.

Cloudflare garde tes mondes gratuitement jusqu'à 10 Go, puis te facture environ 0,02 $ par Go et par mois. Cloudflare demande une
carte bancaire dès le début, même pour la partie gratuite. Cloudex t'avertit quand tu atteins la limite.

## Participer

Une idée, un défaut ? Envoie une pull request : une fois acceptée, elle arrive chez tout le monde à la mise à jour suivante.
[CONTRIBUTING.md](.github/CONTRIBUTING.md) dit comment lancer, essayer et vérifier Cloudex, même sans Windows.

- [Signaler un souci ou proposer une idée](https://github.com/NOUSSS/playcloudex/issues/new/choose)
- [Signaler une faille](.github/SECURITY.md), sans la rendre publique
- [Installer Cloudex depuis le code](docs/installation-manuelle.md)

## Licence

[GPL-3.0](LICENSE). Cloudex n'est lié ni à Mojang, ni à Microsoft, ni à Pocketpair ; les noms et images de leurs jeux
leur appartiennent.

- `app/src/worker/ooz.wasm` : décompresseur Oodle tiré de [ooz-wasm](https://github.com/SnosMe/ooz-wasm) (GPL-3.0), aussi embarqué
  dans l'appli.
- `app/src/worker/troncons.wasm` : compilé depuis `app/src/worker/troncons` avec zlib 1.3.1 (licence zlib).
- `app/src/worker/carte.wasm` : compilé depuis `app/src/worker/carte` avec flate2, zlib-rs et crc32fast (MIT, Apache 2.0, zlib).
- Données de Palworld (`palworld-donnees.js`, `site/utilitaire-palworld*.json`) relevées sur paldb.cc, données de Minecraft relevées
  dans les fichiers du jeu.

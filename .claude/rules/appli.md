---
paths:
  - "app/src/*.cs"
  - "app/src/plugin/**"
  - "app/src/garde/**"
  - "app/src/coop/**"
---

# Appli (C#) et plugins Java

- C# 5 (csc du .NET Framework 4.8), ni NuGet ni projet : csc et les DLL de `app/bin`. mcs, sous Linux, accepte plus que
  csc (`verif-csharp5.py`).
- Ne rien ajouter au lancement d'un serveur qui attende un téléchargement : un service muet empêche de jouer. La version
  déjà là sert, la nouvelle attend la prochaine fois. Attendent encore : Palworld (version demandée à Steam, puis installée), la version
  publiée (`PoserVersionPubliee`), la première vérification des plugins, et ce qui manque à ce PC (`PreparerMods` : sans
  un de ses mods, le monde perdrait ses blocs).
- Essais : options dans l'en-tête de `Cloudex.cs` (`--apercu` : interface remplie d'exemples, sans rien lancer). Avant
  `--auto` ou `--synchro-seule`, vérifier que le serveur de `--serveur=<id>` est connu de ce PC (sinon rien ne se passe).
- Après un changement lourd, mesurer ce que l'appli consomme : `app/src/mesures/`.

## Fenêtre (`Fenetre.cs`)

- Elle montre le site ; `app/ui` est le secours et l'accueil. Retour en arrière de tous les PC sans rien
  publier : `/api/fenetre` du site répond `false`. Site affiché, `Poster` n'envoie rien (codes, phrase du
  compte) : passer par le canal, ou une bulle. Fenêtre rangée pendant un hébergement : `vue` est null.

## Rapports de plantage (`Plantage.cs`)

- Rien ne part sans un clic, et la page montre exactement ce qui part. Un mot absent des textes du programme est
  caché. Ne pas ajouter la console du serveur, où tout le monde écrit.

## Minecraft

- Paper n'écoute que sur 127.0.0.1, sauf quand les joueurs peuvent entrer (`ConnexionDirecte`) :
  `--host 0.0.0.0`, port de l'emplacement ouvert sur la box (`Box.cs` : UPnP, PCP, NAT-PMP, puis
  l'objet de Windows, qui ne trouve pas la box en réseau « Public »), et la garde à l'entrée est alors
  faite par le plugin Cloudex (`/direct/entree`). Seulement si Windows a une règle entrante pour Java
  (un seul accord de Windows, au premier « Héberger », pose les règles de tous les jeux).
- Un site en panne ne bloque que ce qui ne peut pas s'en passer, et l'erreur le nomme (`Web`, `Plugins.Demander`).
- Bedrock (NetherNet) : Geyser écoute le port Bedrock de l'emplacement, en TCP (signalisation) et en
  UDP (jeu) ; Warden (`<nom>.wdn.gg`) reste pour l'ancienne adresse, son inscription voyage avec le monde.
- Plugin maison `plugin/` (repères en jeu) : après un changement de ses sources, `construire.sh`
  (JDK 25, Maven) refait `plugin/Cloudex.jar`, gardé dans le dépôt et mis dans l'exe. Le code du
  serveur lui arrive par l'environnement de Java, jamais écrit dans le monde.
- Fabric et NeoForge (`Mods.cs`) : `cloudex-mods.json` voyage avec le monde et décide seul de ce qui est lancé. La garde
  à l'entrée y est un agent de Java (`garde/construire.sh` refait `Garde.jar`), lancé à part si le jeu veut Java 21
  (`Java21`). Côté d'un mod : l'API v3 de Modrinth ; `client_side` (v2) et les modpacks se trompent.
- Importer une survie (`Mondes.cs`) la copie en `world/`, l'original n'est jamais touché ; Paper la
  convertit seul au 1er lancement, sans ses 30 s d'attente (30 min au plus). Version du serveur
  jamais sous celle du monde. La marque « fabric » ne dit pas si le monde a des blocs de mods : on lit
  les tronçons.
- La pré-génération (Chunky) ne tourne que serveur vide et s'arrête dès qu'un joueur arrive, qu'un
  envoi commence ou qu'une main passe. Monde neuf : 1 500 blocs, puis 3 000 quand un joueur est arrivé au
  bord (place gratuite de Cloudflare). Ne pas changer le rayon noté dans la marque d'un monde.
- Version proposée d'office : la dernière dont Paper est stable, pas la plus récente. Geyser met des
  semaines à suivre une nouvelle version ; ViaVersion laisse entrer les Minecraft plus récents.

## Palworld

- Toujours le serveur dédié. Une partie en coop s'importe convertie (`coop/coop.js`, lancé par
  `ConversionCoop` dans la vue) : l'hôte y est le joueur 000…001 et prend l'UID que le serveur dédié
  calcule de son compte Steam (`uidSteam`), lu dans le chemin de la partie, jamais deviné. Forme
  inconnue : erreur, pas de monde à moitié converti. Après une grosse mise à jour du jeu, refaire
  `banc-coop.mjs` avec une vraie partie (`PARTIE_COOP`).
- Sauvegarder par l'API REST du serveur et vérifier que les `.sav` sont entiers avant chaque envoi.
- Pas de « Qui peut entrer » : le mot de passe du jeu suffit.

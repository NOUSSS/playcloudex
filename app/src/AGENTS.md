# Appli (C#)

Commentaires, partout : ce que le code ne dit pas, sans récit (`verif-ecrits.mjs`). Notes d'admin : `LISEZ-MOI-admin.txt`.

## Installation guidée

- `Installation.cs` monte les Workers sur le compte Cloudflare de celui qui installe, d'après
  `worker/installation.json`, embarqué dans l'exe avec les modules cités. Leurs noms ne sont jamais ceux
  des `deployer*.ps1` (en service chez l'auteur du projet, même compte), et l'appli de l'admin les met à jour
  ensuite (`MettreCloudAJour`). Celle d'un pote peut l'être avant eux : appli et Worker doivent marcher
  avec l'autre de la version d'avant.
- Adresse d'un serveur (`Adresses.cs`) : un domaine du compte Cloudflare, ou deSEC. L'appli n'obtient que
  l'accord ; le jeton part au Worker, qui seul écrit le DNS. deSEC accepte sans rien dire un mail déjà
  inscrit : garder le mot de passe tiré au hasard (`app/desec.json`, chiffré) jusqu'au lien cliqué.
- Adresse du site (`AdresseSite`) : `registre.site`, jamais les liaisons des Workers, qu'une mise à jour
  réécrit. Ne jamais passer d'« override » à Cloudflare en branchant un nom : il effacerait l'adresse déjà là.
- Plusieurs clouds sur un PC (`Groupes.cs`), chacun retrouvé par son adresse, jamais par un nom de site : ses fichiers
  vont sous `Chemins.AppGroupe`, et l'exe vient du groupe de la racine ou de GitHub, jamais d'un code tapé.

## Fenêtre (`Fenetre.cs`)

- Elle montre le site ; `app/ui` est le secours et l'accueil. Retour en arrière de tous les PC sans rien
  publier : `/api/fenetre` du site répond `false`. Site affiché, `Poster` n'envoie rien (codes, phrase du
  compte) : passer par le canal, ou une bulle. Fenêtre rangée pendant un hébergement : `vue` est null.

## Rapports de plantage (`Plantage.cs`)

- Rien ne part sans un clic, et la page montre exactement ce qui part. Un mot absent des textes du programme est
  caché. Ne pas ajouter la console du serveur, où tout le monde écrit.

## Synchro et sauvegardes

- Jamais d'écriture du monde sans le verrou, que tient le Worker (un seul hébergeur à la fois).
- Une région `.mca` est hachée et envoyée complétée de zéros à un multiple de 4 Ko, comme Paper à
  l'arrêt (`Nuage.Completer`) ; sinon toutes les régions touchées repartent en entier. Pareil dans
  les sauvegardes de ce PC.
- Une région que le cloud a déjà part par différence (secteurs changés, sha256 vérifié par le Worker) ;
  au moindre refus, entière. Pas au téléchargement (gain trop faible). Les sauvegardes
  de ce PC en gardent (`Regions.cs`) : ne plus republier une appli d'avant, elle effacerait les `.dif`.
- Rien en double sur le PC : hors du monde lui-même, `sauvegardes/` ne garde que ce que le cloud n'a pas (deux PC en même
  temps, retour en arrière). Un monde ne quitte ce PC (`Place`) que si le cloud l'a entier, ou après l'avoir dit.
- Passer la main : l'hébergeur envoie sans arrêter ; ne pas remettre l'arrêt avant l'envoi.
- Ne pas retirer la lecture de l'ancien rangement à un seul serveur (`Migration.Locale`), qui peut rester.

## Minecraft

- Paper n'écoute que sur 127.0.0.1, sauf quand les joueurs peuvent entrer (`ConnexionDirecte`) :
  `--host 0.0.0.0`, port de l'emplacement ouvert sur la box (`Box.cs` : UPnP, PCP, NAT-PMP, puis
  l'objet de Windows, qui ne trouve pas la box en réseau « Public »), et la garde à l'entrée est alors
  faite par le plugin Cloudex (`/direct/entree`). Seulement si Windows a une règle entrante pour Java
  (un seul accord de Windows, au premier « Héberger », pose les règles de tous les jeux).
- Un site en panne ne bloque que ce qui ne peut pas s'en passer, et l'erreur le nomme (`Web`, `Plugins.Demander`).
- Plugins mis à jour avant chaque hébergement, sauf si `plugins/NE-PAS-METTRE-A-JOUR.txt` existe.
- Bedrock (NetherNet) : Geyser écoute le port Bedrock de l'emplacement, en TCP (signalisation) et en
  UDP (jeu) ; Warden (`<nom>.wdn.gg`) reste pour l'ancienne adresse, son inscription voyage avec le monde.
- Plugin maison `plugin/` (repères en jeu) : après un changement de ses sources, `construire.sh`
  (JDK 25, Maven) refait `plugin/Cloudex.jar`, gardé dans le dépôt et mis dans l'exe. Le code du
  serveur lui arrive par l'environnement de Java, jamais écrit dans le monde.
- Fabric et NeoForge (`Mods.cs`) : `cloudex-mods.json` voyage avec le monde et décide seul de ce qui est lancé. La garde
  à l'entrée y est un agent de Java (`garde/construire.sh` refait `Garde.jar`), lancé à part si le jeu veut Java 21
  (`Java21`). Côté d'un mod : l'API v3 de Modrinth ; `client_side` (v2) et les modpacks se trompent.
- Importer une survie (`Mondes.cs`) la copie en `world/`, l'original n'est jamais touché ; Paper la
  convertit seul au 1er lancement (30 s d'attente en 26.x, d'où 30 min au plus). Version du serveur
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
- Le port UDP du jeu se redirige vers 8211. Pas de « Qui peut entrer » : le mot de passe du jeu suffit.

## Adresses (`Direct.cs`)

- Un emplacement (`relais: "eN"` au registre, `relais.json` sur ce PC : noms d'avant, gardés pour les
  applis déjà installées) donne ses deux ports au serveur : 25600+N (Java), 19200+N (Bedrock, Palworld).
- Aucun relais ni tunnel en secours : la box est essayée avant de lancer. Paper garde
  son port 25005, que des hôtes ont enregistré dans leur jeu (`localhost:25005`).

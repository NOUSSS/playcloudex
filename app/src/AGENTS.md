# Appli (C#)

Ce qui vaut pour les sources de l'appli. Le détail de chaque mécanisme est dans le commentaire du
code qui le porte ; l'usage par l'admin dans `LISEZ-MOI-admin.txt`.

## Installation guidée

- `Installation.cs` monte les Workers sur le compte Cloudflare de celui qui installe, d'après
  `worker/installation.json`, embarqué dans l'exe avec les modules cités. Leurs noms ne sont jamais ceux
  des `deployer*.ps1` (en service chez nouss, même compte), et l'appli de l'admin les met à jour
  ensuite (`MettreCloudAJour`). Celle d'un pote peut l'être avant eux : appli et Worker doivent marcher
  avec l'autre de la version d'avant.
- Adresse d'un serveur (`Adresses.cs`) : un domaine du compte Cloudflare, ou deSEC. L'appli n'obtient que
  l'accord ; le jeton part au Worker, qui seul écrit le DNS. deSEC accepte sans rien dire un mail déjà
  inscrit : garder le mot de passe tiré au hasard (`app/desec.json`, chiffré) jusqu'au lien cliqué.
- Le code tapé (`…@cloudex-7f3k2p`) y choisit le cloud : l'appli ne vient donc jamais de lui, mais
  des versions publiées sur GitHub (`Versions.cs`, fabriquées par `publier-github.ps1`).

## Synchro et sauvegardes

- Le monde voyage par contenu (sha256 + gzip) en générations ; le Worker tient le verrou : un seul
  hébergeur à la fois, jamais d'écriture du monde sans le verrou.
- Une région `.mca` est hachée et envoyée complétée de zéros à un multiple de 4 Ko, comme Paper à
  l'arrêt (`Nuage.Completer`) ; sinon toutes les régions touchées repartent en entier. Pareil dans
  les sauvegardes de ce PC.
- Une région que le cloud a déjà part par différence (secteurs changés, le Worker refait le fichier
  et vérifie son sha256) ; au moindre refus, entière. Le cloud ne garde que des fichiers entiers :
  pas de différence au téléchargement ni dans les sauvegardes (choix du 14/12/2026, gain trop faible).
- Les `*.lock` (verrous du serveur qui tourne) ne voyagent pas.
- Passer la main : l'hébergeur envoie sans arrêter pendant que le repreneur précharge ; l'arrêt ne
  vient qu'ensuite. Ne pas remettre l'arrêt avant l'envoi.
- Ancien rangement à un seul serveur (`serveur/`, `app/etat-local.json`…) : `Migration.Locale` le
  déplace ; tant que ça échoue, l'appli le lit en place. Ne pas retirer cette lecture.

## Minecraft

- Paper n'écoute que sur 127.0.0.1 (tunnel ou relais), sauf en connexion directe (`ConnexionDirecte`) :
  `--host 0.0.0.0`, port de l'emplacement ouvert sur la box (`Box.cs` : UPnP, PCP, NAT-PMP, puis
  l'objet de Windows, qui ne trouve pas la box en réseau « Public »), et la garde à l'entrée est alors
  faite par le plugin Cloudex (`/direct/entree`). Seulement si Windows a une règle entrante pour Java
  (un seul accord de Windows, au premier « Héberger », pose les règles de tous les jeux).
- Plugins remis à leur dernière version avant chaque hébergement, sauf si
  `plugins/NE-PAS-METTRE-A-JOUR.txt` existe.
- Bedrock (NetherNet) : Geyser écoute le port Bedrock de l'emplacement, en TCP (signalisation) et en
  UDP (jeu) ; Warden (`<nom>.wdn.gg`) reste en plus pour qui a gardé l'ancienne adresse, et son
  inscription voyage avec le monde. Détails dans `LISEZ-MOI-admin.txt`.
- Plugin maison `plugin/` (repères en jeu) : après un changement de ses sources, `construire.sh`
  (JDK 25, Maven) refait `plugin/Cloudex.jar`, gardé dans le dépôt et mis dans l'exe. Le code du
  serveur lui arrive par l'environnement de Java, jamais écrit dans le monde.
- Importer une survie (`Mondes.cs`) la copie en `world/`, l'original n'est jamais touché ; Paper la
  convertit seul au 1er lancement (30 s d'attente en 26.x, d'où 30 min au plus). Version du serveur
  jamais sous celle du monde. La marque « fabric » ne dit pas si le monde a des blocs de mods : on lit
  les tronçons. `origine` au registre reconnaît un monde déjà importé.
- La pré-génération (Chunky) ne tourne que serveur vide et s'arrête dès qu'un joueur arrive, qu'un
  envoi commence ou qu'une main passe.

## Palworld

- Toujours le serveur dédié. Une partie en coop s'importe convertie (`coop/coop.js`, lancé par
  `ConversionCoop` dans la vue) : l'hôte y est le joueur 000…001 et prend l'UID que le serveur dédié
  calcule de son compte Steam (`uidSteam`), lu dans le chemin de la partie, jamais deviné. Forme
  inconnue : erreur, pas de monde à moitié converti. Après une grosse mise à jour du jeu, refaire
  `banc-coop.mjs` avec une vraie partie (`PARTIE_COOP`).
- Sauvegarder par l'API REST du serveur et vérifier que les `.sav` sont entiers avant chaque envoi.
- Importer un monde existant le copie ; l'original n'est jamais touché.
- Relais seulement (pas de playit), et connexion directe quand la box le permet : vérifiée avant le
  lancement par la sonde UDP du relais (`ConnexionDirecte.Sonder`), le port du jeu devant être libre.
  Pas de « Qui peut entrer » : le mot de passe du jeu suffit.

## Adresses (relais, playit, DNS)

- Un nouveau serveur prend un emplacement libre du relais ; playit ne sert qu'au-delà. playit
  gratuit : 2 agents au plus, et retirer seulement Java ou Bedrock ne libère aucune place.
- L'admin fait passer l'agent playit d'un serveur à un autre (« Lui donner une adresse », « Retirer
  l'adresse ») ; la clé libérée attend dans `registre.adressesLibres`, aucune n'est effacée.
- Le relais lui-même : `relais/AGENTS.md`.
- Sans VPS (`InfosServeur.SansVps`, `Direct.cs`) : aucun relais ni tunnel en secours (choix de nouss),
  la box est donc essayée avant de lancer. Paper garde son port 25005 : des hôtes ont enregistré
  `localhost:25005` dans leur jeu.

# Cloudex : jeux partagés entre potes

Appli Windows `Cloudex.exe` : un groupe de potes héberge à tour de rôle un serveur de jeu sur son
PC, un seul à la fois. Le monde voyage par Cloudflare R2, le Worker `survie-gifi` sait qui héberge,
et l'adresse reste la même quel que soit le PC (connexion directe à la box de l'hôte, relais du VPS
en secours, playit.gg au-delà). Jeux : Minecraft (Paper), Palworld (serveur dédié) et Sons of the
Forest. Le site donne l'appli à qui a le code d'invitation et montre la page publique de chaque
serveur (stats, carte, fiches des joueurs).

Notes d'admin (tâches courantes, remettre une ancienne version du monde) :
`app/src/LISEZ-MOI-admin.txt`. Notice des joueurs : `LISEZ-MOI.txt`. Identité visuelle : `DESIGN.md`
(appli) et `site/DESIGN.md`. Les dossiers ont leurs propres consignes (`AGENTS.md`) : `app/src`,
`app/src/worker`, `app/src/relais`, `app/ui`, `site`.

## Où sont les choses

- `app/src/` : sources de l'appli (C#), jamais envoyées aux joueurs ; dedans, `worker/` (Worker
  `survie-gifi`, son Durable Object `Coordinateur`, un par serveur, et le MCP), `relais/` (le VPS)
  et `tests/` (les bancs).
- `app/ui/index.html` : toute l'interface de l'appli (WebView2, messages vers `MessageRecu`).
- `site/` : landing, page d'un serveur (`serveur.html`), Utilitaire et Worker `cloudex-site`.
- Hors dépôt, par serveur `<id>` : `serveurs/<id>/` (le monde, synchronisé), `app/serveurs/<id>/`
  (état local), `sauvegardes/<id>/` (sauvegardes de ce PC). `app/cache/` est effaçable.

## Serveurs et décisions de nouss

- `principal` = Survie Lagon, le vrai monde ; `test` = essais (Paper sans plugins, sans tunnel) ;
  `pvp` = serveur PVP 1.8 (`app/src/pvp`).
  Sons of the Forest : `foret-essai` est la vraie partie (noms échangés), `foret` est l'essai.
- Sons of the Forest n'est plus joué : ne rien supprimer, mais ne plus l'adapter aux nouvelles
  fonctions.
- L'appli est centrée sur l'hébergement ; les stats vivent sur le site, que l'appli affiche dans une
  iframe plutôt que de les recoder.
- Seul l'admin crée les serveurs et leurs codes. Supprimer un serveur ne l'efface pas
  (`registre.supprimes`, `-Restaurer`) ; `principal` ne se supprime pas.
- Icônes en SVG et composants maison dans l'interface, site et appli : ni caractère façon emoji, ni
  `<datalist>`, ni champ numérique du navigateur (`verif-interface.mjs`).
- Un maximum de logos officiels et de petites icônes à la place du texte (choix de nouss) : partout
  où l'on nomme un objet, un jeu ou un service, son image du jeu ou son logo (Cloudflare, deSEC,
  Discord…), jamais une icône générique. Texte courant en graisse normale, pas en gras.
- Changement visible de mise en page : montrer des variantes (prototypes cliquables et captures, PC
  et téléphone) avant de mettre en ligne. Peu de texte, pas de doublons.
- Répondre et écrire en français, code compris (noms, commentaires, journaux, messages).

## Pièges

- C# 5 (csc du .NET Framework 4.8), ni NuGet ni projet : csc et les DLL de `app/bin`. mcs, sous
  Linux, accepte plus que csc (`verif-csharp5.py`). JSON par `JavaScriptSerializer` : les tableaux
  arrivent en `object[]`, jamais en `ArrayList` (`Val.Liste`).
- `core.autocrlf=false` : git ne réécrit pas les fichiers, certains sont publiés chez les joueurs.
- Le `.gitignore` est une liste blanche : un nouveau fichier hors des dossiers suivis n'est pas
  commité ; un nouveau fichier de secret dans un dossier suivi doit y être ajouté avant tout commit.
- Une appli qui héberge ne se met pas à jour : publier pendant qu'un pote héberge ne le coupe pas.

## Commandes

- Installation neuve : `README.md`. Compte Cloudflare, zone, domaine et site de l'installation :
  `reglages.json` à la racine (hors git, modèle `reglages.exemple.json`), lu par les deux
  `deployer.ps1` (`app/src/reglages.ps1`) ; l'appli les reçoit du Worker (`/etat`, `Instance`).
- Tout vérifier hors Windows : `sh app/src/tests/verifier.sh` (dernière ligne « == Tout est bon »).
  `DLL_WEBVIEW2=<dossier>` compile aussi le C# avec mcs et lance les essais sous mono ;
  `BANC_INTERFACE=1` ajoute l'interface dans Chromium. GitHub Actions le lance sur chaque PR
  (`.github/workflows/verifier.yml`), interface comprise, sans les essais sous mono.
- Interface hors Windows : `node app/src/navigateur/servir.mjs 8137` (faux hôte
  `hote-factice.js`, `?vide` = accueil, prototypes à `/refonte/`).
- Compiler : `app\src\compiler.ps1` (`-Sortie` pour une copie de test). Publier chez tous les
  joueurs : fait tout seul à chaque fusion sur main qui touche l'appli (GitHub Actions,
  `.github/workflows/publier-appli.yml`, aussi lançable à la main : Actions > Publier l'appli) ;
  sur le PC de l'admin : `app\src\compiler.ps1 -Publier`.
- Version à télécharger, pour les installations guidées (Releases du dépôt, Java compris) :
  `.github/workflows/version.yml` ; seulement un essai sur une PR, et rien de publié tant que le dépôt est privé.
- Worker : `$env:CLOUDFLARE_API_TOKEN = '<jeton>'; app\src\worker\deployer.ps1`.
- Site : `$env:CLOUDFLARE_API_TOKEN = '<jeton>'; site\deployer.ps1` (`-SansZip` : page et code seuls).
- Serveurs et codes : `app\src\serveurs.ps1` (options dans son en-tête).
- Paquet pour les potes : `app\src\paquet.ps1` (`Cloudex.zip`, sans secret).
- Mesurer ce que l'appli consomme (processeur, RAM, GPU, disque, ce qu'elle charge), à refaire après
  un changement lourd : `app\src\mesures\mesurer-appli.ps1` (Windows, `-Lancer` chronomètre le
  démarrage) et `node app/src/mesures/mesurer-interface.mjs` (Chromium) ; chacun compare à sa
  mesure précédente (`app/mesures/`, hors dépôt).
- Interface remplie d'exemples sans rien lancer : `Cloudex.exe --apercu` ; autres options de test
  dans l'en-tête de `Cloudex.cs`. Avant `--auto` ou `--synchro-seule`, vérifier que le serveur de
  `--serveur=<id>` est connu de ce PC (sinon l'appli ne fait rien).

## Prudence

- Fusionner sur main un changement de l'appli la publie chez tous les joueurs : seulement ce qui
  est testé. Redéployer le Worker touche le serveur en service : demander avant. Avant l'un ou
  l'autre : sauvegarder, vérifier que personne n'héberge, ne jamais perdre de données.
- Ordre quand plusieurs morceaux changent : Worker, puis appli, puis relais. Le Worker se déploie
  donc avant de fusionner une PR qui change aussi l'appli.
- Essayer sans toucher au vrai monde : serveur `test`, dans une copie de l'appli. La création se
  teste contre un banc, sans tunnel (un tunnel crée un vrai agent playit sur le compte de l'admin).

## Interdits

- Ne jamais afficher, commiter ni copier ailleurs : `app/connexion.txt`, `app/src/cle-admin.txt`,
  `app/cle-admin.json`, `app/cloudflare.json`, `app/desec.json`,
  `app/serveurs.json`, `app/serveurs/*/playit.toml`, `app/playit/playit.toml`, `app/moi.json`,
  `site/code-invitation.txt`. Le jeton Cloudflare n'est jamais écrit dans le dossier.
- Ne jamais supprimer `original-cloudnord-2026-10-17.zip` (dans `sauvegardes/principal/`).
- Ne jamais effacer une clé playit : une clé remplacée ou d'un agent supprimé va dans
  `registre.adressesPerimees`.
- Ne jamais éditer `Cloudex.exe` : il est compilé depuis `app/src`.

## Travail

- Vérifier avant de dire fini : `sh app/src/tests/verifier.sh`, avec `DLL_WEBVIEW2` quand le C#
  change et `BANC_INTERFACE=1` quand `app/ui` ou `site` change. Montrer la preuve (sortie de
  commande, capture, essai) dans la PR ou la réponse.
- Prouver un correctif n'oblige pas à garder un test. Un test ne reste que s'il attrape une
  régression plausible que les bancs existants ne verraient pas ; « Tests gardés : aucun » est une
  réponse normale. Étendre un banc existant plutôt que créer un fichier. Pas de test qui recopie
  une constante.
- Avant de dire fini, repasser les surfaces que le changement peut toucher et dire lesquelles
  s'appliquaient : ordinateur et téléphone (site), fenêtre large et étroite (appli) ; la page seule
  et dans l'appli (`?appli`) ; Minecraft et Palworld ; admin ou joueur ; serveur libre, qui démarre,
  hébergé ici, chez un autre ; données vides ou anciennes ; les copies de la même logique (appli et
  site, `survie-gifi` et `cloudex-site`, Java et Bedrock).
- Relecture : avant la PR, faire relire le diff complet par un sous-agent neuf, en lui donnant
  seulement la branche de base, l'objectif en une phrase et la profondeur, jamais son propre
  raisonnement. « Aucun bug » est une réponse normale ; vérifier chaque bug rapporté avant de le
  corriger.
- Une même correction demandée deux fois devient une vérification (banc, script de
  `app/src/tests/`) plutôt qu'une ligne de consigne ; une ligne seulement si rien ne peut la vérifier.
  Une règle que l'ancien code viole garde une liste d'exceptions qui rétrécit, elle n'est pas coupée.
- Commits et PR sans mention de Claude (choix de nouss) : ni « Co-Authored-By », ni lien de session,
  ni « Generated with », ni « Requested by ».
- Consignes : n'écrire que ce que le code ne dit pas (pièges, décisions, commandes, interdits) ;
  réécrire un passage plutôt que d'empiler (règles dans `.claude/rules/consignes.md`).

# Cloudex : jeux partagés entre potes

Appli Windows `Cloudex.exe` : un groupe de potes héberge à tour de rôle un serveur de jeu sur son
PC, un seul à la fois. Le monde voyage par Cloudflare R2, le Worker `cloudex-serveurs` sait qui héberge,
et l'adresse reste la même quel que soit le PC (elle vise la box de l'hôte, sans
rien entre lui et les joueurs). Jeux : Minecraft (Paper, Fabric, NeoForge) et Palworld (serveur dédié).
Le site est l'écran de Cloudex : on y pilote ses serveurs, dans la fenêtre de l'appli ou un navigateur. Il
donne l'appli à qui a un lien d'invitation et montre la page publique de chaque serveur (stats, carte, fiches
des joueurs).

Notes d'admin (tâches courantes, remettre une ancienne version du monde) :
`app/src/LISEZ-MOI-admin.txt`. Notice des joueurs : `LISEZ-MOI.txt`. Identité visuelle : `DESIGN.md`
(appli) et `site/DESIGN.md`. Les dossiers ont leurs propres consignes (`AGENTS.md`) : `app/src`,
`app/src/worker`, `app/src/pvp`, `app/ui`, `site`.

## Où sont les choses

- `app/src/` : sources de l'appli (C#), jamais envoyées aux joueurs ; dedans, `worker/` (Worker
  `cloudex-serveurs`, son Durable Object `Coordinateur`, un par serveur, et le MCP)
  et `tests/` (les bancs).
- `site/` : ce que montre la fenêtre de l'appli : accueil (`liste.html`), page d'un serveur (`serveur.html`)
  et ses écrans de pilotage, Utilitaire ; aussi la landing et le Worker `cloudex-site`.
- `app/ui/index.html` : l'interface locale (WebView2, messages vers `MessageRecu`), vue seulement au premier
  accueil, sur quelques écrans et quand le site ne répond pas. Un écran se change donc d'abord dans `site/`.
- Hors dépôt, par serveur `<id>` : `serveurs/<id>/` (le monde, synchronisé), `app/serveurs/<id>/`
  (état local), `sauvegardes/<id>/` (sauvegardes de ce PC). Un autre groupe (le cloud d'un pote, ou le sien) a les mêmes dans
  `groupes/<nom>/`, avec ses propres secrets. `app/cache/` est effaçable.

## Serveurs et décisions

- `principal` = Survie Lagon, le vrai monde ; `test` = essais (Paper sans plugins) ;
  `pvp` = serveur PVP 1.8 de l'admin ; tout le monde peut créer le sien, avec le même plugin (`app/src/pvp`).
- L'appli est centrée sur l'hébergement ; les stats vivent sur le site, ne pas les recoder dans `app/ui`.
- Seul l'admin crée les serveurs et leurs codes. Supprimer un serveur ne l'efface pas
  (`registre.supprimes`, `-Restaurer`) ; `principal` ne se supprime pas.
- Icônes en SVG et composants maison dans l'interface, site et appli : ni caractère façon emoji, ni
  `<datalist>`, ni champ numérique du navigateur (`verif-interface.mjs`).
- Un maximum de logos officiels et de petites icônes à la place du texte : partout
  où l'on nomme un objet, un jeu ou un service, son image du jeu ou son logo (Cloudflare, deSEC,
  Discord…), jamais une icône générique. Texte courant en graisse normale, pas en gras.
- Changement visible de mise en page : montrer des variantes (prototypes cliquables et captures, PC
  et téléphone) avant de mettre en ligne. Peu de texte, pas de doublons.
- Répondre et écrire en français, code compris (noms, commentaires, journaux, messages).

## Pièges

- C# 5 (csc du .NET Framework 4.8), ni NuGet ni projet : csc et les DLL de `app/bin`. mcs, sous
  Linux, accepte plus que csc (`verif-csharp5.py`).
- Ne rien ajouter au lancement d'un serveur qui attende un téléchargement : un service muet empêche de
  jouer. La version déjà là sert, la nouvelle attend la prochaine fois. Attendent encore :
  Palworld (Steam a 45 s pour dire sa version, et une nouvelle version s'installe avant de lancer),
  les fichiers de la version publiée (`PoserVersionPubliee`), la première vérification des plugins, et les
  plugins choisis, mods ou NeoForge qui manquent à ce PC (`PreparerMods` : sans un de ses mods, le monde
  perdrait ses blocs).
- `core.autocrlf` à false avant de cloner : c'est un réglage de chaque PC, le dépôt ne l'impose pas. Sinon git
  réécrit les fins de ligne, et certains fichiers sont publiés chez les joueurs.
- Le `.gitignore` est une liste blanche : un nouveau fichier hors des dossiers suivis n'est pas
  commité ; un nouveau fichier de secret dans un dossier suivi doit y être ajouté avant tout commit.
- Une appli qui héberge ne se met pas à jour : publier pendant qu'un pote héberge ne le coupe pas.

## Commandes

- Installation depuis le code : `docs/installation-manuelle.md` (`README.md` est la vitrine du dépôt : court,
  noms inventés, ni forker ni « payant »). Compte Cloudflare, zone, domaine et site de l'installation :
  `reglages.json` à la racine (hors git, modèle `reglages.exemple.json`), lu par les trois
  scripts de mise en ligne (`app/src/reglages.ps1`) ; l'appli les reçoit du Worker (`/etat`, `Instance`).
- Tout vérifier hors Windows : `sh app/src/tests/verifier.sh` (dernière ligne « == Tout est bon »).
  `DLL_WEBVIEW2=<dossier>` compile aussi le C# avec mcs et lance les essais sous mono ;
  `BANC_INTERFACE=1` ajoute l'interface dans Chromium. GitHub Actions le lance sur chaque PR
  (`.github/workflows/verifier.yml`), interface et essais sous mono compris ; sur une PR, les
  groupes lents que rien n'a touchés sont sautés (`touche`, dans `verifier.sh`). Pour en reprendre un seul cas
  dans le navigateur : `CAS=<mot> node app/src/tests/banc-page-site.mjs .`. « Santé de la CI » en échec sur une PR :
  c'est main qui est cassé ou redevenu lent, à réparer dans une PR à part.
- Interface hors Windows : `node app/src/navigateur/servir.mjs 8137` (faux hôte
  `hote-factice.js`, `?vide` = accueil, prototypes à `/refonte/`).
- Compiler : `app\src\compiler.ps1` (`-Sortie` pour une copie de test). Publier chez tous les
  joueurs : fait tout seul à chaque fusion sur main qui touche l'appli (GitHub Actions,
  `.github/workflows/publier-appli.yml`, aussi lançable à la main : Actions > Publier l'appli) ;
  sur le PC de l'admin : `app\src\compiler.ps1 -Publier`.
- Compiler et publier marchent aussi sous Linux avec les mêmes scripts (`pwsh`, .NET 8, mono pour publier),
  même exe Windows. Machines des workflows : celles de GitHub. Ce dépôt est public : n'y
  enregistrer aucun runner à soi, une PR d'inconnu peut le choisir quel que soit le workflow de main.
- Plugin PvP : la fusion d'un nouveau `app/src/pvp/PVP.jar` publie l'appli, qui le met sur tous les serveurs PvP (`app/src/pvp/AGENTS.md`).
- Ce dépôt est public, branches, PR et journaux compris : jamais le domaine de l'admin, un pseudo de ses potes ni le nom
  d'un de leurs serveurs (`verif-prive.mjs`, à lancer avant d'envoyer une branche ; il ne lit ni les PR ni les images).
- Version à télécharger, pour les installations guidées (Releases du dépôt, Java compris) :
  `.github/workflows/version.yml` ; seulement un essai sur une PR.
- Essai complet de la vraie appli sous Windows (`app/src/tests/essai-windows.mjs`, `.github/workflows/essai-windows.yml`) :
  avant chaque version à télécharger, jamais sur une PR. Son compte Cloudflare est vidé à chaque
  passage : jamais celui de l'admin. Un texte ou un identifiant de l'accueil, de la création ou des boutons qui change
  se change aussi là.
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
  est testé. Appli, site, Workers et plugin PvP se publient même quand quelqu'un héberge.
- Redéployer le Worker : garder la version en ligne sous la main, et relire `/etat` dans la minute. S'il ne
  répond pas, ou si l'hôte n'y est plus, remettre la version d'avant. Un Worker neuf doit marcher avec
  l'état écrit par l'ancien, et l'ancien avec le sien (retour en arrière en pleine partie).
- Ce qui change les données d'un serveur (monde, registre, format) : sauvegarder, et attendre que personne
  n'héberge.
- Ordre quand plusieurs morceaux changent : Worker, puis appli. Le Worker se déploie
  donc avant de fusionner une PR qui change aussi l'appli.
- Aucun essai ni mesure sur le PC de quelqu'un qui joue ou héberge : ça fait saccader sa partie.
- Après une publication, relire la version vraiment en ligne avant de dire que c'est publié.
- Essayer sans toucher au vrai monde : serveur `test`, dans une copie de l'appli. La création se
  teste contre un banc (sinon elle prend un vrai emplacement et écrit le DNS).

## Interdits

- Ne jamais afficher, commiter ni copier ailleurs : `app/connexion.txt`, `app/src/cle-admin.txt`,
  `app/cle-admin.json`, `app/cloudflare.json`, `app/desec.json`,
  `app/serveurs.json`, `app/serveurs/*/playit.toml`, `app/playit/playit.toml`, `app/moi.json`,
  `site/code-invitation.txt`. Le jeton Cloudflare n'est jamais écrit dans le dossier.
- Ne jamais supprimer `original-cloudnord-2026-10-17.zip` (dans `sauvegardes/principal/`).
- Ne jamais effacer les clés playit ni celles du relais qui restent dans le registre, même inutiles.
- Ne jamais éditer `Cloudex.exe` : il est compilé depuis `app/src`.

## Travail

- Vérifier avant de dire fini : `sh app/src/tests/verifier.sh`, avec `DLL_WEBVIEW2` quand le C#
  change et `BANC_INTERFACE=1` quand `app/ui` ou `site` change. Montrer la preuve (sortie de
  commande, capture, essai) dans la PR ou la réponse.
- Attendre la CI, une publication ou une mise en ligne : jamais dans une commande (`sleep`, boucle sur `gh api`).
  S'abonner à la PR ou se programmer un rappel, et rendre la main. Relecture et `verifier.sh` se lancent ensemble. Une
  fusion de main sans conflit ne se revérifie pas ici : la CI de la PR le fait.
- Prouver un correctif n'oblige pas à garder un test. Un test ne reste que s'il attrape une
  régression plausible que les bancs existants ne verraient pas ; « Tests gardés : aucun » est une
  réponse normale. Étendre un banc existant plutôt que créer un fichier. Pas de test qui recopie
  une constante.
- Une fonction s'essaie avec une vraie réponse du service ou un vrai client du jeu, jamais seulement
  avec des données écrites à la main ou des bots en local ; si elle échoue ou ne fait rien, elle le dit
  dans le journal. Ce qui n'a pas pu être essayé en vrai se dit dans la PR.
- Avant de dire fini, repasser les surfaces que le changement peut toucher et dire lesquelles
  s'appliquaient : ordinateur et téléphone (site), fenêtre large et étroite (appli) ; la page seule,
  dans la fenêtre Cloudex (`chrome.webview`) et dans l'iframe de l'interface locale (`?appli`) ;
  Minecraft et Palworld ; admin ou joueur ; serveur libre, qui démarre, hébergé ici, chez un autre ;
  données vides ou anciennes ; les copies de la même logique (appli et site, `cloudex-serveurs` et
  `cloudex-site`, Java et Bedrock).
- Relecture : avant la PR, faire relire le diff complet par un sous-agent neuf, en lui donnant
  seulement la branche de base, l'objectif en une phrase et la profondeur, jamais son propre
  raisonnement. « Aucun bug » est une réponse normale ; vérifier chaque bug rapporté avant de le
  corriger. Pas de relecture pour une PR sans code (notice, consigne, image) : relire soi-même suffit.
- Un problème vu chez les joueurs, un gros défaut trouvé par un audit ou une même correction demandée deux fois ne se corrige pas
  seulement : d'abord une conception qui rend l'erreur impossible, sinon une vérification rapide qui échoue
  sur l'ancien code et dit quoi faire (banc, script de `app/src/tests/`), sinon une règle générale en une ligne.
  Chercher aussi le même défaut ailleurs. Une règle que l'ancien code viole garde une liste
  d'exceptions qui rétrécit, elle n'est pas coupée.
- Consignes : n'écrire que ce que le code ne dit pas (pièges, décisions, commandes, interdits) ;
  réécrire un passage plutôt que d'empiler (règles dans `.claude/rules/consignes.md`).

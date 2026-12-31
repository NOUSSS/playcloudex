# Cloudex : jeux partagés entre potes

Appli Windows `Cloudex.exe` : un groupe de potes héberge à tour de rôle un serveur de jeu sur son
PC, un seul à la fois. Le monde voyage par Cloudflare R2, le Worker `cloudex-serveurs` sait qui héberge,
et l'adresse reste la même quel que soit le PC (elle vise la box de l'hôte, sans rien entre lui et les
joueurs). Jeux : Minecraft (Paper, Fabric, NeoForge) et Palworld (serveur dédié). Le site est l'écran de
Cloudex : on y pilote ses serveurs, dans la fenêtre de l'appli ou un navigateur.

## Où sont les choses, et leurs consignes

Les consignes d'un dossier ne se chargent toutes seules qu'avec l'outil Read : au terminal (`cat`, `sed`), les
lire d'abord soi-même.

| On touche à | Lire |
| --- | --- |
| l'appli, `app/src/*.cs`, et ses plugins Java | `app/src/AGENTS.md`, puis `.claude/rules/appli.md` |
| les Workers et le MCP, `app/src/worker/` | `app/src/AGENTS.md`, puis `app/src/worker/AGENTS.md` |
| le serveur PvP, `app/src/pvp/` | `app/src/pvp/AGENTS.md` |
| le site, `site/` : accueil (`liste.html`), page d'un serveur (`serveur.html`), pilotage, landing | `site/AGENTS.md` |
| l'interface locale, `app/ui/` : premier accueil et secours ; un écran se change d'abord dans `site/` | `app/ui/AGENTS.md` |
| un écran, un texte affiché ou un ordre du PC (`Canal.cs`, `canal.js`), où que ce soit | `DESIGN.md` |
| les bancs, `app/src/tests/` | `app/src/tests/AGENTS.md` |
| compiler, publier, mettre un Worker ou le site en ligne, les workflows | `.claude/rules/mise-en-ligne.md` |

- Notes d'admin (serveurs et codes, remettre une ancienne version du monde) : `app/src/LISEZ-MOI-admin.txt`. Notice
  des joueurs : `LISEZ-MOI.txt`.
- Hors dépôt, par serveur `<id>` : `serveurs/<id>/` (le monde, synchronisé), `app/serveurs/<id>/` (état local),
  `sauvegardes/<id>/`. Un autre groupe a les mêmes dans `groupes/<nom>/`, avec ses propres secrets.
- Le `.gitignore` est une liste blanche : un nouveau fichier hors des dossiers suivis n'est pas commité ; un nouveau
  fichier de secret dans un dossier suivi doit y être ajouté avant tout commit.

## Décisions

- `principal` = Survie Lagon, le vrai monde ; `test` = essais (Paper sans plugins) ; `pvp` = serveur PvP de l'admin ;
  tout le monde peut créer le sien, avec le même plugin.
- Seul l'admin crée les serveurs et leurs codes. Supprimer un serveur ne l'efface pas
  (`registre.supprimes`, `-Restaurer`).
- Un clic, même page : ni question, ni étape pour un état que Cloudex règle seul (dire ce qu'un
  changement entraîne reste dû). Ne gêner un joueur normal que contre un abus vu ou une perte sans retour ;
  faille prouvée : corrigée.
- Répondre et écrire en français, code compris (noms, commentaires, journaux, messages).

## Prudence

- CI verte et relecture faite : fusionner et mettre en ligne soi-même, sans demander, puis le dire.
  Demander seulement avant d'effacer ou convertir des données, ou pour un écran jamais montré.
- Fusionner sur main un changement de l'appli la publie chez tous les joueurs : seulement ce qui est testé. Si la PR
  change aussi un Worker, le mettre en ligne avant la fusion.
- Ce qui est déjà chez les gens (appli d'avant, navigateur connecté, PC relié, lien envoyé, état écrit) suit tout
  seul après un changement de clé, d'adresse, de nom ou de format, essayé avec l'état d'avant.
- Ce qui change les données d'un serveur (monde, registre, format) : sauvegarder, et attendre que personne
  n'héberge.
- Aucun essai ni mesure sur le PC de quelqu'un qui joue ou héberge : ça fait saccader sa partie.
- Essayer sans toucher au vrai monde : serveur `test`, dans une copie de l'appli. La création se
  teste contre un banc (sinon elle prend un vrai emplacement et écrit le DNS).

## Interdits

- Dépôt public, branches, PR et journaux compris : jamais le domaine de l'admin, un pseudo de ses potes ni le nom
  d'un de leurs serveurs (`verif-prive.mjs`, à lancer avant d'envoyer une branche ; il ne lit ni les PR ni les images).
- Ne jamais afficher, commiter ni copier : `app/connexion.txt`, `app/src/cle-admin.txt`,
  `app/cle-admin.json`, `app/cloudflare.json`, `app/desec.json`,
  `app/serveurs.json`, `app/serveurs/*/playit.toml`, `app/playit/playit.toml`, `app/moi.json`, `app/commun.txt`,
  `site/code-invitation.txt`. Le jeton Cloudflare ne s'écrit jamais ici.
- Ne jamais effacer ni remplacer : `sauvegardes/principal/original-cloudnord-2026-10-17.zip`, clés playit et relais du
  registre, Worker (renvoi) et seau R2 (mondes) d'ancien nom (`app/src/reglages.ps1`).
- Ne jamais éditer `Cloudex.exe`, fait depuis `app/src`.

## Travail

- D'abord lire les PR ouvertes : si l'une tient déjà le sujet, partir de sa branche.
- Vérifier avant de dire fini : la CI de la PR lance `verifier.sh` en entier, jamais en local (machine saturée) : là,
  seulement le cas touché, un banc à la fois. Montrer la preuve (sortie, capture) dans la PR.
- Attendre la CI, une publication ou une mise en ligne : jamais dans une commande (`sleep`, boucle sur `gh api`).
  S'abonner à la PR ou se programmer un rappel, et rendre la main. Relecture et CI se lancent ensemble. Une
  fusion de main sans conflit ne se revérifie pas : la CI de la PR le fait.
- Un défaut signalé : voir échouer son cas exact (journal du PC, mesures de Cloudflare, navigateur ou appli
  d'avant), puis passer. Sinon, dire « pas confirmé », jamais « réparé ».
- Une fonction s'essaie avec une vraie réponse du service ou un vrai client du jeu, jamais seulement
  avec des données écrites à la main ou des bots en local ; si elle échoue ou ne fait rien, elle le dit
  dans le journal. Ce qui n'a pas pu être essayé en vrai se dit dans la PR.
- Dire lesquelles comptaient : la page seule, dans la fenêtre Cloudex (`chrome.webview`) et dans l'iframe
  (`?appli`) ; admin ou joueur ; données vides ou anciennes ; les copies de la même logique (appli et site,
  Minecraft et Palworld, `cloudex-serveurs` et `cloudex-site`, Java et Bedrock).
- Relecture : avant la PR, faire relire le diff complet par un sous-agent neuf, en lui donnant
  seulement la branche de base, l'objectif en une phrase et la profondeur, jamais son propre
  raisonnement. « Aucun bug » est une réponse normale ; vérifier chaque bug rapporté avant de le
  corriger. Pas de relecture pour une PR sans code (notice, consigne, image) : relire soi-même suffit.
- Un problème vu chez les joueurs, un gros défaut d'audit ou une correction refaite ne se corrige pas
  seulement : d'abord une conception qui rend l'erreur impossible, sinon une vérification rapide qui échoue
  sur l'ancien code et dit quoi faire (`app/src/tests/`), sinon une règle générale en une ligne.
  Chercher aussi le même défaut ailleurs.
- Consignes : règles dans `.claude/rules/consignes.md`, à lire avant d'en écrire une.

# Cloudex : jeux partagés entre potes

Appli Windows `Cloudex.exe` : un groupe de potes héberge à tour de rôle un serveur Minecraft ou Palworld sur son PC, un
seul à la fois. Le monde voyage par Cloudflare R2, le Worker `cloudex-serveurs` sait qui héberge. Le site est l'écran de
Cloudex, dans la fenêtre de l'appli ou un navigateur.

## Consignes par dossier

Elles ne se chargent toutes seules qu'avec l'outil Read : au terminal (`cat`, `sed`), les lire d'abord soi-même.

| On touche à | Lire |
| --- | --- |
| l'appli, `app/src/*.cs`, et ses plugins Java | `app/src/AGENTS.md`, puis `.claude/rules/appli.md` |
| les Workers et le MCP, `app/src/worker/` | `app/src/AGENTS.md`, puis `app/src/worker/AGENTS.md` |
| le serveur PvP, `app/src/pvp/` | `app/src/pvp/AGENTS.md` |
| le site, `site/` | `site/AGENTS.md` |
| l'interface locale, `app/ui/`, premier accueil et secours : un écran se change d'abord dans `site/` | `app/ui/AGENTS.md` |
| un écran ou un texte affiché | `DESIGN.md` |
| les bancs, `app/src/tests/` | `app/src/tests/AGENTS.md` |
| compiler, publier, mettre en ligne, les workflows | `.claude/rules/mise-en-ligne.md` |
| une consigne ou un commentaire | `.claude/rules/consignes.md` |

Le `.gitignore` est une liste blanche : un nouveau fichier hors des dossiers suivis n'est pas commité ; un nouveau
fichier de secret dans un dossier suivi doit y être ajouté avant tout commit.

## Prudence

- CI verte et relecture faite : fusionner et mettre en ligne soi-même, puis le dire. Demander seulement avant d'effacer
  ou convertir des données, ou pour un écran jamais montré.
- Fusionner sur main un changement de l'appli la publie chez tous les joueurs. Si la PR change aussi un Worker, le mettre
  en ligne avant.
- Ce qui est déjà chez les gens (appli d'avant, navigateur connecté, PC relié, lien envoyé, état écrit) doit suivre tout
  seul un changement de clé, d'adresse, de nom ou de format : l'essayer avec l'état d'avant.
- Ce qui change les données d'un serveur (monde, registre, format) : sauvegarder, et attendre que personne n'héberge.
- Le vrai monde est `principal` : essayer sur le serveur `test`, dans une copie de l'appli. La création se teste contre un
  banc, sinon elle écrit le vrai DNS.
- Ni essai ni mesure sur le PC de quelqu'un qui joue ou héberge : sa partie saccade.

## Interdits

- Dépôt public, branches, PR et journaux compris : jamais le domaine de l'admin, un pseudo de ses potes ni le nom
  d'un de leurs serveurs (`verif-prive.mjs`, à lancer avant d'envoyer une branche ; il ne lit ni les PR ni les images).
- Ne jamais afficher, commiter ni copier : `app/connexion.txt`, `app/src/cle-admin.txt`,
  `app/cle-admin.json`, `app/cloudflare.json`, `app/desec.json`,
  `app/serveurs.json`, `app/serveurs/*/playit.toml`, `app/playit/playit.toml`, `app/moi.json`, `app/commun.txt`,
  `site/code-invitation.txt`. Le jeton Cloudflare ne s'écrit jamais ici.
- Ne jamais effacer ni remplacer : `sauvegardes/principal/original-cloudnord-2026-10-17.zip`, clés playit et relais du
  registre, Worker (renvoi) et seau R2 (mondes) d'ancien nom (`app/src/reglages.ps1`).

## Travail

- D'abord lire les PR ouvertes : si l'une tient déjà le sujet, partir de sa branche.
- La CI de la PR lance `verifier.sh` en entier ; en local, seulement le cas touché, un banc à la fois (machine saturée).
- Attendre la CI ou une mise en ligne : s'abonner à la PR ou se programmer un rappel, jamais une boucle dans une commande.
- Un défaut signalé : voir échouer son cas exact, puis passer. Sinon, dire « pas confirmé », jamais « réparé ».
- Essayer avec une vraie réponse du service ou un vrai client du jeu. Ce qui n'a pas pu l'être se dit dans la PR.
- Surfaces à repasser : la page seule, dans la fenêtre Cloudex (`chrome.webview`) et dans l'iframe (`?appli`) ; admin ou
  joueur ; données vides ou anciennes ; les copies d'une même logique (appli et site, Minecraft et Palworld,
  `cloudex-serveurs` et `cloudex-site`, Java et Bedrock).
- Avant une PR qui change du code, faire relire le diff par un sous-agent neuf : branche de base, objectif en une phrase,
  profondeur, sans son propre raisonnement. Vérifier chaque bug rapporté avant de le corriger.
- Un défaut vu chez les joueurs ou corrigé deux fois devient impossible par conception, sinon une vérification dans
  `app/src/tests/` qui échoue sur l'ancien code. Chercher le même ailleurs.

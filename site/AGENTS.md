# Site (<site>)

Règles visuelles : `site/DESIGN.md`. Mise en ligne : `app/src/mettre-en-ligne.mjs` ; redéployer le site ne
touche pas aux serveurs.

- L'accueil est la liste des serveurs (`liste.html`) : tous pour une installation guidée, reconnue à son nom
  `cloudex-web.<installation>.workers.dev` (le lien vers l'appli y porte `@<installation>`) ; seulement ceux du
  compte connecté ou de la connexion reconnue sinon, avec un lien d'invitation pour un inconnu. L'ancienne landing (`index.html`) est à `/presentation`.
  Le même site répond aussi sur le domaine de la personne si elle l'a voulu (`AdresseSite`, appli) : la liaison
  `SITE` ne change pas, chaque page garde le nom demandé.
- Aperçu des liens d'un serveur (Discord…) : titre et description fixes, sans l'adresse, toujours en
  `noindex`. Ni image, ni couleur, ni état en direct : un aperçu n'est jamais remis à jour dans un
  message.
- `apercu.jpg` (image des liens de la landing) est la première vue en 1200 × 630 : la refaire après
  un changement visible de cette vue.
- `code-invitation.txt` est un secret hors dépôt ; `deployer.ps1` le tire au sort s'il manque.
- Les textes ne parlent que du lien d'invitation. Un code seul, déjà donné, marche encore partout où l'on colle
  un lien, sauf à l'accueil et sur la landing : seul le code d'invitation du site y sert.
- L'adresse d'un serveur ne s'affiche qu'avec son invitation, ou à un membre reconnu ou connecté (elle
  donne l'IP de l'hôte) : jamais dans `/public/` ni dans le HTML.
- `pilote.html`, `joueurs.html`, `gestion.html`, `mods.html`, `poste.html`, `consoles.html`, `wrapped.html` : morceaux ajoutés aux pages par `worker.js`
  (`{{PILOTE}}`), comme `commun.html` (`{{COMMUN}}`). `FENETRE` dans `worker.js` : le site s'ouvre dans l'appli de tous (`true`),
  de l'admin seul (`"admin"` ; tous sur une installation guidée) ou de personne (`false`), sans la republier.
- Modpacks montrés d'abord (`PACKS`, `gestion.html`) : seulement ceux qu'un vrai serveur a démarrés avec `Creation.cs`.
- Modes fun (`MODES_FUN`, `gestion.html`) : versions Modrinth exactes et sha512 de leur fichier, essayées sur un vrai Paper avec deux joueurs. Un
  datapack qui annonce une version du jeu peut quand même empêcher le serveur de démarrer : refaire l'essai avant d'en ajouter une.
- Avant un changement, la page dit ce qu'il entraîne (`Cloudex.confirmer`, `mods.html`), calculé au moment du clic d'après
  PaperMC, Modrinth et le serveur : jamais une version, un plugin en panne ou une date écrits dans la page.
- Une action impossible pour l'instant (PC éteint, Cloudex fermé) garde son bouton : le clic ouvre Cloudex, ou dit pourquoi.
  Sans la permission, elle reste aussi visible et cliquable, avec un cadenas : le clic ou la page le dit
  (`Cloudex.refuser`, `Cloudex.avisRefus`, `droit` d'une page), jamais seulement grisée ou cachée.
- Une mise en place à étapes qui change déjà le serveur avant sa fin a « Annuler » à chaque étape, qui le remet comme avant (`consoles.html`).
- Aucun point de couleur devant un état (« En ligne », « En jeu »).
- La page d'un serveur ne se laisse afficher que dans l'appli (`frame-ancestors
  https://appli.survie`) ; `?appli` adapte sa barre du haut.
- Images relayées (mcasset, mc-heads, paldb, tuiles) : gardées en cache, avec leur propre limite
  d'appels (`LIMITE_IMAGES`) ; la page réessaie une image refusée.
- Serveur PvP (`genre` « pvp », reconnu à `plugins/PVP/`) : classement et combats à la place des joueurs, de
  la carte et des progrès. Noms des modes et des cartes recopiés du plugin (`MODES_PVP`, `CARTES_PVP`, et
  `JEUX_PVP` à la création) : les compléter quand il en gagne. Le même pour tous : rien du jeu ne s'y règle, ni mods, ni version.
- Repères : saisis sur la page avec le lien d'invitation (code gardé dans le navigateur) ; rien dans
  l'appli.
- `/utilitaire` : s'ouvre depuis chaque serveur, avec les outils de son jeu, jamais depuis l'accueil, qui
  mélangeait les jeux ; rien pour le PvP, en 1.8. Essai : `relais-site.mjs` la sert du dépôt.
- Données de l'Utilitaire, à relever de nouveau après une mise à jour du jeu, puis redéployer le site :
  - enchantements et enclume (`E`, `INCOMPATIBLES`, `SUR`) : à la main, d'après
    `data/minecraft/enchantment` et ses tags chez mcasset ; règles de Java, Bedrock compris ;
  - Recherche (`site/utilitaire-minecraft.json`) : `site/outils/releve-minecraft.py`, qui lit les
    fichiers du jeu chez Mojang ; ce qu'ils ne disent pas est écrit à la main dans sa liste `MAIN` et
    dans `site/outils/descriptions-minecraft.json` ;
  - Palworld : `site/outils/releve-paldb.py` et `releve-carte-palworld.py` (paldb.cc, pas les
    fichiers du jeu).

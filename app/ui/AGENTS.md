# Interface locale de l'appli

La fenêtre montre le site dès qu'il répond (`app/src/AGENTS.md`, « Fenêtre ») : cette interface sert au premier
accueil, à quelques écrans et de secours. Un changement fait seulement ici ne se voit pas d'habitude ; elle
convertit aussi les parties Palworld en coop (`ConversionCoop`), même cachée.

Règles visuelles : `DESIGN.md` à la racine (« le tableau à clés »). Essai hors Windows :
`node app/src/navigateur/servir.mjs 8137`.

- Vocabulaire : « Passer la main » / « Prendre la main », jamais « relais » dans les textes
  (`banc-vocabulaire.mjs`).
- Jeux : leur logo (`app/ui/jeux/`), jamais leur nom écrit à côté (choix de nouss).
- `app/ui/box/` : logos officiels des opérateurs et de Windows. Un chemin de menus de `BOX` ne
  s'ajoute que lu dans l'aide de l'opérateur, sinon le seul nom du réglage.
- Pas d'onglet Joueurs pour Minecraft ni de stats dans l'appli : la page du site les montre dans
  l'iframe `#vueSite` dès qu'elle s'annonce. Page injoignable ou serveur absent du site : l'écran local.
- Pont avec la page du site : origines vérifiées des deux côtés (`https://appli.survie` et
  `https://<site>`) ; un clic de la page déclenche le vrai bouton de l'appli
  (`ciblesPage`), jamais une copie de sa logique. Essai :
  `app/src/navigateur/relais-site.mjs` + `servir.mjs`, `?origineSite=http://localhost:8138`.
- `#cadre[data-jeu]` masque ce qui ne vaut que pour un autre jeu (`.mc-seul`).
- Un bouton qui attend une réponse montre une roue (classe `charge`, ou `occupe` à côté d'un texte
  qui change).

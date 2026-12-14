# Interface de l'appli

Règles visuelles : `DESIGN.md` à la racine (« le tableau à clés »). Essai hors Windows :
`node app/src/navigateur/servir.mjs 8137`.

- Vocabulaire : « Passer la main » / « Prendre la main », jamais « relais » dans les textes
  (`banc-vocabulaire.mjs`).
- Logos officiels des jeux (`app/ui/jeux/`), jamais le nom du jeu écrit à côté (choix de nouss).
- Pas d'onglet Joueurs pour Minecraft ni de stats dans l'appli : la page du site les montre dans
  l'iframe `#vueSite` dès qu'elle s'annonce. Page injoignable ou serveur absent du site : l'écran de
  l'appli comme avant.
- Pont avec la page du site : origines vérifiées des deux côtés (`https://appli.survie` et
  `https://cloudex.exemple.com`) ; un clic de la page déclenche le vrai bouton de l'appli
  (`ciblesPage`), jamais une copie de sa logique. Essai :
  `app/src/navigateur/relais-site.mjs` + `servir.mjs`, `?origineSite=http://localhost:8138`.
- `#cadre[data-jeu]` masque `.mc-seul` et `.sotf-seul` ; une nouvelle fonction n'a pas à prévoir
  Sons of the Forest.
- Un bouton qui attend une réponse montre une roue (classe `charge`, ou `occupe` à côté d'un texte
  qui change).

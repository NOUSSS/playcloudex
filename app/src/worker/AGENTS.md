# Worker `survie-gifi`

- Liaisons et secrets à garder à chaque mise en ligne : `deployer.ps1` les liste et les vérifie.
  Le retirer du Worker, c'est couper ce qui s'en sert (retirer `CLE` coupe les installations d'avant
  les codes, encore acceptées par `X-Cle` + `X-Salon`).
- Routes `/public/` (lues par le site) : jamais le code, la clé playit, le jeton du relais, une IP
  ni l'identifiant d'un PC. Un serveur supprimé ou `prive: true` n'y est pas, ni les UUID de
  `joueursMasques`.
- Connexion directe (`/direct`, Coordinateur) : chemin par défaut, le relais reste branché en secours.
  Java : le Worker vérifie lui-même le port de l'hôte (`cloudflare:sockets`, simulé dans les bancs par
  `wasm-hooks.mjs`) avant de faire viser sa box par le SRV, puis chaque minute (2 ratés : relais).
  Palworld (`udp`) : pas de test possible d'ici, l'appli a fait la sonde UDP du relais ; le nom
  lui-même devient une A vers la box (pas de SRV en Palworld). L'alarme remet le relais quand l'hôte se
  tait. Jamais l'IP de l'hôte dans `/etat` ni `/public/`.
- `/dns` ne touche qu'aux entrées marquées `[appli:<id>]` dans leur commentaire ; les entrées de
  Survie Lagon sont faites à la main.
- `morts.json` se met à jour avant chaque ménage, sinon les générations effacées sont perdues. Les
  morts d'une partie abandonnée par un retour à une sauvegarde restent (choix de nouss).
- Carte : un chunk pré-généré que personne n'a vu n'est pas dessiné (`filtrePregen`) ; ni villages
  ni portails trouvés tout seuls, seulement les repères ajoutés (choix de nouss).
- Le coffre de l'Ender n'est jamais lu.
- `palworld.js`, `palworld-donnees.js`, `ooz.wasm` et `survie-gifi.js` se déploient ensemble.
  `palworld-donnees.js` est généré depuis paldb.cc par un script hors dépôt
  (`/mnt/project-files/palworld/outils/gen-donnees.py`), à relancer après une mise à jour du jeu.
- `ooz.wasm` est sous GPL-3.0 (ooz-wasm 2.0.0).
- Se teste dans Node (`app/src/tests/banc-worker.mjs` et les autres bancs), pas avec `wrangler dev`.

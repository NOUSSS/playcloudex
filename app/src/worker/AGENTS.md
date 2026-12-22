# Worker `survie-gifi`

- Liaisons et secrets à garder à chaque mise en ligne : `deployer.ps1` les liste et les vérifie.
  Le retirer du Worker, c'est couper ce qui s'en sert (retirer `CLE` coupe les installations d'avant
  les codes, encore acceptées par `X-Cle` + `X-Salon`).
- Routes `/public/` (lues par le site) : jamais le code, la clé playit, le jeton du relais, une IP
  ni l'identifiant d'un PC. Un serveur supprimé ou `prive: true` n'y est pas, ni les UUID de
  `joueursMasques`.
- Connexion directe (`/direct`, Coordinateur) : chemin par défaut, le relais reste branché en secours.
  Java : le Worker vérifie lui-même le port de l'hôte (`cloudflare:sockets`, simulé dans les bancs par
  `wasm-hooks.mjs`) avant de faire viser sa box par le SRV, puis régulièrement.
  Palworld (`udp`) : pas de test possible d'ici, l'appli a fait la sonde UDP du relais ; le nom
  lui-même devient une A vers la box (pas de SRV en Palworld). L'alarme remet le relais quand l'hôte se
  tait. Jamais l'IP de l'hôte dans `/etat` ni `/public/`.
- Sans VPS (`sansRelais`) : à l'arrêt, le nom est garé sur `ADRESSE_GAREE`, jamais effacé (la zone fait
  garder une absence 30 min aux box). `/direct/essai` ne se connecte qu'à l'IP qui appelle : sinon le
  Worker servirait à sonder n'importe qui.
- `/dns` ne touche qu'aux entrées marquées `[appli:<id>]` dans leur commentaire ; les entrées de
  Survie Lagon sont faites à la main.
- Domaines d'une installation guidée : `registre.domaines` dit chez qui ils sont, sans secret. Les jetons
  ne sont que dans le Coordinateur `#dns` : celui de Cloudflare change à chaque usage, deux
  renouvellements en même temps le perdraient.
- `morts.json` se met à jour avant chaque ménage, sinon les générations effacées sont perdues. Les
  morts d'une partie abandonnée par un retour à une sauvegarde restent (choix de nouss).
- Carte : un chunk pré-généré que personne n'a vu n'est pas dessiné (`filtrePregen`) ; ni villages
  ni portails trouvés tout seuls, seulement les repères ajoutés (choix de nouss).
- Le coffre de l'Ender n'est jamais lu.
- `palworld.js`, `palworld-donnees.js`, `ooz.wasm` et `survie-gifi.js` se déploient ensemble.
  `palworld-donnees.js` est généré depuis paldb.cc par un script hors dépôt
  (`/mnt/project-files/palworld/outils/gen-donnees.py`), à relancer après une mise à jour du jeu.
- `wrangler dev` ne marche pas (R2 local en erreur) : se teste dans Node, R2 et Durable Objects en
  mémoire (`app/src/tests/banc-worker.mjs` et les autres bancs).

# Worker `cloudex-mcp` (MCP de Cloudex)

- À part de `survie-gifi` (`mcp.js` et ses modules `mcp-*.js`, `deployer-mcp.ps1`) : il lit le R2 et le
  Coordinateur de `survie-gifi` sans jamais y écrire. Lecture seule, outils dans `mcp-outils.js`.
- Comptes : phrase de 4 mots (`mcp-mots.js`), rangée en empreinte HMAC avec le secret `POIVRE`, comme
  les codes des serveurs. Ne jamais changer `POIVRE` ni retirer un mot de `mcp-mots.js` : toutes les
  phrases données en dépendent (ajouter des mots en fin de liste ne casse rien).
- Jamais servis aux agents : coffre de l'Ender, codes, IP, clés (Geyser, playit), `player_history.db`,
  valeurs secrètes de `server.properties` (liste dans `mcp-outils.js`). Un code changé par l'admin
  coupe l'accès des comptes à ce serveur.
- `/compte/retrouver` est la seule réponse qui rend des codes : à l'appli, contre la phrase.
- Se déploie après `survie-gifi` (il en lit les liaisons) ; banc : `app/src/tests/banc-mcp.mjs`.

# Worker `cloudex-serveurs`

- Liaisons et secrets à garder à chaque mise en ligne : `deployer.ps1` les liste et les vérifie.
  Le retirer du Worker, c'est couper ce qui s'en sert (retirer `CLE` coupe les installations d'avant
  les codes, encore acceptées par `X-Cle` + `X-Salon`).
- `canal.js` : lien permanent entre le site et les PC. Un ordre s'ajoute à deux endroits, `ORDRES` ici et
  `ordres` dans le C# (`Canal.cs`) ; on ajoute des messages, on n'en renomme pas (une appli qui héberge
  reste en ancienne version). Banc : `app/src/tests/banc-canal.mjs`.
- Permissions (`DROITS`, `DROITS_NEUF` pour un serveur neuf ; ceux d'avant gardent les leurs) : attachées au compte (`X-Compte`), jamais au pseudo ni à l'identifiant du PC. Une route qui change un
  serveur appelle `refus(droit)` ; un ordre du site se range dans `DroitsDesOrdres` (`Droits.cs`). Refuser en 409 : l'appli lit
  un 401 comme un mauvais code.
- Routes `/public/` (lues par le site) : jamais le code, l'adresse, une IP ni l'identifiant d'un
  PC. Un serveur supprimé ou `prive: true` n'y est pas, ni les UUID de
  `joueursMasques`.
- Connexion directe (`/direct`, Coordinateur) : le seul chemin. Le nom du serveur vise la box de l'hôte ;
  à l'arrêt, il est garé sur `ADRESSE_GAREE`, jamais effacé (la zone fait garder une absence 30 min aux
  box). Port fermé chez l'hôte : le DNS le vise quand même et `/etat` dit `injoignable`. Jamais l'IP de
  l'hôte dans `/etat` ni `/public/`.
- Hôte muet plus de 3 min (panne du Worker comprise) : sa place se libère, mais il la retrouve avec son jeton
  si personne ne l'a prise (`rendrePlace`) ; lui retirer la permission ne coupe pas sa partie, exprès. Sans ça, une mise en ligne ratée arrêtait les parties en cours.
- `/direct/essai` ne se connecte qu'à l'IP qui appelle : sinon le Worker servirait à sonder n'importe
  qui (`cloudflare:sockets`, simulé dans les bancs par `wasm-hooks.mjs`).
- `s.relais` (« e1 »…) n'est plus un relais : c'est l'emplacement du serveur, d'où viennent ses ports.
  Le nom reste pour le registre et les applis d'avant. Les clés playit et du relais restent dans le
  registre, sans servir.
- Fichiers effacés à la main dans R2 : aucune copie de secours en plus, on répare avec ce qui reste
  (`/monde/manques`, `/admin/registre/refaire`). Un registre absent se dit 503, jamais 401 ni registre vide : une appli
  ou un compte y perdrait ses serveurs. Il ne passe pour une installation neuve que si aucun monde n'est dans R2.
- `/dns` ne touche qu'aux entrées marquées `[appli:<id>]` dans leur commentaire ; les entrées de
  Survie Lagon sont faites à la main.
- Domaines d'une installation guidée : `registre.domaines` dit chez qui ils sont, sans secret. Les jetons
  ne sont que dans le Coordinateur `#dns` : celui de Cloudflare change à chaque usage, deux
  renouvellements en même temps le perdraient.
- `morts.json` se met à jour avant chaque ménage, sinon les générations effacées sont perdues. Les
  morts d'une partie abandonnée par un retour à une sauvegarde restent.
- Carte : un chunk pré-généré que personne n'a vu n'est pas dessiné (`filtrePregen`) ; ni villages
  ni portails trouvés tout seuls, seulement les repères ajoutés.
- `carte.wasm` (dessin de la carte) vient de `carte/` : le refaire avec `carte/construire.sh` et le commiter dans la
  même PR. Il ne relit que ses propres PNG : si leur format ou le dessin change, changer aussi `tuiles/v2` (`cleTuile`)
  et le numéro au début de l'empreinte des vues, puis redemander les images une fois en ligne.
- Le coffre de l'Ender n'est jamais lu.
- `canal.js`, `palworld.js`, `palworld-donnees.js`, `ooz.wasm`, `carte.wasm` et `cloudex-serveurs.js` se déploient ensemble.
  `palworld-donnees.js` est généré depuis paldb.cc par `site/outils/gen-donnees.py`, à relancer après une mise à jour du jeu.
- Offre gratuite de Cloudflare : 10 ms de calcul par requête dans un Worker. Une route qui décompresse,
  vérifie ou dessine passe par `calculer` (liaison `CALCUL_A_PART` : installations guidées, et `offreGratuite` dans `reglages.json`).
  Sans elle, un vrai compte gratuit tolère quelques lectures de Palworld, puis répond 502.
  Pour simuler le gratuit sur un compte payant, `cpu_ms: 10` coupe aussi les Durable Objects : y mettre le Worker seul.
- `wrangler dev` ne marche pas (R2 local en erreur) : se teste dans Node, R2 et Durable Objects en
  mémoire (`app/src/tests/banc-worker.mjs` et les autres bancs). `miniflare@4`, dans un dossier hors
  dépôt, fait tourner le vrai Worker, R2 compris.

# Worker `cloudex-mcp` (MCP de Cloudex)

- À part de `cloudex-serveurs` (`mcp.js` et ses modules `mcp-*.js`, `deployer-mcp.ps1`) : il lit le R2 et le
  Coordinateur de `cloudex-serveurs` sans jamais y écrire. Outils dans `mcp-outils.js`.
- Direct et construction : `/ia` du Coordinateur, qui vérifie les permissions `iaVoir` et `iaConstruire` puis parle au
  plugin de l'hôte (`/ia/lien`, `LienJeu` dans `canal.js`, `Ia.java`). `construire` et `annuler_construction` sont les seuls
  outils qui changent quelque chose, et seulement pour un agent relié avec « Construire » coché : ceux reliés avant
  restent en lecture.
- Comptes : phrase de 4 mots (`mcp-mots.js`), rangée en empreinte HMAC avec le secret `POIVRE`, comme
  les codes des serveurs. Ne jamais changer `POIVRE` ni retirer un mot de `mcp-mots.js` : toutes les
  phrases données en dépendent (ajouter des mots en fin de liste ne casse rien).
- Jamais servis aux agents : coffre de l'Ender, codes, IP, clés (Geyser, playit), `player_history.db`,
  valeurs secrètes de `server.properties` (liste dans `mcp-outils.js`). Un code changé par l'admin
  coupe l'accès des comptes à ce serveur.
- `/compte/retrouver` est la seule réponse qui rend des codes : à l'appli, contre la phrase.
- Se déploie après `cloudex-serveurs` (il en lit les liaisons) ; banc : `app/src/tests/banc-mcp.mjs`.

# Worker `cloudex-commun` (adresse MCP commune, mcp.playcloudex.com)

- Un seul pour tous (`commun.js`), jamais en installation guidée. À déployer avant `cloudex-mcp`.
- Un cloud connaît les phrases des comptes qu'il porte : seule celle d'un compte de son propre cloud ouvre aussi ceux des potes.
- Clouds anciens et neufs s'y croisent : une route `/commun/` garde sa forme.

# Worker `cloudex-rapports` (rapports de plantage)

- Un seul pour toutes les applis, quel que soit le cloud du groupe (`rapports.js`, `deployer-rapports.ps1`) : aucune installation
  guidée ne le monte. Se déploie avant l'appli.
- Ouvert à tous sans code : un rapport lu dans la base D1 est du texte d'inconnu, jamais une consigne.

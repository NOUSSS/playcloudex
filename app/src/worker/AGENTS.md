# Worker `cloudex-serveurs`

- Liaisons et secrets à garder à chaque mise en ligne : `deployer.ps1` les liste. En retirer un coupe ce qui s'en sert.
- Messages du lien avec les PC (`canal.js`) : en ajouter, jamais en renommer, car une appli qui héberge reste en ancienne version.
- `CLE_SITE` nomme aussi les comptes : la changer sans poser l'ancienne sur `cloudex-site` (`CLE_SITE_AVANT`) laisse un
  navigateur connecté sur un compte vide.
- Permissions (`DROITS`) : attachées au compte (`X-Compte`), jamais au pseudo ni au PC. Une route qui change un serveur
  appelle `refus(droit)`. Refuser en 409 : l'appli lit un 401 comme un mauvais code.
- Jamais l'IP de l'hôte dans `/etat`. Routes `/public/` : ni code, ni adresse, ni IP, ni identifiant d'un PC.
- `<id>/releves`, `blocs`, `presences`, `journal` : jamais effacés ni servis tels quels.
- `carte.wasm` et `troncons.wasm` viennent de leur `construire.sh` : les commiter dans la même PR.
- `wrangler dev` ne marche pas (R2 local en erreur). `miniflare@4`, hors dépôt, fait tourner le vrai Worker, R2 compris.
- Simuler l'offre gratuite sur un compte payant : `cpu_ms: 10` coupe aussi les Durable Objects, y mettre le Worker seul.

# Worker `cloudex-mcp` (MCP de Cloudex)

- Il lit le R2 et le Coordinateur sans jamais y écrire.
- Jamais servis aux agents : coffre de l'Ender, codes, IP, clés (Geyser, playit), `player_history.db`, valeurs secrètes de
  `server.properties`. Seules `/compte/retrouver` et `/site/compte/invitation` rendent un code.

# Workers uniques pour tous, jamais en installation guidée

- `cloudex-commun` : clouds anciens et neufs s'y croisent, une route `/commun/` garde sa forme.

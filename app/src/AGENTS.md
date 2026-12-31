# Appli et Worker

Commentaires, partout : `.claude/rules/consignes.md`, et leur forme dans `verif-ecrits.mjs`. Pour le C# et les plugins Java, lire aussi
`.claude/rules/appli.md`.

## Installation guidée

- `Installation.cs` monte les Workers sur le compte Cloudflare de celui qui installe, d'après
  `worker/installation.json`, embarqué dans l'exe avec les modules cités. Leurs noms ne sont jamais ceux
  des `deployer*.ps1` (en service chez l'auteur du projet, même compte), et l'appli de l'admin les met à jour
  ensuite (`MettreCloudAJour`). Celle d'un pote peut l'être avant eux : appli et Worker doivent marcher
  avec l'autre de la version d'avant.
- Adresse d'un serveur (`Adresses.cs`) : un domaine du compte Cloudflare, ou deSEC. L'appli n'obtient que
  l'accord ; le jeton part au Worker, qui seul écrit le DNS. deSEC accepte sans rien dire un mail déjà
  inscrit : garder le mot de passe tiré au hasard (`app/desec.json`, chiffré) jusqu'au lien cliqué.
- Adresse du site (`AdresseSite`) : `registre.site`, jamais les liaisons des Workers, qu'une mise à jour
  réécrit. Ne jamais passer d'« override » à Cloudflare en branchant un nom : il effacerait l'adresse déjà là.
- Plusieurs clouds sur un PC (`Groupes.cs`), chacun retrouvé par son adresse, jamais par un nom de site : ses fichiers
  vont sous `Chemins.AppGroupe`, et l'exe vient du groupe de la racine ou de GitHub, jamais d'un code tapé.

## Synchro et sauvegardes

- Jamais d'écriture du monde sans le verrou, que tient le Worker (un seul hébergeur à la fois).
- Une région `.mca` est hachée et envoyée complétée de zéros à un multiple de 4 Ko, comme Paper à
  l'arrêt (`Nuage.Completer`) ; sinon toutes les régions touchées repartent en entier.
- Le cloud garde les régions entières ; une région voyage par ses tronçons changés sur une ligne lente, sinon
  par ses secteurs changés ; au moindre refus, entière.
- `sauvegardes/` : seulement ce que le cloud n'a pas, par différence (une appli d'avant effacerait
  les `.dif`). Un monde ne quitte ce PC (`Place`) que si le cloud l'a entier.
- Passer la main : l'hébergeur envoie sans arrêter ; ne pas remettre l'arrêt avant l'envoi.
- Ne pas retirer la lecture de l'ancien rangement à un seul serveur (`Migration.Locale`), qui peut rester.

## Adresses (`Direct.cs`)

- Un emplacement (`relais: "eN"` au registre, `relais.json` sur ce PC : noms d'avant, gardés pour les
  applis déjà installées) donne ses deux ports au serveur : 25600+N (Java), 19200+N (Bedrock, Palworld).
- Aucun relais ni tunnel en secours : la box est essayée avant de lancer. Paper garde
  son port 25005, que des hôtes ont enregistré dans leur jeu (`localhost:25005`).

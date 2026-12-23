// Publie des fichiers d'un serveur Minecraft sans PC (.github/workflows/publier-pvp.yml), comme
// « serveurs.ps1 -PublierFichiers » : ils entrent dans sa version publiée (/publiee), que l'appli pose avant
// chaque lancement. Le monde du cloud n'est pas touché, on peut donc publier pendant une partie : elle finit
// avec l'ancien fichier. Les autres fichiers déjà publiés restent. Relancer est sans danger.
//   CLOUDEX_WORKER=<adresse> CLOUDEX_CLE_ADMIN=<clé> node envoyer.mjs [--essai] <serveur> <chemin>=<fichier>…
//   --essai : lit et vérifie seulement, rien n'est écrit.
import { readFileSync } from "node:fs";
import { createHash } from "node:crypto";
import { gzipSync, gunzipSync } from "node:zlib";
import { pathToFileURL } from "node:url";

const sha = (octets) => createHash("sha256").update(octets).digest("hex");
// Ce que le jeu écrit ne se remplace jamais d'ici : ce serait effacer des scores à chaque lancement.
const DONNEES = /^world[^/]*\/|^[^/]*\.json$|^server\.properties$|^plugins\/PVP\/|\.(jsonl|db|sqlite|dat|mca)$/i;

// nouveaux : { chemin: octets }. aller : fetch, remplacé dans le banc.
export async function envoyer({ url, cle, serveur, nouveaux, essai, dire = console.log, aller = fetch }) {
  const appel = (chemin, methode = "GET", corps, entetes = {}) => {
    const brut = corps instanceof Uint8Array;
    return aller(url + chemin, {
      method: methode, body: corps === undefined || brut ? corps : JSON.stringify(corps), signal: AbortSignal.timeout(120000),
      headers: { "x-admin": cle, "x-salon": serveur, "content-type": brut ? "application/gzip" : "application/json", ...entetes },
    });
  };
  const lire = async (...args) => {
    const r = await appel(...args), j = await r.json().catch(() => ({}));
    if (!r.ok) throw new Error(`${args[0]} : réponse ${r.status}${j.erreur ? ` (${j.erreur})` : ""}`);
    return j;
  };

  for (const chemin of Object.keys(nouveaux)) if (DONNEES.test(chemin)) throw new Error(`${chemin} est écrit par le jeu : refusé`);
  const monde = await lire("/monde"), publiee = await lire("/publiee");
  const fichiers = { ...publiee.fichiers }, changes = [];
  for (const [voulu, octets] of Object.entries(nouveaux)) {
    // Le nom exact qu'a déjà le fichier : une faute de frappe ajouterait un second plugin à côté du premier.
    const chemin = [...Object.keys(fichiers), ...Object.keys(monde.fichiers || {})].find((c) => c.toLowerCase() === voulu.toLowerCase());
    if (!chemin) throw new Error(`${voulu} n'existe pas sur ${serveur}`);
    const h = sha(octets), avant = fichiers[chemin];
    if (avant && avant.h === h) continue;
    changes.push({ chemin, octets, h });
    fichiers[chemin] = { h, t: octets.length };
    dire(`  ${chemin} : ${((avant || monde.fichiers[chemin]).h).slice(0, 12)} -> ${h.slice(0, 12)}`);
  }
  if (!changes.length) { dire(`${serveur} : déjà publié, rien à envoyer.`); return { version: publiee.version, inchange: true }; }
  if (essai) { dire("Essai : rien n'est écrit."); return { version: publiee.version, essai: true }; }

  for (const c of changes) {
    const gz = gzipSync(c.octets);
    await lire("/objet/" + c.h, "PUT", gz, { "x-sha256-gz": sha(gz) });
  }
  const { version } = await lire("/publiee", "POST", { fichiers });

  // Relu dans le cloud, comme l'appli le lira.
  const relue = await lire("/publiee");
  for (const c of changes) {
    if ((relue.fichiers[c.chemin] || {}).h !== c.h) throw new Error(`version ${version} : ${c.chemin} n'est pas celui attendu`);
    const r = await appel("/objet/" + c.h);
    if (!r.ok || sha(gunzipSync(Buffer.from(await r.arrayBuffer()))) !== c.h) throw new Error(`contenu ${c.h.slice(0, 12)} illisible dans le cloud`);
  }
  dire(`${serveur} : version ${version} publiée, posée au prochain lancement.`);
  return { version };
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  const args = process.argv.slice(2), essai = args[0] === "--essai";
  if (essai) args.shift();
  const [serveur, ...paires] = args;
  // Le secret peut contenir tout app\connexion.txt (« url=… » et d'autres lignes), comme dans publier-ci.ps1.
  const url = ((process.env.CLOUDEX_WORKER || "").match(/^\s*(?:url=)?(https:\/\/\S+)/m) || [])[1], cle = (process.env.CLOUDEX_CLE_ADMIN || "").trim();
  try {
    if (!serveur || !paires.length || paires.some((p) => !/^[^=]+=.+$/.test(p))) throw new Error("usage : envoyer.mjs [--essai] <serveur> <chemin>=<fichier>…");
    if (!url || !cle) throw new Error("CLOUDEX_WORKER ou CLOUDEX_CLE_ADMIN absent");
    const nouveaux = Object.fromEntries(paires.map((p) => [p.slice(0, p.indexOf("=")), readFileSync(p.slice(p.indexOf("=") + 1))]));
    await envoyer({ url: url.replace(/\/+$/, ""), cle, serveur, nouveaux, essai });
  } catch (e) {
    console.log("::error::" + e.message);
    process.exitCode = 1;
  }
}

// Remplace des fichiers dans la dernière génération d'un serveur, sans PC (.github/workflows/publier-pvp.yml) :
// le même geste que SynchroServeur.PublierRemplacements dans l'appli. Tout le reste du monde (scores,
// combats, réglages) est repris tel quel ; chaque PC reçoit la nouvelle génération comme une autre.
// Personne ne doit héberger. Relancer est sans danger : un fichier déjà en place ne part pas.
//   CLOUDEX_WORKER=<adresse> CLOUDEX_CLE_ADMIN=<clé> node envoyer.mjs [--essai] <serveur> <chemin>=<fichier>…
//   --essai : lit et vérifie seulement, rien n'est écrit.
import { readFileSync } from "node:fs";
import { createHash, randomBytes } from "node:crypto";
import { gzipSync, gunzipSync } from "node:zlib";
import { pathToFileURL } from "node:url";

const sha = (octets) => createHash("sha256").update(octets).digest("hex");
// Ce que le jeu écrit ne se remplace jamais d'ici : ce serait effacer des scores.
const DONNEES = /^world[^/]*\/|^[^/]*\.json$|^server\.properties$|^plugins\/PVP\/|\.(jsonl|db|sqlite|dat|mca)$/i;

// nouveaux : { chemin: octets }. aller : fetch, remplacé dans le banc.
export async function envoyer({ url, cle, serveur, nouveaux, essai, dire = console.log, aller = fetch }) {
  const appel = async (chemin, methode = "GET", corps, entetes = {}) => {
    const brut = corps instanceof Uint8Array;
    const r = await aller(url + chemin, {
      method: methode, body: corps === undefined || brut ? corps : JSON.stringify(corps), signal: AbortSignal.timeout(120000),
      headers: { "x-admin": cle, "x-salon": serveur, "content-type": brut ? "application/gzip" : "application/json", ...entetes },
    });
    return r;
  };
  const lire = async (chemin, methode, corps, entetes) => {
    const r = await appel(chemin, methode, corps, entetes), j = await r.json().catch(() => ({}));
    if (!r.ok) throw Object.assign(new Error(`${chemin.split("?")[0]} : réponse ${r.status}${j.erreur ? ` (${j.erreur})` : ""}`), { j });
    return j;
  };
  const libre = (e) => {
    if (e.hebergeur) throw new Error(`${e.hebergeur.pseudo} héberge ${serveur} : rien n'est envoyé, à relancer une fois le serveur éteint`);
    if (e.reserve) throw new Error(`${serveur} change d'hôte : rien n'est envoyé, à relancer plus tard`);
    if (e.coupure) throw new Error(`${e.coupure.pseudo} a coupé sans envoyer sa partie : rien n'est envoyé tant qu'elle n'est pas dans le cloud`);
    if (e.muet === undefined) throw new Error("le Worker en ligne est d'avant cette vérification : rien n'est envoyé");
    if (e.muet) throw new Error(`${e.muet.pseudo} n'a pas fini son arrêt : sa dernière partie n'est peut-être que sur son PC. Rien n'est envoyé avant qu'il rouvre le serveur`);
  };
  // La génération g avec les nouveaux fichiers à leur place.
  const preparer = async (g) => {
    const m = await lire("/monde?generation=" + g);
    if (m.generation !== g || !Object.keys(m.fichiers || {}).length) throw new Error(`génération ${g} illisible`);
    const fichiers = { ...m.fichiers }, changes = [];
    for (const [voulu, octets] of Object.entries(nouveaux)) {
      const chemin = Object.keys(fichiers).find((c) => c.toLowerCase() === voulu.toLowerCase());
      if (!chemin) throw new Error(`${voulu} n'existe pas sur ${serveur}`);
      const h = sha(octets);
      if (fichiers[chemin].h === h) continue;
      changes.push({ chemin, avant: fichiers[chemin].h, h });
      fichiers[chemin] = { h, t: octets.length };
    }
    return { fichiers, changes };
  };

  for (const chemin of Object.keys(nouveaux)) if (DONNEES.test(chemin)) throw new Error(`${chemin} est écrit par le jeu : refusé`);
  const etat = await lire("/etat");
  if (!etat.generation) throw new Error(`${serveur} n'a pas de monde dans le cloud`);
  // La version publiée (/publiee) repasse par-dessus le monde à chaque lancement : elle annulerait cet envoi.
  const publiee = await lire("/publiee");
  const publies = [...Object.keys(publiee.fichiers || {}), ...(publiee.retires || []).map((x) => x.chemin)].map((c) => c.toLowerCase());
  for (const c of Object.keys(nouveaux)) if (publies.includes(c.toLowerCase())) throw new Error(`${c} est dans la version publiée de ${serveur} : c'est elle qu'il faut changer`);
  const avance = await preparer(etat.generation);
  dire(`${serveur} : génération ${etat.generation}, ${Object.keys(avance.fichiers).length} fichiers.`);
  for (const c of avance.changes) dire(`  ${c.chemin} : ${c.avant.slice(0, 12)} -> ${c.h.slice(0, 12)}`);
  if (!avance.changes.length) { dire("Déjà en place, rien à envoyer."); return { generation: etat.generation, inchange: true }; }
  if (essai) {
    try { libre(etat); } catch (e) { dire("Pas maintenant : " + e.message); }
    dire("Essai : rien n'est écrit.");
    return { generation: etat.generation, essai: true };
  }
  libre(etat);

  // Les contenus d'abord, sans rien réserver : la place n'est prise que le temps d'écrire la génération.
  for (const octets of Object.values(nouveaux)) {
    const gz = gzipSync(octets);
    await lire("/objet/" + sha(octets), "PUT", gz, { "x-sha256-gz": sha(gz) });
  }
  // Le pseudo a une espace : il ne peut pas être pris pour celui d'un joueur.
  const pseudo = "Mise à jour";
  const pris = await lire("/prendre", "POST", { machine: "envoi-direct-" + randomBytes(8).toString("hex"), pseudo, coupureConnue: true });
  let avant, apres;
  try {
    libre({ ...pris, hebergeur: null });   // l'hôte a pu se taire depuis /etat
    avant = pris.generation;
    const { fichiers } = await preparer(avant);   // relu : quelqu'un a pu jouer depuis
    apres = (await lire("/monde", "POST", { jeton: pris.jeton, base: avant, fichiers })).generation;
  } finally {
    // Raté : la place se rend seule au bout de 3 min.
    await appel("/liberer", "POST", { jeton: pris.jeton }).catch(() => {});
  }

  // Relu dans le cloud : seuls ces fichiers ont changé, et leur contenu est le bon.
  const [a, b] = [await lire("/monde?generation=" + avant), await lire("/monde?generation=" + apres)];
  const attendus = new Map(avance.changes.map((c) => [c.chemin, c.h]));
  for (const c of new Set([...Object.keys(a.fichiers), ...Object.keys(b.fichiers)])) {
    const h = attendus.get(c) || (a.fichiers[c] || {}).h;
    if (!h || (b.fichiers[c] || {}).h !== h) throw new Error(`génération ${apres} : ${c} n'est pas celui attendu (revenir à la ${avant})`);
  }
  for (const h of attendus.values()) {
    const r = await appel("/objet/" + h);
    if (!r.ok || sha(gunzipSync(Buffer.from(await r.arrayBuffer()))) !== h) throw new Error(`contenu ${h.slice(0, 12)} illisible dans le cloud (revenir à la ${avant})`);
  }
  dire(`Envoyé : génération ${apres}. Les ${Object.keys(b.fichiers).length - attendus.size} autres fichiers sont ceux de la ${avant}.`);
  return { generation: apres, avant };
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

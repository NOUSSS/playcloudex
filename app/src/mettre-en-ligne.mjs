// Met en ligne un Worker sans jeton : écrit le code à passer tel quel à l'outil « execute » du connecteur Cloudflare.
//   node app/src/mettre-en-ligne.mjs <worker>                     lit les empreintes des fichiers en ligne
//   node app/src/mettre-en-ligne.mjs <worker> '<lecture>' [ref]   envoie ce qui diffère de ref (origin/main par défaut) ;
//                                       « liaisons-relues » après ref : le script de mise en ligne a changé, sans liaison
//                                       ni réglage neuf, ou ils sont déjà posés (PATCH …/settings par le connecteur)
//   node app/src/mettre-en-ligne.mjs <worker> --retour <version>  remet une version d'avant
// Seules les lignes changées partent : le connecteur ne lit aucun fichier. Chaque fichier est refait à partir de celui
// en ligne, et rien ne part si une seule empreinte diffère de celle du dépôt. Liaisons et secrets ne bougent pas.
import { execFileSync } from "node:child_process";
import { createHash } from "node:crypto";

const DEPLOYEURS = {
  "cloudex-serveurs": "app/src/worker/deployer.ps1",
  "cloudex-mcp": "app/src/worker/deployer-mcp.ps1",
  "cloudex-commun": "app/src/worker/deployer-commun.ps1",
  "cloudex-rapports": "app/src/worker/deployer-rapports.ps1",
  "cloudex-site": "site/deployer.ps1",
};
const TEXTE = /\.(js|html|json)$/;
const TROP = 60000; // au-delà, un agent ne recopie plus le code sans faute

const git = (...a) => execFileSync("git", a, { maxBuffer: 1 << 28, stdio: ["ignore", "pipe", "pipe"] });
const sha = (o) => createHash("sha256").update(o).digest("hex");
const arret = (m) => { console.error(m); process.exit(1); };

// Part avec le code : lit un Worker en ligne, octet pour octet.
const COMMUN = `
  const sha = async (o) => [...new Uint8Array(await crypto.subtle.digest("SHA-256", o))].map((x) => x.toString(16).padStart(2, "0")).join("");
  const comptes = [];
  for (const c of (await cloudflare.request({ method: "GET", path: "/accounts" })).result) {
    const l = await cloudflare.request({ method: "GET", path: "/accounts/" + c.id + "/workers/scripts" });
    if (l.result.some((s) => s.id === W)) comptes.push(c.id);
  }
  if (comptes.length !== 1) return { erreur: W + " trouvé sur " + comptes.length + " comptes" };
  const base = "/accounts/" + comptes[0] + "/workers/scripts/" + W;
  const lire = async () => {
    const r = await cloudflare.request({ method: "GET", path: base + "/content/v2" });
    const u = typeof r === "string" ? new TextEncoder().encode(r) : new Uint8Array(r);
    let t = "";
    for (let i = 0; i < u.length; i += 32768) t += String.fromCharCode.apply(null, u.subarray(i, i + 32768));
    const m = {};
    for (const p of t.split(t.slice(0, t.indexOf("\\r\\n"))).slice(1, -1)) {
      const i = p.indexOf("\\r\\n\\r\\n"), tete = p.slice(0, i);
      m[tete.match(/name="([^"]+)"/)[1]] = { type: tete.match(/Content-Type: *([^\\r\\n]+)/i)[1], o: Uint8Array.from(p.slice(i + 4, -2), (c) => c.charCodeAt(0)) };
    }
    return m;
  };
  const enLigne = async () => (await cloudflare.request({ method: "GET", path: base + "/deployments" })).result.deployments[0].versions[0].version_id;`;

const code = (worker, corps) => console.log(`async () => {\n  const W = ${JSON.stringify(worker)};${COMMUN}\n${corps}\n}`);

// Lignes à remplacer, de la dernière à la première : [première ligne, combien, texte neuf].
function retouches(avant, apres, chemin) {
  const lignes = git("diff", "-U0", "--no-color", "--no-ext-diff", "--text", avant, apres, "--", chemin).toString("utf8").split("\n");
  const faites = [];
  for (const l of lignes) {
    const h = l.match(/^@@ -(\d+)(?:,(\d+))? \+\d+(?:,\d+)? @@/);
    if (h) { const n = h[2] === undefined ? 1 : +h[2]; faites.push([n ? +h[1] - 1 : +h[1], n, []]); }
    else if (faites.length && l[0] === "+") faites.at(-1)[2].push(l.slice(1));
  }
  return faites.reverse();
}

const [worker, lecture, suite, relues] = process.argv.slice(2);
const deployeur = DEPLOYEURS[worker];
if (!deployeur) arret(`Worker attendu : ${Object.keys(DEPLOYEURS).join(", ")}`);

if (!lecture) {
  code(worker, `  const f = {};
  for (const [n, x] of Object.entries(await lire())) f[n] = await sha(x.o);
  return f;`);
} else if (lecture === "--retour") {
  if (!/^[0-9a-f-]{36}$/.test(suite || "")) arret("Version attendue après --retour.");
  code(worker, `  await cloudflare.request({ method: "POST", path: base + "/deployments", body: { strategy: "percentage", versions: [{ version_id: ${JSON.stringify(suite)}, percentage: 100 }] } });
  return { enLigne: await enLigne() };`);
} else {
  const ref = suite || "origin/main";
  const vu = JSON.parse(lecture);
  const dossier = deployeur.slice(0, deployeur.lastIndexOf("/") + 1);
  const ps1 = git("show", `${ref}:${deployeur}`).toString("utf8");
  const boucle = ps1.match(/foreach \(\$m in ([^)]*)\)/);
  const noms = [...ps1.matchAll(/-F "([\w.-]+)=@\$ici/g)].map((m) => m[1]).concat(boucle ? [...boucle[1].matchAll(/'([\w-]+)'/g)].map((m) => m[1] + ".js") : []);
  if (!noms.length) noms.push(...Object.keys(vu)); // un seul fichier, écrit autrement dans le script
  const principal = ps1.match(/main_module\s*=\s*'([^']+)'/)[1];

  const attendus = {}, changes = {}, neufs = {}, bases = [];
  for (const nom of noms) {
    const chemin = dossier + nom;
    const neuf = git("show", `${ref}:${chemin}`);
    attendus[nom] = sha(neuf);
    if (vu[nom] === attendus[nom]) { bases.push(git("log", "-1", "--format=%ct %H", ref, "--", chemin).toString().trim()); continue; }
    if (vu[nom] && /\.jpg$/.test(nom)) {
      console.error(`${nom} : l'image en ligne reste l'ancienne, elle ne part que du PC de l'admin (${deployeur}).`);
      attendus[nom] = vu[nom];
      continue;
    }
    if (!TEXTE.test(nom)) arret(`${nom} a changé et n'est pas du texte : à envoyer du PC de l'admin (${deployeur}).`);
    if (!vu[nom]) { neufs[nom] = neuf.toString("utf8"); continue; }
    const base = git("log", "--format=%ct %H", ref, "--", chemin).toString().split("\n").filter(Boolean)
      .find((c) => { try { return sha(git("show", `${c.split(" ")[1]}:${chemin}`)) === vu[nom]; } catch { return false; } });
    if (!base) arret(`${nom} : la version en ligne n'est dans aucun commit de ${ref}. Une autre branche est en ligne ?`);
    changes[nom] = retouches(base.split(" ")[1], ref, chemin);
    bases.push(base);
  }
  if (!Object.keys(changes).length && !Object.keys(neufs).length) arret(`${worker} : déjà à jour avec ${ref}.`);
  // Le fichier en ligne le plus récent dit de quand date la mise en ligne.
  const date = bases.sort((a, b) => parseInt(b) - parseInt(a))[0]?.split(" ")[1];
  if (relues !== "liaisons-relues" && date && git("diff", "--name-only", date, ref, "--", deployeur).length) {
    arret(`${deployeur} a changé depuis la version en ligne : liaisons ou réglages à relire (git diff ${date.slice(0, 9)} ${ref} -- ${deployeur}).`);
  }
  const envoi = JSON.stringify({ attendus, changes, neufs });
  if (envoi.length > TROP) arret(`${Math.round(envoi.length / 1000)} Ko à recopier, trop pour le connecteur : à envoyer du PC de l'admin (${deployeur}).`);
  code(worker, `  const { attendus, changes, neufs } = ${envoi};
  const m = await lire(), avant = await enLigne();
  for (const [n, r] of Object.entries(changes)) {
    const l = new TextDecoder("utf-8", { ignoreBOM: true }).decode(m[n].o).split("\\n");
    for (const [i, combien, neuves] of r) l.splice(i, combien, ...neuves);
    m[n].o = new TextEncoder().encode(l.join("\\n"));
  }
  for (const [n, t] of Object.entries(neufs)) m[n] = { type: n.endsWith(".js") ? "application/javascript+module" : "text/plain", o: new TextEncoder().encode(t) };
  for (const n of Object.keys(m)) if (!attendus[n]) delete m[n];
  for (const n of Object.keys(attendus)) if (!m[n] || (await sha(m[n].o)) !== attendus[n]) return { erreur: n + " : empreinte différente, rien n'est envoyé" };
  const f = new FormData();
  f.append("metadata", new Blob([JSON.stringify({ main_module: ${JSON.stringify(principal)} })], { type: "application/json" }));
  for (const [n, x] of Object.entries(m)) f.append(n, new Blob([x.o], { type: x.type }), n);
  await cloudflare.request({ method: "PUT", path: base + "/content", body: f });
  const relu = await lire(), ecarts = [];
  for (const n of Object.keys(attendus)) if (!relu[n] || (await sha(relu[n].o)) !== attendus[n]) ecarts.push(n);
  return { envoyes: [...Object.keys(changes), ...Object.keys(neufs)], ecarts, enLigne: await enLigne(), avant };`);
}

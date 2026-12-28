// Une installation guidée entière pour parcours.mjs : ses trois vrais Workers (installation.json) dans workerd, et de faux PC
// qui répondent aux ordres du site comme Canal*.cs. Rien ne sort sur Internet, sauf par « dehors ».
import { createRequire } from "node:module";
import { createHash } from "node:crypto";
import { readdirSync, readFileSync } from "node:fs";

const SOUS = "cloudex-7f3k2p", CLE = "cle-admin";
export const SITE = "https://cloudex-web." + SOUS + ".workers.dev";
export const PHRASE = "loup lune sable vent";   // montrée à la place de la vraie, tirée au sort

export async function installation(depot, dehors) {
  const { Miniflare } = createRequire(import.meta.url)("miniflare");
  const plan = JSON.parse(readFileSync(depot + "/app/src/worker/installation.json", "utf8"));
  const secrets = { ADMIN: CLE, CLE_SITE: "cle-site", POIVRE: "poivre" }, TYPES = { js: "ESModule", wasm: "CompiledWasm", texte: "Text", octets: "Data" };
  const workers = plan.workers.map((w) => {
    const d = depot + "/" + w.dossier + "/", o = { name: w.nom, modulesRoot: d, compatibilityDate: "2026-06-01", compatibilityFlags: w.node ? ["nodejs_compat"] : [], bindings: {}, serviceBindings: {}, r2Buckets: {}, durableObjects: {},
      routes: [w.nom + "." + SOUS + ".workers.dev/*"], outboundService: dehors };
    o.modules = [w.principal, ...Object.keys(w.modules).filter((m) => m !== w.principal)].map((m) => ({ type: TYPES[w.modules[m]], path: d + m, contents: readFileSync(d + m, ["js", "texte"].includes(w.modules[m]) ? "utf8" : null) }));
    for (const s of w.secrets || []) o.bindings[s] = secrets[s];
    for (const l of w.liaisons) {   // « ratelimit » : sans elle, rien n'est limité, et un essai va plus vite qu'une personne
      if (l.type === "plain_text") o.bindings[l.name] = l.text.replaceAll("{{SOUS}}", SOUS);
      if (l.type === "r2_bucket") o.r2Buckets[l.name] = l.bucket_name;
      if (l.type === "service") o.serviceBindings[l.name] = l.service;
      if (l.type === "durable_object_namespace") o.durableObjects[l.name] = { className: l.class_name, useSQLite: true, ...(l.script_name ? { scriptName: l.script_name } : {}) };
    }
    return o;
  });
  const mf = new Miniflare({ https: true, host: "127.0.0.1", port: 0, cf: false, workers, handleRuntimeStdio() {} });
  const port = (await mf.ready).port, jeu = await mf.getWorker("cloudex"), agents = await mf.getWorker("cloudex-agents");
  const appeler = async (w, chemin, entetes, corps) => {
    const r = await w.fetch("https://interne" + chemin, { method: "POST", headers: { "content-type": "application/json", ...entetes }, body: JSON.stringify(corps) }), t = await r.text();
    try { return { statut: r.status, ...JSON.parse(t) }; } catch (e) { throw new Error(chemin + " : " + r.status + " " + t.slice(0, 200)); }
  };
  // Les ordres que l'appli de ce dépôt annonce : un nouvel ordre que le faux PC ne connaît pas fait échouer le parcours qui s'en sert.
  const ordres = readdirSync(depot + "/app/src").filter((f) => f.endsWith(".cs")).flatMap((f) => [...readFileSync(depot + "/app/src/" + f, "utf8").matchAll(/\bordres\["(\w+)"\]/g)].map((m) => m[1]));
  // De même, ce que la page peut attendre d'une appli à jour : les « { "…", true } » d'EtatGestion.
  const [etat] = /EtatGestion\(\)\s*\{[^;]*;/.exec(readFileSync(depot + "/app/src/CanalGestion.cs", "utf8")) || [""];
  const atouts = Object.fromEntries([...etat.matchAll(/\{ "(\w+)", true \}/g)].map((m) => [m[1], true]));
  if (!Object.keys(atouts).length) throw new Error("CanalGestion.cs : EtatGestion() ne se lit plus, change la lecture ci-dessus");
  return { port, fermer: () => mf.dispose(), atouts, ordres: [...new Set(ordres)], refus: new Set(),
    jeu: (chemin, code, corps, entetes) => appeler(jeu, chemin, { "x-code": code, ...entetes }, corps), admin: (chemin, corps) => appeler(jeu, chemin, { "x-admin": CLE }, corps),
    compte: (chemin, corps) => appeler(agents, chemin, {}, corps), canal: (entetes) => jeu.fetch("https://interne/canal", { headers: { upgrade: "websocket", ...entetes } }) };
}

const DEFAUTS_PAL = { ExpRate: 1, PalCaptureRate: 1, PalEggDefaultHatchingTime: 1, DayTimeSpeedRate: 1, NightTimeSpeedRate: 1, WorkSpeedRate: 1, PalSpawnNumRate: 1, PlayerDamageRateAttack: 1, PlayerDamageRateDefense: 1, PalDamageRateAttack: 1,
  PalDamageRateDefense: 1, PlayerStomachDecreaceRate: 1, PlayerStaminaDecreaceRate: 1, CollectionDropRate: 1, EnemyDropItemRate: 1, BaseCampWorkerMaxNum: 15, GuildPlayerMaxNum: 20, ServerPlayerMaxNum: 32, bEnableInvaderEnemy: true, bIsPvP: false,
  bEnableFriendlyFire: false, bEnableFastTravel: true, DeathPenalty: "Item", RandomizerType: "None" };
const reglagesNeufs = () => ({ description: "La bande", difficulte: "normal", mode: "survival", hardcore: false, sommeil: 1, joueursMax: 20, distanceVue: 10, distanceSimulation: 8, pvp: true, garderInventaire: false, monstres: true, phantoms: true, nether: true,
  blocsCommande: false, verifComptes: true });

// Un PC avec Cloudex ouvert, relié à un compte. « admin » : celui qui crée les serveurs.
export class FauxPc {
  constructor(cloud, nom, pseudo, admin) {
    Object.assign(this, { cloud, nom, pseudo, admin: !!admin, serveurs: [], invitations: [], choix: {}, id: createHash("md5").update(nom).digest("hex"), etat: { etat: "arrete", mode: "libre", joueurs: [] }, creation: null, mondes: null });
    const reserves = ["creer", "creerAnnuler", "creationInfos", "serveurSupprimer", "stockageLire", "stockageReconnecter", "ouvrirIci", "droitsLire", "droitsChanger", "adminsLire", "adminRetirer", "lienChanger", "consolesLire", "consolesOuvrir"];
    this.sait = cloud.ordres.filter((o) => admin ? o !== "creerChezMoi" : !reserves.includes(o));
  }
  async relier() {
    const r = await this.cloud.compte("/compte/creer", { appli: this.id + "00000000", pseudo: this.pseudo, codes: this.serveurs.map((s) => s.code) });
    if (!r.phrase) throw new Error("compte refusé : " + JSON.stringify(r));
    const mots = r.phrase.replace(/@.*/, "").normalize("NFD").replace(/[\u0300-\u036f]/g, "").toLowerCase().split(/[^a-z]+/).filter(Boolean).join(" ");
    this.phrase = r.phrase; this.mots = mots;
    await this.ouvrir();
  }
  async ouvrir() {
    const compte = createHash("sha256").update("cloudex-site:" + this.mots).digest("hex");
    // SignalerConnexion (Cloudex.cs) : le cloud sait ensuite qui a quelles permissions, Cloudex fermé.
    for (const s of this.serveurs) await this.cloud.jeu("/acces/jeton", s.code, { pseudo: this.pseudo }, { "x-compte": compte, ...(this.admin ? { "x-admin": CLE } : {}) });
    const c = await this.cloud.canal({ "x-code": this.serveurs[0].code, "x-compte": compte });
    if (!c.webSocket) throw new Error("canal refusé : " + c.status);
    this.prise = c.webSocket; this.prise.accept();
    this.prise.addEventListener("message", (ev) => this.recevoir(ev.data));
    this.bonjour(); await this.ticket();   // le cloud a traité le bonjour
  }
  dire(m) { if (this.prise) this.prise.send(JSON.stringify(m)); }
  bonjour() { this.dire({ t: "bonjour", pc: this.id, nom: this.nom, pseudo: this.pseudo, version: "200", sait: this.sait, codes: this.serveurs.map((s) => s.code) }); this.change({}); }
  change(plus) {
    Object.assign(this.etat, plus);
    const s = this.la || this.serveurs[0], droits = Object.fromEntries(["heberger", "reglages", "sauvegardes", "joueurs", "console", "mods", "inviter"].map((d) => [d, true]));
    this.dire({ t: "etat", etat: { ...this.etat, pseudo: this.pseudo, serveur: { id: s.id, nom: s.nom, jeu: s.jeu }, peutChanger: this.etat.mode === "libre", maxJoueurs: 20, motDePasse: s.jeu === "palworld" ? "potes42" : null,
      gestion: { admin: this.admin, peutCreer: this.admin && this.etat.mode === "libre", arretVide: true, ...this.cloud.atouts, majMonde: 1, creation: this.creation, mondes: this.mondes, droits } } });
  }
  ticket() { return new Promise((ok) => { this.surTicket = ok; this.dire({ t: "ticket" }); }); }
  // Cloudex se ferme en disant pourquoi (DirePourquoi, Canal.cs), ou rien s'il est coupé net : le site ne parle plus qu'au cloud.
  fermer(raison = "quitte") { if (raison) this.dire({ t: "parti", raison }); this.prise.close(1000, "fini"); this.prise = null; }
  signaler() { return this.cloud.jeu("/signal", this.la.code, { jeton: this.jeton, etat: this.etat.etat, joueurs: this.etat.joueurs }); }
  async recevoir(brut) {
    if (brut === "pong") return;
    const m = JSON.parse(brut);
    if (m.t === "ticket" && this.surTicket) this.surTicket(m.ticket);
    if (m.t === "regarde" && m.oui) { this.change({}); this.dire({ t: "console", debut: true, lignes: this.etat.mode === "moi" ? ["[Appli] Lancement du serveur…", '[12:00:00 INFO]: Done (6.812s)! For help, type "help"'] : [] }); }
    if (m.t !== "ordre") return;
    const faire = Object.hasOwn(ORDRES, m.nom) && ORDRES[m.nom];
    try {
      if (!faire) throw new Error("ordre inconnu du faux PC, ajoute sa réponse à ORDRES (faux-cloudex.mjs) comme la donne Canal*.cs");
      const s = this.serveurs.find((x) => x.id === m.id) || this.serveurs[0];
      this.dire({ t: "reponse", n: m.n, ok: true, ...await faire.call(this, m, s) });
    } catch (e) { this.cloud.refus.add(m.nom + " : " + e.message); this.dire({ t: "reponse", n: m.n, ok: false, erreur: "refus", texte: e.message }); }
  }
  async creer(v) {
    const suivre = (plus) => { this.creation = { id: v.id, nom: v.nom, fait: 0, total: 0, annule: false, fini: false, remarques: [], erreur: null, ...plus }; this.change({}); };
    suivre({ etape: "verif" });
    const s = await this.cloud.admin("/admin/serveur", { id: v.id, nom: v.nom, jeu: v.jeu, genre: v.genre, nouveau: true, adresses: { [v.jeu === "palworld" ? "palworld" : "java"]: v.id + "." + v.domaine } });
    if (!s.code) return suivre({ erreur: s.erreur || "refus" });
    this.serveurs.push({ ...s, jeu: v.jeu, genre: v.genre });
    this.bonjour(); suivre({ etape: "enregistrement", fini: true });
  }
}

// Mêmes noms et mêmes réponses que dans Canal*.cs.
const rien = () => ({}), T = Date.now(), HEURE = 36e5;
const DROITS = ["heberger", "reglages", "sauvegardes", "joueurs", "console", "mods", "inviter"], permis = (non) => Object.fromEntries(DROITS.map((d) => [d, !non.includes(d)]));
const joueurs = () => ({ liste: ["Tom", "Lina", "Kenzo", "Mae"].map((nom, i) => ({ id: "00000000-0000-4000-8000-00000000000" + i, nom, enJeu: i < 2, op: !i, banni: i === 3 })) });
const droits = () => ({ tous: permis(["console", "mods"]), gens: [{ qui: "a", pseudo: "Tom", admin: true, moi: true, droits: permis([]), propres: [], vu: T }, { qui: "b", pseudo: "Lina", droits: permis([]), propres: ["console", "mods"], vu: T - HEURE }] });
const place = (pc) => ({ disque: { disque: "C:", total: 1e12, libre: 4.1e11, mondes: 2.4e9, sauvegardes: 1.2e9, cache: 3.1e9 }, ici: [...pc.serveurs.map((s) => ({ id: s.id, nom: s.nom, jeu: s.jeu, monde: 1.2e9, sauvegardes: 6e8, connu: true, misesDeCote: 0 })),
  { id: "cache:", nom: "Téléchargements", monde: 3.1e9, connu: true }] });
const ORDRES = {
  async heberger(m, s) {
    const r = await this.cloud.jeu("/prendre", s.code, { machine: this.id, pseudo: this.pseudo });
    if (!r.ok) throw new Error("Ce serveur est déjà hébergé.");
    this.la = s; this.jeton = r.jeton; this.change({ etat: "demarrage", mode: "moi" }); await this.signaler();
    // La page a le temps de montrer « Démarrage ».
    setTimeout(async () => { this.change({ etat: "enligne", debut: Date.now(), joueurs: [this.pseudo] }); await this.signaler(); }, 1500);
  },
  async arreter() { await this.cloud.jeu("/liberer", this.la.code, { jeton: this.jeton, raison: "arret" }); this.change({ etat: "arrete", mode: "libre", debut: null, joueurs: [] }); },
  commande(m) { this.dire({ t: "console", lignes: ["> " + m.texte, "[12:00:00 INFO]: There are 1 of a max of 20 players online: " + this.pseudo] }); },
  creationInfos() { this.mondes = [{ id: "a1", jeu: "minecraft", nom: "Le monde de Lina", version: "26.1", date: T - 24 * HEURE, taille: 412e6 }]; this.change({});
    return { versions: ["26.3", "26.2"], conseillee: "26.3", ids: this.serveurs.map((s) => s.id), domaines: ["potes.dedyn.io"], pseudo: this.pseudo, modesFun: true, modpacks: true, pvp: true, mondePlat: true }; },
  creer(m) { this.creer(m.serveur); },
  inviter: (m, s) => ({ code: s.code, motDePasse: s.jeu === "palworld" ? "potes42" : null }),
  reglagesLire(m, s) { return s.jeu === "palworld" ? { valeurs: { ...DEFAUTS_PAL, ...this.choix }, defauts: DEFAUTS_PAL, redemarrage: [], enDirect: false, arretVide: true, retours: 7 }
    : { valeurs: { ...reglagesNeufs(), ...this.choix }, logo: null, redemarrage: [], bedrock: true, bedrockAttend: false, enDirect: true, plugins: [], bedrockFige: false, arretVide: true, retours: 7 }; },
  reglagesChanger(m) { Object.assign(this.choix, m.valeurs); return { enMarche: this.etat.mode === "moi", redemarrage: [] }; },
  sauvegardesLire: () => ({ liste: [0, 1, 26, 50].map((h, i) => ({ id: "g:" + (9 - i), date: T - h * HEURE, par: i % 2 ? "Lina" : "Tom", actuelle: !i, cloud: true, sorte: "auto" })), taillePc: 734003200, cloudMuet: false, retours: 7 }),
  joueursLire: joueurs, joueurGerer: joueurs, droitsLire: droits, droitsChanger: droits,
  modsLire: () => ({ admin: true, logiciel: "paper", minecraft: "26.3", chargeur: null, mods: [{ projet: "9eGKb6K1", version: "x", numero: "2.6", titre: "Simple Voice Chat", joueurs: "option", serveur: true, demande: true, besoins: [] }], fichiers: [], geres: [], pack: 0,
    attente: false, versions: { paper: ["26.3"], fabric: ["26.3"], neoforge: ["26.3"] } }),
  consolesLire: () => ({ impossible: null, installees: false }), consolesOuvrir: rien,
  compteLire: () => ({ phrase: PHRASE, mcp: SITE.replace("-web", "-agents") + "/mcp", exemples: [], agents: [] }), phraseMontrer: () => ({ phrase: PHRASE + "@" + SOUS }),
  adminsLire() { return { admins: [{ id: "A1", nom: this.nom, ici: true, vu: T }] }; },
  async ticketAppareil() { return { ticket: await this.ticket() }; },
  placeLire() { return place(this); },
  stockageLire() { return { cloudflare: { mondes: 1.3e9, envois: 400, lectures: 9000, appels: 800 }, serveurs: { jours: 7, choix: [3, 7, 14, 30], serveurs: this.serveurs.map((s) => ({ id: s.id, nom: s.nom, monde: 4e8, versions: { 3: 1e8, 7: 2e8 } })) } }; },
  codeAjouter(m) {
    const s = this.invitations.find((x) => x.code === m.code.replace(/@.*/, ""));
    if (!s) throw new Error("Ce code ne correspond à aucun serveur. Vérifie-le auprès de l’admin.");
    this.serveurs.push(s); this.bonjour(); return { serveur: s.id };
  },
  pseudo(m) { this.pseudo = m.texte; this.bonjour(); },
  ouvrirIci: rien, arretVide: rien, bedrock: () => ({ enMarche: false, pret: true }), retours: rien, distance: rien, laisserTourner: rien, passer() { this.change({ passage: { moi: true } }); }, annulerPassage() { this.change({ passage: null }); },
};

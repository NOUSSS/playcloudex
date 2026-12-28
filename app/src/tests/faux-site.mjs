// Faux site pour banc-page-site.mjs : sert les pages de site/worker.js et de fausses routes /api/ tenues en mémoire.
// Un id qui commence par « pal » est un monde Palworld, par « pvp » un serveur PvP (« pvp-neuf » : aucun
// combat, « pvp-ancien » : genre pas encore noté), « absent » un serveur qui n'existe pas.
// Usage : const { serveur, etat } = fauxSite("<dépôt>"); serveur.listen(port, "127.0.0.1");
import http from "node:http";
import fs from "node:fs";
import path from "node:path";
import { pathToFileURL } from "node:url";

const PNG = Buffer.from("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==", "base64");
const uuid = (i) => "00000000-0000-4000-8000-" + String(i).padStart(12, "0");
const NOMS = ["Tom", "Kenzo", "Mae", "Lina", "Wwwwwwwwwwwwwwww", ".BedrockJoueur", "Sami", "Noa", "Ilyes", "Jade", "Leo", "Zoe"];
const PALS = ["SheepBall", "PinkCat", "ChickenPal", "Anubis", "JetDragon"];

export function fauxSite(depot) {
  // Les heures ne bougent pas pendant un essai : la page écrit « il y a 10 min », qui ne doit pas
  // changer entre deux lectures sans que l'essai l'ait voulu.
  const T0 = Date.now();
  // Ce que les essais changent : etat.echecs["/api/carte"] = 2 fait échouer les 2 prochains appels (502).
  const etat = {
    generation: 5, echecs: {}, enJeu: ["Tom", "Kenzo"], palIllisible: false,
    adresses: { java: "survie.exemple.fr", bedrock: "survie.wdn.gg" },
    serveurs: [
      { id: "creatif", nom: "Créatif", jeu: "minecraft", hebergeur: null, majMonde: T0 - 50 * 3600e3 },
      { id: "survie", nom: "Survie des potes du lycée", jeu: "minecraft", majMonde: T0 - 6e4,
        hebergeur: { pseudo: "Tom", etat: "enligne", muet: false, joueurs: NOMS.slice(0, 10) } },
      { id: "pal", nom: "Palpagos", jeu: "palworld", majMonde: T0 - 6 * 60e3,
        hebergeur: { pseudo: "Kenzo", etat: "demarrage", muet: false, joueurs: [] } },
      { id: "neuf", nom: "Tout neuf", jeu: "minecraft", hebergeur: null, majMonde: null },
    ],
    reperes: [{ id: "r1", nom: "Maison de Tom au bord du grand lac gelé", type: "maison", dim: "overworld", x: 120, y: 64, z: -340 }],
  };
  const vu = (i) => T0 - (i + 1) * 3600e3 - 600e3;
  const joueursMc = () => ({ generation: etat.generation, jeu: "minecraft", monde: { version: "26.2", jour: 64 },
    joueurs: NOMS.map((nom, i) => ({ uuid: uuid(i + 1), nom, bedrock: nom.startsWith("."), secondes: 90000 - i * 5000, morts: i, creatures: 1234 * (12 - i), km: 100 - i,
      blocsMines: 50000 - i * 100, dragon: i === 0 ? 1 : 0, joueursTues: 0, derniere: vu(i) })) });
  const joueursPal = () => (etat.palIllisible ? { generation: etat.generation, joueurs: [], erreur: "lecture" } : {
    generation: etat.generation, jeu: "palworld", jour: 12, pals: { total: 240, especes: PALS },
    joueurs: ["Jean Michel", "Maé", "Tom"].map((nom, i) => ({ uid: String(i + 1).repeat(32), nom, niveau: 40 - i, position: { x: 100 + i * 40, y: -200 }, derniere: vu(i),
      plateforme: i ? "Steam" : "PS5", pals: 80, captures: 300, paldex: PALS, capturesParEspece: { SheepBall: 12 }, boss: 3, bossTours: 2, technologies: 50, zones: 10,
      effigies: 5, donjons: 2, peche: 1, fabrique: 9, guilde: "g1", meilleurs: [{ espece: "Anubis", niveau: 45 }] })),
    guildes: [{ id: "g1", nom: "Les potes", niveauBase: 12, bases: 2 }], bases: [{ nom: null, position: { x: 100, y: -200 }, guilde: "g1", objets: 420 }] });
  // Comme semaine.js : les gains de chacun, sept jours, et ce qui est à retenir.
  const semaine = (pal) => {
    const jour = (n) => new Date(T0 - 4 * 3600e3 - n * 864e5).toISOString().slice(0, 10), qui = pal ? [1, 2].map((i) => String(i).repeat(32)) : [2, 1, 4, 7].map(uuid);
    const gains = (k) => Object.fromEntries(qui.map((u, i) => [u, pal ? { especes: 3 - i, captures: 40 * k, boss: 2, niveau: k, fabrique: 90 } : { secondes: (4 - i) * 9000 * k, creatures: 300 * k + i, blocsMines: 2000 * k, km: 12.4 * k, morts: i }]));
    return { recap: recap(pal).mois, jour: jour(0), depuis: jour(20), semaine: gains(1), mois: gains(3),
      jours: [6, 5, 4, 3, 2, 1, 0].map((n) => ({ jour: jour(n), qui: Object.fromEntries(qui.slice(0, n % 5).map((u, i) => [u, pal ? null : 3600 * (i + n)])) })),
      faits: pal ? [{ u: qui[0], t: "record", c: "captures", n: 41, jour: jour(1), quoi: "Anubis" }, { u: qui[1], t: "niveau", n: 39, jour: jour(2) }]
        : [{ u: qui[2], t: "premier", n: 1, jour: jour(2), quoi: "wither" }, { u: qui[0], t: "record", c: "blocs", n: 6480, jour: jour(1), quoi: "netherrack" }, { u: qui[3], t: "morts", n: 9, jour: jour(1), quoi: "player", dont: 6 }] };
  };
  // Comme recap.js : le mois raconté.
  const recap = (pal) => {
    const mois = new Date(T0 - 4 * 3600e3).toISOString().slice(0, 7), qui = pal ? [1, 2, 3].map((i) => String(i).repeat(32)) : NOMS.map((_, i) => uuid(i + 1)), jour = (n) => mois + "-" + String(n).padStart(2, "0");
    const titres = pal ? [["filet", 640], ["marteau", 12], ["hamecon", 118]] : [["pilier", 172800], ["taupe", 64800], ["faucheuse", 20950], ["cible", 52], ["architecte", 17300], ["fusee", 398], ["eponge", 3835], ["fantome", 761]];
    const jours = Object.fromEntries([2, 5, 6, 9, 12, 13, 19].map((n) => [jour(n), n * 3600])), un = (u, i) => ({ secondes: 172800 - i * 9000, jour: [jour(19), 27600 - i * 600], pote: [qui[i ? 0 : 1], 14], titre: titres[i] || null,
      ...(pal ? { captures: 640 - i * 90, especes: 40 - i, boss: 12 - i, pal: ["PinkCat", 52] } : { blocs: 64800 - i * 900, poses: 900, creatures: 20950 - i, km: 398 - i, morts: i, bloc: ["netherrack", 40000 - i], creature: ["enderman", 19860 - i], tueur: i ? ["player", 19] : null }) });
    const groupe = { secondes: 237600, duo: [qui[0], qui[1], 14], unite: "jours", ...(pal ? { captures: 1266, especes: PALS, boss: 31, tours: 2, peche: 118, pal: ["PinkCat", 87, qui[2], 52], chasseur: [qui[1], 12] }
      : { blocs: 149820, poses: 38150, creatures: 41680, km: 1676, morts: 131, bloc: ["netherrack", 96300], creature: ["enderman", 31200, qui[2], 19860], mort: [qui[3], 52, "player", 19] }) };
    return { mois, jusqua: jour(19), jours, groupe, joueurs: Object.fromEntries(qui.map((u, i) => [u, un(u, i)])) };
  };
  const palFiche = (p) => ({ espece: p, niveau: 50, surnom: null, genre: "m", etoiles: 4, alpha: true, place: 0, confiance: 5,
    stats: { pv: 12345, attaque: 1234, defense: 1099, travail: 170 }, ames: { pv: 20, attaque: 20, defense: 20, travail: 20 },
    passifs: [{ id: "a", nom: "Légende", rang: 4, effet: "Attaque +20 %" }, { id: "b", nom: "Musclé", rang: 2, effet: "Efficacité au travail +30 %" }],
    attaques: [{ id: "x", nom: "Colère du dragon ancestral", element: 8, puissance: 150 }], travail: [[4, 4], [11, 2]] });
  const fichePal = () => ({ equipe: PALS.map((p, i) => ({ ...palFiche(p), place: i })), meilleurs: [palFiche("Anubis")],
    inventaire: { armure: { objets: [] }, armes: { objets: [] }, nourriture: { places: 5, objets: [] }, placesAccessoires: 2, placesArmes: 4, argent: 123456, importants: 3,
      sac: { places: 42, objets: Array.from({ length: 42 }, (_, i) => ({ s: i, n: 100 + i, id: "Wood", nom: "Lingot de métal raffiné au nom très long " + i, rarete: i % 5 })) } },
    statuts: [["Vie", 10, 2], ["Endurance", 5, 0]] });
  const ficheMc = () => ({ dimension: "overworld", mode: 0, pos: [120, 64, -340], vie: 17, faim: 14, niveau: 23, xp: 0.6, selection: 0,
    equipement: { head: { id: "diamond_helmet", n: 1, ench: [["protection", 4]] } },
    inventaire: Array.from({ length: 36 }, (_, i) => ({ slot: i, id: "diamond_sword", n: 1 + (i % 3), nom: i % 2 ? "L’épée légendaire de la bande des potes" : null,
      ench: [["sharpness", 5], ["unbreaking", 3]], degats: 100 })) });
  const joueursPvp = (neuf) => {
    const c = (i, plus) => ({ q: T0 - (i + 1) * 36e5, m: i % 3 ? "sumo" : "nodebuff", c: i ? "ponton" : "carteinconnue", t: 65, g: i % 2, ...(i % 3 ? { s: i % 2 ? [1, 3] : [3, 1], elo: 12 } : {}),
      e: [0, 1].map((k) => [{ u: uuid(k + 1), n: NOMS[k], coups: 40, combo: 5, crit: 3, pv: k ? 0 : 7, soins: 10, reussis: 8 }]), ...plus });
    const autre = (k) => ({ u: uuid(k + 1), n: NOMS[k], coups: 9, combo: 2, crit: 1, pv: 0 });
    const combats = neuf ? [] : Array.from({ length: 12 }, (_, i) => c(i, i === 3 ? { g: 0, chacun: true, e: [[autre(4)], [autre(0), autre(1), autre(2), autre(3)]] } : i === 6 ? { g: null }
      : i === 1 ? { e: [0, 4].map((k) => [0, 1, 2, 3].map((n) => autre(k + n))) } : {}));
    return { generation: etat.generation, jeu: "minecraft", genre: "pvp", monde: { jour: null, version: "1.8.8" },
      pvp: { total: combats.length, parMode: neuf ? {} : { sumo: 8, nodebuff: 4 }, combats },
      joueurs: neuf ? [] : NOMS.slice(0, 6).map((nom, i) => ({ uuid: uuid(i + 1), nom, derniere: vu(i), combo: 5, elo: [1010, 1064, 1031, 990, 1000, 1000][i], classes: i > 3 ? 0 : 5, faces: i < 2 ? { [uuid(2 - i)]: [3, 2] } : {},
        modes: i === 5 ? {} : { sumo: { v: 9 - i, d: i, tues: 9, meilleure: 4, elo: 1100 - i * 30, classes: i === 4 ? 0 : 3 } } })) };
  };
  const json = (res, o, statut = 200) => { res.writeHead(statut, { "content-type": "application/json" }); res.end(JSON.stringify(o)); };
  // Les pages viennent du vrai worker.js, avec leur règle de sécurité : un script ou un geste qu'elle refuse se voit ici.
  const site = import("data:text/javascript;base64," + Buffer.from(fs.readFileSync(depot + "/site/worker.js", "utf8")
    .replace(/import (\w+) from "\.\/([^"]+)";/g, (_, n, f) => "const " + n + " = " + (f.endsWith(".html") ? JSON.stringify(fs.readFileSync(depot + "/site/" + f, "utf8")) : '""') + ";")
    .replace('"./pack.js"', JSON.stringify(pathToFileURL(path.resolve(depot, "site/pack.js")).href))).toString("base64"));
  const env = { SITE: "cloudex-web.exemple.workers.dev", JEU: { fetch: async () => new Response("{}", { status: 503 }) } };

  const serveur = http.createServer(async (req, res) => {
    const u = new URL(req.url, "http://localhost");
    const id = u.searchParams.get("id") || "";
    const pal = id.startsWith("pal"), pvp = id.startsWith("pvp");
    if (etat.echecs[u.pathname] > 0) { etat.echecs[u.pathname]--; return json(res, { erreur: "serveurs" }, 502); }
    if (u.pathname === "/api/serveur") {
      if (id === "absent") return json(res, { erreur: "absent" }, 404);
      return json(res, { id, nom: pal ? "Palpagos des potes" : "Survie des potes du lycée", jeu: pal ? "palworld" : "minecraft", genre: pvp && id !== "pvp-ancien" ? "pvp" : undefined,
        maintenant: T0, generation: etat.generation, majMonde: T0 - 6e5, parQui: "Tom", majPersonnages: 0,
        hebergeur: { pseudo: "Tom", depuis: T0 - 4e6, etat: "enligne", joueurs: pal ? ["Tom"] : etat.enJeu, passage: null }, reserve: null,
        generations: Array.from({ length: 12 }, (_, i) => ({ generation: etat.generation - i, date: T0 - 6e5 - i * 5e6, par: i % 2 ? "Tom" : "Kenzo" })) });
    }
    if (u.pathname === "/api/compte") return json(res, { relie: false });
    // etat.adresses à null : ce visiteur n'est pas reconnu, il lui faut le code.
    if (u.pathname === "/api/adresses") {
      let c = ""; for await (const x of req) c += x;
      c = JSON.parse(c);
      if (c.code !== undefined && c.code !== "ABCD-EFGH-JKMN") return json(res, { ok: false, erreur: "code" }, 403);
      const a = c.id.startsWith("pal") ? { palworld: "pal.exemple.fr:19201" } : etat.adresses || (c.code ? { java: "survie.exemple.fr" } : null);
      return json(res, a ? { ok: true, adresses: a } : { ok: false, erreur: "code" });
    }
    // etat.essai : { pseudo, quand } d'un joueur refusé.
    if (u.pathname === "/api/cestmoi") {
      let c = ""; for await (const x of req) c += x;
      c = JSON.parse(c);
      if (c.pseudo === undefined) return json(res, { ok: true, essais: etat.essai ? [etat.essai] : [] });
      const bon = !!etat.essai && c.pseudo === etat.essai.pseudo && c.quand === etat.essai.quand;
      if (bon) etat.essai = null;
      return json(res, bon ? { ok: true } : { ok: false, erreur: "essai" }, bon ? 200 : 409);
    }
    if (u.pathname === "/api/serveurs") return json(res, { maintenant: T0, serveurs: etat.serveurs });
    if (u.pathname === "/api/joueurs") return json(res, pal ? joueursPal() : pvp ? joueursPvp(id === "pvp-neuf") : joueursMc());
    if (u.pathname === "/api/semaine") return json(res, semaine(pal));
    if (u.pathname === "/api/recap") return json(res, recap(pal));
    if (u.pathname === "/api/morts") return json(res, { generation: etat.generation, depuis: T0 - 20 * 864e5, morts: pal ? [] : [{ uuid: uuid(2), n: 1, quand: T0 - 96e5, par: { creeper: 1 }, pos: [10, 64, 20], dim: "overworld" },
      { uuid: uuid(7), n: 4, quand: T0 - 80e6, par: { player: 3 }, tueur: uuid(1) }] });
    if (u.pathname === "/api/joueur") return json(res, pal ? fichePal() : ficheMc());
    if (u.pathname === "/api/progres") return json(res, { joueurs: NOMS.map((_, i) => ({ uuid: uuid(i + 1),
      faits: [["story/root", 1], ["story/mine_stone", 1700000000000 + i], ["nether/root", 5], ["husbandry/plant_seed", 1700000000000]] })) });
    if (u.pathname === "/api/carte") return json(res, { regions: { overworld: [[0, 0, "0123456789abcdef"], [-1, -1, "0123456789abcdee"]], the_nether: [], the_end: [] }, spawn: [0, 64, 0],
      joueurs: NOMS.map((_, i) => ({ uuid: uuid(i + 1), pos: [i * 30, 64, i * -20], dim: "overworld", lit: { dim: "overworld", pos: [5, 64, 5] } })), reperes: etat.reperes });
    if (u.pathname === "/api/reperes/droit") return json(res, { reconnu: false });
    if (u.pathname.startsWith("/api/")) { res.writeHead(200, { "content-type": "image/png" }); return res.end(PNG); }
    const r = await (await site).default.fetch(new Request("https://" + req.headers.host + u.pathname, { headers: { cookie: req.headers.cookie || "", "cache-control": req.headers["cache-control"] || "" } }), env);
    // Le banc de l'interface la montre dans un cadre.
    res.writeHead(r.status, { "content-type": r.headers.get("content-type") || "text/plain", ...(u.pathname.startsWith("/m/") ? { "cache-control": r.headers.get("cache-control") } : {}), "content-security-policy": (r.headers.get("content-security-policy") || "").replace(/; frame-ancestors [^;]*/, "") });
    res.end(await r.text());
  });
  return { serveur, etat, uuid };
}

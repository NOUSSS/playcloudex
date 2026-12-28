// Worker « cloudex-serveurs » : le cerveau des serveurs partagés.
//
// - Un Durable Object par serveur (« salon ») : qui héberge (verrou avec bail), passage de main, génération courante du
//   monde. Seul celui qui tient le verrou en publie une.
// - R2 : fichiers par contenu (<salon>/objets/<sha256>, en gzip), manifestes du monde (<salon>/mondes/<génération>.json) et
//   de l'appli (appli/<version>.json), registre des serveurs (registre/serveurs.json).
// - Adresse <sous-domaine>.<domaine> : le Worker en tient le DNS (secret CF_DNS, ou un domaine relié depuis l'appli). Elle
//   vise la box de l'hôte.
// - Un serveur supprimé passe dans registre.supprimes : rien n'est effacé, /admin/restaurer le remet tel quel.
// - Qui peut entrer : le plugin de l'hôte demande, pour chaque connexion Java, si ce pseudo peut entrer depuis cette IP
//   (/direct/entree). Jamais vu : il entre et se lie à cette IP. Connu : seulement depuis une IP où il a déjà joué, ou où une
//   appli avec le code a été vue (/acces/jeton). Robots (IP nue) : refusés. Bedrock : l'appli qui héberge les note
//   (/acces/demande).
// - La page publique d'un serveur lit /public/serveur et /public/joueurs, sans clé (voir « vue publique »).
//
// - Permissions : ce que chacun peut faire d'un serveur (voir DROITS), choisi par l'admin (/admin/droits).
//
// Accès : X-Code (code d'un serveur) n'ouvre que ce serveur, plus la lecture de l'appli. X-Admin ouvre tout.
// X-Cle (ancienne clé partagée) ouvre encore les ANCIENS_SALONS : retirer le secret CLE du Worker la
// désactive.

import { lireMondePalworld, especeDe } from "./palworld.js";
import carteWasm from "./carte.wasm";
import { appliquer, difference, DIFFERENCE_OUVERTE } from "./regions.js";
import { comparerRegions, ligne } from "./blocs.js";
import { jourPlus, resumeSemaine, sansJoueurs, sansDepart, etatFinal } from "./semaine.js";
import { recapDuMois } from "./recap.js";
import { canalPc, routesCompte, lireCompte, lireInvitation, noterAdmin, noterPc, lireAdmins, CompteSite, LienJeu, json, hex as hexDe } from "./canal.js";
import { gzipSync, gunzipSync, deflateRawSync, crc32, constants as ZLIB } from "node:zlib";
import { createHash } from "node:crypto";
// Connexion directe : le Worker vérifie lui-même que le Minecraft de l'hôte répond avant d'y envoyer les joueurs.
import { connect } from "cloudflare:sockets";

const BAIL = 3 * 60 * 1000;        // sans signal de l'hébergeur pendant 3 min : verrou libéré
const RESERVE = 5 * 60 * 1000;     // après un passage de main, la place est gardée 5 min au repreneur
const HOTE_MUET = 60 * 1000;       // hébergeur sans signal depuis 1 min (il en donne toutes les 20 s) : « ne répond plus »
const RAISONS_ARRET = ["arret", "passage", "vide", "extinction", "session", "plantage"];   // pourquoi l'hôte a rendu sa place
const SERVEUR_LANCE = ["demarrage", "enligne", "arret", "envoi"];   // états où le monde de l'hébergeur a pu changer
const ETATS_HEBERGEMENT = ["demarrage", "enligne", "arret"];        // jamais ceux d'un entretien, qui prépare et envoie seulement
const CANDIDAT_MUET = 60 * 1000;  // repreneur dont l'appli donne des nouvelles (battement) : sans elles pendant 1 min, il a disparu
// Opérateur de la connexion (numéro d'AS) : l'appli montre à l'hôte les réglages de sa box.
const FAI = { 12322: "free", 3215: "orange", 15557: "sfr", 21502: "sfr", 5410: "bouygues", 51207: "free-mobile" };
const PORT_PC = 25005;               // Paper sur le PC de l'hôte (Creation.PortLocal), joint tel quel en IPv6
const DUREE_ESSAI = 60 * 60 * 1000; // essai de la box avant d'héberger (/direct/essai) : compte une heure
const REGLAGES_OUVERTS = 5 * 60 * 1000; // réglages ouverts quelque part : l'hôte signale toutes les 2 s pendant 5 min
const DEMANDE_REGLAGES = 60 * 1000;  // un changement de réglages sans réponse de l'hôte ne bloque plus les suivants
const CONNUS_MAX = 200;            // pseudos vus en jeu gardés par serveur
// Qui peut entrer (voir en tête).
const ACCES_APPLI = 7 * 24 * 3600 * 1000;    // une appli vue sur une connexion lui ouvre la porte 7 jours
const ACCES_DEMANDE = 24 * 3600 * 1000;      // un essai refusé reste 24 h dans les applis
const ACCES_VENU = 30 * 60 * 1000;           // un essai refusé s'ouvre d'un clic pendant 30 min
const ACCES_REFUS_IP = 30 * 24 * 3600 * 1000; // la connexion d'un banni reste fermée 30 jours après son dernier essai
const AVIS_LU = 10 * 60 * 1000;              // avertissement lu : le temps de se reconnecter quand même
const ACCES_OUBLI = 60 * 1000;               // après un changement de code : le temps que l'ancien soit refusé partout (cache du registre)
const ACCES_IPS = 8;                         // connexions gardées par joueur
const ACCES_JOUEURS_MAX = 300;
const ACCES_PREVENUS_MAX = 200, ACCES_IPS_MAX = 500;   // avertissements et connexions retenus, les plus récents
const ACCES_PASSAGE = 24 * 3600 * 1000;      // venu moins longtemps que ça, seul : il cède sa place quand la liste est pleine
const ACCES_NOUVEAUX_PAR_IP = 10;            // nouveaux pseudos qui entrent seuls depuis une même IP, par jour
const ACCES_PROVISOIRES = 50;                 // entrés avant que la liste soit faite
const ACCES_ESSAIS = 10;                     // derniers refus montrés dans la page Joueurs
const ACCES_MEME = 30 * 24 * 3600 * 1000;    // un pseudo neuf sur la connexion d'un joueur vu depuis moins que ça : peut-être lui
// Java : lettres sans accent, chiffres, « _ » ; Bedrock (Floodgate) : un point, puis des lettres de toute langue.
const PSEUDO_ACCES = /^(?:[A-Za-z0-9_]{1,16}|\.[\p{L}\p{M}\p{N}_]{1,16})$/u;
// Salons d'avant les codes d'accès, les seuls que l'ancienne clé partagée (X-Cle) ouvre encore.
const ANCIENS_SALONS = ["principal", "test", "appli"];
// Versions du monde gardées pour revenir en arrière, par serveur (« retours » au registre) : 0, aucune ; 1, les 6 dernières
// heures de jeu ; 7 ou 30, aussi la dernière de chacun de ces jours.
const RETOURS = [0, 1, 7, 30], RETOURS_OFFICE = 1;
const ENVOIS_HEURE = 30;           // générations publiées par heure de jeu : leurs numéros comptent le temps joué
const GARDER_DERNIERES = 3;        // gardées quoi qu'il arrive : « Réparer » s'en sert
const GARDER_RECENTES = 10 * 60 * 1000;   // + celles-ci : une appli en télécharge peut-être une
const ELAGUER_TOUTES = 10;         // générations publiées entre deux ménages pendant une partie
const GARDER_APPLI = 5;            // versions de l'appli gardées
const REGISTRE = "registre/serveurs.json";
const PLACE = "registre/stockage.json";   // la place de chaque serveur, comptée par le ménage
const RESERVES = ["appli", "registre"];   // préfixes R2 qui ne sont pas des serveurs
const ALPHABET = "23456789ABCDEFGHJKMNPQRSTUVWXYZ";   // ni 0/O ni 1/I/L : rien à confondre
// Réglages de l'installation, posés par deployer.ps1 d'après reglages.json. Sans DOMAINE (celui des adresses
// de jeu) ni ZONE_DNS, les serveurs n'ont pas d'adresse à eux (erreur « jeton-dns »).
let DOMAINE = "", ZONE_DNS = "", SITE = "", VERSION = "";
function lireReglages(env) {
  DOMAINE = String(env.DOMAINE || "").toLowerCase().replace(/^\.+|\.+$/g, "");
  ZONE_DNS = String(env.ZONE_DNS || "");
  SITE = String(env.SITE || "").replace(/\/+$/, "");
  VERSION = String(env.VERSION || "");
}
// Permissions d'un serveur, et ce que chacun peut tant que l'admin n'a rien choisi. Une personne est son compte (X-Compte,
// empreinte de sa phrase) : l'identifiant de son PC se lit dans /etat, il ne prouve rien. Sans compte, ou jamais vue :
// les permissions de tout le monde. L'admin a toujours tout. « console » ne se vérifie que dans l'appli.
const DROITS = { heberger: true, reglages: true, sauvegardes: true, joueurs: true, console: true, mods: false, inviter: false,
  ia: false };   // les agents IA (MCP) : un seul choix, dans « tous ». L'agent de l'admin lit sans lui (/ia).
// Un serveur neuf ne laisse aux potes que « héberger » : l'admin ouvre le reste. Ceux d'avant gardent DROITS.
const DROITS_NEUF = Object.fromEntries(Object.keys(DROITS).map((k) => [k, k === "heberger"]));
const PANNE_COURTE = 60 * 60 * 1000;   // retirer la permission ne coupe pas une partie en cours
// Ce pour quoi une appli prend la place (/prendre) : la permission qu'il faut, null si c'est l'entretien du serveur.
const POUR = { heberger: "heberger", reglages: "reglages", sauvegardes: "sauvegardes", mods: "mods", joueurs: "joueurs", plugins: null, rattrapage: null, reparation: null };
const PERSONNES_MAX = 200;
// Offre gratuite de Cloudflare : 10 ms de calcul par requête dans un Worker, 30 s dans un Durable Object, et
// 1 000 appels à R2 dans les deux. Une installation guidée (liaison CALCUL_A_PART) confie donc ce qui
// décompresse, vérifie ou dessine à des Coordinateur à part (« calcul:<sorte>:<salon> »), jamais celui du
// serveur, qu'ils feraient attendre. Le Worker garde pour lui les chemins /admin/….
const CALCUL = "/admin/calcul";
function calculer(env, sorte, salon, req) {
  const url = new URL(req.url), entetes = new Headers(req.headers);
  entetes.set("x-salon", salon);
  return env.COORD.get(env.COORD.idFromName("calcul:" + sorte + ":" + salon))
    .fetch(new Request(url.origin + CALCUL + url.pathname + url.search, { method: req.method, headers: entetes, body: req.method === "GET" ? null : req.body, duplex: "half" }));
}
const dnsPret = (env) => !!(env.CF_DNS && DOMAINE && ZONE_DNS);
const SOUS_DOMAINES_GARDES = ["www", "mail", "smtp", "ftp", "api", "admin", "minecraft", "bedrock", "send", "relais"];
const SHA_VIDE = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";   // sha256 d'un fichier vide
// Tailles décompressées, au plus. Une région pleine fait 9,5 Mo, un Level.sav 3 Mo.
const OBJET_MAX = 48 * 1024 * 1024, NBT_MAX = 16 * 1024 * 1024, JSON_MAX = 8 * 1024 * 1024;
const NBT_VALEURS = 1e6;           // valeurs lues dans un fichier NBT
const GZIP_VIDE = new Uint8Array([0x1f, 0x8b, 8, 0, 0, 0, 0, 0, 0, 0x0b, 3, 0, 0, 0, 0, 0, 0, 0, 0, 0]);

// Comparaison à temps constant d'une clé reçue avec un secret (sur les empreintes : même longueur).
async function cleEgale(recue, secret) {
  if (!secret || typeof recue !== "string" || !recue) return false;
  const enc = new TextEncoder();
  const [a, b] = await Promise.all([recue, secret].map((t) => crypto.subtle.digest("SHA-256", enc.encode(t))));
  return crypto.subtle.timingSafeEqual(a, b);
}

// La clé d'admin : ADMIN (deployer.ps1), ou une par PC, ADMIN_<…> (installation guidée, Installation.cs).
const CLE_ADMIN = /^ADMIN(_[0-9A-F]{12})?$/;
const empreinteAdmin = (cle) => createHash("sha256").update("admin:" + cle).digest("hex").slice(0, 16);
// Le nom de cette clé, null si aucune.
async function estAdmin(req, env) {
  const recue = req.headers.get("x-admin");
  if (!recue) return null;
  for (const nom of Object.keys(env)) if (CLE_ADMIN.test(nom) && await cleEgale(recue, env[nom])) return nom;
  return null;
}

// Les PC admin d'une installation guidée : leur nom et leur dernier appel, notés une fois par heure au plus.
const adminsNotes = new Map();
async function voirAdmin(req, env, nom) {
  if (nom === "ADMIN" || Date.now() - (adminsNotes.get(nom) || 0) < 3600000) return;
  let pc = "";
  try { pc = decodeURIComponent(req.headers.get("x-pc") || ""); } catch (e) {}
  adminsNotes.set(nom, Date.now());
  await noterAdmin(env, nom.slice(6), pc.replace(/[\p{Cc}\u2028-\u202e\u2066-\u2069]+/gu, " ").trim()).catch(() => adminsNotes.delete(nom));
}
async function adminsConnus(env, moi) {
  const vus = await lireAdmins(env);
  return Object.keys(env).filter((nom) => nom !== "ADMIN" && CLE_ADMIN.test(nom) && env[nom]).map((nom) => nom.slice(6))
    .map((id) => ({ id, nom: null, vu: null, ...vus[id], ici: "ADMIN_" + id === moi })).sort((a, b) => b.ici - a.ici || (b.vu || 0) - (a.vu || 0));
}

function nomSalon(req) {
  const s = (req.headers.get("x-salon") || "principal").toLowerCase().replace(/[^a-z0-9-]/g, "");
  return s || "principal";
}

// Vérifie par lots que les objets existent dans R2 ; renvoie ceux qui manquent.
async function manquants(seau, prefixe, hashes, seuil = 900) {
  // Premier envoi d'un gros monde : 1 000 appels à R2 par requête en offre gratuite ; la liste rend 1 000 objets par appel.
  if (hashes.length > seuil) {
    const la = new Set((await listerTout(seau, prefixe)).map((o) => o.key.slice(prefixe.length)));
    return hashes.filter((h) => !la.has(h));
  }
  const absents = [];
  for (let i = 0; i < hashes.length; i += 50) {
    const lot = hashes.slice(i, i + 50);
    const tetes = await Promise.all(lot.map((h) => seau.head(prefixe + h)));
    lot.forEach((h, k) => { if (!tetes[k]) absents.push(h); });
  }
  return absents;
}

// Même règle que SynchroServeur.AUnMonde de l'appli : un dossier « world » (Minecraft)
// ou le Level.sav d'un monde Palworld.
function aUnMonde(fichiers) {
  return Object.keys(fichiers || {}).some((k) => /^world\//i.test(k) || /^Level\.sav$/i.test(k));
}

function hashesDe(manifeste) {
  return new Set(Object.values((manifeste && manifeste.fichiers) || {}).map((f) => f.h));
}

// Combien de fichiers dont l'objet est parmi ces absents.
const compterFichiers = (fichiers, absents) => Object.values(fichiers).filter((f) => absents.has(f.h)).length;

// Un manifeste ne cite que des chemins relatifs qui restent dans le dossier (ni « .. », ni
// chemin absolu) et des sha256 valides : il est appliqué tel quel sur le PC de chacun. Windows retire le point et l'espace
// à la fin d'un nom : seulement ceux d'un monde déjà publié (« deja », ses fichiers).
function manifesteValide(fichiers, deja) {
  return Object.entries(fichiers).every(([chemin, f]) =>
    chemin.length > 0 && chemin.length <= 400 && !/[:\\]/.test(chemin) &&
    chemin.split("/").every((s) => /[^. ]/.test(s)) && (!/[. ](\/|$)/.test(chemin) || propre(deja, chemin) !== undefined) &&
    f && /^[0-9a-f]{64}$/.test(f.h));
}

// Un manifeste se lit en entier, ici et dans cloudex-mcp : bien au-delà d'un vrai monde, il est refusé.
const MANIFESTE_FICHIERS = 100000, MANIFESTE_MAX = 20 * 1024 * 1024;

// Un gzip, une fois décompressé, a bien ce sha256.
async function gzipConforme(gz, attendu) {
  try {
    const empreinte = new crypto.DigestStream("SHA-256");
    await new Response(gz).body.pipeThrough(new DecompressionStream("gzip")).pipeTo(empreinte);
    return hexDe(await empreinte.digest) === attendu;
  } catch (e) {
    return false;
  }
}

// Version publiée d'un serveur (/publiee, Publiee.cs). Jamais ce que le jeu écrit (monde, fiches, listes,
// réglages de « Gérer ») : ça reviendrait en arrière à chaque lancement.
const clePubliee = (id) => id + "/publiee.json";
const PUBLIEE_MAX = 500;
const nonPubliable = (chemin) => /^world[^/]*\/|^[^/]*\.json$|^server\.properties$|\/(joueurs|players|playerdata|userdata)\/|\.(jsonl|db|sqlite|dat|mca)$/i.test(chemin);

// Vérifie qu'un objet envoyé, une fois décompressé, a bien le sha256 qui lui sert de nom.
async function contenuConforme(seau, cle, attendu) {
  const o = await seau.get(cle);
  return !!o && gzipConforme(o.body, attendu);
}

// ------------------------------------------------------------------ envoi par différence
// Seul ce qui a changé d'une région (.mca) voyage : ses secteurs de 4 Kio (empreintes en POST, secteurs en PUT), ou la différence
// de ses tronçons décompressés (regions.js), moins d'octets et plus de calcul. Le Worker refait le fichier, vérifie son sha256 et
// le range comme un envoi entier. Au moindre refus, l'appli l'envoie entier (Nuage.EnvoyerDifference).
const SECTEUR = 4096;
const EMPREINTE = 8;                        // octets gardés du sha256 de chaque secteur
const DIFFERENCE_MAX = 16 * 1024 * 1024;    // une région pleine fait 9,5 Mo ; au-delà, envoi entier
// Une reconstruction tient 30 à 40 Mo sur 128 : deux à la fois au plus, une seule par tronçons (« seul »). Une de
// plus est refusée tout de suite (429, l'appli réessaie) : workerd coupe une requête qui attend la promesse d'une
// autre. Une place se libère au bout de 2 min si sa requête a été coupée.
const RECONSTRUCTIONS = 2;
const places = new Set();
function prendrePlace(seul) {
  const maintenant = Date.now();
  for (const p of places) if (maintenant - p.depuis > 120000) places.delete(p);
  if (places.size >= RECONSTRUCTIONS || (places.size && (seul || [...places][0].seul))) return null;
  const place = { depuis: maintenant, seul };
  places.add(place);
  return place;
}

// Différences en cours de réception : leurs octets tiennent en mémoire jusqu'au bout. Même délai qu'une place.
const RECEPTIONS_MAX = 48 * 1024 * 1024;
const receptions = new Set();
function recevoir(octets) {
  const maintenant = Date.now();
  let total = octets;
  for (const r of receptions) if (maintenant - r.depuis > 120000) receptions.delete(r); else total += r.octets;
  if (total > RECEPTIONS_MAX && receptions.size) return null;
  const reception = { depuis: maintenant, octets };
  receptions.add(reception);
  return reception;
}

// Empreintes des secteurs des dernières régions vues : l'envoi suivant (2 min plus tard) compare sans relire
// R2. 20 Ko par région ; perdues avec l'instance, elles se recalculent.
const EMPREINTES_GARDEES = 150;
const empreintesConnues = new Map();   // salon/sha256 -> Uint8Array
function noterEmpreintes(cle, e) {
  empreintesConnues.delete(cle);
  empreintesConnues.set(cle, e);
  while (empreintesConnues.size > EMPREINTES_GARDEES) empreintesConnues.delete(empreintesConnues.keys().next().value);
}

function empreintesSecteurs(octets) {
  const n = Math.ceil(octets.length / SECTEUR), e = new Uint8Array(n * EMPREINTE);
  for (let i = 0; i < n; i++)
    e.set(createHash("sha256").update(octets.subarray(i * SECTEUR, Math.min(octets.length, (i + 1) * SECTEUR))).digest().subarray(0, EMPREINTE), i * EMPREINTE);
  return e;
}

// Lit un flux en entier, sans jamais dépasser « max » octets.
async function lireBorne(flux, max) {
  const morceaux = [];
  let total = 0;
  if (flux) {
    const lecteur = flux.getReader();
    for (;;) {
      const { done, value } = await lecteur.read();
      if (done) break;
      total += value.length;
      if (total > max) { await lecteur.cancel(); throw new Error("trop long"); }
      morceaux.push(value);
    }
  }
  const tout = new Uint8Array(total);
  let p = 0;
  for (const m of morceaux) { tout.set(m, p); p += m.length; }
  return tout;
}

// Les tronçons d'une région sont-ils tous compressés (gzip ou zlib) ? Pas si le serveur est réglé sur « none » ou « lz4 ».
function tronconsCompresses(f) {
  const d = new DataView(f.buffer, f.byteOffset, f.byteLength);
  for (let i = 0; i < SECTEUR; i += 4) {
    const ou = (d.getUint32(i) >>> 8) * SECTEUR;
    if (ou && (ou + 5 > f.length || ![1, 2].includes(f[ou + 4] & 0x7f))) return false;
  }
  return true;
}

// Gzip d'une région : zlib chercherait en vain des répétitions dans des tronçons déjà compressés. Ils partent tels
// quels, seuls les zéros qui finissent leurs secteurs sont réduits, par des bouts de flux tout prêts. Pas les petites :
// leurs tronçons à moitié générés se ressemblent, et zlib y va vite.
const REGION_PLEINE = 4 * 1024 * 1024;
const zerosReduits = new Map();   // nombre de zéros -> deflate, terminé sur un octet entier
function gzipRegion(f) {
  if (f.length < REGION_PLEINE || !tronconsCompresses(f)) return gzipSync(f, { level: 1 });
  const morceaux = [new Uint8Array([0x1f, 0x8b, 8, 0, 0, 0, 0, 0, 4, 0xff])];
  let debut = 0;
  const brut = (fin) => {
    for (; debut < fin; debut += 65535) {
      const n = Math.min(65535, fin - debut);
      morceaux.push(new Uint8Array([0, n & 255, n >> 8, ~n & 255, (~n >> 8) & 255]), f.subarray(debut, debut + n));
    }
  };
  for (let s = 0; s < f.length; s += SECTEUR) {
    const fin = Math.min(f.length, s + SECTEUR);
    let plein = fin;
    while (plein > s && !f[plein - 1]) plein--;
    const n = (fin - plein) & ~31;   // peu de longueurs différentes : 128
    if (n < 64) continue;
    brut(fin - n);
    if (!zerosReduits.has(n)) zerosReduits.set(n, deflateRawSync(new Uint8Array(n), { level: 1, finishFlush: ZLIB.Z_SYNC_FLUSH }));
    morceaux.push(zerosReduits.get(n));
    debut = fin;
  }
  brut(f.length);
  const queue = new DataView(new ArrayBuffer(13));
  queue.setUint32(0, 0x010000ff);   // dernier bloc, vide : 01 00 00 ff ff
  queue.setUint8(4, 0xff);
  queue.setUint32(5, crc32(f), true);
  queue.setUint32(9, f.length, true);
  morceaux.push(new Uint8Array(queue.buffer));
  const gz = new Uint8Array(morceaux.reduce((t, m) => t + m.length, 0));
  let p = 0;
  for (const m of morceaux) { gz.set(m, p); p += m.length; }
  return gz;
}

// Rend tout de suite la mémoire d'un gros tampon qui ne sert plus. Le ramasse-miettes attend, et deux régions à la fois
// peuvent dépasser les 128 Mo du Worker. Jamais un petit tampon de Node : il partage sa mémoire avec d'autres.
const liberer = (octets) => { octets.buffer.transfer(0); };

// Ce gzip, relu d'un coup (gzipConforme le ferait par morceaux de 4 Ko), a bien ce sha256. Borne large : au plus juste,
// workerd refuse à tort des fichiers de 64 à 100 Ko.
async function gzipRelu(gz, taille, attendu) {
  let relu;
  try {
    relu = gunzipSync(gz, { chunkSize: taille + 64, maxOutputLength: 2 * taille + 65536 });
    return hexDe(await crypto.subtle.digest("SHA-256", relu)) === attendu;
  } catch (e) {
    return false;
  } finally {
    if (relu && relu.length > 65536) liberer(relu);
  }
}

// gzip de [nombre][numéros des secteurs, croissants][leurs octets], entiers sur 4 octets (gros-boutistes). Un secteur
// fait 4 Kio, sauf le dernier du fichier s'il est plus court.
async function appliquerSecteurs(ancien, corps, taille) {
  const n = Math.ceil(taille / SECTEUR), refus = () => { throw new Error("morceaux"); };
  const brut = await lireBorne(new Response(corps).body.pipeThrough(new DecompressionStream("gzip")), 4 + 4 * n + taille);
  const d = new DataView(brut.buffer, brut.byteOffset, brut.byteLength);
  const nombre = brut.length >= 4 ? d.getUint32(0) : -1;
  if (nombre < 0 || nombre > n || brut.length < 4 + 4 * nombre) refus();
  let fichier = ancien;
  if (ancien.length !== taille) {
    fichier = new Uint8Array(taille);
    fichier.set(ancien.subarray(0, Math.min(ancien.length, taille)));
  }
  let p = 4 + 4 * nombre, avant = -1;
  for (let k = 0; k < nombre; k++) {
    const i = d.getUint32(4 + 4 * k), l = Math.min(SECTEUR, taille - i * SECTEUR);
    if (i <= avant || i >= n || p + l > brut.length) refus();
    fichier.set(brut.subarray(p, p + l), i * SECTEUR);
    p += l;
    avant = i;
  }
  if (p !== brut.length) refus();
  liberer(brut);
  return [fichier, nombre];
}

async function routeDifference(req, env, salon, cible, troncons) {
  const base = (req.headers.get("x-base") || "").toLowerCase();
  const taille = Number(req.headers.get("x-taille"));
  const ignorer = async () => { if (req.body) await req.body.pipeTo(new WritableStream()).catch(() => {}); };
  if (!/^[0-9a-f]{64}$/.test(base) || base === cible || !Number.isInteger(taille) || taille < 1 || taille > DIFFERENCE_MAX) {
    await ignorer();
    return json({ erreur: "entetes" }, 400);
  }
  const cle = salon + "/objets/" + cible;
  if (await env.SEAU.head(cle)) {
    await ignorer();
    return json({ ok: true, deja: true });
  }
  const n = Math.ceil(taille / SECTEUR);
  // Le corps d'abord, sans tenir de place : sur une ligne lente, il arrive sans rien d'autre en mémoire.
  const annonce = Number(req.headers.get("content-length")), max = troncons ? DIFFERENCE_OUVERTE : req.method === "POST" ? n * EMPREINTE : 2 * (4 + 4 * n + taille) + 65536;
  const reception = recevoir(annonce > 0 && annonce <= max ? annonce : max);
  if (!reception) { await ignorer(); return json({ erreur: "occupe" }, 429); }
  let corps;
  try { corps = await lireBorne(req.body, reception.octets); }
  catch (e) { return json({ erreur: "corps" }, 413); }
  finally { receptions.delete(reception); }
  if (req.method === "POST" && corps.length !== n * EMPREINTE) return json({ erreur: "empreintes" }, 400);
  const comparer = (a) => {
    const manquants = [];
    for (let i = 0; i < n; i++) {
      let pareil = (i + 1) * EMPREINTE <= a.length;
      for (let k = 0; pareil && k < EMPREINTE; k++) pareil = a[i * EMPREINTE + k] === corps[i * EMPREINTE + k];
      if (!pareil) manquants.push(i);
    }
    return json({ ok: true, manquants });
  };
  // Empreintes de la version d'avant déjà connues : ni place ni lecture de R2. L'objet doit
  // toujours exister (le PUT le relira).
  const connues = req.method === "POST" && empreintesConnues.get(salon + "/" + base);
  if (connues && await env.SEAU.head(salon + "/objets/" + base)) return comparer(connues);
  const place = prendrePlace(troncons);
  if (!place) return json({ erreur: "occupe" }, 429);
  try {
    let ancien = await octetsDuMonde(env, salon, base, DIFFERENCE_MAX);
    if (!ancien) return json({ erreur: "base" }, 404);
    if (req.method === "POST") {
      const a = empreintesSecteurs(ancien);
      noterEmpreintes(salon + "/" + base, a);
      return comparer(a);
    }
    let fichier, secteurs;
    try { [fichier, secteurs] = troncons ? [appliquer(ancien, corps, taille)] : await appliquerSecteurs(ancien, corps, taille); }
    catch (e) { return json({ erreur: "morceaux" }, 400); }
    if (fichier !== ancien) liberer(ancien);
    liberer(corps);
    ancien = corps = null;
    if (hexDe(await crypto.subtle.digest("SHA-256", fichier)) !== cible) return json({ erreur: "difference" }, 422);
    const gz = gzipRegion(fichier);
    const empreintes = troncons ? null : empreintesSecteurs(fichier);
    liberer(fichier);
    fichier = null;
    // Le gzip redonne bien le fichier attendu (vérifié ici, en mémoire), et R2 vérifie à son tour
    // que ce qu'il range est ce gzip à l'octet près (sha256 du put) : pas besoin de le relire.
    if (!(await gzipRelu(gz, taille, cible))) return json({ erreur: "contenu" }, 422);
    try {
      await env.SEAU.put(cle, gz, { sha256: hexDe(await crypto.subtle.digest("SHA-256", gz)) });
    } catch (e) {
      return json({ erreur: "integrite", detail: String(e && e.message || e) }, 422);
    }
    if (empreintes) noterEmpreintes(salon + "/" + cible, empreintes);
    return json({ ok: true, secteurs });
  } finally {
    places.delete(place);
  }
}

// La différence des tronçons entre une région que l'appli a déjà (« base ») et celle qu'elle doit recevoir. Au moindre refus,
// elle la demande entière.
async function routeDifferenceRecue(req, env, salon, cible) {
  const base = (req.headers.get("x-base") || "").toLowerCase();
  if (!/^[0-9a-f]{64}$/.test(base) || base === cible) return json({ erreur: "entetes" }, 400);
  const place = prendrePlace(true);
  if (!place) return json({ erreur: "occupe" }, 429);
  try {
    const vieux = await octetsDuMonde(env, salon, base, DIFFERENCE_MAX), neuf = vieux && await octetsDuMonde(env, salon, cible, DIFFERENCE_MAX);
    if (!neuf) return json({ erreur: "base" }, 404);
    const z = difference(vieux, neuf);
    if (!z || z.length > neuf.length / 2) return json({ erreur: "inutile" }, 409);
    return new Response(z, { headers: { "content-length": String(z.length), "content-type": "application/octet-stream" } });
  } finally {
    places.delete(place);
  }
}

async function lireJson(seau, cle) {
  const o = await seau.get(cle);
  return o ? o.json() : null;
}

async function listerTout(seau, prefixe, options = {}) {
  const tout = [];
  let curseur;
  do {
    const page = await seau.list({ prefix: prefixe, cursor: curseur, limit: 1000, ...options });
    tout.push(...page.objects);
    curseur = page.truncated ? page.cursor : undefined;
  } while (curseur);
  return tout;
}

// ------------------------------------------------------------------ objets effacés à la main dans R2

// null : effacé ou illisible. Une panne de R2, elle, lève une erreur : elle ne dit pas qu'il manque.
async function lireManifeste(seau, salon, n) {
  const o = await seau.get(salon + "/mondes/" + n + ".json");
  if (!o) return null;
  const texte = await o.text();
  try {
    const m = JSON.parse(texte);
    return m && m.fichiers && typeof m.fichiers === "object" ? m : null;
  } catch (e) { return null; }
}

// Avec les listes et 300 vérifications au plus (manquants), une requête gratuite reste sous ses 1 000 appels à R2.
const GENERATIONS_LUES = 400;

// Ce qui manque au monde de cette génération, et les versions d'avant qui restent (réponse de /monde/manques).
// voulus : les fichiers d'un PC à la place de ceux du monde. Lit les générations de la plus récente à la plus
// ancienne, jusqu'à avoir tout trouvé.
async function manquesDuMonde(seau, salon, generation, voulus) {
  const prefixe = salon + "/objets/", courant = generation ? await lireManifeste(seau, salon, generation) : null;
  let gens = !generation ? [] : (await listerTout(seau, salon + "/mondes/"))
    .map((o) => ({ n: parseInt(o.key.split("/").pop()), date: o.uploaded ? o.uploaded.getTime() : 0 }))
    .filter((g) => g.n > 0 && g.n < generation).sort((a, b) => b.n - a.n);
  if (gens.length > GENERATIONS_LUES) {
    const garder = generationsAGarder(gens, Date.now(), Math.max(...RETOURS));
    let reste = GENERATIONS_LUES - garder.size;
    gens = gens.filter((g) => garder.has(g.n) || reste-- > 0);
  }
  const anciennes = (async function* () {
    for (let i = 0; i < gens.length; i += 6) {
      const lot = gens.slice(i, i + 6), lus = await Promise.all(lot.map((g) => lireManifeste(seau, salon, g.n)));
      for (let k = 0; k < lot.length; k++) if (lus[k]) yield { n: lot[k].n, m: lus[k] };
    }
  })();
  let base = courant && { n: generation, m: courant };
  while (!base) {
    const { value, done } = await anciennes.next();
    if (done) break;
    if (aUnMonde(value.m.fichiers)) base = value;
  }
  const resume = ({ n, m }) => ({ generation: n, date: m.date || 0, par: m.par || null, fichiers: m.fichiers });

  const fichiers = voulus || (base ? base.m.fichiers : {});
  const la = new Set((await listerTout(seau, prefixe)).map((o) => o.key.slice(prefixe.length)));
  const douteux = [...hashesDe({ fichiers })].filter((h) => !la.has(h));
  const absents = new Set(await manquants(seau, prefixe, douteux, 300));   // un hôte a pu les renvoyer depuis la liste
  for (const h of douteux) if (!absents.has(h)) la.add(h);
  const trouves = new Map(Object.entries(fichiers).filter(([, f]) => absents.has(f.h)).map(([c, f]) => [c, { h: f.h, t: f.t, ancienne: null }]));
  const cherches = new Set(trouves.keys());
  // Palworld : ses fichiers ne vont qu'ensemble, il faut une génération entière (ses réglages, eux, sont à part).
  const entier = !!base && Object.keys(base.m.fichiers).some((c) => /^Level\.sav$/i.test(c));
  let complete = null;
  const examiner = (g, remplace) => {
    if (remplace) for (const c of cherches) {
      const f = propre(g.m.fichiers, c);
      if (!f || !la.has(f.h)) continue;
      trouves.get(c).ancienne = { h: f.h, t: f.t, generation: g.n, date: g.m.date || 0 };
      cherches.delete(c);
    }
    if (entier && !complete && aUnMonde(g.m.fichiers) && Object.entries(g.m.fichiers).every(([c, f]) => la.has(f.h) || /^PalWorldSettings\.ini$/i.test(c))) complete = resume(g);
  };
  if (base) examiner(base, !!voulus);
  while (base && (cherches.size || (entier && !complete))) {
    const { value, done } = await anciennes.next();
    if (done) break;
    examiner(value, true);
  }
  return { manifeste: !generation || !!courant, base: base ? resume(base) : null, manquants: Object.fromEntries(trouves), complete };
}

// ------------------------------------------------------------------ registre des serveurs

// Relu au plus toutes les 30 s par instance du Worker (chaque requête de l'appli en a besoin).
let registreEnCache = null, registreLu = 0;
// L'empreinte (etag) et le texte de chaque registre lu « frais », pour qu'ecrireRegistre n'écrase jamais ce
// qu'une autre requête a écrit entre-temps.
const origineDe = new WeakMap();

class ConflitRegistre extends Error {
  constructor() { super("conflit du registre"); }
}
// Registre ou bucket effacés à la main : ni un code refusé ni une installation neuve. 503 partout, que les
// applis prennent pour un cloud muet : aucune n'en retire ses serveurs.
class RegistreAbsent extends Error {
  constructor() { super("le registre des serveurs n'est plus dans R2"); this.registreAbsent = true; }
}
const seauAbsent = (e) => /\(10006\)|bucket does not exist/i.test(String(e && e.message));
const direPerdu = (promesse) => promesse.catch((e) => {
  if (e && e.registreAbsent) return json({ erreur: "registre" }, 503);
  if (seauAbsent(e)) return json({ erreur: "seau" }, 503);
  throw e;
});

// Aucun monde dans R2 : pas de registre veut dire installation neuve.
async function installationNeuve(env) {
  for (const racine of (await env.SEAU.list({ delimiter: "/" })).delimitedPrefixes || [])
    if (!RESERVES.includes(racine.slice(0, -1)) && (await env.SEAU.list({ prefix: racine + "mondes/", limit: 1 })).objects.length) return false;
  return true;
}
const registresNeufs = new WeakSet();   // registres vides d'une installation neuve : rien de tel dans R2
const SI_ABSENT = () => new Headers({ "if-none-match": "*" });

const refusConflit = (e) => { if (e instanceof ConflitRegistre) return json({ erreur: "conflit" }, 409); throw e; };
// Hors des routes d'admin : rien de noté cette fois, l'appli le redit à la prochaine mise en ligne.
const sansConflit = (promesse, defaut) => promesse.catch((e) => { if (e instanceof ConflitRegistre) return defaut; throw e; });

// Un serveur d'un jeu retiré compte comme supprimé, sinon les applis le prendraient pour un Minecraft. Même
// date à chaque lecture : deux écritures en même temps doivent donner la même entrée (fusion3).
function sansJeuxRetires(registre) {
  for (const [id, s] of Object.entries(registre.serveurs || {})) {
    if (!s.jeu || JEUX.includes(s.jeu)) continue;
    (registre.supprimes || (registre.supprimes = {}))[id] = { ...s, supprime: s.maj || s.cree || 0 };
    delete registre.serveurs[id];
  }
  return registre;
}

// frais : relu dans R2, et rendu en copie privée (celui qui la change sans l'écrire ne salit pas
// le cache des autres requêtes). Lève RegistreAbsent s'il a été effacé.
async function lireRegistre(env, frais) {
  if (frais || !registreEnCache || Date.now() - registreLu > 30000) {
    const o = await env.SEAU.get(REGISTRE);
    const texte = o ? await o.text() : null;
    if (!o && !(await installationNeuve(env))) { registreEnCache = null; throw new RegistreAbsent(); }
    registreEnCache = sansJeuxRetires(texte ? JSON.parse(texte) : { serveurs: {} });
    registreLu = Date.now();
    if (!o) registresNeufs.add(registreEnCache);
    if (frais) {
      const prive = sansJeuxRetires(texte ? JSON.parse(texte) : { serveurs: {} });
      if (!o) registresNeufs.add(prive);
      origineDe.set(prive, { etag: o ? o.etag : null, texte });
      return prive;
    }
  }
  return registreEnCache;
}

const pareil = (a, b) => JSON.stringify(a) === JSON.stringify(b);

// Fusion à trois : les changements de « mien » depuis « base », refaits sur « actuel », clé par clé.
// « tables » : clés fusionnées elles-mêmes clé par clé. null : les deux ont changé la même chose autrement.
function fusion3(base, mien, actuel, tables) {
  base = base || {}; mien = mien || {}; actuel = actuel || {};
  const sortie = {};
  for (const k of new Set([...Object.keys(actuel), ...Object.keys(mien)])) {
    let v;
    if (tables.includes(k)) {
      v = fusion3(base[k], mien[k], actuel[k], []);
      if (!v) return null;
    }
    else if (pareil(mien[k], base[k])) v = actuel[k];
    else if (pareil(actuel[k], base[k]) || pareil(actuel[k], mien[k])) v = mien[k];
    else return null;
    if (v !== undefined) sortie[k] = v;
  }
  return sortie;
}

// Ce qu'une fusion ne doit jamais créer : deux serveurs sur le même emplacement
// (supprimés compris), avec le même sous-domaine ou le même code. Ces valeurs restent en mémoire : ne jamais les journaliser.
function doublonsRegistre(r) {
  const vus = new Set(), doubles = [];
  const noter = (sorte, v) => {
    if (!v) return;
    const c = sorte + ":" + v;
    if (vus.has(c)) doubles.push(c);
    vus.add(c);
  };
  for (const s of Object.values(r.serveurs || {})) { noter("relais", s.relais); noter("dns", s.dns); noter("code", s.code); }
  for (const s of Object.values(r.supprimes || {})) noter("relais", s.relais);
  return doubles;
}

const ESSAIS_REGISTRE = 4;

// Écrit seulement si le registre est encore tel que lu (onlyIf de R2) ; sinon refait les changements sur
// l'actuel (sur place : la route garde le même objet) et réessaie. ConflitRegistre si les deux ont changé la
// même chose.
async function ecrireRegistre(env, registre) {
  for (let essai = 1; ; essai++) {
    const origine = origineDe.get(registre);
    const texte = JSON.stringify(registre);
    const ecrit = await env.SEAU.put(REGISTRE, texte, !origine ? undefined : origine.etag ? { onlyIf: { etagMatches: origine.etag } }
      : origine.texte === null ? { onlyIf: SI_ABSENT() } : undefined);
    if (ecrit !== null) {
      origineDe.set(registre, { etag: ecrit && ecrit.etag ? ecrit.etag : null, texte });
      registreEnCache = JSON.parse(texte);
      registreLu = Date.now();
      return;
    }
    registreLu = 0;   // le cache de cette instance est en retard
    const o = await env.SEAU.get(REGISTRE);
    if (!o) throw new RegistreAbsent();   // effacé depuis la lecture
    const texteActuel = await o.text(), actuel = JSON.parse(texteActuel);
    const fusion = essai < ESSAIS_REGISTRE ? fusion3(origine.texte ? JSON.parse(origine.texte) : {}, registre, actuel, ["serveurs", "supprimes"]) : null;
    if (!fusion) throw new ConflitRegistre();
    const deja = doublonsRegistre(actuel).concat(doublonsRegistre(registre));
    if (doublonsRegistre(fusion).some((d) => !deja.includes(d))) throw new ConflitRegistre();
    for (const k of Object.keys(registre)) delete registre[k];
    Object.assign(registre, fusion);
    origineDe.set(registre, { etag: o.etag, texte: texteActuel });
  }
}

// Les codes se tapent à la main : casse, espaces et tirets ne comptent pas. Ceux d'une installation
// guidée finissent par « @cloudex-7f3k2p », le cloud où aller : on y est déjà.
function normaliserCode(code) {
  return String(code || "").replace(/@.*$/s, "").toUpperCase().replace(/[^A-Z0-9]/g, "");
}

function serveurDuCode(registre, code, supprimes) {
  const n = normaliserCode(code);
  if (n.length < 8) return null;
  for (const [id, s] of Object.entries(supprimes ? registre.supprimes || {} : registre.serveurs))
    if (s.code && normaliserCode(s.code) === n) return id;
  return null;
}

// Un code ne sert qu'une fois, même celui d'un serveur supprimé (il le retrouve s'il est restauré).
const codePris = (registre, code) => serveurDuCode(registre, code) || serveurDuCode(registre, code, true);

// 12 caractères tirés au hasard (environ 59 bits) : impossible à deviner en essayant.
function nouveauCode() {
  const lettres = [];
  while (lettres.length < 12) {
    for (const o of crypto.getRandomValues(new Uint8Array(16))) {
      if (o < 248 && lettres.length < 12) lettres.push(ALPHABET[o % ALPHABET.length]);
    }
  }
  return [0, 4, 8].map((i) => lettres.slice(i, i + 4).join("")).join("-");
}

// Ce que l'appli reçoit d'un serveur dont elle a le code.
// jeu : « minecraft » ou « palworld ». relais : son emplacement (placeDe) ; le nom et « hote: null » restent
// pour les applis d'avant. palworld : identifiant du monde (le même sur tous les PC) et mot de passe du jeu.
function vueServeur(id, s, registre) {
  const v = { id, nom: s.nom, jeu: s.jeu || "minecraft", adresses: adressesSelonBedrock(s), relais: placeDe(registre, s) };
  if (typeof s.bedrock === "boolean") v.bedrock = s.bedrock;
  v.retours = retoursDe(registre, s);
  if (s.genre) v.genre = s.genre;
  if (s.jeu === "palworld") v.palworld = s.palworld || null;
  return v;
}

// Bedrock au choix : false, sans joueurs Bedrock ; true, avec ; absent, comme le serveur est déjà. L'appli qui héberge
// met ou retire les plugins à son prochain démarrage. L'adresse Bedrock reste au registre : elle revient avec eux.
function adressesSelonBedrock(s) {
  if (s.bedrock !== false) return s.adresses || {};
  const { bedrock, portBedrock, nethernet, console: xbox, ...reste } = s.adresses || {};
  return reste;
}
// Ce que peut celui qui appelle, demandé au Coordinateur de ce serveur.
async function droitsDuServeur(env, id, compte, admin) {
  return (await (await env.COORD.get(env.COORD.idFromName(id)).fetch(new Request("https://coordinateur/droits", {
    headers: { "x-salon": id, "x-compte": compte || "", "x-est-admin": admin ? "1" : "" } }))).json()).droits;
}
async function routeBedrock(req, env, id, admin) {
  const corps = await req.json().catch(() => ({}));
  if (!(await droitsDuServeur(env, id, req.headers.get("x-compte"), admin)).reglages) return json({ ok: false, refusDroit: "reglages" }, 409);
  if (typeof corps.actif !== "boolean") return json({ erreur: "actif" }, 400);
  const registre = await lireRegistre(env, true), s = registre.serveurs[id];
  if (!s) return json({ erreur: "absent" }, 404);
  if ((s.jeu || "minecraft") !== "minecraft") return json({ erreur: "jeu" }, 409);
  if (s.bedrock !== corps.actif) {
    s.bedrock = corps.actif;
    s.maj = Date.now();
    await ecrireRegistre(env, registre);
  }
  return json({ ok: true, ...vueServeur(id, s, registre) });
}

// « Retours en arrière » d'un serveur. En choisir moins efface les versions en trop tout de suite.
async function routeRetours(req, env, id, admin) {
  const corps = await req.json().catch(() => ({}));
  const droits = await droitsDuServeur(env, id, req.headers.get("x-compte"), admin), manque = ["reglages", "sauvegardes"].find((d) => !droits[d]);   // en garder moins en efface
  if (manque) return json({ ok: false, refusDroit: manque }, 409);
  if (!RETOURS.includes(corps.retours)) return json({ erreur: "retours" }, 400);
  const registre = await lireRegistre(env, true), s = registre.serveurs[id];
  if (!s) return json({ erreur: "absent" }, 404);
  if (s.retours !== corps.retours) {
    s.retours = corps.retours;
    s.maj = Date.now();
    await ecrireRegistre(env, registre);
    await env.COORD.get(env.COORD.idFromName(id)).fetch(new Request("https://coordinateur/admin/elaguer", { method: "POST", headers: { "x-salon": id } })).catch(() => {});   // sinon cette nuit
  }
  return json({ ok: true, ...(await vueServeurEnJeu(env, id, s, registre)) });
}

// Emplacement d'un serveur (s.relais = « e1 »…, nom du temps du relais) : ses deux ports, les mêmes sur la
// box de chaque hôte, Java (TCP) et Bedrock ou Palworld (UDP). Ceux de registre.relais.emplacements passent
// avant. Le registre garde aussi les clés playit et du relais, inutilisées : ne jamais les effacer.
const PLACES_MAX = 99;
function placeDe(registre, s) {
  const r = registre && registre.relais;
  const e = s && s.relais && r && r.emplacements ? propre(r.emplacements, s.relais) : null;
  const n = s && s.relais ? Number(String(s.relais).slice(1)) : 0;
  if (!e && !(n >= 1 && n <= PLACES_MAX)) return null;
  return { hote: null, service: s.relais, java: e ? e.java : 25600 + n, bedrock: e ? e.bedrock : 19200 + n };
}

// L'inverse de placeDe : l'emplacement qui a ces ports, null s'ils ne vont pas. Des ports à part (anciennes
// installations) retournent dans registre.relais.emplacements.
function emplacementDe(registre, relais) {
  const { service, java, bedrock } = relais, n = java - 25600;
  if (!portValide(java) || !portValide(bedrock)) return null;
  if (n >= 1 && n <= PLACES_MAX && bedrock === 19200 + n) return "e" + n;
  if (typeof service !== "string" || !/^e[1-9]\d?$/.test(service)) return null;
  registre.relais = { emplacements: { ...(registre.relais || {}).emplacements, [service]: { java, bedrock } } };
  return service;
}

// Le premier emplacement qu'aucun serveur n'a (supprimés compris), null s'ils sont tous pris.
function placeLibre(registre) {
  const pris = new Set(Object.values({ ...(registre.supprimes || {}), ...registre.serveurs }).map((s) => s && s.relais));
  for (let n = 1; n <= PLACES_MAX; n++) if (!pris.has("e" + n)) return "e" + n;
  return null;
}

const portValide = (p) => Number.isInteger(p) && p >= 1 && p <= 65535;

const JEUX = ["minecraft", "palworld"];

// Palworld : l'identifiant du monde est le nom de son dossier (32 chiffres hexadécimaux, en
// majuscules comme le serveur les écrit). Le mot de passe se tape en jeu, PS5 comprise.
const mondePalworldValide = (m) => typeof m === "string" && /^[0-9A-F]{32}$/.test(m);
const motDePassePalworldValide = (m) => typeof m === "string" && /^[A-Za-z0-9-]{4,32}$/.test(m);
function nouveauMondePalworld() {
  return [...crypto.getRandomValues(new Uint8Array(16))].map((b) => b.toString(16).padStart(2, "0")).join("").toUpperCase();
}

// Un salon de l'appli ou du registre n'est jamais un serveur, et un nom de serveur reste simple.
function idValide(id) {
  return typeof id === "string" && /^[a-z0-9][a-z0-9-]{1,31}$/.test(id) && !RESERVES.includes(id);
}

// ------------------------------------------------------------------ DNS (<domaine>)

// L'adresse : l'IP de la box de l'hôte, et un SRV pour Java. Les entrées écrites ici portent [appli:<id>] en
// commentaire : on ne touche jamais à une entrée qui ne l'a pas.
const marque = (id) => "[appli:" + id + "]";

// « minecraft » : l'adresse historique de Survie Lagon, à lui seul.
function sousDomaineValide(s, id) {
  if (s === "minecraft" && id === "principal") return true;
  return typeof s === "string" && /^[a-z0-9]([a-z0-9-]{0,30}[a-z0-9])?$/.test(s) && !SOUS_DOMAINES_GARDES.includes(s);
}

// Domaines des adresses de jeu : DOMAINE, puis ceux reliés depuis l'appli dans registre.domaines :
// { "<domaine>": { chez: "cloudflare", zone, connexion } ou { chez: "desec", ttl, connexion } }. Leurs jetons ne sont jamais
// dans le registre : le Coordinateur SALON_DNS les garde, et lui seul renouvelle celui de Cloudflare (il ne
// sert qu'une fois). Le premier de la liste sert par défaut.
const SALON_DNS = "#dns";   // pas un identifiant de serveur (idValide)
const domaineValide = (d) => typeof d === "string" && d.length <= 100 && /^([a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?\.)+[a-z][a-z0-9-]*[a-z0-9]$/.test(d);

function domainesDe(env, registre) {
  const relies = { ...(registre.domaines || {}) };
  if (!dnsPret(env)) return relies;
  delete relies[DOMAINE];
  return { [DOMAINE]: { chez: "cloudflare", zone: ZONE_DNS }, ...relies };
}

// Le domaine dont dépend une adresse, avec de quoi en changer le DNS ; null s'il n'est pas relié.
function zoneDe(env, registre, nom) {
  const tous = domainesDe(env, registre);
  const domaine = Object.keys(tous).filter((d) => String(nom || "").endsWith("." + d)).sort((a, b) => b.length - a.length)[0];
  // adresses : celles de tous les serveurs, pour ne pas prendre « j-survie » pour l'IPv6 de « survie » (deSEC).
  return domaine ? { env, domaine, ...tous[domaine], adresses: Object.values(registre.serveurs).map((s) => s.dns) } : null;
}

const appelDns = async (env, chemin, corps) => {
  const stub = env.COORD.get(env.COORD.idFromName(SALON_DNS));
  return (await stub.fetch(new Request("https://coordinateur/admin/domaines/" + chemin, { method: "POST",
    headers: { "x-salon": SALON_DNS, "content-type": "application/json" }, body: JSON.stringify(corps) }))).json();
};

const domainePerdu = (z) => Object.assign(new Error("Cloudex n'a plus accès au domaine " + z.domaine + " : choisis-le de nouveau dans « Créer un serveur »"), { perdu: true });
// Refus franc, à ne pas confondre avec une panne passagère. Seulement pour un domaine relié depuis l'appli.
const domaineRefuse = (z, e) => !!z.connexion && (e.perdu || [401, 403, 404].includes(e.statut));

// neuf : le jeton gardé vient d'être refusé.
async function jetonDe(z, neuf) {
  if (!z.connexion) return z.env.CF_DNS;
  if (!z.jeton || neuf) {
    const r = await appelDns(z.env, "jeton", { connexion: z.connexion, age: neuf ? 60 * 1000 : undefined });
    if (r.erreur === "perdue") throw domainePerdu(z);
    if (!r.jeton) throw new Error(r.detail || "pas de jeton pour " + z.domaine);
    z.jeton = r.jeton;
  }
  return z.jeton;
}

async function apiZone(env, jeton, zone, methode, chemin, corps) {
  const r = await fetch((env.API_CF || "https://api.cloudflare.com/client/v4") + "/zones" + (zone ? "/" + zone : "") + chemin, {
    method: methode,
    headers: { authorization: "Bearer " + jeton, "content-type": "application/json" },
    body: corps ? JSON.stringify(corps) : undefined,
  });
  const d = await r.json().catch(() => ({}));
  if (!d.success) throw Object.assign(new Error("Cloudflare " + r.status + " : " + JSON.stringify(d.errors || d).slice(0, 300)), { statut: r.status });
  return d.result;
}

async function cloudflare(z, methode, chemin, corps) {
  try { return await apiZone(z.env, await jetonDe(z), z.zone, methode, chemin, corps); }
  catch (e) {
    if (!z.connexion || (e.statut !== 401 && e.statut !== 403)) throw e;
    return apiZone(z.env, await jetonDe(z, true), z.zone, methode, chemin, corps);
  }
}

const entreesDns = (z, nom) => cloudflare(z, "GET", "/dns_records?per_page=100&name=" + encodeURIComponent(nom));

// deSEC (https://desec.readthedocs.io) : pas de commentaire sur les entrées ; une adresse est à nous si le
// registre la donne à un serveur. 15 écritures par minute et 300 par jour pour un domaine : toujours tout
// dans un seul envoi.
async function desec(env, jeton, methode, chemin, corps) {
  const appel = () => fetch((env.API_DESEC || "https://desec.io/api/v1") + chemin, {
    method: methode,
    headers: { authorization: "Token " + jeton, "content-type": "application/json" },
    body: corps ? JSON.stringify(corps) : undefined,
  });
  let r = await appel();
  const attente = Number(r.headers.get("retry-after"));
  if (r.status === 429 && attente > 0 && attente <= 5) {
    await new Promise((suite) => setTimeout(suite, attente * 1000));
    r = await appel();
  }
  const d = await r.json().catch(() => null);
  if (!r.ok) throw Object.assign(new Error("deSEC " + r.status + " : " + JSON.stringify(d).slice(0, 300)), { statut: r.status });
  return d;
}

const nomsDe = (nom) => [nom, "_minecraft._tcp." + nom, nomDirect(nom)];

async function entreesDesec(z, nom) {
  const jeton = await jetonDe(z);
  try {
    return (await Promise.all(nomsDe(nom).filter((n) => n === nom || !z.adresses.includes(n)).map((n) =>
      desec(z.env, jeton, "GET", "/domains/" + z.domaine + "/rrsets/?subname=" + encodeURIComponent(n.slice(0, -z.domaine.length - 1)))))).flat();
  } catch (e) {
    if (e.statut !== 401) throw e;
    await appelDns(z.env, "perdre", { connexion: z.connexion, chez: "desec" });   // jeton supprimé sur desec.io
    throw domainePerdu(z);
  }
}

// Les entrées de ce nom deviennent exactement « voulues » (mêmes formes que pour Cloudflare). Rend le
// nombre d'entrées changées.
async function ecrireDesec(z, nom, voulues) {
  const cle = (e) => e.subname + "|" + e.type, point = (h) => String(h).replace(/\.$/, "") + ".";
  const apres = new Map(voulues.map((v) => {
    const e = { subname: v.name.slice(0, -z.domaine.length - 1), type: v.type, ttl: Math.max(v.ttl, z.ttl || 0),
      records: [v.type === "SRV" ? [v.data.priority, v.data.weight, v.data.port, point(v.data.target)].join(" ") : v.type === "CNAME" ? point(v.content) : v.content] };
    return [cle(e), e];
  }));
  const change = [];
  for (const e of await entreesDesec(z, nom)) {
    const v = apres.get(cle(e));
    if (!v && !["A", "AAAA", "CNAME", "SRV"].includes(e.type)) continue;   // TXT… : pas de nous
    if (!v) change.push({ subname: e.subname, type: e.type, records: [] });
    else if (e.ttl === v.ttl && e.records.length === 1 && (v.type === "AAAA" ? memeIpv6(e.records[0], v.records[0]) : e.records[0].toLowerCase() === v.records[0].toLowerCase())) apres.delete(cle(e));
  }
  change.push(...apres.values());
  if (change.length) await desec(z.env, await jetonDe(z), "PATCH", "/domains/" + z.domaine + "/rrsets/", change);
  return change.length;
}

// Libre pour ce serveur : rien à ce nom (ni à son SRV), ou seulement des entrées à sa marque. sien : le
// registre lui donne déjà ce nom (seule façon de le savoir chez deSEC).
async function dnsLibre(z, id, nom, sien) {
  if (z.chez === "desec") return sien || !(await entreesDesec(z, nom)).length;
  for (const n of nomsDe(nom))
    for (const e of await entreesDns(z, n)) if (!(e.comment || "").includes(marque(id))) return false;
  return true;
}

// Retire les entrées DNS d'un serveur (seulement celles à sa marque) : son adresse ne mène plus nulle part.
async function effacerDns(z, id, nom) {
  if (!z) throw new Error("le domaine de " + nom + " n'est plus relié");
  if (z.chez === "desec") { await ecrireDesec(z, nom, []); return; }
  for (const n of nomsDe(nom))
    for (const e of await entreesDns(z, n))
      if ((e.comment || "").includes(marque(id))) await cloudflare(z, "DELETE", "/dns_records/" + e.id);
}

// Relie un domaine. jeton : celui que l'appli vient d'obtenir ; absent, on essaie les connexions déjà là.
// Rien n'est noté tant que le domaine ne répond pas avec ce jeton.
async function relierDomaine(env, registre, corps) {
  const domaine = String(corps.domaine || "").toLowerCase();
  if (!domaineValide(domaine) || !["cloudflare", "desec"].includes(corps.chez)) return json({ erreur: "domaine" }, 400);
  if (corps.chez === "cloudflare" && !/^[0-9a-f]{32}$/.test(corps.zone || "")) return json({ erreur: "domaine" }, 400);
  if (corps.jeton !== undefined && (typeof corps.jeton !== "string" || !corps.jeton || corps.jeton.length > 4000)) return json({ erreur: "jeton" }, 400);
  if (dnsPret(env) && domaine === DOMAINE) return json({ ok: true, domaine });
  const r = await appelDns(env, "relier", { domaine, chez: corps.chez, zone: corps.zone, jeton: corps.jeton, client: corps.client, domaines: registre.domaines || {} });
  if (!r.ok) return json(r, 409);
  registre.domaines = { ...(registre.domaines || {}), ...r.domaines };
  await ecrireRegistre(env, registre);
  return json({ ok: true, domaine });
}

// Le registre effacé, refait par le PC de l'admin avec ce que /serveur lui avait donné. Les jetons DNS, eux, sont
// encore dans SALON_DNS : reste à retrouver lequel ouvre quel domaine. Ce que l'appli n'a jamais reçu (prive,
// joueursMasques, garderJours, origine, serveurs supprimés) est perdu : garderJours et retours prennent le plus long, pour ne rien jeter.
async function refaireRegistre(env, corps) {
  if (await env.SEAU.head(REGISTRE)) return json({ erreur: "present" }, 409);
  const quand = Date.now(), registre = { garderJours: Math.max(...RETOURS), serveurs: {} }, codes = new Set(), sansPlace = [];
  if (!Array.isArray(corps.serveurs) || !corps.serveurs.length || corps.serveurs.length > 200) return json({ erreur: "serveurs" }, 400);
  for (const c of corps.serveurs) {
    const refus = (erreur) => json({ erreur, id: c && typeof c.id === "string" ? c.id.slice(0, 40) : null }, 400);
    if (!c || !idValide(c.id) || Object.hasOwn(registre.serveurs, c.id)) return refus("id");
    if (typeof c.nom !== "string" || !c.nom.trim()) return refus("nom");
    const code = typeof c.code === "string" ? c.code.replace(/@.*$/s, "").trim() : "", n = normaliserCode(code);
    if (n.length < 8 || code.length > 40 || codes.has(n)) return refus("code");
    codes.add(n);
    const s = { cree: quand, maj: quand, nom: c.nom.trim().slice(0, 40), code, codeChange: quand };   // l'ancienne clé partagée n'ouvre plus rien
    if (c.jeu != null && !JEUX.includes(c.jeu)) return refus("jeu");
    if (c.jeu && c.jeu !== "minecraft") s.jeu = c.jeu;
    if (s.jeu === "palworld" && c.palworld != null) {
      if (!mondePalworldValide(c.palworld.monde)) return refus("monde");
      if (!motDePassePalworldValide(c.palworld.motDePasse)) return refus("mot-de-passe");
      s.palworld = { monde: c.palworld.monde, motDePasse: c.palworld.motDePasse };
    }
    if (typeof c.bedrock === "boolean") s.bedrock = c.bedrock;
    if (c.genre === "pvp" && !s.jeu) s.genre = "pvp";
    s.adresses = adressesDe({ adresses: c.adresses && typeof c.adresses === "object" ? c.adresses : {} });
    const dns = String(s.adresses.palworld || s.adresses.java || "").replace(/:\d+$/, "").toLowerCase(), point = dns.indexOf(".");
    const nomme = sousDomaineValide(dns.slice(0, Math.max(0, point)), c.id) && domaineValide(dns.slice(point + 1));
    if (c.relais != null) {
      s.relais = emplacementDe(registre, c.relais);
      if (!s.relais) return refus("relais");
      if (nomme) s.dns = dns;
    } else if (nomme) sansPlace.push([s, dns]);   // ce PC n'a plus ses ports
    registre.serveurs[c.id] = s;
  }
  if (doublonsRegistre(registre).length) return json({ erreur: "doublon" }, 400);
  if (corps.site != null) {
    const site = String(corps.site).toLowerCase().replace(/^https:\/\//, "").replace(/\/+$/, "");
    if (!domaineValide(site)) return json({ erreur: "domaine" }, 400);
    if ("https://" + site !== SITE.toLowerCase()) registre.site = site;   // celui de workers.dev n'est pas noté
  }

  const inconnus = [];
  for (const racine of (await env.SEAU.list({ delimiter: "/" })).delimitedPrefixes || []) {
    const id = racine.slice(0, -1);
    if (!idValide(id) || Object.hasOwn(registre.serveurs, id)) continue;
    const [un] = (await env.SEAU.list({ prefix: racine + "mondes/", limit: 1 })).objects;
    if (!un) continue;
    const m = await env.SEAU.get(un.key), palworld = !!m && /"Level\.sav"\s*:/i.test(await m.text());
    (registre.supprimes || (registre.supprimes = {}))[id] = { nom: id, ...(palworld ? { jeu: "palworld" } : {}), supprime: quand };
    inconnus.push(id);
  }

  const domaineDe = (dns) => dns.slice(dns.indexOf(".") + 1);
  const noms = [...new Set([...Object.values(registre.serveurs).map((s) => s.dns), ...sansPlace.map(([, dns]) => dns)].filter(Boolean).map(domaineDe))];
  const domaines = Object.fromEntries(noms.map((d) => [d, dnsPret(env) && d === DOMAINE]));
  const aRelier = noms.filter((d) => !domaines[d]);
  const relies = aRelier.length ? (await appelDns(env, "retrouver", { domaines: aRelier }).catch(() => ({}))).domaines || {} : {};
  if (Object.keys(relies).length) registre.domaines = relies;
  for (const d of Object.keys(relies)) domaines[d] = true;
  for (const [s, dns] of sansPlace) if (domaines[domaineDe(dns)] && (s.relais = placeLibre(registre))) s.dns = dns; else delete s.relais;

  const texte = JSON.stringify(registre);
  if (await env.SEAU.put(REGISTRE, texte, { onlyIf: SI_ABSENT() }) === null) return json({ erreur: "present" }, 409);
  registreEnCache = JSON.parse(texte);
  registreLu = Date.now();
  return json({ ok: true, serveurs: corps.serveurs.length, inconnus, domaines });
}

// Celui qui héberge le serveur ou s'apprête à le reprendre ({ pseudo… }), ou null.
async function quiHeberge(env, id) {
  const v = await etatDe(env, id);
  return v.hebergeur || v.reserve || null;
}

// Mot de passe à taper en jeu : celui d'un code changé en pleine partie n'est pris qu'au lancement suivant.
async function motDePassePalworld(env, id, s) {
  const { motDePasse, enCours } = s.palworld;
  if (!enCours) return motDePasse;
  const h = await quiHeberge(env, id).catch(() => null);
  return h && h.depuis === enCours.depuis && h.machine === enCours.machine ? enCours.motDePasse : motDePasse;
}
async function vueServeurEnJeu(env, id, s, registre) {
  const v = vueServeur(id, s, registre);
  if (v.palworld) v.palworld = { monde: s.palworld.monde, motDePasse: await motDePassePalworld(env, id, s) };
  return v;
}

const memeIpv6 = (a, b) => a === b || prefixeIp(a) === prefixeIp(b) && finIpv6(a) === finIpv6(b);
const memeHote = (a, b) => String(a || "").toLowerCase().replace(/\.$/, "") === String(b || "").toLowerCase().replace(/\.$/, "");

// <nom> est toujours une A, vers la box de l'hôte ou garée sur ADRESSE_GAREE ; le SRV Java vise <nom>. Jamais
// effacées à l'arrêt : un nom absent reste noté « absent » une demi-heure chez les fournisseurs d'accès, et
// le serveur suivant serait introuvable. Hôte joignable en IPv6 seulement : le SRV vise j-<nom>, qui ne porte
// qu'une AAAA (Java seulement).
const nomDirect = (nom) => "j-" + nom;
const ADRESSE_GAREE = "192.0.2.1";   // réservée à la documentation : ne mène nulle part
const TTL_DIRECT = 60;

// IPv4 publique d'une box (pas une adresse privée, partagée ou réservée).
function ipv4Publique(ip) {
  const m = /^(\d{1,3})\.(\d{1,3})\.(\d{1,3})\.(\d{1,3})$/.exec(String(ip || ""));
  if (!m) return false;
  const [a, b] = [Number(m[1]), Number(m[2])];
  if ([m[1], m[2], m[3], m[4]].some((x) => Number(x) > 255)) return false;
  return !(a === 0 || a === 10 || a === 127 || a >= 224 || (a === 100 && b >= 64 && b <= 127) || (a === 169 && b === 254)
    || (a === 172 && b >= 16 && b <= 31) || (a === 192 && b === 168) || (a === 198 && (b === 18 || b === 19)));
}

// IPv6 publique (2000::/3), sans les adresses de documentation ni de tunnel.
function ipv6Publique(ip) {
  return ipValide(ip) && /^[23][0-9a-f]{3}:/i.test(ip) && !/^(2001:0?db8|2001:0{0,4}|2002):/i.test(ip);
}
const hotePrise = (ip) => (ip.includes(":") ? "[" + ip + "]" : ip);

// Avant d'héberger (/direct/essai) : l'appli écoute au port du serveur et envoie « mot » à qui se
// connecte. Le lire d'ici prouve que la box laisse passer ce port jusqu'à ce PC.
async function motRecu(ip, port, mot) {
  const minuteries = [];
  const delai = (ms) => new Promise((_, non) => minuteries.push(setTimeout(() => non(new Error("délai")), ms)));
  let prise;
  try {
    prise = connect({ hostname: hotePrise(ip), port });
    await Promise.race([prise.opened, delai(5000)]);
    const lire = prise.readable.getReader();
    const { value } = await Promise.race([lire.read(), delai(5000)]);
    lire.releaseLock();
    return !!value && new TextDecoder().decode(value.slice(0, 64)).trim() === mot;
  } catch (e) {
    return false;
  } finally {
    minuteries.forEach(clearTimeout);
    if (prise) prise.close().catch(() => {});
  }
}

// Le Minecraft de l'hôte répond-il à cette adresse ? Demande de statut comme la liste des serveurs
// du jeu (poignée de main état 1, puis demande), 5 s au plus.
async function joignable(ip, port) {
  const varInt = (n) => { const o = []; do { let b = n & 0x7f; n >>>= 7; if (n) b |= 0x80; o.push(b); } while (n); return o; };
  const hote = [...new TextEncoder().encode(ip)];
  const corps = [0, ...varInt(0), ...varInt(hote.length), ...hote, port >> 8, port & 255, 1];
  const paquet = new Uint8Array([...varInt(corps.length), ...corps, 1, 0]);
  const minuteries = [];
  const delai = (ms) => new Promise((_, non) => minuteries.push(setTimeout(() => non(new Error("délai")), ms)));
  let prise;
  try {
    prise = connect({ hostname: hotePrise(ip), port });
    await Promise.race([prise.opened, delai(5000)]);
    const ecrire = prise.writable.getWriter();
    await ecrire.write(paquet);
    ecrire.releaseLock();
    const lire = prise.readable.getReader();
    const { value } = await Promise.race([lire.read(), delai(5000)]);
    lire.releaseLock();
    // Réponse de statut : longueur, identifiant 0, puis le JSON du serveur.
    return !!(value && value.length > 3 && [...value.slice(0, 8)].includes(0x7b));
  } catch (e) {
    return false;
  } finally {
    minuteries.forEach(clearTimeout);
    if (prise) prise.close().catch(() => {});
  }
}

// Signalisation de Geyser (NetherNet, HTTP sur TCP) à ip:port : une réponse HTTP, quelle qu'elle soit.
async function signalisationJoignable(ip, port) {
  const minuteries = [];
  const delai = (ms) => new Promise((_, non) => minuteries.push(setTimeout(() => non(new Error("délai")), ms)));
  let prise;
  try {
    prise = connect({ hostname: hotePrise(ip), port });
    await Promise.race([prise.opened, delai(5000)]);
    const ecrire = prise.writable.getWriter();
    await ecrire.write(new TextEncoder().encode("GET /v1/join HTTP/1.1\r\nHost: " + ip + ":" + port + "\r\nConnection: close\r\n\r\n"));
    ecrire.releaseLock();
    const lire = prise.readable.getReader();
    const { value } = await Promise.race([lire.read(), delai(5000)]);
    lire.releaseLock();
    return !!value && new TextDecoder().decode(value.slice(0, 5)) === "HTTP/";
  } catch (e) {
    return false;
  } finally {
    minuteries.forEach(clearTimeout);
    if (prise) prise.close().catch(() => {});
  }
}

// Met les entrées Cloudflare d'un serveur d'accord avec « voulues » ; rend { ecrites } ou le refus.
async function ecrireCloudflare(z, id, nom, voulues, commentaire, enIpv6) {
  let ecrites = 0;
  // Rien d'écrit si l'un des noms est pris : l'adresse de la box ne reste jamais seule.
  for (const v of voulues)
    if ((await entreesDns(z, v.name)).some((e) => !(e.comment || "").includes(marque(id)))) return { ok: false, erreur: "dns-pris", nom: v.name };
  for (const v of voulues) {
    const existantes = await entreesDns(z, v.name);
    if (existantes.some((e) => !(e.comment || "").includes(marque(id)))) return { ok: false, erreur: "dns-pris", nom: v.name };
    const e = existantes.find((x) => x.type === v.type);
    if (e && v.pareil(e)) continue;
    // Un CNAME ne côtoie rien sous le même nom : l'entrée de l'autre sorte (CNAME du
    // temps du relais) part juste avant.
    for (const autre of existantes)
      if (autre.type !== v.type && (v.type === "CNAME" || autre.type === "CNAME")) { await cloudflare(z, "DELETE", "/dns_records/" + autre.id); ecrites++; }
    const { pareil, ...entree } = v;
    const corps = { ttl: 1, ...entree, comment: commentaire };
    if (e) await cloudflare(z, "PATCH", "/dns_records/" + e.id, corps);
    else await cloudflare(z, "POST", "/dns_records", corps);
    ecrites++;
  }
  // j-<nom> ne sert qu'en IPv6 : le reste (seulement ce qui est à sa marque) part.
  for (const e of await entreesDns(z, nomDirect(nom)))
    if (!(enIpv6 && e.type === "AAAA") && (e.comment || "").includes(marque(id))) { await cloudflare(z, "DELETE", "/dns_records/" + e.id); ecrites++; }
  return { ecrites };
}

// Met le DNS d'accord avec celui qui héberge. N'écrit que ce qui a changé. « direct » : { ip, port } de
// l'hôte, null quand personne n'héberge ; absent, l'état gardé par le Coordinateur du serveur.
async function synchroDns(env, id, direct) {
  const registre = await lireRegistre(env, true);
  const s = registre.serveurs[id];
  const place = placeDe(registre, s);
  if (!s || !s.dns || !place) return { ok: false, erreur: "pas-de-dns" };
  const z = zoneDe(env, registre, s.dns);
  if (!z) return { ok: false, erreur: "jeton-dns" };
  if (direct === undefined) {
    const stub = env.COORD.get(env.COORD.idFromName(id));
    direct = (await (await stub.fetch(new Request("https://coordinateur/direct/cible", { headers: { "x-salon": id } }))).json()).direct || null;
  }
  const nom = s.dns, palworld = s.jeu === "palworld", enIpv6 = !!direct && direct.ip.includes(":");
  // Le port de l'emplacement seulement, ou celui de Paper sur le PC en IPv6 (PORT_PC).
  const portJava = enIpv6 ? PORT_PC : place.java;
  if (direct && (palworld ? !direct.udp || direct.port !== place.bedrock : direct.udp || direct.port !== portJava))
    return { ok: false, erreur: "port" };

  const commentaire = ("Serveur " + (palworld ? "Palworld " : "Minecraft ") + s.nom).slice(0, 55) + " " + marque(id);   // 100 caractères au plus
  const ip = direct && !enIpv6 ? direct.ip : ADRESSE_GAREE;
  const voulues = [{ type: "A", name: nom, content: ip, proxied: false, ttl: TTL_DIRECT,
    pareil: (e) => e.content === ip && e.ttl === TTL_DIRECT && !e.proxied }];
  if (enIpv6 && !palworld)
    voulues.push({ type: "AAAA", name: nomDirect(nom), content: direct.ip, proxied: false, ttl: TTL_DIRECT,
      pareil: (e) => memeIpv6(e.content, direct.ip) && e.ttl === TTL_DIRECT && !e.proxied });
  const cible = enIpv6 ? nomDirect(nom) : nom;
  if (!palworld)
    voulues.push({ type: "SRV", name: "_minecraft._tcp." + nom, data: { priority: 0, weight: 5, port: portJava, target: cible },
      ttl: TTL_DIRECT, pareil: (e) => e.data && e.data.port === portJava && memeHote(e.data.target, cible) && e.ttl === TTL_DIRECT });

  const ecrit = z.chez === "desec" ? { ecrites: await ecrireDesec(z, nom, voulues) } : await ecrireCloudflare(z, id, nom, voulues, commentaire, enIpv6);
  if (ecrit.erreur) return ecrit;
  const ecrites = ecrit.ecrites;

  const adresses = palworld ? { palworld: nom + ":" + place.bedrock } : { java: nom, bedrock: nom, portBedrock: String(place.bedrock) };
  // NetherNet : les joueurs Bedrock passent par l'adresse Warden notée par noterBedrock.
  // Geyser à son port (s.bedrockIntegre) : même nom que Java, au port Bedrock de l'emplacement.
  const vieilles = s.adresses || {};
  if (bedrockWarden(s) && !palworld) Object.assign(adresses, { bedrock: vieilles.bedrock, portBedrock: vieilles.portBedrock, nethernet: true });
  // Consoles : le compte Xbox noté par noterConsole, que ses amis voient dans l'onglet Amis.
  if (vieilles.console) adresses.console = vieilles.console;
  if (JSON.stringify(adresses) !== JSON.stringify(s.adresses || {})) {
    s.adresses = adresses;
    s.maj = Date.now();
    await ecrireRegistre(env, registre);
  }
  return { ok: true, ecrites, adresses };
}

// Un joueur qui héberge demande la synchro à chaque mise en ligne : une fois par minute au
// plus et par serveur, pour ne pas épuiser les appels à Cloudflare.
const derniereSynchroDns = new Map();

// Adresse Warden (<nom>.wdn.gg, port 443), que seul le journal de Geyser donne (champ « bedrock » de /dns).
// Rien d'autre n'est accepté.
function adresseWarden(v) {
  const m = typeof v === "string" && v.trim().toLowerCase().match(/^([a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?\.wdn\.gg)(?::(\d{1,5}))?$/);
  if (!m) return null;
  const port = m[3] ? parseInt(m[3], 10) : 443;
  return port >= 1 && port <= 65535 ? { hote: m[1], port: String(port) } : null;
}

// Les joueurs Bedrock passent-ils par l'adresse Warden ? Plus quand Geyser répond au port Bedrock de
// l'emplacement (bedrockIntegre) ; une appli d'avant renote Warden.
function bedrockWarden(s) {
  return !!(s.adresses || {}).nethernet && !s.bedrockIntegre;
}

// Vrai si le registre a changé.
async function noterBedrock(env, id, adr) {
  const registre = await lireRegistre(env, true);
  const s = registre.serveurs[id];
  if (!s) return false;
  const a = s.adresses || {};
  if (bedrockWarden(s) && a.bedrock === adr.hote && String(a.portBedrock) === adr.port) return false;
  s.adresses = { ...a, bedrock: adr.hote, portBedrock: adr.port, nethernet: true };
  delete s.bedrockIntegre;
  s.maj = Date.now();
  await ecrireRegistre(env, registre);
  return true;
}

// Geyser répond au port Bedrock de l'emplacement : vrai si le registre a changé (synchroDns refait
// ensuite les adresses, même nom que Java).
async function noterBedrockIntegre(env, id) {
  const registre = await lireRegistre(env, true);
  const s = registre.serveurs[id];
  if (!s || s.bedrockIntegre || !placeDe(registre, s)) return false;
  s.bedrockIntegre = true;
  s.maj = Date.now();
  await ecrireRegistre(env, registre);
  return true;
}

// Pseudo Xbox du serveur (MCXboxBroadcast), lu dans le journal de l'hébergeur (champ « console » de /dns) :
// lettres, chiffres, espaces, suffixe « #123 ».
function pseudoXbox(v) {
  const t = typeof v === "string" ? v.trim() : "";
  return /^[A-Za-z0-9][A-Za-z0-9 ]{0,15}(#\d{1,4})?$/.test(t) ? t : null;
}

// Vrai si le registre a changé.
async function noterConsole(env, id, pseudo) {
  const registre = await lireRegistre(env, true);
  const s = registre.serveurs[id];
  if (!s) return false;
  const a = s.adresses || {};
  if (a.console === pseudo) return false;
  s.adresses = { ...a, console: pseudo };
  s.maj = Date.now();
  await ecrireRegistre(env, registre);
  return true;
}

// Le site prouve qui il est par le secret CLE_SITE (PREUVE_SITE s'il a été refait sous ce cloud, Installation.cs), et donne
// l'IP et la session du visiteur ; sans ce secret, rien. Une
// connexion reconnue laisse voir un serveur et y jouer, jamais y changer quelque chose : il faut le compte ou le code.
async function routesSite(req, env, url) {
  if (!(await cleEgale(req.headers.get("x-site-cle"), env.PREUVE_SITE || env.CLE_SITE))) return json({ erreur: "site" }, 403);
  if (url.pathname === "/site/compte/invitation" && req.method === "POST") return invitationPour(req, env);
  if (url.pathname === "/site/canal" || url.pathname.startsWith("/site/compte")) return routesCompte(req, env, url, prefixeIp(req.headers.get("x-ip-visiteur") || ""));
  const ip = req.headers.get("x-ip-visiteur") || "";
  const registre = await lireRegistre(env);
  if (url.pathname === "/site/mes-serveurs" && req.method === "GET") return mesServeurs(env, registre, ip, req.headers.get("x-session"));
  if (url.pathname === "/site/adresses" && req.method === "POST") return adressesPour(req, env, registre, ip);
  if (url.pathname === "/site/cestmoi" && req.method === "POST") return cestMoi(req, env, registre);
  if (url.pathname === "/site/serveurs" && req.method === "GET") return tousLesServeurs(env, registre);
  let id, corps = null;
  if (url.pathname === "/site/reconnu" && req.method === "GET") id = url.searchParams.get("id");
  else if (url.pathname === "/site/reperes" && req.method === "POST") { corps = await req.json().catch(() => ({})); id = corps.id; }
  else return json({ erreur: "route" }, 404);
  const reconnu = !!serveurPublic(registre, id) && await duCompte(env, req, id);
  if (url.pathname === "/site/reconnu") return json({ reconnu });
  if (!reconnu) return json({ ok: false, erreur: "code" }, 403);
  return routeReperes(new Request(req.url, { method: "POST", headers: { "content-type": "application/json" }, body: JSON.stringify(corps) }), env, id, registre);
}

const duCompte = async (env, req, id) => ((await lireCompte(env, req.headers.get("x-session")).catch(() => ({}))).serveurs || []).includes(id);

// « Laisser entrer » : qui a le code ou ce serveur dans son compte ouvre au joueur refusé la connexion d'où il vient d'essayer.
// Sans « pseudo » : les essais refusés.
async function cestMoi(req, env, registre) {
  const corps = await req.json().catch(() => ({})), { id, code } = corps;
  if (!serveurPublic(registre, id)) return json({ ok: false, erreur: "absent" }, 404);
  const parCode = typeof code === "string" && (serveurDuCode(registre, code) === id || serveurDuCode(await lireRegistre(env, true), code) === id);
  if (!parCode && !(await duCompte(env, req, id))) return json({ ok: false, erreur: "code" }, 403);
  const { compte } = await lireInvitation(env, req.headers.get("x-session"), id, req.headers.get("x-cle-avant")).catch(() => ({}));
  return env.COORD.get(env.COORD.idFromName(id)).fetch(new Request("https://coordinateur/acces/cestmoi", { method: "POST",
    headers: { "x-salon": id, "x-compte": compte || "", "content-type": "application/json" }, body: JSON.stringify({ pseudo: corps.pseudo, quand: corps.quand, ip: req.headers.get("x-ip-visiteur") || "" }) }));
}

// « Mes serveurs » : les serveurs publics où cette connexion est reconnue. Un Coordinateur par serveur, en
// parallèle ; un serveur qui ne répond pas est laissé de côté.
async function mesServeurs(env, registre, ip, temoin) {
  const compte = await lireCompte(env, temoin).catch(() => ({}));
  const siens = new Set(compte.serveurs || []);
  if (!ipValide(ip) && !siens.size) return json({ serveurs: [] });
  const ids = Object.keys(registre.serveurs || {}).filter((id) => serveurPublic(registre, id)).slice(0, 60);
  const liste = await Promise.all(ids.map(async (id) => {
    try {
      const s = registre.serveurs[id];
      const v = await accesDe(env, id, "mien", ip);
      if (v.reconnu && v.vue) return await resumeServeur(env, id, s, v.vue);
      return siens.has(id) ? await resumeServeur(env, id, s, await etatDe(env, id)) : null;
    } catch (e) { return null; }
  }));
  return json({ maintenant: Date.now(), serveurs: liste.filter(Boolean) });
}

// Cette connexion est-elle reconnue ? « reconnu » : { reconnu } ; « mien » : la vue du serveur avec.
async function accesDe(env, id, route, ip) {
  const r = await env.COORD.get(env.COORD.idFromName(id)).fetch(new Request("https://coordinateur/acces/" + route, {
    method: "POST", headers: { "x-salon": id, "content-type": "application/json" }, body: JSON.stringify({ ip }),
  }));
  return r.json().catch(() => ({}));
}

const etatDe = async (env, id) => (await env.COORD.get(env.COORD.idFromName(id)).fetch(new Request("https://coordinateur/etat", { headers: { "x-salon": id } }))).json();

// Les adresses d'un serveur, telles qu'on les tape en jeu.
function adressesDe(s) {
  const a = adressesSelonBedrock(s), adresses = {};
  for (const k of ["java", "bedrock", "portBedrock", "console", "palworld"]) if (typeof a[k] === "string" && a[k]) adresses[k] = a[k].slice(0, 120);
  if (a.nethernet) adresses.nethernet = true;
  return adresses;
}

// L'adresse vise la box de l'hôte : la page publique ne la donne pas. Elle s'ouvre avec le
// code, au compte connecté qui l'a, ou à une connexion reconnue.
async function adressesPour(req, env, registre, ip) {
  const corps = await req.json().catch(() => ({}));
  const s = serveurPublic(registre, corps.id);
  if (!s) return json({ erreur: "absent" }, 404);
  // Le mot de passe Palworld part avec, sauf à une connexion seulement reconnue : un invité joue sans Cloudex.
  const donner = async (invite = true) => json({ ok: true, adresses: adressesDe(s), ...(invite && s.palworld ? { motDePasse: await motDePassePalworld(env, corps.id, s) } : {}) });
  if (corps.code !== undefined) {
    if (typeof corps.code === "string" && serveurDuCode(registre, corps.code) === corps.id) return donner();
    // Code tout juste changé par l'admin : le registre de cette instance est peut-être ancien.
    registre = await lireRegistre(env, true);
    return typeof corps.code === "string" && serveurDuCode(registre, corps.code) === corps.id ? donner() : json({ ok: false, erreur: "code" }, 403);
  }
  const compte = await lireCompte(env, req.headers.get("x-session")).catch(() => ({}));
  if ((compte.serveurs || []).includes(corps.id)) return donner();
  if (ipValide(ip) && (await accesDe(env, corps.id, "reconnu", ip)).reconnu) return donner(false);
  return json({ ok: false, erreur: "code" });
}

// « Inviter » sans PC allumé : le code d'un serveur du compte connecté, s'il a la permission. Même réponse que l'ordre « inviter »
// de l'appli (CanalPoste.cs).
async function invitationPour(req, env) {
  const { id } = (await req.json().catch(() => null)) || {}, r = await lireInvitation(env, req.headers.get("x-session"), id, req.headers.get("x-cle-avant"));
  if (r.erreur) return json({ ok: false, erreur: r.erreur }, r.erreur === "session" ? 401 : 409);
  if (!(await droitsDuServeur(env, id, r.compte)).inviter) return json({ ok: false, erreur: "droit" }, 409);
  const s = propre((await lireRegistre(env, true)).serveurs, id);   // le mot de passe change avec le code
  return json({ ok: true, code: r.code, motDePasse: s && s.palworld ? await motDePassePalworld(env, id, s) : null });
}

// Un serveur en une ligne ou une carte (menu « Mes serveurs », accueil d'une installation guidée).
async function resumeServeur(env, id, s, vue) {
  const h = vue.hebergeur, tus = h ? await nomsCaches(env, id, s, vue.generation) : null;
  return {
    id, nom: s.nom, jeu: s.jeu || "minecraft",
    hebergeur: h ? {
      pseudo: texteCourt(h.pseudo, 40), etat: texteCourt(h.etat, 20), depuis: nombreOuNull(h.depuis),
      muet: Number.isFinite(h.signal) && vue.maintenant - h.signal > HOTE_MUET,
      joueurs: Array.isArray(h.joueurs) ? sansCaches(h.joueurs, tus).slice(0, 20).map((j) => texteCourt(j, 40)) : [],
    } : null,
    majMonde: nombreOuNull(vue.majMonde), parQui: texteCourt(vue.parQui, 40),
  };
}

// L'accueil du site d'une installation guidée : tous ses serveurs publics, sans leur adresse. Derrière
// CLE_SITE : une installation faite avec les scripts ne montre pas cette liste. Un serveur qui ne répond pas
// garde sa carte (panne).
async function tousLesServeurs(env, registre) {
  const ids = Object.keys(registre.serveurs || {}).filter((id) => serveurPublic(registre, id)).slice(0, 60);
  const serveurs = await Promise.all(ids.map(async (id) => {
    const s = registre.serveurs[id];
    try { return await resumeServeur(env, id, s, await etatDe(env, id)); }
    catch (e) { return { id, nom: s.nom, jeu: s.jeu || "minecraft", panne: true }; }
  }));
  return json({ maintenant: Date.now(), serveurs });
}

// Une appli avec le code vue sur cette connexion, ou un joueur accepté depuis là.
function connexionReconnue(a, ipVisiteur) {
  const ip = prefixeIp(ipVisiteur);
  // Un joueur entré tout seul (par : null) n'ouvre rien sur le site : n'importe qui peut taper l'adresse. Ni un joueur
  // d'avant le dernier changement de code (oublie).
  // Une connexion change de mains : seule compte celle d'où il est venu il y a peu.
  const t = Date.now(), siennes = (j) => Object.entries(j.ips || {}).filter(([, q]) => t - q < ACCES_MEME).map(([x]) => x);
  const connues = [...Object.keys(a.applis), ...Object.values(a.joueurs).filter((j) => j.par != null && !j.oublie).flatMap(siennes)];
  return !!ip && connues.some((x) => prefixeIp(x) === ip);
}

// Même connexion : même IPv4, ou même /64 en IPv6 (adresses temporaires d'un même PC).
function groupesIpv6(ip) {
  const [g, d] = ip.toLowerCase().split("::");
  const gauche = g ? g.split(":") : [], droite = d !== undefined && d ? d.split(":") : [];
  const groupes = d === undefined ? gauche : [...gauche, ...Array(Math.max(0, 8 - gauche.length - droite.length)).fill("0"), ...droite];
  return groupes.map((x) => x.replace(/^0+(?=.)/, ""));
}
const prefixeIp = (ip) => (ip.includes(":") ? groupesIpv6(ip).slice(0, 4).join(":") + "::/64" : ip);
// null : l'une en IPv4, l'autre en IPv6 (souvent le jeu et le navigateur d'un même PC), on ne sait pas.
const memeConnexion = (x, y) => (!ipValide(y) || x.includes(":") !== y.includes(":") ? null : prefixeIp(x) === prefixeIp(y));
const finIpv6 = (ip) => groupesIpv6(ip).slice(4).join(":");
// Une table rangée par connexion (IP complètes d'avant, ou préfixes) : la clé de cette connexion, ou undefined.
const cleConnexion = (table, ip) => {
  if (!table || !ip) return undefined;
  if (Object.hasOwn(table, ip)) return ip;
  const p = prefixeIp(ip);
  return Object.keys(table).find((x) => prefixeIp(x) === p);
};

// Lecture d'une table par une clé venue du client (pseudo, identifiant) : seulement ce que la table
// contient vraiment. Sans cela « constructor » ou « __proto__ » rendent ce que tout objet hérite.
const propre = (table, cle) => (table != null && Object.hasOwn(table, cle) ? table[cle] : undefined);
// Un pseudo qui peut servir de clé : « __proto__ » changerait le prototype de la table au lieu d'y entrer.
const cleSure = (pseudo) => typeof pseudo === "string" && pseudo.toLowerCase() !== "__proto__";
// Adresse tapée par le joueur (poignée de main de Minecraft, « nom:port » possible) : un de nos noms ?
const nomDuServeur = (nom, domaines) => {
  if (typeof nom !== "string" || nom.length > 255) return false;
  const n = nom.split("\0")[0].replace(/:\d+$/, "").replace(/\.$/, "").toLowerCase();
  return [DOMAINE, ...domaines].some((d) => d && n.endsWith("." + d)) && /^([a-z0-9-]+\.)+[a-z0-9-]+$/.test(n);
};
const ipValide = (ip) => typeof ip === "string" && ip.length <= 45 && (/^\d{1,3}(\.\d{1,3}){3}$/.test(ip) || /^[0-9a-f:]+$/i.test(ip));

// Pseudos vus en jeu sur un serveur (Java : lettres, chiffres, « _ ») : seuls ceux-là peuvent
// faire dire « Machin veut jouer ». Vrai si la liste a changé.
// Ce que lit un joueur refusé : ce qui s'est passé, pour qui, et quoi faire. Rédigé ici seulement, les gardes
// (plugins Paper et PvP, agent Fabric/NeoForge) l'affichent tel quel ; une garde d'avant a ses propres phrases.
function messageEntree(r, pseudo, nom) {
  const n = nom || "ce serveur", ecris = (p) => "Écris " + p + " dans ton launcher, puis reconnecte-toi.";
  switch (r.cas || r.raison) {
    case "refuse": return { titre: "Tu es banni de " + n, texte: r.motif ? "Raison : " + r.motif : "Le pseudo " + pseudo + " est banni.",
      faire: "Pour revenir, demande à l'hôte de te débannir." };
    case "connexion": return { titre: "Ta connexion est bannie de " + n, texte: (r.autre || "Un joueur banni") + " a joué depuis cette connexion Internet.",
      faire: "Ce n'est pas toi ? Demande à l'hôte de débannir " + (r.autre || "ce joueur") + "." };
    case "pris": return { titre: "Le pseudo " + pseudo + " est déjà pris sur " + n, texte: "Son joueur vient d'une autre connexion Internet.",
      faire: "C'est toi ? Ouvre le lien d'invitation, clique « Laisser entrer », puis reconnecte-toi.\nPas de lien ? Demande-le à l'hôte.\nSinon, choisis un autre pseudo." };
    case "garde": return { titre: "Le pseudo " + pseudo + " est réservé sur " + n, texte: "Il est gardé pour l'hôte ou un joueur du serveur.",
      faire: "C'est toi ? Ouvre le lien d'invitation, clique « Laisser entrer », puis reconnecte-toi.\nPas de lien ? Demande-le à l'hôte.\nSinon, choisis un autre pseudo." };
    case "casse": return { titre: "Ici, ton pseudo s'écrit " + r.autre,
      texte: "Avec " + pseudo + ", tu commences un nouveau personnage.", faire: ecris(r.autre) + "\nPour garder " + pseudo + ", reconnecte-toi, puis demande à l'hôte de transférer ton personnage." };
    case "renomme": return { titre: "Le personnage de " + pseudo + " est passé à " + r.autre, texte: "Avec " + pseudo + ", tu commences un nouveau personnage.", faire: ecris(r.autre) + "\nPour garder " + pseudo + ", reconnecte-toi." };
    case "plein": return { titre: "Trop de nouveaux pseudos aujourd'hui", texte: "Ta connexion en a déjà créé " + ACCES_NOUVEAUX_PAR_IP + " sur " + n + ".",
      faire: "Reviens avec l'un d'eux, ou réessaie demain." };
    case "complet": return { titre: "La liste des joueurs de " + n + " est pleine", texte: "Aucun nouveau pseudo ne peut entrer.", faire: "Préviens l'hôte." };
    case "adresse": return { titre: "Ce n'est pas la bonne adresse", texte: "Tu as tapé une adresse IP, qui change avec l'hôte.",
      faire: "Connecte-toi avec l'adresse que tes potes t'ont donnée." };
  }
  return null;
}

// ------------------------------------------------------------ bannir et débannir dans la liste d'entrée

// Une connexion où joue quelqu'un d'autre n'est jamais fermée. Rend les pseudos de ceux qui la partagent.
function fermerConnexions(a, cle, ips, t) {
  const partage = new Set();
  for (const ip of ips) {
    const autres = Object.entries(a.joueurs).filter(([k, j]) => k !== cle && cleConnexion(j.ips, ip) !== undefined).map(([, j]) => j.pseudo);
    if (autres.length) autres.forEach((p) => partage.add(p)); else a.ipsRefusees[ip] = t;
  }
  return [...partage];
}

// Ce qu'un joueur était avant d'être refusé, pour le redevenir : qui l'a fait entrer, et s'il était reconnu.
const avantRefus = (connu) => (connu ? { parAvant: connu.par ?? null, ...(connu.oublie ? { oublie: true } : {}) } : {});

function bannirAcces(a, cle, pseudo, t, plus) {
  const connu = propre(a.joueurs, cle), ips = { ...((connu && connu.ips) || {}) };
  a.refuses[cle] = { pseudo: connu ? connu.pseudo : pseudo, par: null, quand: t, ip: null, ips, ...avantRefus(connu), ...plus };
  delete a.joueurs[cle];
  return fermerConnexions(a, cle, Object.keys(ips), t);
}

// Débanni : il redevient ce qu'il était, connexions et pseudo gardé compris. Jamais venu : il redevient un inconnu, sinon son
// pseudo lui serait fermé.
// « essais » : connexions d'où quelqu'un a tapé son pseudo pendant le bannissement, rouvertes sans lui être données.
function debannirAcces(a, cle, par, t) {
  const r = propre(a.refuses, cle);
  if (!r) return;
  delete a.refuses[cle];
  const siennes = { ...(r.ips || {}) };
  if (r.ip && siennes[r.ip] === undefined) siennes[r.ip] = t;
  const encore = Object.values(a.refuses).flatMap((x) => [...Object.keys(x.ips || {}), ...Object.keys(x.essais || {}), x.ip]);
  for (const ip of [...Object.keys(siennes), ...Object.keys(r.essais || {})]) if (!encore.includes(ip)) delete a.ipsRefusees[ip];
  const etait = r.parAvant !== undefined;   // absent : refusé avant que ce soit noté, ou jamais venu
  if ((etait || Object.keys(siennes).length) && Object.keys(a.joueurs).length < ACCES_JOUEURS_MAX)
    a.joueurs[cle] = { pseudo: r.pseudo, ips: siennes, par: etait ? r.parAvant : par || null, quand: t, ...(r.oublie ? { oublie: true } : {}) };
}

// Tables qui se remplissent toutes seules : les plus récents restent. Les connexions d'un banni partent les dernières.
function bornerAcces(a) {
  const garder = (table, max, rang) => {
    const cles = Object.keys(table || {});
    if (cles.length > max) for (const k of cles.sort((x, y) => rang(y) - rang(x)).slice(max)) delete table[k];
  };
  garder(a.prevenus, ACCES_PREVENUS_MAX, (k) => a.prevenus[k]);
  garder(a.nouveaux, ACCES_IPS_MAX, (k) => a.nouveaux[k].nb * 1e14 + a.nouveaux[k].depuis);
  if (Object.keys(a.ipsRefusees || {}).length > ACCES_IPS_MAX) {
    const bannies = new Set(Object.values(a.refuses).flatMap((r) => [...Object.keys(r.ips || {}), r.ip]));
    garder(a.ipsRefusees, ACCES_IPS_MAX, (k) => (bannies.has(k) ? 1e14 : 0) + a.ipsRefusees[k]);
  }
}

const dernierPassage = (j) => Math.max(0, ...Object.values(j.ips || {}));
// Le réseau d'une connexion : en IPv6, le /48 qu'une même personne obtient sans peine.
const reseau = (ip) => (ip.includes(":") ? groupesIpv6(ip).slice(0, 3).join(":") : ip);
// Par réseau, combien de pseudos entrés seuls : beaucoup, ce sont des robots.
function compterReseaux(a) {
  const n = new Map();
  for (const j of Object.values(a.joueurs)) if (j.par == null) for (const r of new Set(Object.keys(j.ips || {}).map(reseau))) n.set(r, (n.get(r) || 0) + 1);
  return n;
}
const voisins = (j, reseaux) => Math.max(0, ...Object.keys(j.ips || {}).map((ip) => reseaux.get(reseau(ip)) || 0));
// Entré seul, et jamais revenu un autre jour ou venu d'un réseau de robots.
const dePassage = (j, n) => j.par == null && !j.renomme && (dernierPassage(j) - (j.quand || 0) < ACCES_PASSAGE || n > 5);

// La liste est-elle pleine ? Ceux de passage laissent leur place, les réseaux de robots d'abord. Venu aujourd'hui d'un réseau
// calme, un joueur garde la sienne : son pseudo serait libre pour un autre.
function listePleine(s, t) {
  const a = s.acces, trop = Object.keys(a.joueurs).length - ACCES_JOUEURS_MAX + 1;
  if (trop <= 0) return false;
  const enJeu = new Set(((s.verrou && s.verrou.joueurs) || []).map((x) => String(x).toLowerCase())), reseaux = compterReseaux(a);
  const passage = Object.entries(a.joueurs).map(([k, j]) => ({ k, j, vu: dernierPassage(j), n: voisins(j, reseaux) }))
    .filter(({ k, j, vu, n }) => vu && !enJeu.has(k) && dePassage(j, n) && (n > 2 || t - vu > ACCES_PASSAGE))
    .sort((x, y) => y.n - x.n || x.vu - y.vu).slice(0, trop);
  for (const { k } of passage) delete a.joueurs[k];
  return passage.length < trop;
}

// Pseudos à garder pour leur joueur, même s'il n'est jamais entré par Internet : l'hôte, les opérateurs.
function reserverPseudos(a, noms, t) {
  for (const nom of noms) {
    const cle = String(nom).toLowerCase();
    if (!/^[A-Za-z0-9_]{1,16}$/.test(nom) || !cleSure(cle) || propre(a.refuses, cle) || propre(a.joueurs, cle)) continue;
    if (Object.keys(a.joueurs).length < ACCES_JOUEURS_MAX) a.joueurs[cle] = { pseudo: nom, ips: {}, par: null, quand: t };
  }
}

// Entré avant que la liste soit faite : un pseudo jamais vu garde sa connexion, qui l'y attend (amorcerAcces).
function noterProvisoire(s, pseudo, ip, t) {
  const cle = pseudo.toLowerCase(), p = s.provisoires || {}, deja = Object.values(p);
  if (propre(s.connus, cle) || propre(p, cle) || deja.length >= ACCES_PROVISOIRES || deja.filter((x) => x.ip === ip).length >= ACCES_NOUVEAUX_PAR_IP) return false;
  p[cle] = { pseudo, ip, quand: t };
  s.provisoires = p;
  return true;
}

function noterConnus(s, noms) {
  const c = s.connus || (s.connus = {});
  let change = false;
  for (const n of noms) {
    const nom = String(n == null ? "" : n).trim();
    if (!/^[A-Za-z0-9_]{1,16}$/.test(nom) || !cleSure(nom) || propre(c, nom.toLowerCase()) === nom) continue;
    c[nom.toLowerCase()] = nom;
    change = true;
  }
  const cles = Object.keys(c);
  for (const k of cles.slice(0, Math.max(0, cles.length - CONNUS_MAX))) delete c[k];
  return change;
}

// Code changé : les connexions reconnues avec l'ancien ne le sont plus. Faux si le serveur n'a pas répondu.
async function oublierConnexions(env, id) {
  for (let essai = 0; essai < 3; essai++) {
    try {
      const r = await env.COORD.get(env.COORD.idFromName(id)).fetch(new Request("https://coordinateur/admin/oublier", { method: "POST", headers: { "x-salon": id }, body: "{}" }));
      if (r.ok) return true;
    } catch (e) {}
  }
  return false;
}

const reglerDroits = (env, id, requete, compte) => env.COORD.get(env.COORD.idFromName(id)).fetch(new Request("https://coordinateur/admin/droits",
  { ...requete, headers: { "x-salon": id, "x-compte": compte || "", "x-est-admin": "1", "content-type": "application/json" } }));
async function routesAdmin(req, env, url) {
  const registre = await lireRegistre(env, true);
  if (url.pathname === "/admin/serveurs" && req.method === "GET") {
    // relaisLibres : l'appli de l'admin d'avant le retrait de playit s'en sert pour demander « relais: libre ».
    return json({ ...registre, relaisLibres: placeLibre(registre) ? 1 : 0 });
  }
  if (url.pathname === "/admin/serveur" && req.method === "POST") {
    const corps = await req.json().catch(() => ({}));
    if (!idValide(corps.id)) return json({ erreur: "id" }, 400);
    // nouveau : création depuis l'appli, l'identifiant ne doit pas déjà servir. Celui d'un serveur
    // supprimé non plus : ses mondes sont encore là, le nouveau repartirait de sa dernière génération.
    // Ni la page d'un autre : ses liens déjà envoyés mèneraient au nouveau.
    if (corps.nouveau && (serveurDeLaPage(registre, corps.id) || (registre.supprimes || {})[corps.id])) return json({ erreur: "existe" }, 409);
    if ((registre.supprimes || {})[corps.id] && !registre.serveurs[corps.id]) return json({ erreur: "supprime" }, 409);
    const avant = registre.serveurs[corps.id] || { cree: Date.now() };
    const s = { ...avant, maj: Date.now() };
    if (typeof corps.nom === "string" && corps.nom.trim()) s.nom = corps.nom.trim().slice(0, 40);
    const page = nomEnAdresse(avant.nom), neuve = nomEnAdresse(s.nom);
    if (page && page !== neuve) {
      s.pages = { ...avant.pages, [page]: pageDepuis(avant, page) };
      s.pages[neuve] = s.pages[neuve] || s.maj;
    }
    if (!s.nom) return json({ erreur: "nom" }, 400);
    if (corps.jeu !== undefined) {
      if (!JEUX.includes(corps.jeu)) return json({ erreur: "jeu" }, 400);
      // Le jeu d'un serveur ne change pas : ses adresses et son dossier ne
      // serviraient pas à l'autre jeu. On en crée un nouveau.
      if (registre.serveurs[corps.id] && (avant.jeu || "minecraft") !== corps.jeu)
        return json({ erreur: "jeu-change", jeu: avant.jeu || "minecraft" }, 409);
      if (corps.jeu === "minecraft") delete s.jeu;
      else s.jeu = corps.jeu;
    }
    // Palworld : identifiant du monde (fixé à la création : celui d'un monde importé, sinon un
    // nouveau) et mot de passe du jeu (tiré au sort s'il manque, changeable ensuite).
    if (s.jeu === "palworld") {
      const p = corps.palworld && typeof corps.palworld === "object" ? corps.palworld : {};
      const avantP = avant.palworld || {};
      if (p.monde !== undefined && !mondePalworldValide(p.monde)) return json({ erreur: "monde" }, 400);
      if (p.monde !== undefined && avantP.monde && p.monde !== avantP.monde) return json({ erreur: "monde-change" }, 409);
      if (p.motDePasse !== undefined && !motDePassePalworldValide(p.motDePasse)) return json({ erreur: "mot-de-passe" }, 400);
      s.palworld = {
        monde: avantP.monde || p.monde || nouveauMondePalworld(),
        motDePasse: p.motDePasse || (!corps.nouveauCode && avantP.motDePasse) || nouveauCode(),
      };
      if (avantP.motDePasse && avantP.motDePasse !== s.palworld.motDePasse) {
        const h = await quiHeberge(env, corps.id).catch(() => null);
        if (h && h.depuis) s.palworld.enCours = { motDePasse: await motDePassePalworld(env, corps.id, avant), machine: h.machine, depuis: h.depuis };
      } else if (avantP.enCours) s.palworld.enCours = avantP.enCours;
    }
    // Monde Minecraft importé : l'empreinte que l'appli en a tirée, pour le reconnaître.
    if (corps.origine !== undefined) {
      if (typeof corps.origine !== "string" || !/^[0-9a-f]{32}$/.test(corps.origine)) return json({ erreur: "origine" }, 400);
      s.origine = corps.origine;
    }
    // Le même monde ne s'enregistre pas deux fois : il est déjà ce serveur-là.
    if (corps.nouveau) {
      const deja = Object.entries(registre.serveurs).find(([, x]) => (s.origine && x.origine === s.origine)
        || (s.palworld && x.palworld && x.palworld.monde === s.palworld.monde));
      if (deja) return json({ erreur: "monde-pris", id: deja[0], nom: deja[1].nom }, 409);
    }
    if (corps.adresses && typeof corps.adresses === "object") s.adresses = corps.adresses;
    if (typeof corps.bedrock === "boolean") s.bedrock = corps.bedrock;
    // Serveur PvP créé par l'appli : connu avant son premier envoi (ensuite, genreDe le voit dans le monde).
    if (corps.nouveau && corps.genre === "pvp" && !s.jeu) s.genre = "pvp";
    // dns : sous-domaine de <domaine> que l'appli tient à jour (null : plus aucun).
    if (corps.dns === null) delete s.dns;
    else if (corps.dns !== undefined) {
      if (!sousDomaineValide(corps.dns, corps.id)) return json({ erreur: "sous-domaine" }, 400);
      // domaine : celui choisi dans l'appli ; sinon celui que son adresse avait, sinon le premier.
      const domaine = corps.domaine !== undefined ? String(corps.domaine).toLowerCase()
        : avant.dns && avant.dns.startsWith(corps.dns + ".") ? avant.dns.slice(corps.dns.length + 1) : Object.keys(domainesDe(env, registre))[0];
      const nom = corps.dns + "." + domaine, z = zoneDe(env, registre, nom);
      if (!z || z.domaine !== domaine) return json({ erreur: "jeton-dns" }, 409);
      // « j-survie » est aussi le nom que prend l'IPv6 de « survie ».
      const autre = Object.entries(registre.serveurs).find(([i, x]) => i !== corps.id && x.dns && (x.dns === nom || avant.dns !== nom && (nomDirect(x.dns) === nom || x.dns === nomDirect(nom))));
      let libre;
      try { libre = !autre && await dnsLibre(z, corps.id, nom, avant.dns === nom); }
      catch (e) { return json({ erreur: "dns", detail: String(e && e.message || e) }, 409); }
      if (!libre) return json({ erreur: "dns-pris", nom }, 409);
      s.dns = nom;
    }
    // relais : « libre », le premier emplacement libre (création et « Lui donner une adresse » dans l'appli).
    if (corps.relais === "libre") {
      if (!s.dns) return json({ erreur: "sous-domaine" }, 400);
      if (!zoneDe(env, registre, s.dns)) return json({ erreur: "jeton-dns" }, 409);
      if (s.relais) return json({ erreur: "deja-adresse" }, 409);
      s.relais = placeLibre(registre);
      if (!s.relais) return json({ erreur: "relais-plein" }, 409);
    } else if (corps.relais !== undefined) return json({ erreur: "relais" }, 400);
    // essai : tout vérifier sans rien enregistrer (l'appli le fait avant de télécharger quoi que ce soit).
    if (corps.essai) return json({ ok: true, essai: true, modpacks: true });
    const codeChange = !!s.code && !!corps.nouveauCode;
    if (codeChange) s.codeChange = Date.now();   // l'ancienne clé partagée n'ouvre plus ce serveur
    if (!s.code || corps.nouveauCode) {
      do s.code = nouveauCode(); while (codePris(registre, s.code));
    }
    // Avant le registre : un serveur ne s'ouvre jamais avec les permissions d'avant.
    if (!registre.serveurs[corps.id]) {
      const r = await reglerDroits(env, corps.id, { method: "POST", body: JSON.stringify({ qui: "tous", droits: DROITS_NEUF }) });
      if (!r.ok) return json({ erreur: "droits" }, 503);
    }
    derniereSynchroDns.delete(corps.id);
    registre.serveurs[corps.id] = s;
    await ecrireRegistre(env, registre);
    // Son nom d'avant ne vise plus personne.
    if (avant.dns && avant.dns !== s.dns) await effacerDns(zoneDe(env, registre, avant.dns), corps.id, avant.dns).catch((e) => console.error("ancien nom : " + (e && e.message || e)));
    const oubli = !codeChange || await oublierConnexions(env, corps.id);
    return json({ ok: true, id: corps.id, ...s, ...(oubli ? {} : { connexionsGardees: true }) });
  }
  // Supprime un serveur pour tout le monde. Rien n'est effacé : ses mondes restent, son identifiant reste
  // pris. Personne ne doit l'héberger ; « principal » ne se supprime pas.
  if (url.pathname === "/admin/supprimer" && req.method === "POST") {
    const corps = await req.json().catch(() => ({}));
    if (!idValide(corps.id) || !registre.serveurs[corps.id]) return json({ erreur: "absent" }, 404);
    if (corps.id === "principal") return json({ erreur: "principal" }, 409);
    const s = registre.serveurs[corps.id];
    // Il rend son emplacement (noté dans relaisAvant : /admin/restaurer le lui redonne s'il est encore
    // libre) et ses entrées DNS partent.
    const avecDns = !!s.dns && !!(s.relais || s.playit), z = zoneDe(env, registre, s.dns);
    if (avecDns && !z) return json({ erreur: "jeton-dns" }, 409);
    const avant = await quiHeberge(env, corps.id).catch(() => ({ pseudo: "?" }));   // dans le doute, on n'y touche pas
    if (avant) return json({ erreur: "heberge", pseudo: avant.pseudo }, 409);
    // Le code cesse de marcher d'abord, puis on revérifie. Celui qui a pris
    // la place entre-temps garde le serveur, qui revient tel quel dans la liste.
    const remettre = async () => {
      const r = await lireRegistre(env, true);
      const parti = (r.supprimes || {})[corps.id];
      if (!parti || r.serveurs[corps.id]) return;
      const { supprime, ...remis } = parti;
      r.serveurs[corps.id] = remis;
      delete r.supprimes[corps.id];
      await ecrireRegistre(env, r);
    };
    registre.supprimes = { ...(registre.supprimes || {}), [corps.id]: { ...s, supprime: Date.now() } };
    delete registre.serveurs[corps.id];
    derniereSynchroDns.delete(corps.id);
    await ecrireRegistre(env, registre);
    const qui = await quiHeberge(env, corps.id).catch(() => ({ pseudo: "?" }));
    if (qui) {
      await remettre();
      return json({ erreur: "heberge", pseudo: qui.pseudo }, 409);
    }
    if (avecDns) {
      try { await effacerDns(z, corps.id, s.dns); }
      catch (e) {
        // Domaine vendu ou compte fermé : ses entrées ne sont plus à nous, le serveur part quand même.
        if (!domaineRefuse(z, e)) {
          await remettre();
          return json({ erreur: "synchro", detail: String(e && e.message || e) }, 409);
        }
      }
    }
    if (s.relais) {
      const r = await lireRegistre(env, true);
      const parti = (r.supprimes || {})[corps.id];
      if (parti && parti.relais) {
        parti.relaisAvant = parti.relais;
        delete parti.relais;
        parti.adresses = {};
        await ecrireRegistre(env, r);
      }
    }
    return json({ ok: true, id: corps.id });
  }
  // Remet un serveur supprimé, avec son emplacement s'il est encore libre ; sinon sans adresse (« Lui donner
  // une adresse »).
  if (url.pathname === "/admin/restaurer" && req.method === "POST") {
    const corps = await req.json().catch(() => ({}));
    const supprimes = registre.supprimes || {};
    if (!idValide(corps.id) || !supprimes[corps.id] || registre.serveurs[corps.id]) return json({ erreur: "absent" }, 404);
    if (supprimes[corps.id].jeu && !JEUX.includes(supprimes[corps.id].jeu)) return json({ erreur: "jeu" }, 409);
    const { supprime, relaisAvant, ...s } = supprimes[corps.id];
    if (relaisAvant && !s.relais && !Object.values({ ...supprimes, ...registre.serveurs }).some((x) => x.relais === relaisAvant)) s.relais = relaisAvant;
    // Son nom a servi à un autre depuis : il revient sans adresse.
    if (s.dns && Object.values(registre.serveurs).some((x) => x.dns && (x.dns === s.dns || nomDirect(x.dns) === s.dns || x.dns === nomDirect(s.dns)))) {
      delete s.dns; delete s.relais;
      s.adresses = {};
    }
    if (!s.code) do s.code = nouveauCode(); while (codePris(registre, s.code));   // inconnu de refaireRegistre
    registre.serveurs[corps.id] = { ...s, maj: Date.now() };
    delete supprimes[corps.id];
    await ecrireRegistre(env, registre);
    return json({ ok: true, id: corps.id, ...registre.serveurs[corps.id] });
  }
  // Place des serveurs dans R2 (comptée par le ménage). POST : recompter. { jours }, d'une appli d'avant /retours, vaut
  // pour tous les serveurs. Un ménage qui échoue n'annule pas le réglage : fini vaut alors false.
  if (url.pathname === "/admin/stockage" && (req.method === "GET" || req.method === "POST")) {
    let fini = true;
    if (req.method === "POST") {
      const { jours } = await req.json().catch(() => ({}));
      if (jours !== undefined) {
        if (!Number.isInteger(jours) || jours < 1 || jours > 365) return json({ erreur: "jours" }, 400);
        registre.garderJours = jours;
        for (const s of Object.values(registre.serveurs)) delete s.retours;
        await ecrireRegistre(env, registre);
      }
      try { fini = (await faireMenage(env)).ok; } catch (e) { fini = false; }
    }
    const place = (await lireJson(env.SEAU, PLACE)) || {}, supprimes = registre.supprimes || {};
    const serveurs = Object.entries(place.serveurs || {}).map(([id, p]) => {
      const s = registre.serveurs[id] || supprimes[id];
      return s && { id, nom: s.nom, jeu: s.jeu || "minecraft", supprime: !registre.serveurs[id], retours: retoursDe(registre, s), ...p };
    }).filter(Boolean);
    return json({ fini, date: place.date || null, jours: Math.max(1, ...serveurs.map((s) => s.retours)), choix: RETOURS.filter((n) => n > 1), serveurs });
  }
  // Domaines où un serveur peut prendre son adresse, reliés depuis l'appli (voir domainesDe). perdu : le
  // jeton ne marche plus, à relier de nouveau.
  if (url.pathname === "/admin/domaines" && req.method === "GET") {
    const tous = Object.entries(domainesDe(env, registre));
    const { perdues } = tous.some(([, d]) => d.connexion) ? await appelDns(env, "perdues", {}) : { perdues: [] };
    return json({ domaines: tous.map(([nom, d]) => ({ nom, chez: d.chez, perdu: perdues.includes(d.connexion) })) });
  }
  if (url.pathname === "/admin/domaine" && req.method === "POST") return relierDomaine(env, registre, await req.json().catch(() => ({})));
  // Adresse du site sur un domaine de la personne (site ; null : retour à workers.dev). L'appli l'a déjà
  // branchée et vue répondre (AdresseSite). essai : vérifier sans rien changer. avant : ne changer que si le
  // site est encore celui-là.
  if (url.pathname === "/admin/site" && req.method === "GET") return json({ site: registre.site || null, origine: SITE.replace(/^https:\/\//, "") || null });
  if (url.pathname === "/admin/site" && req.method === "POST") {
    const { site, essai, avant } = await req.json().catch(() => ({}));
    if (site !== null && !domaineValide(site)) return json({ erreur: "domaine" }, 400);
    // Un serveur supprimé garde son nom : /admin/restaurer le lui rend.
    const pris = site && [...Object.values(registre.serveurs), ...Object.values(registre.supprimes || {})].some((s) => s.dns && nomsDe(s.dns).includes(site));
    if (pris) return json({ erreur: "dns-pris", nom: site }, 409);
    if (essai || (avant !== undefined && avant !== (registre.site || null))) return json({ ok: true, site: registre.site || null });
    if (site) registre.site = site; else delete registre.site;
    await ecrireRegistre(env, registre);
    return json({ ok: true, site });
  }
  if (url.pathname === "/admin/dns" && req.method === "POST") {
    const corps = await req.json().catch(() => ({}));
    if (!idValide(corps.id) || !registre.serveurs[corps.id]) return json({ erreur: "id" }, 400);
    try { return json(await synchroDns(env, corps.id)); }
    catch (e) { return json({ ok: false, erreur: "synchro", detail: String(e && e.message || e) }); }
  }
  // Permissions d'un serveur : GET ?id= les lit, POST { id, qui, droits } les change (voir « /admin/droits » dans le Coordinateur).
  if (url.pathname === "/admin/droits") {
    const corps = req.method === "POST" ? await req.json().catch(() => ({})) : null, id = corps ? corps.id : url.searchParams.get("id");
    if (!idValide(id) || !registre.serveurs[id]) return json({ erreur: "id" }, 400);
    return reglerDroits(env, id, { method: req.method, ...(corps ? { body: JSON.stringify(corps) } : {}) }, req.headers.get("x-compte"));
  }
  // Serveur dont le monde courant manque dans R2 (effacé à la main) : voir « /admin/reparer »
  // dans le Coordinateur. Le Worker ne transmet jamais /admin/… venu d'un joueur.
  if (url.pathname === "/admin/reparer" && req.method === "POST") {
    const corps = await req.json().catch(() => ({}));
    if (!idValide(corps.id) || !registre.serveurs[corps.id]) return json({ erreur: "id" }, 400);
    const stub = env.COORD.get(env.COORD.idFromName(corps.id));
    return stub.fetch(new Request("https://coordinateur/admin/reparer", { method: "POST", headers: { "x-salon": corps.id } }));
  }
  return json({ erreur: "route" }, 404);
}

// ------------------------------------------------------------------ vue publique (site)
//
// Routes sans clé, en lecture seule, pour la page d'un serveur. Elles ne disent que ce que voit déjà
// quiconque rejoint le serveur, sauf son adresse (adressesPour). Jamais le code d'accès, l'identifiant des PC
// ni le coffre de l'Ender. Un serveur supprimé, ou marqué « prive: true » dans le registre, n'y est pas.

const JOUEURS_PUBLICS_MAX = 60;

function serveurPublic(registre, id) {
  const s = /^[a-z0-9-]{1,40}$/.test(id || "") ? propre(registre.serveurs, id) : null;
  return s && !s.prive ? s : null;
}

// La page d'un serveur sur le site répond à son identifiant, à son nom et aux noms d'avant : un lien déjà envoyé marche toujours.
// Un nom va pour toujours au premier serveur qui l'a porté (pages : nom -> depuis quand, noté au premier changement de nom).
const nomEnAdresse = (nom) => String(nom || "").normalize("NFD").replace(/[\u0300-\u036f]/g, "").toLowerCase().replace(/[^a-z0-9]+/g, "-").slice(0, 40).replace(/^-+|-+$/g, "");
const pageDepuis = (s, page) => (s.pages ? propre(s.pages, page) : nomEnAdresse(s.nom) === page ? s.cree || 1 : undefined);
function serveurDeLaPage(registre, adresse) {
  const serveurs = registre.serveurs || {};
  if (!adresse || propre(serveurs, adresse)) return adresse;
  return Object.keys(serveurs).filter((id) => pageDepuis(serveurs[id], adresse)).sort((a, b) => pageDepuis(serveurs[a], adresse) - pageDepuis(serveurs[b], adresse))[0];
}
function pageDuServeur(registre, id) {
  const adresse = nomEnAdresse(registre.serveurs[id].nom);
  return serveurDeLaPage(registre, adresse) === id ? adresse : id;
}

const texteCourt = (v, n) => (typeof v === "string" ? v.slice(0, n) : null);
const nombreOuNull = (v) => (Number.isFinite(v) ? v : null);

// Liste des générations d'un serveur, gardée par instance tant que la génération courante ne change pas, dix
// minutes au plus : la page redemande /public/serveur toutes les 15 secondes, pour chaque visiteur.
const generationsGardees = new Map();   // id -> { generation, quand, liste }
const GARDE_GENERATIONS = 10 * 60 * 1000;
async function vuePublique(env, id, s) {
  const stub = env.COORD.get(env.COORD.idFromName(id));
  const appel = (chemin) => stub.fetch(new Request("https://coordinateur" + chemin, { headers: { "x-salon": id } })).then((r) => r.json());
  const v = await appel("/etat");
  let memo = generationsGardees.get(id);
  if (!memo || memo.generation !== v.generation || Date.now() - memo.quand > GARDE_GENERATIONS) {
    const m = await appel("/mondes").catch(() => null);
    memo = { generation: v.generation, quand: Date.now(), liste: (m && m.generations) || [] };
    if (m) generationsGardees.set(id, memo);   // une liste qui n'a pas pu être lue n'est pas gardée
  }
  const h = v.hebergeur, tus = h ? await nomsCaches(env, id, s, v.generation) : null;
  const c = h && h.passage && h.passage.candidat;
  return {
    id, nom: s.nom, jeu: s.jeu || "minecraft", genre: v.genre || s.genre,
    maintenant: v.maintenant, generation: v.generation, majMonde: v.majMonde, parQui: texteCourt(v.parQui, 40),
    hebergeur: h ? {
      pseudo: texteCourt(h.pseudo, 40), depuis: nombreOuNull(h.depuis), etat: texteCourt(h.etat, 20),
      muet: Number.isFinite(h.signal) && v.maintenant - h.signal > HOTE_MUET,
      veille: h.veille === true,
      joueurs: Array.isArray(h.joueurs) ? sansCaches(h.joueurs, tus).slice(0, 100).map((j) => texteCourt(j, 40)) : [],
      passage: h.passage ? { depuis: nombreOuNull(h.passage.depuis), candidat: c ? texteCourt(c.pseudo, 40) : null } : null,
      avancement: h.avancement && h.etat !== "enligne" ? { texte: texteCourt(h.avancement.texte, 40), part: nombreOuNull(h.avancement.part) || 0 } : null,
      souci: h.souci && h.souci.texte ? { code: texteCourt(h.souci.code, 20), texte: texteCourt(h.souci.texte, 120) } : null,
    } : null,
    reserve: v.reserve ? { pseudo: texteCourt(v.reserve.pseudo, 40), jusqua: nombreOuNull(v.reserve.jusqua) } : null,
    coupure: v.coupure && !h ? { pseudo: texteCourt(v.coupure.pseudo, 40), quand: nombreOuNull(v.coupure.quand), envoi: nombreOuNull(v.coupure.envoi), veille: v.coupure.veille === true } : null,
    arret: v.arret && !h && !v.coupure ? { pseudo: texteCourt(v.arret.pseudo, 40), quand: nombreOuNull(v.arret.quand), raison: texteCourt(v.arret.raison, 12) } : null,
    mods: v.mods,
    generations: memo.liste.slice(0, 80).map((g) => ({ generation: g.generation, date: g.date, par: texteCourt(g.par, 40) })),
  };
}

// Un fichier du monde (gzippé dans R2 sous son sha256), en octets ; null s'il manque ou dépasse max.
async function octetsDuMonde(env, id, h, max = OBJET_MAX) {
  if (!/^[0-9a-f]{64}$/.test(h || "")) return null;
  const o = await env.SEAU.get(id + "/objets/" + h);
  if (!o) return null;
  try { return await lireBorne(o.body.pipeThrough(new DecompressionStream("gzip")), max); }
  catch (e) { return null; }
}
async function jsonDuMonde(env, id, h, max = JSON_MAX) {
  const b = await octetsDuMonde(env, id, h, max);
  try { return b ? JSON.parse(new TextDecoder().decode(b)) : null; } catch (e) { return null; }
}
// Une fiche par joueur : quelques-unes à la fois. Une vraie fait quelques centaines de Ko au plus.
async function fichesDuMonde(env, id, hashes) {
  const r = [];
  for (let i = 0; i < hashes.length; i += 8) r.push(...await Promise.all(hashes.slice(i, i + 8).map((h) => jsonDuMonde(env, id, h, 2 * 1024 * 1024))));
  return r;
}

// Fait « faire » sur chaque élément, plusieurs à la fois, et rend les réponses dans l'ordre de la liste. Cloudflare n'ouvre que six
// connexions par requête ; « t » (taille du fichier) garde les gros pour quand il y a de la place en mémoire.
const A_LA_FOIS = 6, POIDS_A_LA_FOIS = 4 * 1024 * 1024;
async function aLaFois(liste, faire, places = A_LA_FOIS) {
  const faits = [], enCours = new Set();
  let poids = 0;
  for (const [i, x] of liste.entries()) {
    const t = x.t || 0;
    while (enCours.size >= places || (enCours.size && poids + t > POIDS_A_LA_FOIS)) await Promise.race(enCours);
    poids += t;
    // Un échec reste dans « enCours » : l'attente suivante le rend.
    const p = faire(x).then((v) => { faits[i] = v; poids -= t; enCours.delete(p); });
    enCours.add(p);
  }
  await Promise.all(enCours);
  return faits;
}

// Ce que la page tire de chaque fichier ({ h, t }), gardé sous l'empreinte du fichier : une génération neuve ne relit que ce qui a changé.
// Un seul texte par sorte et par serveur : l'offre gratuite compte aussi les appels au cache. Le jour est dans la clé : tout est relu au
// moins une fois par jour.
const TIRES_MAX = 4e6, UN_JOUR = 86400;
const tires = new Map();   // clé du cache -> texte, la plus récente à la fin
// « lire » ne dépend que du contenu. undefined : illisible, relu la prochaine fois ; null : rien à montrer. Après « max » réponses à
// montrer, le reste n'est pas lu.
async function tirerDesFichiers(sorte, id, liste, lire, { max = Infinity, places } = {}) {
  // Le code qui lit est dans la clé : dès qu'il change, plus rien de ce qu'il avait tiré ne sert (verif-gardes.mjs tient LECTEURS à jour).
  const LECTEURS = [statsJoueur, nombresDe, court, dateUsercache, dimCourte, jsonDuMonde, octetsDuMonde, lireBorne, gunzip, lireNbt, OBJET_MAX, JSON_MAX, NBT_MAX, NBT_VALEURS, JSON.stringify(DIMS)];
  const cle = "https://cache.cloudex-serveurs/fichiers/" + sorte + "/" + createHash("sha256").update([lire, ...LECTEURS].join("\n")).digest("hex").slice(0, 16) + "/" + Math.floor(Date.now() / 1000 / UN_JOUR) + "/" + id;
  const cache = typeof caches !== "undefined" ? caches.default : null;
  let texte = tires.get(cle), avant = new Map();
  const apres = new Map();
  // Cache en panne ou abîmé : tout se lit dans R2, comme s'il était vide.
  try {
    if (texte === undefined && cache) { const deja = await cache.match(cle); if (deja) texte = await deja.text(); }
    if (texte) avant = new Map(JSON.parse(texte));
  } catch (e) { texte = undefined; console.error("page de " + id + " : ce qui était gardé (" + sorte + ") est illisible, tout est relu", e && e.message); }
  let montres = 0, neuf = false;
  const valeurs = await aLaFois(liste, async ({ h }) => {
    if (montres >= max) return undefined;
    let v = avant.get(h);
    if (v === undefined) { v = await lire(h); if (v !== undefined) neuf = true; }
    if (v !== undefined) apres.set(h, v);
    if (v) montres++;
    return v;
  }, places);
  if (neuf) {
    texte = JSON.stringify([...apres]);
    try { if (cache) await cache.put(cle, new Response(texte, { headers: { "cache-control": "max-age=" + UN_JOUR } })); }
    catch (e) { console.error("page de " + id + " : rien gardé (" + sorte + ")", e && e.message); }
  }
  if (texte !== undefined) {
    tires.delete(cle);
    tires.set(cle, texte);
    let total = 0;
    for (const t of tires.values()) total += t.length;
    for (const [c, t] of tires) { if (total <= TIRES_MAX) break; tires.delete(c); total -= t.length; }
  }
  return valeurs;
}

// Le manifeste d'une génération, pour la page : chacune de ses routes le demande, et il ne change plus.
const manifestesGardes = new Map();   // id -> { generation, m }
const MANIFESTE_GARDE = 2 * 1024 * 1024;
async function manifestePublic(env, id, generation) {
  const garde = manifestesGardes.get(id);
  if (garde && garde.generation === generation) return garde.m;
  const o = await env.SEAU.get(id + "/mondes/" + generation + ".json"), m = o ? await o.json() : null;
  if (m && !(o.size > MANIFESTE_GARDE)) {
    manifestesGardes.delete(id);
    manifestesGardes.set(id, { generation, m });
    if (manifestesGardes.size > 2) manifestesGardes.delete(manifestesGardes.keys().next().value);
  }
  return m;
}

// Lecteur NBT minimal (level.dat) : listes et petits tableaux d'entiers en tableaux, longs en Number.
const DECODEUR_NBT = new TextDecoder();
function lireNbt(octets, octetsGardes) {
  const d = new DataView(octets.buffer, octets.byteOffset, octets.byteLength);
  let i = 0, valeurs = 0;
  const chaine = () => { const n = d.getUint16(i); i += 2; const t = DECODEUR_NBT.decode(octets.subarray(i, i + n)); i += n; return t; };
  // Longueur d'un tableau : négative, ou plus longue que le fichier, elle est refusée.
  const longueur = (octet) => { const n = d.getInt32(i); i += 4; if (n < 0 || n * octet > octets.length - i) throw new Error("nbt"); return n; };
  const valeur = (type) => {
    if (++valeurs > NBT_VALEURS) throw new Error("nbt");
    switch (type) {
      case 1: return d.getInt8(i++);
      case 2: i += 2; return d.getInt16(i - 2);
      case 3: i += 4; return d.getInt32(i - 4);
      case 4: i += 8; return Number(d.getBigInt64(i - 8));
      case 5: i += 4; return d.getFloat32(i - 4);
      case 6: i += 8; return d.getFloat64(i - 8);
      case 7: { const n = longueur(1); i += n; return octetsGardes ? octets.subarray(i - n, i) : null; }
      case 8: return chaine();
      case 9: { const t = d.getInt8(i++); const n = d.getInt32(i); i += 4; const l = []; for (let k = 0; k < n; k++) l.push(valeur(t)); return l; }
      case 10: { const o = {}; for (;;) { const t = d.getInt8(i++); if (t === 0) return o; const nom = chaine(); o[nom] = valeur(t); } }
      case 11: { const n = longueur(4); if (n > 16) { i += 4 * n; return null; } const l = []; for (let k = 0; k < n; k++) { l.push(d.getInt32(i)); i += 4; } return l; }
      case 12: { const n = longueur(8); i += 8 * n; return octetsGardes ? octets.subarray(i - 8 * n, i) : null; }
      default: throw new Error("nbt");
    }
  };
  const t = d.getInt8(i++);
  chaine();
  return valeur(t);
}

async function gunzip(octets) {
  return lireBorne(new Response(octets).body.pipeThrough(new DecompressionStream("gzip")), NBT_MAX);
}

function statsJoueur(j) {
  const p = (j && j.stats && j.stats["minecraft:custom"]) || {};
  const n = (k) => (Number.isFinite(p["minecraft:" + k]) ? p["minecraft:" + k] : 0);
  const tues = (j && j.stats && j.stats["minecraft:killed"]) || {};
  const somme = (o) => Object.values(o || {}).reduce((t, x) => t + (Number.isFinite(x) ? x : 0), 0);
  const cm = ["walk_one_cm", "sprint_one_cm", "crouch_one_cm", "swim_one_cm", "walk_on_water_one_cm", "walk_under_water_one_cm",
    "climb_one_cm", "fly_one_cm", "aviate_one_cm", "horse_one_cm", "boat_one_cm", "minecart_one_cm", "pig_one_cm", "strider_one_cm",
    "happy_ghast_one_cm", "nautilus_one_cm"].reduce((t, k) => t + n(k), 0);
  return {
    secondes: Math.round((n("play_time") || n("play_one_minute")) / 20),   // en ticks (20 par seconde)
    morts: n("deaths"), creatures: n("mob_kills"), joueursTues: n("player_kills"),
    dragon: Number.isFinite(tues["minecraft:ender_dragon"]) ? tues["minecraft:ender_dragon"] : 0,
    blocsMines: somme(j && j.stats && j.stats["minecraft:mined"]),
    km: Math.round(cm / 100000),
  };
}

// « 2027-01-10 21:15:00 +0100 » (usercache.json de Paper) → millisecondes, ou null.
function dateUsercache(s) {
  const m = /^(\d{4}-\d\d-\d\d) (\d\d:\d\d:\d\d) ([+-]\d\d)(\d\d)$/.exec(String(s || ""));
  if (!m) return null;
  const t = Date.parse(m[1] + "T" + m[2] + m[3] + ":" + m[4]);
  return Number.isFinite(t) ? t : null;
}

// Monde Minecraft : jour et version (level.dat) ; joueurs qui ont des statistiques, nommés d'après
// usercache.json, où Paper met l'expiration un mois après la dernière connexion.
async function mondeMinecraft(env, id, fichiers) {
  const parMonde = {};
  for (const chemin of Object.keys(fichiers)) {
    const m = /^([^/]+)\/(?:players\/)?stats\/([0-9a-f-]{36})\.json$/i.exec(chemin);
    if (m) (parMonde[m[1]] = parMonde[m[1]] || []).push({ uuid: m[2].toLowerCase(), h: fichiers[chemin].h, t: fichiers[chemin].t });
  }
  const nomMonde = Object.keys(parMonde).sort((x, y) => parMonde[y].length - parMonde[x].length || (y === "world") - (x === "world"))[0]
    || (fichiers["world/level.dat"] ? "world" : null);
  const resultat = { joueurs: [], monde: null };
  if (!nomMonde) return resultat;
  const mondeLu = (async () => { try {
    const niveau = fichiers[nomMonde + "/level.dat"] && await octetsDuMonde(env, id, fichiers[nomMonde + "/level.dat"].h);
    if (fichiers[nomMonde + "/level.dat"] && !niveau) resultat.partiel = true;
    const data = niveau && (lireNbt(await gunzip(niveau)) || {}).Data;
    if (data) resultat.monde = {
      jour: Number.isFinite(data.DayTime) ? Math.floor(data.DayTime / 24000) + 1 : null,
      version: data.Version && typeof data.Version.Name === "string" ? data.Version.Name.slice(0, 20) : null,
    };
    // Depuis 26.x, l'heure du jour n'est plus dans level.dat : horloge de l'Overworld dans
    // world_clocks.dat de sa dimension (total_ticks).
    if (resultat.monde && resultat.monde.jour == null) {
      const horloge = fichiers[nomMonde + "/dimensions/minecraft/overworld/data/minecraft/world_clocks.dat"]
        || fichiers[nomMonde + "/data/minecraft/world_clocks.dat"];
      const o = horloge && await octetsDuMonde(env, id, horloge.h);
      const c = o && ((lireNbt(await gunzip(o)) || {}).data || {})["minecraft:overworld"];
      if (c && Number.isFinite(c.total_ticks) && c.total_ticks > 0) resultat.monde.jour = Math.floor(c.total_ticks / 24000) + 1;
    }
  } catch (e) { resultat.partiel = true; } })();
  const cache = fichiers["usercache.json"] ? await jsonDuMonde(env, id, fichiers["usercache.json"].h) : null;
  if (fichiers["usercache.json"] && !cache) resultat.partiel = true;
  const noms = {};
  for (const e of Array.isArray(cache) ? cache : []) {
    if (e && typeof e.uuid === "string" && typeof e.name === "string") {
      const fin = dateUsercache(e.expiresOn);
      // Un mois du calendrier avant l'expiration (pas 30 jours : décembre en a 31).
      let derniere = null;
      if (fin) { const d = new Date(fin); d.setUTCMonth(d.getUTCMonth() - 1); derniere = Math.min(d.getTime(), Date.now()); }
      noms[e.uuid.toLowerCase()] = { nom: e.name.slice(0, 40), derniere };
    }
  }
  const liste = (parMonde[nomMonde] || [])
    .filter((j) => j.uuid !== "00000000-0000-0000-0000-000000000000" && noms[j.uuid])
    .sort((x, y) => (noms[y.uuid].derniere || 0) - (noms[x.uuid].derniere || 0))
    .slice(0, JOUEURS_PUBLICS_MAX);
  const stats = await tirerDesFichiers("stats", id, liste, async (h) => {
    const j = await jsonDuMonde(env, id, h, 2 * 1024 * 1024);
    return j ? statsJoueur(j) : undefined;
  }, { places: A_LA_FOIS - 1 });
  await mondeLu;
  if (stats.some((x) => !x)) resultat.partiel = true;
  resultat.joueurs = liste.map((j, i) => ({
    // Joueurs Bedrock (Floodgate) : uuid en 00000000-0000-0000-…, pseudo précédé d'un point.
    nom: noms[j.uuid].nom, uuid: j.uuid, bedrock: j.uuid.startsWith("00000000-0000-0000-"),
    derniere: noms[j.uuid].derniere, ...(stats[i] || statsJoueur(null)),
  }));
  return resultat;
}

// Serveur PvP : reconnu à son genre au registre ou, pour celui d'avant, aux fiches et combats du plugin maison (un plugin
// de quelqu'un d'autre peut aussi s'appeler « PVP », et l'appli refuse de modifier un serveur PvP). Sa page montre un classement et des combats au
// lieu d'une survie (statistiques, carte et progrès n'y existent pas).
// ---------- mods et logiciel d'un serveur (Mods.cs) ----------
// Relus à chaque publication dans cloudex-mods.json, qui voyage avec le monde : revenir à une sauvegarde ramène
// aussi le logiciel de ce jour-là. « inconnu » (fichier illisible) compte comme autre chose que Paper.
const LISTE_MODS = "cloudex-mods.json";
// Un fichier rangé chez Modrinth sous le projet annoncé (même règle que deSonProjet, site/pack.js).
function deSonProjet(m) {
  const u = typeof m.url === "string" && URL.canParse(m.url) ? new URL(m.url).href : "", [, projet, reste] = /^https:\/\/cdn\.modrinth\.com\/data\/([A-Za-z0-9]{8})\/versions\/([^/?#]+\/[^/?#]+)$/.exec(u) || [];
  return !!projet && projet === m.projet && !/%(2f|5c)/i.test(reste);
}
async function modsDuMonde(env, id, h) {
  const d = await jsonDuMonde(env, id, h).catch(() => null);
  if (!d || typeof d !== "object") return { h, logiciel: "inconnu", minecraft: null, chargeur: null, pack: [] };
  const mods = Array.isArray(d.mods) ? d.mods.filter((m) => m && typeof m === "object") : [];
  // Les mods du modpack s'installent avec lui, depuis son .mrpack.
  const modpack = modpackSur(d.modpack, mods.filter((m) => m.duPack).length), liste = modpack ? mods.filter((m) => !m.duPack) : mods;
  // Même règle que ListeMods.Pack : rien à installer tant qu'aucun mod n'est obligatoire chez les joueurs.
  const pack = d.logiciel === "paper" || !liste.some((m) => m.joueurs === "requis" || m.joueurs === "envie") ? [] : liste.filter((m) => m.joueurs !== "non"
    && /^[^/\\:*?"<>|\x00-\x1f]{1,150}\.jar$/.test(m.fichier) && deSonProjet(m)
    && /^[0-9a-f]{40}$/.test(m.sha1) && /^[0-9a-f]{128}$/.test(m.sha512) && Number.isSafeInteger(m.taille) && m.taille > 0)
    .map((m) => ({ chemin: "mods/" + m.fichier, projet: texteCourt(m.projet, 8) || null, titre: texteCourt(m.titre, 80) || m.fichier, 
      // Pas obligatoire : au choix du joueur (« envie »), sauf s'il sert à un autre mod (« option »).
      joueurs: m.joueurs === "requis" ? "requis" : m.demande && !liste.some((x) => Array.isArray(x.besoins) && x.besoins.includes(m.projet)) ? "envie" : "option", url: m.url, sha1: m.sha1, sha512: m.sha512, taille: m.taille }));
  const m = { logiciel: texteCourt(d.logiciel, 20) || "inconnu", minecraft: texteCourt(d.minecraft, 20) || null, chargeur: texteCourt(d.chargeur, 40) || null, pack, ...(modpack ? { modpack } : {}) };
  // Ce que les joueurs installent, seul : le reste du fichier change sans qu'ils aient rien à refaire.
  const cle = [...new Uint8Array(await crypto.subtle.digest("SHA-256", new TextEncoder().encode(JSON.stringify(m)))).slice(0, 8)].map((x) => x.toString(16).padStart(2, "0")).join("");
  return { h, cle, ...m };
}
const modpackSur = (p, mods) => (p && typeof p === "object" && /^[A-Za-z0-9]{8}$/.test(p.projet) && /^[A-Za-z0-9]{8}$/.test(p.version) && deSonProjet(p)
  && /^[0-9a-f]{128}$/.test(p.sha512) && Number.isSafeInteger(p.taille) && p.taille > 0
  ? { projet: p.projet, version: p.version, numero: texteCourt(p.numero, 40) || null, titre: texteCourt(p.titre, 80) || "Modpack", url: p.url, sha512: p.sha512, taille: p.taille, joueurs: ["requis", "envie", "non"].includes(p.joueurs) ? p.joueurs : "requis", mods } : null);
// Un modpack qui ne sert que sur le serveur ne concerne pas les joueurs.
const chezLesJoueurs = (m) => (m.modpack && m.modpack.joueurs !== "non" ? m.modpack : null);
function vueMods(m) {
  if (!m) return null;
  const p = chezLesJoueurs(m), enPlus = p ? p.mods : 0;
  return { logiciel: m.logiciel, minecraft: m.minecraft, chargeur: m.chargeur, pack: m.pack.length + enPlus,
    requis: (p && p.joueurs === "requis") || m.pack.some((x) => x.joueurs === "requis") ? m.pack.filter((x) => x.joueurs !== "envie").length + enPlus : 0,
    cle: m.cle || m.h.slice(0, 16), ...(p ? { modpack: { projet: p.projet, titre: p.titre, numero: p.numero } } : {}) };
}
// Une appli d'avant lancerait Paper sur un monde Fabric : ses mods, et leurs blocs, y seraient perdus. Elle affiche
// « La place est réservée à … ».
// Pareil pour un modpack : ses mods seraient lancés sans le Java qu'il leur faut.
const tropVieille = (s, corps) => !!s.mods && s.mods.logiciel !== "paper" && !["logiciel", ...(s.mods.modpack ? ["modpack"] : [])].every((x) => Array.isArray(corps.sait) && corps.sait.includes(x));
// La liste changée pendant une partie vaut dès que ce serveur-là ne tourne plus.
const finirMods = (s) => { if (s.modsApres) { s.mods = s.modsApres; delete s.modsApres; } };
const RESERVE_A_JOUR = { pseudo: "ceux qui ont mis Cloudex à jour", machine: "", jusqua: 0 };
// Une appli d'avant les permissions ne lit que « reserve » dans un refus.
const RESERVE_PERMISSION = { pseudo: "ceux que l'admin laisse héberger", machine: "", jusqua: 0 };

const genreDe = (fichiers) => (Object.keys(fichiers || {}).some((c) => /^plugins\/PVP\/(joueurs|combats)\//.test(c)) ? "pvp" : null);
const COMBATS_MAX = 500, COMBATS_CHACUN = 10;   // les plus récents, donnés à la page ; les comptes portent sur tous
const entierOu0 = (v) => (Number.isFinite(v) ? Math.max(0, Math.round(v)) : 0);
const idCourt = (v) => (typeof v === "string" && /^[a-z0-9_-]{1,30}$/i.test(v) ? v.toLowerCase() : null);

// Une ligne du journal des combats (Journal.java) → ce que montre la page.
// { q fin en ms, m mode, c carte, t durée en s, g camp gagnant ou null, elo points gagnés, s score, e camps }.
// Deux camps toujours : à plus de deux équipes (chacun: true), la gagnante contre les autres, par rang.
// null : rien à montrer.
function combatPublic(ligne) {
  let l; try { l = JSON.parse(ligne); } catch (e) { return null; }
  const q = Date.parse(l && l.fin), m = idCourt(l && l.mode);
  if (!Number.isFinite(q) || !m || l.issue === "arret" || !Array.isArray(l.equipes) || l.equipes.length < 2) return null;
  // Une équipe où personne n'est passé (« Trouvés » de Prop Hunt) ne compte pas.
  const equipes = l.equipes.filter((e) => e && Array.isArray(e.joueurs) && e.joueurs.length);
  if (equipes.length < 2) return null;
  const joueur = (j) => {
    const x = { u: String(j.uuid || "").toLowerCase(), n: texteCourt(j.nom, 40) || "?", coups: entierOu0(j.coups), combo: entierOu0(j.serie), crit: entierOu0(j.critiques), pv: Number.isFinite(j.vie) ? Math.min(20, Math.max(0, j.vie)) : 0 };
    if (j.soins > 0) { x.soins = entierOu0(j.soins); x.reussis = Math.max(0, x.soins - entierOu0(j.soinsRates)); }
    if (l.genre === "partie" && Number.isFinite(j.tenu)) x.tenu = entierOu0(j.tenu);   // secondes tenues avant d'être éliminé ; écrit aussi dans un duel, où il n'apprend rien
    return x;
  };
  const camps = equipes.map((e) => e.joueurs.filter((j) => j && UUID_MC.test(String(j.uuid || "").toLowerCase())));
  if (camps.some((c) => !c.length)) return null;
  const gagnant = equipes.findIndex((e) => e.gagne === true), c = { q, m, c: idCourt(l.carte), t: entierOu0(l.duree), g: gagnant < 0 ? null : gagnant };
  if (equipes.length === 2) {
    c.e = camps.map((x) => x.map(joueur));
    if (l.points > 1) c.s = equipes.map((e) => entierOu0(e.points));
    const v = gagnant < 0 ? null : camps[gagnant][0];
    if (v && Number.isFinite(v.elo) && Number.isFinite(v.eloAvant)) c.elo = v.elo - v.eloAvant;
  } else {
    // Égalité : qui était encore en jeu n'a pas de rang, et passe devant.
    const rang = (i) => equipes[i].rang || (gagnant < 0 ? 1 : equipes.length), ordre = camps.map((x, i) => i).sort((x, y) => (y === gagnant) - (x === gagnant) || rang(x) - rang(y));
    c.e = [camps[ordre[0]].map(joueur), ordre.slice(1).flatMap((i) => camps[i].map(joueur))];
    if (gagnant >= 0) c.g = 0;
    c.chacun = true;
  }
  return c;
}

// La fin d'un journal : ses derniers octets, à partir d'une ligne entière. Le plugin écrit des fichiers plus petits que
// JOURNAL_MAX (Journal.java, FICHIER_MAX) : seul un journal d'avant est coupé.
const JOURNAL_MAX = 12 * 1024 * 1024, COMBATS_LUS = 60000, JOURNAUX_LUS = 120;
async function finDuTexte(flux, max) {
  const morceaux = [];
  let n = 0, coupe = false;
  for (const lecteur = flux.getReader(); ;) {
    const { done, value } = await lecteur.read();
    if (done) break;
    morceaux.push(value);
    n += value.length;
    while (n - morceaux[0].length >= max) { n -= morceaux.shift().length; coupe = true; }
  }
  const d = new TextDecoder(), t = morceaux.map((m) => d.decode(m, { stream: true })).join("") + d.decode();
  return { texte: coupe ? t.slice(t.indexOf("\n") + 1) : t, coupe };
}

// Les combats d'un journal, et s'il en manque le début (« coupe »). Un mois passé ne change plus : gardé en cache sous son sha256.
async function combatsDuMois(env, id, h) {
  const cache = typeof caches !== "undefined" ? caches.default : null, cle = "https://cache.cloudex-serveurs/combats/v3/" + id + "/" + h;
  const deja = cache && await cache.match(cle);
  if (deja) return deja.json();
  const o = /^[0-9a-f]{64}$/.test(h || "") ? await env.SEAU.get(id + "/objets/" + h) : null;
  const fin = o && await finDuTexte(o.body.pipeThrough(new DecompressionStream("gzip")), JOURNAL_MAX).catch(() => null);
  if (!fin) return null;
  const lus = { coupe: fin.coupe, combats: fin.texte.split("\n").filter(Boolean).map(combatPublic).filter(Boolean) };
  if (cache) await cache.put(cle, new Response(JSON.stringify(lus), { headers: { "cache-control": "max-age=604800" } }));
  return lus;
}

// Bilans par mode et ELO global (Fiche.java du plugin ; classes 0 : fiche d'avant, sans global), face à face et combats.
async function mondePvp(env, id, fichiers) {
  const resultat = { genre: "pvp", monde: { jour: null, version: "1.8.8" }, joueurs: [], pvp: { total: 0, parMode: {}, combats: [] } };
  const chemins = Object.keys(fichiers), trouves = (motif) => chemins.map((c) => [motif.exec(c), fichiers[c].h]).filter(([m]) => m);
  // Un gros mois a plusieurs fichiers : 2026-12.jsonl, puis 2026-12.suite02.jsonl… (Journal.java).
  const mois = trouves(/^plugins\/PVP\/combats\/(\d{4}-\d\d)(?:\.suite(\d{2,3}))?\.jsonl$/i)
    .sort(([a], [b]) => (a[1] === b[1] ? (b[2] || 0) - (a[2] || 0) : a[1] < b[1] ? 1 : -1)).slice(0, JOURNAUX_LUS);
  const parMois = [];
  // Un à la fois, le plus récent d'abord : la mémoire d'un Worker.
  let nbLus = 0;
  for (const [, h] of mois) if (nbLus < COMBATS_LUS) { const c = await combatsDuMois(env, id, h); parMois.push(c); nbLus += c ? c.combats.length : 0; }
  if (parMois.some((x) => !x || x.coupe)) resultat.partiel = true;
  const combats = parMois.flatMap((x) => (x ? x.combats : [])).sort((a, b) => b.q - a.q);
  // Trop de joueurs pour une lecture : ceux qui ont combattu le plus récemment.
  const recence = new Map();
  for (const c of combats) for (const x of c.e.flat()) if (!recence.has(x.u)) recence.set(x.u, c.q);
  const fiches = trouves(/^plugins\/PVP\/joueurs\/([0-9a-f-]{36})\.json$/i)
    .sort((a, b) => (recence.get(b[0][1].toLowerCase()) || 0) - (recence.get(a[0][1].toLowerCase()) || 0)).slice(0, JOUEURS_PUBLICS_MAX);
  const lues = await fichesDuMonde(env, id, fiches.map(([, h]) => h));
  if (lues.some((x) => !x)) resultat.partiel = true;
  const parUuid = new Map();
  lues.forEach((f, i) => {
    if (!f || typeof f.nom !== "string" || !f.nom) return;
    const modes = {};
    for (const [m, b] of Object.entries(f.modes || {})) {
      if (!idCourt(m) || !b) continue;
      const x = { v: entierOu0(b.victoires), d: entierOu0(b.defaites), tues: entierOu0(b.tues), meilleure: entierOu0(b.meilleureSerie), elo: entierOu0(b.elo), classes: entierOu0(b.classes) };
      if (x.v + x.d + x.tues) modes[idCourt(m)] = x;
    }
    const uuid = fiches[i][0][1].toLowerCase();
    parUuid.set(uuid, { nom: f.nom.slice(0, 40), uuid, derniere: null, modes, elo: entierOu0(f.global), classes: entierOu0(f.classes), combo: 0, faces: {} });
  });
  for (const c of combats) {
    resultat.pvp.total++;
    resultat.pvp.parMode[c.m] = (resultat.pvp.parMode[c.m] || 0) + 1;
    const duel = c.g != null && c.e[0].length === 1 && c.e[1].length === 1;
    c.e.forEach((camp, i) => camp.forEach((x) => {
      const j = parUuid.get(x.u);
      if (!j) return;
      x.n = j.nom;   // un pseudo changé depuis : le nom d'aujourd'hui
      j.derniere = Math.max(j.derniere || 0, c.q);
      j.combo = Math.max(j.combo, x.combo);
      if (duel) { const f = j.faces[c.e[1 - i][0].u] || (j.faces[c.e[1 - i][0].u] = [0, 0]); f[c.g === i ? 0 : 1]++; }
    }));
  }
  // Plus loin que COMBATS_MAX, encore les derniers de chaque mode et de chaque joueur : la page filtre dessus.
  const gardes = new Map(), garder = (cle) => { const n = (gardes.get(cle) || 0) + 1; gardes.set(cle, n); return n <= COMBATS_CHACUN; };
  resultat.pvp.combats = combats.filter((c, i) => [c.m, ...c.e.flat().map((x) => x.u)].map(garder).some(Boolean) || i < COMBATS_MAX);
  resultat.joueurs = [...parUuid.values()].sort((x, y) => (y.derniere || 0) - (x.derniere || 0));
  return resultat;
}

// Fiche d'un joueur de Palworld (route /public/joueur) : ses pals comme en jeu, son inventaire et ses
// points de statut. Rien que des chiffres et des identifiants du jeu, recopiés champ par champ.
const nombreCourt = (v) => (Number.isFinite(v) ? v : 0);
function palFiche(p) {
  const st = p.stats && typeof p.stats === "object" ? p.stats : null, a = p.ames || {};
  return {
    espece: texteCourt(p.espece, 60), alpha: !!p.alpha, niveau: nombreCourt(p.niveau), surnom: texteCourt(p.surnom, 30), rare: !!p.rare,
    genre: p.genre === "f" || p.genre === "m" ? p.genre : null, etoiles: nombreCourt(p.etoiles), eveil: !!p.eveil, confiance: nombreCourt(p.confiance),
    place: Number.isFinite(p.place) ? p.place : null, lieu: ["equipe", "box", "base"].includes(p.lieu) ? p.lieu : null,
    stats: st ? { pv: nombreCourt(st.pv), attaque: nombreCourt(st.attaque), defense: nombreCourt(st.defense), travail: nombreCourt(st.travail) } : null,
    ames: { pv: nombreCourt(a.pv), attaque: nombreCourt(a.attaque), defense: nombreCourt(a.defense), travail: nombreCourt(a.travail) },
    passifs: (p.passifs || []).slice(0, 8).map((x) => ({ id: texteCourt(x.id, 60), nom: texteCourt(x.nom, 60), rang: nombreCourt(x.rang), effet: texteCourt(x.effet, 260) })),
    attaques: (p.attaques || []).slice(0, 3).map((x) => ({ id: texteCourt(x.id, 60), nom: texteCourt(x.nom, 60), element: nombreCourt(x.element), puissance: nombreCourt(x.puissance) })),
    travail: (p.travail || []).slice(0, 13).map(([t, n]) => [nombreCourt(t), nombreCourt(n)]),
  };
}
const objetsFiche = (c) => ({ places: nombreCourt(c && c.places), objets: ((c && c.objets) || []).slice(0, 300).map((o) => ({
  s: nombreCourt(o.s), n: nombreCourt(o.n), id: texteCourt(o.id, 60), nom: texteCourt(o.nom, 80), icone: texteCourt(o.icone, 80), rarete: nombreCourt(o.rarete) })) });
function fichePalworld(j) {
  const f = j.fiche || {}, inv = f.inventaire;
  return {
    uid: j.uid, pointsArene: nombreCourt(j.pointsArene),
    statuts: (j.statuts || []).slice(0, 30).map(([nom, a, b]) => [texteCourt(nom, 40), nombreCourt(a), nombreCourt(b)]),
    equipe: (f.equipe || []).slice(0, 5).map(palFiche), meilleurs: (f.meilleurs || []).slice(0, 8).map(palFiche),
    inventaire: inv ? { argent: nombreCourt(inv.argent), sac: objetsFiche(inv.sac), armes: objetsFiche(inv.armes), armure: objetsFiche(inv.armure),
      nourriture: objetsFiche(inv.nourriture), placesArmes: nombreCourt(inv.placesArmes), placesAccessoires: nombreCourt(inv.placesAccessoires), importants: nombreCourt(inv.importants) } : null,
  };
}

// Palworld : lu dans Level.sav et Players/*.sav (palworld.js), une fois par génération : jusqu'à ~50 Mo à
// décompresser. fiches : le détail de chaque joueur, servi seulement par /public/joueur.
async function mondePalworld(env, id, fichiers) {
  // partiel : un fichier listé dans la génération n'a pas pu être lu (voir joueursPublics).
  let partiel = false;
  const lire = async (chemin) => {
    if (!fichiers[chemin]) return null;
    const o = await octetsDuMonde(env, id, fichiers[chemin].h);
    if (!o) partiel = true;
    return o;
  };
  let w;
  try { w = await lireMondePalworld(lire, fichiers); }
  catch (e) { return { joueurs: [], erreur: "lecture" }; }
  const connus = new Set(w.joueurs.map((j) => j.uid));
  return {
    ...(partiel ? { partiel: true } : {}),
    nomMonde: w.nomMonde || null,
    jour: Number.isFinite(w.jour) ? w.jour : null,
    joueurs: w.joueurs.slice(0, 64).map((j) => ({
      uid: j.uid, nom: texteCourt(j.nom, 40), niveau: j.niveau, position: j.position || null, derniere: j.derniere || null,
      plateforme: texteCourt(j.plateforme, 20), technologies: j.technologies || 0, pals: j.pals || 0, captures: j.captures || 0,
      // Paldex : espèces vues (capturées ou vaincues) ; captures par espèce, alphas regroupés.
      paldex: (j.paldeck || []).slice(0, 400).map((x) => texteCourt(x, 60)),
      capturesParEspece: Object.entries(j.capturesParEspece || {}).slice(0, 400).reduce((o, [k, n]) => {
        const e = texteCourt(especeDe(k), 60);
        o[e] = (o[e] || 0) + n;
        return o;
      }, {}),
      especes: j.especesCapturees || 0, bossTours: j.bossTours || 0, boss: j.boss || 0, predateurs: j.predateurs || 0,
      effigies: j.effigies || 0, notes: j.notes || 0, voyages: j.voyages || 0, zones: j.zones || 0, donjons: j.donjons || 0,
      plateformesPetrolieres: j.plateformes || 0, camps: j.camps || 0, tresors: j.tresors || 0, peche: j.peche || 0,
      fabrique: j.fabrique || 0, arene: j.arene || 0, rangs: j.rangs || 0, fini: !!j.fini, quetes: j.quetes || 0,
      guilde: j.guilde || null,
      meilleurs: (j.meilleurs || []).slice(0, 8).map((p) => ({ espece: texteCourt(p.espece, 60), alpha: !!p.alpha, niveau: p.niveau,
        surnom: texteCourt(p.nom, 30), rare: !!p.rare, rang: p.rang })),
      // Combien il en a de chaque espèce en ce moment (équipe, Palbox, bases ; alphas compris).
      possedes: ((j.fiche && j.fiche.tous) || []).reduce((o, p) => {
        const e = texteCourt(especeDe(p.espece), 60);
        o[e] = (o[e] || 0) + 1;
        return o;
      }, {}),
    })),
    // Aptitudes au travail de chaque espèce (filtres du Paldex) : 3 chiffres par aptitude (n°, niveau).
    travaux: Object.fromEntries(Object.entries(w.travaux || {}).slice(0, 400).map(([k, v]) => [texteCourt(k, 60), /^(\d\d\d)+$/.test(v) ? v : ""])),
    guildes: w.guildes.slice(0, 20).map((g) => ({ id: g.id, nom: texteCourt(g.nom, 40), niveauBase: g.niveauBase, bases: g.bases,
      admin: g.admin, membres: [...new Set(g.membres)].filter((u) => connus.has(u)) })),
    bases: w.bases.slice(0, 64).map((b) => ({ nom: b.nom && !/[\u3040-\u30ff\u4e00-\u9fff]/.test(b.nom) ? texteCourt(b.nom, 40) : null, position: b.position, guilde: b.guilde, objets: b.objets })),
    pals: { total: w.pals.total || 0, rares: w.pals.rares || 0, sansDresseur: w.pals.sauvages || 0,
      especes: (w.pals.especes || []).slice(0, 400).map((e) => ({ id: texteCourt(e.id, 60), n: e.n, alphas: e.alphas, rares: e.rares, niveauMax: e.niveauMax })),
      meilleurs: (w.pals.meilleurs || []).slice(0, 12).map((p) => ({ espece: texteCourt(p.espece, 60), alpha: !!p.alpha, niveau: p.niveau,
        surnom: texteCourt(p.nom, 30), rare: p.rare, proprio: p.proprio, rang: p.rang })) },
    constructions: { total: w.constructions.total || 0, sortes: (w.constructions.sortes || []).slice(0, 40) },
    fiches: Object.fromEntries(w.joueurs.slice(0, 64).map((j) => [j.uid, fichePalworld(j)])),
    // Tous les pals de chacun, détaillés : servis une espèce à la fois par /public/pals.
    palsDe: Object.fromEntries(w.joueurs.slice(0, 64).map((j) => [j.uid, ((j.fiche && j.fiche.tous) || []).slice(0, 3000).map(palFiche)])),
  };
}

// Gardé par génération, qui ne change plus une fois publiée. Une lecture douteuse (erreur, fichier illisible)
// ne l'est qu'une minute : assez pour ne pas relire un gros monde à chaque appel.
const GARDE_LECTURE = 604800, GARDE_DOUTE = 60;
// Lectures en cours, par clé de cache : deux demandes arrivées ensemble partagent la même, car un monde
// Palworld prend près de 64 Mo et deux à la fois dépassent la mémoire. Si elle ne revient pas (demande
// coupée, sans « finally »), celle qui attend la retire après ATTENTE_LECTURE et lit à sa place.
const lecturesEnCours = new Map();
const ATTENTE_LECTURE = 20000;
async function joueursPublics(env, id, s) {
  const v = await etatDe(env, id);
  const jeu = s.jeu || "minecraft";
  const cle = "https://cache.cloudex-serveurs/public/joueurs/v7/" + id + "/" + v.generation;
  const cache = typeof caches !== "undefined" ? caches.default : null;
  if (cache) {
    const deja = await cache.match(cle);
    if (deja) return deja.json();
  }
  const lire = async () => {
    let resultat = { generation: v.generation, jeu, joueurs: [] };
    const m = v.generation ? await manifestePublic(env, id, v.generation) : null;
    if (m) Object.assign(resultat, jeu === "palworld" ? await mondePalworld(env, id, m.fichiers || {}) : (s.genre || genreDe(m.fichiers)) === "pvp" ? await mondePvp(env, id, m.fichiers) : await mondeMinecraft(env, id, m.fichiers || {}));
    const doute = (v.generation && !m) || resultat.erreur || resultat.partiel;
    if (cache) await cache.put(cle, new Response(JSON.stringify(resultat), { headers: { "cache-control": "max-age=" + (doute ? GARDE_DOUTE : GARDE_LECTURE) } }));
    return resultat;
  };
  const lancer = async () => {
    const lecture = lire();
    lecturesEnCours.set(cle, lecture);
    try { return await lecture; }
    finally { if (lecturesEnCours.get(cle) === lecture) lecturesEnCours.delete(cle); }
  };
  const autre = lecturesEnCours.get(cle);
  if (!autre) return lancer();
  let minuterie;
  const trop = new Promise((fini) => { minuterie = setTimeout(() => fini(null), ATTENTE_LECTURE); });
  const r = await Promise.race([autre.catch(() => null), trop]);
  clearTimeout(minuterie);
  if (r) return r;
  // La lecture partagée n'est pas revenue (demande coupée : son « finally » ne tourne jamais) :
  // elle ne retient plus les suivantes. Si une autre demande a déjà pris sa place, on lit sans s'inscrire.
  if (lecturesEnCours.get(cle) === autre) lecturesEnCours.delete(cle);
  return lecturesEnCours.has(cle) ? lire() : lancer();
}

// Texte d'un composant de texte Minecraft (chaîne, JSON ou compound NBT), sans mise en forme.
function texteMc(v, profondeur = 0) {
  if (v == null || profondeur > 4) return "";
  if (typeof v === "string") {
    if (/^[{["]/.test(v)) { try { return texteMc(JSON.parse(v), profondeur + 1); } catch (e) {} }
    return v;
  }
  if (Array.isArray(v)) return v.map((x) => texteMc(x, profondeur + 1)).join("");
  if (typeof v === "object") return (typeof v.text === "string" ? v.text : "") + (Array.isArray(v.extra) ? v.extra.map((x) => texteMc(x, profondeur + 1)).join("") : "");
  return "";
}

const court = (id) => String(id || "").replace(/^minecraft:/, "").slice(0, 60);
const ID_OBJET = /^[a-z0-9_:.\/-]{1,80}$/;

// Une pile d'objets (format 1.20.5+ « components », ou ancien « tag ») → ce que montre la page.
function objetPublic(p) {
  if (!p || typeof p.id !== "string" || !ID_OBJET.test(p.id) || /(^|:)air$/.test(p.id)) return null;
  const c = p.components || {};
  const o = { id: court(p.id), n: Number.isFinite(p.count) ? p.count : Number.isFinite(p.Count) ? p.Count : 1 };
  const nom = c["minecraft:custom_name"] != null ? texteMc(c["minecraft:custom_name"]) : p.tag && p.tag.display ? texteMc(p.tag.display.Name) : "";
  if (nom) o.nom = nom.slice(0, 60);
  const ench = [];
  for (const cle of ["minecraft:enchantments", "minecraft:stored_enchantments"]) {
    const e = c[cle];
    const niveaux = e && typeof e === "object" ? (e.levels && typeof e.levels === "object" ? e.levels : e) : null;
    if (niveaux) for (const [k, n] of Object.entries(niveaux)) if (Number.isFinite(n) && k !== "show_in_tooltip" && ID_OBJET.test(k)) ench.push([court(k), n]);
  }
  for (const e of (p.tag && (p.tag.Enchantments || p.tag.StoredEnchantments)) || []) if (e && ID_OBJET.test(e.id)) ench.push([court(e.id), e.lvl | 0]);
  if (ench.length) o.ench = ench.slice(0, 20);
  const degats = Number.isFinite(c["minecraft:damage"]) ? c["minecraft:damage"] : p.tag && Number.isFinite(p.tag.Damage) ? p.tag.Damage : 0;
  if (degats > 0) o.degats = degats;
  if (Number.isFinite(c["minecraft:max_damage"])) o.max = c["minecraft:max_damage"];
  // Pénalité d'enclume (2^passages − 1) : l'enclume de l'Utilitaire en a besoin.
  const repare = Number.isFinite(c["minecraft:repair_cost"]) ? c["minecraft:repair_cost"] : p.tag && Number.isFinite(p.tag.RepairCost) ? p.tag.RepairCost : 0;
  if (repare > 0) o.repare = repare;
  return o;
}

// ---------- inventaire en direct ----------
// Envoyé par le plugin Cloudex (POST /inventaire), gardé dans <id>/inventaires/<uuid>.json, et montré quand
// il est plus récent que la dernière sauvegarde du monde. Sans le coffre de l'Ender (privé).
const UUID_MC = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/;
function objetDirect(o) {
  if (!o || typeof o !== "object" || typeof o.id !== "string" || !ID_OBJET.test(o.id)) return null;
  const entier = (v, max) => (Number.isInteger(v) && v >= 0 && v <= max ? v : null);
  const r = { id: court(o.id), n: entier(o.n, 127) || 1 };
  const nom = texteCourt(o.nom, 60);
  if (nom) r.nom = nom;
  const ench = Array.isArray(o.ench) ? o.ench.filter((e) => Array.isArray(e) && typeof e[0] === "string" && /^[a-z0-9_:]{1,60}$/.test(e[0]) && entier(e[1], 255) !== null).slice(0, 20).map((e) => [court(e[0]), e[1]]) : [];
  if (ench.length) r.ench = ench;
  for (const k of ["degats", "max"]) if (entier(o[k], 100000)) r[k] = o[k];
  if (entier(o.repare, 2147483647)) r.repare = o.repare;
  return r;
}
async function routeInventaire(req, env, salon, registre) {
  const s = registre.serveurs[salon];
  if (!s || (s.jeu || "minecraft") !== "minecraft") return json({ erreur: "absent" }, 404);
  if (req.method !== "POST") return json({ erreur: "methode" }, 405);
  let texte;
  try { texte = new TextDecoder().decode(await lireBorne(req.body, 200000)); } catch (e) { return json({ erreur: "trop" }, 413); }
  let c;
  try { c = JSON.parse(texte); } catch (e) { return json({ erreur: "json" }, 400); }
  const uuid = String((c && c.uuid) || "").toLowerCase();
  if (!UUID_MC.test(uuid)) return json({ erreur: "uuid" }, 400);
  const inventaire = [];
  for (const o of Array.isArray(c.inventaire) ? c.inventaire.slice(0, 36) : []) {
    const r = objetDirect(o), slot = o && Number.isInteger(o.slot) && o.slot >= 0 && o.slot < 36 ? o.slot : -1;
    if (r && slot >= 0) inventaire.push({ slot, ...r });
  }
  const equipement = {};
  for (const k of ["head", "chest", "legs", "feet", "offhand"]) { const r = objetDirect(c.equipement && c.equipement[k]); if (r) equipement[k] = r; }
  const envoi = Number.isFinite(c.envoi) ? c.envoi : Date.now();
  const cle = salon + "/inventaires/" + uuid + ".json";
  const avant = await lireJson(env.SEAU, cle).catch(() => null);
  // Deux envois croisés du même hôte : le plus ancien est ignoré. L'heure vient du PC qui héberge,
  // donc seulement face à un envoi reçu il y a moins d'une minute (un autre PC peut avancer).
  if (avant && avant.envoi > envoi && Date.now() - (avant.quand || 0) < 60000) return json({ ok: true, ignore: true });
  await env.SEAU.put(cle, JSON.stringify({ uuid, nom: texteCourt(c.nom, 16), quand: Date.now(), envoi, inventaire, equipement }), { httpMetadata: { contentType: "application/json" } });
  return json({ ok: true });
}
const inventaireDirect = (env, id, uuid) => lireJson(env.SEAU, id + "/inventaires/" + uuid + ".json").catch(() => null);

// L'icône du serveur (server-icon.png de la génération courante, 64 × 64 dans le jeu) : rien
// d'autre du dossier n'est servi. 404 sans icône ; la page dessine alors un bloc d'herbe.
async function iconePublique(env, id, s) {
  const absent = () => new Response("absent", { status: 404, headers: { "Cache-Control": "public, max-age=300" } });
  if ((s.jeu || "minecraft") !== "minecraft") return absent();
  const v = await etatDe(env, id);
  if (!v.generation) return absent();
  const m = await manifestePublic(env, id, v.generation);
  const f = m && m.fichiers && m.fichiers["server-icon.png"];
  const png = f && await octetsDuMonde(env, id, f.h, 256 * 1024);
  const signature = [0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a];
  if (!png || signature.some((o, i) => png[i] !== o)) return absent();
  return new Response(png, { headers: { "Content-Type": "image/png", "Cache-Control": "public, max-age=300", "X-Content-Type-Options": "nosniff" } });
}

// ------------------------------------------------------------------ progrès, carte, repères

// Le dossier du monde (« world » d'ordinaire) : celui qui a level.dat.
function dossierMonde(fichiers) {
  if (fichiers["world/level.dat"]) return "world";
  const c = Object.keys(fichiers).find((x) => /^[^/]+\/level\.dat$/.test(x));
  return c ? c.split("/")[0] : null;
}

// Gardé dans le cache par génération : le monde d'une génération ne change plus.
async function parGeneration(nom, id, generation, calcul) {
  const cle = "https://cache.cloudex-serveurs/public/" + nom + "/v1/" + id + "/" + generation;
  const cache = typeof caches !== "undefined" ? caches.default : null;
  if (cache) { const deja = await cache.match(cle); if (deja) return deja.json(); }
  const { douteux, valeur } = await calcul().then((x) => (x && x.douteux ? x : { valeur: x }));   // fichier illisible : relu la prochaine fois
  if (cache && !douteux) await cache.put(cle, new Response(JSON.stringify(valeur), { headers: { "cache-control": "max-age=604800" } }));
  return valeur;
}

// Les fichiers d'un manifeste dont le nom porte l'UUID d'un joueur.
function fichesDe(fichiers, motif) {
  const l = [];
  for (const [chemin, f] of Object.entries(fichiers)) { const x = motif.exec(chemin); if (x) l.push({ uuid: x[1].toLowerCase(), h: f.h, t: f.t }); }
  return l;
}

// Progrès (advancements/<uuid>.json) : pour chaque joueur, les progrès faits et quand (dernier
// critère rempli). Les recettes débloquées n'en sont pas.
async function progresPublics(env, id, s, masques) {
  const v = await etatDe(env, id);
  if ((s.jeu || "minecraft") !== "minecraft" || !v.generation) return { joueurs: [] };
  const r = await parGeneration("progres", id, v.generation, async () => {
    const m = await manifestePublic(env, id, v.generation);
    const fichiers = (m && m.fichiers) || {};
    const liste = fichesDe(fichiers, /^[^/]+\/(?:players\/)?advancements\/([0-9a-f-]{36})\.json$/i);
    const lus = await tirerDesFichiers("progres", id, liste, async (h) => {
      const a = await jsonDuMonde(env, id, h);
      if (!a || typeof a !== "object") return undefined;
      const faits = [];
      for (const [cle, p] of Object.entries(a)) {
        if (!p || p.done !== true || !/^minecraft:[a-z_]+\/[a-z0-9_/]+$/.test(cle) || cle.startsWith("minecraft:recipes/")) continue;
        const dates = Object.values(p.criteria || {}).map(dateUsercache).filter(Number.isFinite);
        faits.push([cle.slice(10), dates.length ? Math.max(...dates) : null]);
      }
      return faits.length ? faits.slice(0, 300) : null;
    }, { max: 200 });
    const joueurs = liste.map(({ uuid }, i) => ({ uuid, faits: lus[i] })).filter((j) => j.faits).slice(0, 200);
    return { generation: v.generation, joueurs };
  });
  return { ...r, joueurs: r.joueurs.filter((j) => !masques.has(j.uuid)) };
}

// ------------------------------------------------------------------ morts
// Le jeu ne garde que la dernière mort, sans date : on refait l'historique en comparant les générations l'une
// après l'autre. Statistique deaths en hausse = mort(s) entre les deux ; lieu = LastDeathLocation ; heure =
// date de la génération moins time_since_death ; cause = killed_by en hausse, ou un autre joueur dont
// killed.minecraft:player monte. Rangé dans <id>/morts.json, qui survit au ménage et aux retours à une
// sauvegarde. La première génération lue ne donne que la dernière mort de chacun, « avant » sa date.
const MORTS_MAX = 2000, MORTS_GARDEES = 20000;   // montrées ; gardées
// Fichiers lus au plus par requête, le reste à la suivante : Cloudflare refuse au-delà de 1 000 appels en offre gratuite, 10 000 en payante.
const MORTS_LECTURES = 500, MORTS_LECTURES_PAYANT = 8000;
// Rend l'historique et s'il est à jour et rangé (« fini »).
async function majMorts(env, id, budgetMs, max = MORTS_LECTURES) {
  const cle = id + "/morts.json";
  const objet = await env.SEAU.get(cle);
  let h = null;
  if (objet) try { h = JSON.parse(await objet.text()); } catch (e) {}
  if (!h || h.v !== 1) h = { v: 1, derniere: 0, date: 0, debut: 0, suivi: {}, morts: [] };
  const gens = (await listerTout(env.SEAU, id + "/mondes/"))
    .map((o) => ({ n: parseInt(o.key.split("/").pop()), cle: o.key, date: o.uploaded.getTime(), t: o.size }))
    .filter((g) => g.n > h.derniere).sort((a, b) => a.n - b.n);
  const debut = Date.now();
  let change = false, lectures = 0, fini = true, textes = [];
  for (const [i, g] of gens.entries()) {
    if (Date.now() - debut > budgetMs || lectures > max) { fini = false; break; }
    // Un manifeste illisible se saute ; une panne de R2, elle, remonte. Ils se lisent par six, d'avance ; les morts se comptent dans l'ordre.
    if (i % A_LA_FOIS === 0) textes = await aLaFois(gens.slice(i, i + A_LA_FOIS), async (x) => { const o = await env.SEAU.get(x.cle); return o && o.text(); });
    let m = null;
    try { m = JSON.parse(textes[i % A_LA_FOIS]); } catch (e) {}
    lectures += 1 + await mortsDeGeneration(env, id, h, (m && m.fichiers) || {}, g);
    if (!h.debut) h.debut = g.date;
    h.derniere = g.n; h.date = g.date; change = true;
  }
  if (change) {
    if (h.morts.length > MORTS_GARDEES) h.morts = h.morts.slice(-MORTS_GARDEES);
    // Deux lectures en même temps : la seconde écriture n'écrase pas la première.
    if (!(await env.SEAU.put(cle, JSON.stringify(h), objet ? { onlyIf: { etagMatches: objet.etag } } : {}))) fini = false;
  }
  return { h, fini };
}

// Toutes les morts à lire, avant un ménage ; faux s'il en reste. Offre gratuite : une requête par morceau.
async function rattraperMorts(env, id) {
  if (!env.CALCUL_A_PART) return (await majMorts(env, id, 120000, MORTS_LECTURES_PAYANT)).fini;
  for (let i = 0; i < 40; i++)
    if ((await (await calculer(env, "morts", id, new Request("https://coordinateur/morts"))).json()).fini) return true;
  return false;
}

// Rend le nombre de fichiers lus.
async function mortsDeGeneration(env, id, h, fichiers, g) {
  const monde = dossierMonde(fichiers);
  if (!monde) return 0;
  let lectures = 0;
  const premiere = h.derniere === 0;
  const changes = [], lieux = [];
  for (const [chemin, f] of Object.entries(fichiers)) {
    const x = /^([^/]+)\/(?:players\/)?stats\/([0-9a-f-]{36})\.json$/i.exec(chemin);
    if (!x || x[1] !== monde) continue;
    const uuid = x[2].toLowerCase(), avant = h.suivi[uuid];
    if (avant && avant.s === f.h) continue;
    changes.push({ uuid, avant, h: f.h, t: f.t });
  }
  lectures += changes.length;
  const lus = (await aLaFois(changes, async ({ uuid, avant, h: s }) => {
    const j = await jsonDuMonde(env, id, s);
    if (!j || !j.stats || typeof j.stats !== "object") return null;
    const nombre = (v) => (Number.isFinite(v) ? v : 0);
    const custom = j.stats["minecraft:custom"] || {};
    const k = {};
    for (const [e, v] of Object.entries(j.stats["minecraft:killed_by"] || {})) if (Number.isFinite(v) && v > 0) k[court(e)] = v;
    return { uuid, avant, s, d: nombre(custom["minecraft:deaths"]), k,
      p: nombre((j.stats["minecraft:killed"] || {})["minecraft:player"]), depuisMort: custom["minecraft:time_since_death"] };
  })).filter(Boolean);
  const tueurs = lus.filter((c) => c.avant && c.p > (c.avant.p || 0)).map((c) => c.uuid);
  for (const c of lus) {
    // Joueur apparu après la première génération lue : il partait de zéro.
    const avant = c.avant || (premiere ? null : { d: 0, k: {}, p: 0 });
    if (avant ? c.d > avant.d : c.d > 0) {
      const mort = { uuid: c.uuid, n: avant ? c.d - avant.d : 1 };
      if (avant) {
        const t = Number.isFinite(c.depuisMort) ? g.date - c.depuisMort * 50 : g.date;
        mort.quand = Math.round(Math.min(g.date, Math.max(h.date || 0, t)));
      } else { mort.avant = g.date; mort.total = c.d; }   // total : ses morts d'avant le début de l'historique
      if (avant) {
        // par : combien de morts par créature (killed_by) ; le reste (chute, lave…) n'y est pas.
        const par = {};
        for (const e of Object.keys(c.k)) { const n = c.k[e] - ((avant.k || {})[e] || 0); if (n > 0) par[e] = n; }
        if (Object.keys(par).length) mort.par = par;
        const tueur = par.player ? tueurs.find((u) => u !== c.uuid) : null;
        if (tueur) mort.tueur = tueur;
        // Plusieurs morts entre deux sauvegardes : entre « depuis » et « quand » (la dernière).
        if (mort.n > 1 && h.date) mort.depuis = h.date;
      }
      const chemin = Object.keys(fichiers).find((x) => x.startsWith(monde + "/") && new RegExp("/(?:players/data|playerdata)/" + c.uuid + "\\.dat$", "i").test(x));
      if (chemin) lieux.push({ mort, ...fichiers[chemin] });
      h.morts.push(mort);
    }
    // Retour à une sauvegarde (compteur qui redescend) : les morts déjà notées restent, toutes parties
    // confondues ; on repart du compteur repris.
    h.suivi[c.uuid] = { s: c.s, d: c.d, k: c.k, p: c.p };
  }
  await aLaFois(lieux, async ({ mort, h: fiche }) => {
    try {
      const o = await octetsDuMonde(env, id, fiche);
      const l = o && (lireNbt(await gunzip(o)) || {}).LastDeathLocation;
      if (l && Array.isArray(l.pos) && l.pos.length === 3) { mort.pos = l.pos.slice(0, 3); mort.dim = dimCourte(l.dimension) || "overworld"; }
    } catch (e) {}
  });
  return lectures + lieux.length;
}

// ------------------------------------------------------------------ relevés
// <id>/releves/AAAA-MM.json : les compteurs de chaque joueur, un relevé par jour de jeu, plus avant et après un retour (r). j : tous au
// premier relevé du mois, puis ceux qui changent (0 : disparu ; joueur null : absent).
const HEURE_DU_JOUR = 4;   // UTC : une soirée qui passe minuit reste un seul jour, fini quand vient le ménage de la nuit
const RELEVE_ATTENTE = 30 * 86400000;   // un monde illisible (jeu mis à jour) est réessayé jusque-là
const RELEVE_JOUEURS = 250;   // par relevé, deux fichiers chacun, pour les 1 000 appels de l'offre gratuite ; les suivants au relevé d'après
const jourDeJeu = (date) => new Date(date - HEURE_DU_JOUR * 3600000).toISOString().slice(0, 10);

// Les générations à relever, de la plus ancienne à la plus récente, dans une liste triée pareil ({ n, date, retour }).
function aRelever(gens, maintenant) {
  return gens.filter((g, i) => { const suite = gens[i + 1]; return g.retour || (suite ? suite.retour || jourDeJeu(suite.date) !== jourDeJeu(g.date) : jourDeJeu(maintenant) !== jourDeJeu(g.date)); });
}

// Les nombres d'un objet, à plat : { "mined/stone": 12 }. Rien des listes ni des textes.
function nombresDe(o, sauf = [], prefixe = "", r = {}) {
  for (const [k, v] of Object.entries(o || {})) {
    if (sauf.includes(k)) continue;
    if (Number.isFinite(v)) r[prefixe + court(k)] = v;
    else if (v && typeof v === "object" && !Array.isArray(v)) nombresDe(v, [], prefixe + court(k) + "/", r);
  }
  return r;
}

// Les joueurs dont le fichier a changé ({ uuid: { h, nom, k compteurs } }) et tous ceux de ce monde ; null s'il ne se lit pas.
async function compteursDuMonde(env, id, jeu, fichiers, vus) {
  const r = {};
  if (jeu === "palworld") {
    const w = await mondePalworld(env, id, fichiers);
    if (w.erreur || w.partiel) return null;
    for (const j of w.joueurs) r[j.uid] = { h: 1, nom: j.nom, k: nombresDe(j, ["position", "derniere"]) };
    return { lus: r, tous: new Set(Object.keys(r)) };
  }
  const monde = dossierMonde(fichiers), trouves = [], fiches = new Map(fichesDe(fichiers, /^[^/]+\/(?:players\/data|playerdata)\/([0-9a-f-]{36})\.dat$/i).map((x) => [x.uuid, x.h]));
  for (const [chemin, f] of Object.entries(fichiers)) {
    const x = /^(?:([^/]+)\/(?:players\/)?stats|plugins\/PVP\/joueurs)\/([0-9a-f-]{36})\.json$/i.exec(chemin), uuid = x && x[2].toLowerCase();
    if (x && (!x[1] || x[1] === monde) && !/^[0-]+$/.test(uuid)) trouves.push({ uuid, pvp: !x[1], h: f.h, t: f.t });
  }
  // Un serveur PvP a aussi les statistiques du jeu : ses fiches seules comptent.
  const pvp = trouves.some((x) => x.pvp), liste = trouves.filter((x) => x.pvp === pvp && vus[x.uuid] !== x.h).slice(0, RELEVE_JOUEURS);
  const cache = !pvp && liste.length && fichiers["usercache.json"] ? await jsonDuMonde(env, id, fichiers["usercache.json"].h) : null, noms = {};
  for (const e of Array.isArray(cache) ? cache : []) if (e && typeof e.uuid === "string") noms[e.uuid.toLowerCase()] = e.name;
  await aLaFois(liste, async ({ uuid, h }) => {
    const j = await jsonDuMonde(env, id, h);
    if (j) r[uuid] = { h, nom: pvp ? j.nom : noms[uuid], k: { ...nombresDe(pvp ? j : j.stats), ...(pvp ? {} : await etatDuJoueur(env, id, fiches.get(uuid))) } };
  });
  return { lus: r, tous: new Set(trouves.filter((x) => x.pvp === pvp).map((x) => x.uuid)) };
}

// Où était un joueur ce jour-là (dim : 0, -1 Nether, 1 End), et son niveau.
async function etatDuJoueur(env, id, h) {
  try {
    const d = lireNbt(await gunzip(await octetsDuMonde(env, id, h))), dim = { overworld: 0, the_nether: -1, the_end: 1 }[dimCourte(d.Dimension)];
    return nombresDe({ etat: { niveau: d.XpLevel, dim, ...Object.fromEntries(["x", "y", "z"].map((a, i) => [a, Math.floor(d.Pos[i])])) } });
  } catch (e) { return {}; }
}

// Ce que le plugin note en jeu (Journal.java), un fichier par lancement et par jour. Il ne fait que grossir : après un retour à une
// sauvegarde, celui du monde est plus court que celui déjà rangé.
async function rangerJournal(env, id, fichiers) {
  const prefixe = id + "/journal/", trouves = Object.entries(fichiers).map(([c, f]) => [/^plugins\/Cloudex\/journal\/([0-9-]{8,30})\.json$/.exec(c), f]).filter(([x]) => x);
  if (!trouves.length) return;
  const la = new Map((await listerTout(env.SEAU, prefixe, { include: ["customMetadata"] })).map((o) => [o.key, Number((o.customMetadata || {}).t)]));
  await aLaFois(trouves.filter(([x, f]) => !(la.get(prefixe + x[1] + ".json.gz") >= f.t)).slice(0, 100).map(([x, f]) => ({ cle: prefixe + x[1] + ".json.gz", h: f.h, t: f.t })), async ({ cle, h, t }) => {
    const o = t <= JSON_MAX && await env.SEAU.get(id + "/objets/" + h);
    if (o) await env.SEAU.put(cle, await o.arrayBuffer(), { customMetadata: { t: String(t) } });
  });
}

// Relève ce qui ne l'est pas encore. « derniere » : la dernière génération relevée ; « fini » faux s'il en reste à lire.
async function releverJours(env, id, jeu, budgetMs) {
  const prefixe = id + "/releves/", debut = Date.now();
  const cle = (await listerTout(env.SEAU, prefixe)).map((o) => o.key).sort().pop(), objet = cle && await env.SEAU.get(cle);
  let mois = objet ? JSON.parse(await objet.text()) : { v: 1, vus: {}, noms: {}, releves: [] }, ou = cle, etag = objet && objet.etag, change = false, lectures = 0, fini = true;
  let derniere = mois.releves.length ? mois.releves[mois.releves.length - 1].g : 0;
  const dernierRange = derniere;
  // Deux relevés en même temps : le second n'écrase pas le premier.
  const ranger = async () => !change || !!(await env.SEAU.put(ou, JSON.stringify(mois), etag ? { onlyIf: { etagMatches: etag } } : { onlyIf: new Headers({ "if-none-match": "*" }) }));
  const gens = (await listerTout(env.SEAU, id + "/mondes/", { include: ["customMetadata"] }))
    .map((o) => ({ n: parseInt(o.key.split("/").pop()), cle: o.key, date: o.uploaded.getTime(), retour: estRetour(o) })).filter((g) => g.n > 0).sort((a, b) => a.n - b.n);
  // Ce que dit l'ensemble des relevés du mois sur chaque joueur.
  const totaux = {}, ajouter = (j) => { for (const [u, k] of Object.entries(j)) if (k) Object.assign(totaux[u] = totaux[u] || {}, k); else delete totaux[u]; };
  mois.releves.forEach((x) => ajouter(x.j));
  for (const g of aRelever(gens, debut).filter((g) => g.n > derniere)) {
    if (Date.now() - debut > budgetMs || lectures > RELEVE_JOUEURS) { fini = false; break; }
    const m = await lireJson(env.SEAU, g.cle).catch((e) => { if (e instanceof SyntaxError) return null; throw e; });
    const monde = m && await compteursDuMonde(env, id, jeu, m.fichiers || {}, mois.vus);
    if (m && jeu === "minecraft") await rangerJournal(env, id, m.fichiers || {});
    if (!monde) {
      console.error("relevé de " + id + " : génération " + g.n + " illisible");
      if (debut - g.date < RELEVE_ATTENTE) break;   // les suivantes attendent aussi : chacune se compte depuis la précédente
    }
    const { lus, tous } = monde || { lus: {} };
    lectures += 3 + 2 * Object.keys(lus).length;
    const nouveau = prefixe + jourDeJeu(g.date).slice(0, 7) + ".json";
    if (ou && nouveau > ou) {
      if (!(await ranger())) return { derniere: dernierRange, fini: false };
      mois = { v: 1, vus: mois.vus, noms: mois.noms, releves: [] };
      for (const u of Object.keys(totaux)) delete totaux[u];
      ou = nouveau; etag = null;
    }
    ou = ou || nouveau;
    const j = {};
    for (const [u, { h, nom, k }] of Object.entries(lus)) {
      const avant = totaux[u], bouge = {};
      for (const x in k) if (!avant || avant[x] !== k[x]) bouge[x] = k[x];
      for (const x in avant) if (avant[x] && !(x in k) && !x.startsWith("etat/")) bouge[x] = 0;
      if (h) mois.vus[u] = h;
      if (texteCourt(nom, 40)) mois.noms[u] = texteCourt(nom, 40);
      if (Object.keys(bouge).length) j[u] = bouge;
    }
    // Parti de ce monde (retour à une sauvegarde d'avant lui).
    for (const u of tous ? Object.keys(mois.vus) : []) if (!tous.has(u)) { j[u] = null; delete mois.vus[u]; }
    ajouter(j);
    mois.releves.push({ g: g.n, d: g.date, ...(g.retour ? { r: 1 } : {}), ...(monde ? {} : { illisible: 1 }), j });
    derniere = g.n; change = true;
  }
  return (await ranger()) ? { derniere, fini } : { derniere: dernierRange, fini: false };
}

// ------------------------------------------------------------------ blocs
// Ce qui a changé dans le monde entre deux fins de journée (blocs.js), gardé pour toujours : de quoi rejouer une construction sans ses
// vieilles générations. Un fichier par jour, en morceaux si le temps manque : « suite » dit où reprendre.
const REGION = /(?:^|\/)region\/r\.-?\d+\.-?\d+\.mca$/;
const BLOCS_MORCEAU = 60, BLOCS_REGIONS = 300, BLOCS_TEMPS = 90000;
const cleBlocs = (id, n, depart) => id + "/blocs/" + String(n).padStart(8, "0") + "-" + String(depart).padStart(5, "0") + ".gz";

async function blocsDeRegion(env, id, q) {
  const lire = (h) => octetsDuMonde(env, id, h, 32 * 1024 * 1024), f = q.get("f"), avant = q.get("avant");
  const a = avant && await lire(avant), b = await lire(q.get("apres"));
  // Là mais pas lue : peut-être une panne. releverBlocs réessaie, puis finit par s'en passer.
  for (const [o, h] of [[a, avant], [b, q.get("apres")]]) if (h && !o && await env.SEAU.head(id + "/objets/" + h)) return json({ erreur: "lecture" }, 503);
  const r = !b || (avant && !a) ? { illisibles: 1 } : comparerRegions(a, b);
  for (const o of [a, b]) if (o) liberer(o);
  return r ? new Response(ligne({ f, ...r })) : new Response(null, { status: 204 });
}

// Rend la génération d'où partira la prochaine comparaison : le ménage la garde. Infinity : aucune.
async function releverBlocs(env, id) {
  const faits = (await listerTout(env.SEAU, id + "/blocs/", { include: ["customMetadata"] })).map((o) => ({ n: parseInt(o.key.split("/").pop()), cle: o.key, suite: parseInt((o.customMetadata || {}).suite) || 0 }))
    .sort((a, b) => (a.cle < b.cle ? -1 : 1));
  const dernier = faits[faits.length - 1], reprise = dernier && dernier.suite ? dernier : null, debut = Date.now();
  let base = (reprise ? faits.filter((x) => x.n < reprise.n).pop() || { n: 0 } : dernier || { n: 0 }).n, regions = 0;
  const poser = async (n, depart, lignes, suite) => {
    if (!(await env.SEAU.put(cleBlocs(id, n, depart), Buffer.concat(lignes), { onlyIf: new Headers({ "if-none-match": "*" }), customMetadata: suite ? { suite: String(suite) } : {} }))) throw new Error("déjà en cours");
  };
  try {
    const gens = (await listerTout(env.SEAU, id + "/mondes/", { include: ["customMetadata"] }))
      .map((o) => ({ n: parseInt(o.key.split("/").pop()), cle: o.key, date: o.uploaded.getTime(), retour: estRetour(o) })).filter((g) => g.n > 0).sort((a, b) => a.n - b.n);
    if (!gens.length) return base;
    // Illisible pour de bon : null. Une panne de R2 remonte, sinon elle ferait perdre un jour.
    const manifeste = (cle) => lireJson(env.SEAU, cle).catch((e) => { if (e instanceof SyntaxError) return null; throw e; });
    let avant = null;
    const jours = aRelever(gens, debut).filter((g) => g.n > base);
    if (!base && jours[0] !== gens[0]) jours.unshift(gens[0]);
    for (const g of jours) {
      const m = await manifeste(g.cle);
      if (!m) continue;
      if (genreDe(m.fichiers) === "pvp") return Infinity;   // ses cartes se cassent et se refont à chaque partie
      const fichiers = m.fichiers || {}, de = gens.find((x) => x.n === base);
      if (!avant && de) avant = await manifeste(de.cle);
      const tete = { v: 1, g: g.n, d: g.date, ...(g.retour ? { r: 1 } : {}), ...(avant ? { avant: base } : {}) };
      // Premier jour, ou génération d'avant perdue : un point de départ, sans rien à comparer.
      const changees = avant ? Object.keys(fichiers).filter((c) => REGION.test(c) && fichiers[c].h !== ((avant.fichiers || {})[c] || {}).h).sort() : [];
      let i = reprise && reprise.n === g.n ? reprise.suite : 0, depart = i, lignes = i ? [] : [ligne(tete)];
      for (; i < changees.length; i++) {
        const fin = regions >= BLOCS_REGIONS || Date.now() - debut > BLOCS_TEMPS;
        if (i > depart && (fin || i - depart >= BLOCS_MORCEAU)) { await poser(g.n, depart, lignes, i); depart = i; lignes = []; }
        if (fin) return base;
        const c = changees[i], q = new URLSearchParams({ f: c, avant: ((avant.fichiers || {})[c] || {}).h || "", apres: fichiers[c].h });
        const r = await calculer(env, "blocs", id, new Request("https://coordinateur/blocs?" + q)).catch((e) => ({ ok: false, status: e && e.message }));
        regions++;
        if (r.ok) { if (r.status !== 204) lignes.push(new Uint8Array(await r.arrayBuffer())); }
        else if (debut - g.date < RELEVE_ATTENTE) throw new Error(c + " : " + r.status);
        else lignes.push(ligne({ f: c, illisibles: 1 }));   // une région qui échoue toujours n'arrête pas les jours suivants
      }
      await poser(g.n, depart, lignes);
      base = g.n; avant = m;
    }
  } catch (e) { console.error("blocs de " + id + " pas relevés, réessai au prochain ménage", e && e.message); }
  return base;
}

// Les relevés à faire avant un ménage, chacun dans sa requête : lire un monde de Palworld prend du calcul. Rend la dernière génération relevée.
async function rattraperReleves(env, id, jeu) {
  for (let i = 0; ; i++) {
    const r = await calculer(env, "releves", id, new Request("https://coordinateur/releves?jeu=" + jeu));
    if (!r.ok) throw new Error("relevés de " + id + " : " + r.status);
    const { derniere, fini } = await r.json();
    if (fini || i === 40) return derniere;
  }
}

// /public/semaine : ce que chacun a fait cette semaine et ce mois-ci (semaine.js). Le ménage relève les jours finis ; ce qui a bougé
// depuis se compte ici, dans la dernière génération, sans rien ranger.
async function semainePublique(env, id, s, masques) {
  const v = await etatDe(env, id), jeu = s.jeu || "minecraft", t = Date.now(), auj = jourDeJeu(t);
  if (!v.generation || !["minecraft", "palworld"].includes(jeu) || (s.genre || v.genre) === "pvp") return { jour: auj, depuis: null, semaine: {}, mois: {}, jours: [], faits: [] };
  // Les présences changent sans nouvelle génération : leur nombre est dans la clé.
  const presences = jeu === "palworld" ? (await aLaFois([...new Set([jourPlus(auj, -6).slice(0, 7), auj.slice(0, 7)])], (mm) => lireJson(env.SEAU, id + "/presences/" + mm + ".json"))).filter(Boolean) : [];
  const r = await parGeneration("semaine/2/" + auj + "/" + presences.reduce((n, f) => n + f.joueurs.length, 0), id, v.generation, async () => {
    const fichiers = (await listerTout(env.SEAU, id + "/releves/")).map((o) => o.key).sort(), avant = fichiers.length > 2;
    const mois = (await aLaFois(fichiers.slice(-2), (cle) => lireJson(env.SEAU, cle))).filter(Boolean), dernier = mois[mois.length - 1], releves = mois.flatMap((m) => m.releves);
    const fin = releves.length ? releves[releves.length - 1].g : 0, noms = Object.assign({}, ...mois.map((m) => m.noms));
    let direct = null, douteux = false;
    if (v.generation > fin) {
      const m = await manifestePublic(env, id, v.generation), j = {};
      if (jeu === "palworld") {
        const w = await joueursPublics(env, id, s);
        douteux = !!(w.erreur || w.partiel);
        if (!douteux) for (const x of w.joueurs) { j[x.uid] = nombresDe(x, ["position", "derniere"]); noms[x.uid] = x.nom; }
      } else {
        const fichiersMonde = (m && m.fichiers) || {}, monde = dossierMonde(fichiersMonde), vus = dernier ? dernier.vus : {};
        const liste = fichesDe(Object.fromEntries(Object.entries(fichiersMonde).filter(([c]) => c.startsWith(monde + "/"))), /^[^/]+\/(?:players\/)?stats\/([0-9a-f-]{36})\.json$/i).filter((x) => vus[x.uuid] !== x.h).slice(0, RELEVE_JOUEURS);
        const lus = await tirerDesFichiers("compteurs", id, liste, async (h) => {
          const o = await jsonDuMonde(env, id, h);
          return o ? nombresDe(o.stats) : undefined;
        });
        douteux = !m || lus.some((k) => !k);
        liste.forEach((x, i) => { if (lus[i]) j[x.uuid] = lus[i]; });
      }
      direct = { d: v.majMonde || t, j };
    }
    // Un habitué revenu après des mois : son dernier état est dans un fichier plus ancien.
    const departs = await etatsAvant(env, fichiers.slice(0, -2), sansDepart(mois, direct, [auj.slice(0, 7) + "-01", jourPlus(auj, -6)].sort()[0], jourDeJeu));
    const valeur = resumeSemaine({ jeu, mois, direct, departs, ne: avant ? null : jourDeJeu(s.cree || 0), presences, noms, maintenant: t, jourDe: jourDeJeu });
    return douteux ? { douteux, valeur } : valeur;
  });
  return sansJoueurs(r, masques);
}

// Le dernier état de ces joueurs dans des fichiers de relevés, du plus récent au plus ancien.
async function etatsAvant(env, fichiers, uuids) {
  const departs = {}, cherches = new Set(uuids);
  for (const cle of fichiers.slice().reverse()) {
    if (!cherches.size) break;
    const m = await lireJson(env.SEAU, cle);
    for (const u of cherches) {
      const etat = m && etatFinal(m, u);
      if (etat) departs[u] = etat;
      if (etat || (m && !m.vus[u])) cherches.delete(u);
    }
  }
  return departs;
}

// /public/recap : le mois raconté (recap.js), jusqu'au dernier jour relevé. Un mois fini ne change plus : gardé par l'empreinte de son
// fichier, et par les joueurs cachés, dont rien ne doit rester dans les sommes.
let blocsPoses = null;
async function recapPublic(env, id, s, masques, mois) {
  const v = await etatDe(env, id), jeu = s.jeu || "minecraft", cle = id + "/releves/" + mois + ".json";
  if (!/^\d{4}-\d\d$/.test(mois || "") || !["minecraft", "palworld"].includes(jeu) || (s.genre || v.genre) === "pvp") return null;
  const fichiers = (await listerTout(env.SEAU, id + "/releves/")).sort((a, b) => (a.key < b.key ? -1 : 1)), la = fichiers.find((o) => o.key === cle);
  if (!la) return null;
  const presences = ((await lireJson(env.SEAU, id + "/presences/" + mois + ".json")) || {}).joueurs || [];
  const version = createHash("sha256").update([la.etag, presences.length, ...[...masques].sort()].join()).digest("hex").slice(0, 24);
  return parGeneration("recap/" + mois, id, version, async () => {
    const releve = await lireJson(env.SEAU, cle), avant = fichiers.map((o) => o.key).filter((c) => c < cle);
    if (!releve || !releve.releves.length) return { douteux: true, valeur: null };
    blocsPoses = blocsPoses || new Set(TABLE_BLOCS.split(",").map((x) => x.split(":")[0]));
    return recapDuMois({ jeu, mois, releve, departs: await etatsAvant(env, avant, sansDepart([releve], null, "", jourDeJeu)), ne: avant.length ? null : jourDeJeu(s.cree || 0), presences, noms: releve.noms, estBloc: (x) => blocsPoses.has(x), caches: masques, jourDe: jourDeJeu });
  });
}

// La page déplie une ligne par mort : 1 000 par entrée, 10 000 en tout, les plus récentes d'abord.
function mortsBornees(morts) {
  let reste = 10000;
  return morts.map((m) => {
    const n = Math.min(m.n || 1, 1000, Math.max(1, reste)), r = { ...m, n };
    reste -= n;
    if (m.par) {
      let libres = n;
      r.par = {};
      for (const [e, k] of Object.entries(m.par).sort((a, b) => b[1] - a[1])) { if (libres <= 0) break; r.par[e] = Math.min(k, libres); libres -= r.par[e]; }
    }
    return r;
  });
}

// /public/morts : l'historique, mis à jour d'abord s'il manque des générations (8 s au plus : le
// reste à la lecture suivante ; le ménage quotidien le complète aussi).
async function mortsPubliques(env, id, s, masques) {
  if ((s.jeu || "minecraft") !== "minecraft") return { morts: [] };
  const v = await etatDe(env, id);
  let h = null;
  try { h = await lireJson(env.SEAU, id + "/morts.json"); } catch (e) {}
  if (!h || h.v !== 1 || (v.generation && v.generation > h.derniere)) ({ h } = await majMorts(env, id, 8000));
  return {
    generation: h.derniere, depuis: h.debut || null,
    morts: mortsBornees(h.morts.filter((m) => !masques.has(m.uuid)).slice(-MORTS_MAX).reverse()).map(({ tueur, ...m }) => (tueur && !masques.has(tueur) ? { ...m, tueur } : m)),
  };
}

// Sans prototype : DIMS[x] ne rend rien pour « constructor » ou « toString ».
const DIMS = Object.assign(Object.create(null), { overworld: "overworld", the_nether: "the_nether", the_end: "the_end" });
const dimCourte = (x) => { const c = String(x || "").replace(/^minecraft:/, ""); return DIMS[c] || (x === 0 ? "overworld" : x === -1 ? "the_nether" : x === 1 ? "the_end" : null); };

// Couleur moyenne de la texture du dessus de chaque bloc, tirée du client.jar de Minecraft 26.3
// (bloc:rrvvbb, suivi de h pour l'herbe, f feuillage, s sapin, b bouleau, e eau : teintés par biome).
const TABLE_BLOCS = "acacia_button:a85a32,acacia_door:a85f3d,acacia_fence:a85a32,acacia_fence_gate:a85a32,acacia_hanging_sign:9b573e,acacia_leaves:959595f,acacia_log:975937,acacia_planks:a85a32,acacia_pressure_plate:a85a32,acacia_sapling:777618,acacia_shelf:9c5636,acacia_sign:9d5a36,acacia_slab:a85a32,acacia_stairs:a85a32,acacia_trapdoor:9d5733,acacia_wall_hanging_sign:9b573e,acacia_wall_sign:9d5a36,acacia_wood:676157,activator_rail:73574a,allium:9f89b8,amethyst_block:8662bf,amethyst_cluster:a47fcf,ancient_debris:5f423a,andesite:888889,andesite_slab:888889,andesite_stairs:888889,andesite_wall:888889,anvil:494949,attached_melon_stem:9a9a9a,attached_pumpkin_stem:9a9a9a,azalea:667d30,azalea_leaves:5a732c,azure_bluet:a9cd7f,bamboo:5e9014,bamboo_block:8b8e3e,bamboo_button:c1ad50,bamboo_door:bfab51,bamboo_fence:cfba59,bamboo_fence_gate:ceba57,bamboo_hanging_sign:b4a455,bamboo_mosaic:beaa4e,bamboo_mosaic_slab:beaa4e,bamboo_mosaic_stairs:beaa4e,bamboo_planks:c1ad50,bamboo_pressure_plate:c1ad50,bamboo_sapling:5c5924,bamboo_shelf:b6a44c,bamboo_sign:d0bb58,bamboo_slab:c1ad50,bamboo_stairs:c1ad50,bamboo_trapdoor:c7b355,bamboo_wall_hanging_sign:b4a455,bamboo_wall_sign:d0bb58,barrel:87653a,basalt:515156,beacon:b0d6db,bedrock:555555,bee_nest:caa04b,beehive:b5925a,beetroots:428a29,bell:bd942a,big_dripleaf:708e34,big_dripleaf_stem:5b732e,birch_button:c0af79,birch_door:dcd2b0,birch_fence:c0af79,birch_fence_gate:c0af79,birch_hanging_sign:b09e6f,birch_leaves:838182b,birch_log:c1b387,birch_planks:c0af79,birch_pressure_plate:c0af79,birch_sapling:80a150,birch_shelf:af9c6a,birch_sign:c3b484,birch_slab:c0af79,birch_stairs:c0af79,birch_trapdoor:cfc29d,birch_wall_hanging_sign:b09e6f,birch_wall_sign:c3b484,birch_wood:d9d7d2,black_banner:a2834f,black_bed:a2834f,black_candle:26253a,black_candle_cake:f8dfd6,black_carpet:15151a,black_concrete:080a0f,black_concrete_powder:191b20,black_concrete_slab:080a0f,black_concrete_stairs:080a0f,black_glazed_terracotta:441e20,black_shulker_box:19191e,black_stained_glass:191919,black_stained_glass_pane:191919,black_terracotta:251710,black_wall_banner:a2834f,black_wool:15151a,black_wool_slab:15151a,black_wool_stairs:15151a,blackstone:2a242a,blackstone_slab:2a242a,blackstone_stairs:2a242a,blackstone_wall:2a2429,blast_furnace:515051,blue_banner:a2834f,blue_bed:a2834f,blue_candle:394ca1,blue_candle_cake:f8dfd6,blue_carpet:35399d,blue_concrete:2d2f8f,blue_concrete_powder:4649a7,blue_concrete_slab:2d2f8f,blue_concrete_stairs:2d2f8f,blue_glazed_terracotta:2f418b,blue_ice:74a8fd,blue_orchid:2fa2a8,blue_shulker_box:2c2e8c,blue_stained_glass:334cb2,blue_stained_glass_pane:334cb2,blue_terracotta:4a3c5b,blue_wall_banner:a2834f,blue_wool:35399d,blue_wool_slab:35399d,blue_wool_stairs:35399d,bone_block:d2ceb3,bookshelf:a2834f,brain_coral:c65598,brain_coral_block:cf5b9f,brain_coral_fan:cb549a,brain_coral_wall_fan:cb549a,brewing_stand:7a6551,brick_slab:976253,brick_stairs:976253,brick_wall:976253,bricks:976253,brown_banner:a2834f,brown_bed:a2834f,brown_candle:704629,brown_candle_cake:f8dfd6,brown_carpet:724829,brown_concrete:603c20,brown_concrete_powder:7e5536,brown_concrete_slab:603c20,brown_concrete_stairs:603c20,brown_glazed_terracotta:786a56,brown_mushroom:9a755c,brown_mushroom_block:957051,brown_shulker_box:6a4224,brown_stained_glass:664c33,brown_stained_glass_pane:664c33,brown_terracotta:4d3324,brown_wall_banner:a2834f,brown_wool:724829,brown_wool_slab:724829,brown_wool_stairs:724829,bubble_column:b1b1b1e,bubble_coral:a118a0,bubble_coral_block:a51aa2,bubble_coral_fan:a0219f,bubble_coral_wall_fan:a0219f,budding_amethyst:8460bb,bush:787978h,cactus:567f2b,cactus_flower:d27987,cake:f8dfd6,calcite:dfe0dd,calibrated_sculk_sensor:1c4f65,campfire:4f4b44,candle:e8c999,candle_cake:f8dfd6,carrots:2d6e28,cartography_table:442c14,carved_pumpkin:c67718,cauldron:4a494a,cave_vines:5a6d29,cave_vines_plant:586626,chain_command_block:83a194,cherry_button:e3b3ad,cherry_door:dfaba5,cherry_fence:e3b3ad,cherry_fence_gate:e3b3ad,cherry_hanging_sign:bd8288,cherry_leaves:e5adc2,cherry_log:b98d89,cherry_planks:e3b3ad,cherry_pressure_plate:e3b3ad,cherry_sapling:a4768f,cherry_shelf:cb8281,cherry_sign:cc9e9b,cherry_slab:e3b3ad,cherry_stairs:e3b3ad,cherry_trapdoor:e2b3ac,cherry_wall_hanging_sign:bd8288,cherry_wall_sign:cc9e9b,cherry_wood:37212c,chest:a2834f,chipped_anvil:494949,chiseled_bookshelf:b29159,chiseled_cinnabar:933737,chiseled_copper:b8654a,chiseled_deepslate:363637,chiseled_nether_bricks:2e171b,chiseled_polished_blackstone:363139,chiseled_quartz_block:e8e3d9,chiseled_red_sandstone:b5621f,chiseled_resin_bricks:c95419,chiseled_sandstone:e0d6aa,chiseled_stone_bricks:787778,chiseled_sulfur:bbaa5b,chiseled_tuff:5e635b,chiseled_tuff_bricks:6f726b,chorus_flower:977998,chorus_plant:5e395e,cinnabar:98534e,cinnabar_brick_slab:943836,cinnabar_brick_stairs:943836,cinnabar_brick_wall:943836,cinnabar_bricks:943836,cinnabar_slab:98534e,cinnabar_stairs:98534e,cinnabar_wall:98534e,clay:a1a6b3,closed_eyeblossom:6c6265,coal_block:101010,coal_ore:6a6a69,coarse_dirt:77563b,cobbled_deepslate:4d4d51,cobbled_deepslate_slab:4d4d51,cobbled_deepslate_stairs:4d4d51,cobbled_deepslate_wall:4d4d51,cobblestone:807f80,cobblestone_slab:807f80,cobblestone_stairs:807f80,cobblestone_wall:807f80,cobweb:e5e9ea,cocoa:85873e,command_block:b1866c,comparator:a6a2a0,composter:996334,conduit:a08c71,copper_bars:9c5137,copper_block:c06c50,copper_bulb:9c5739,copper_chain:984f37,copper_chest:c06c50,copper_door:c16d53,copper_golem_statue:c06c50,copper_grate:c06c4f,copper_lantern:a06e4d,copper_ore:7d7e78,copper_torch:756e49,copper_trapdoor:bf6a50,copper_wall_torch:756e49,cornflower:507993,cracked_deepslate_bricks:414141,cracked_deepslate_tiles:353535,cracked_nether_bricks:281418,cracked_polished_blackstone_bricks:2c262c,cracked_stone_bricks:767676,crafter:706364,crafting_table:816a46,creaking_heart:99542d,creeper_head:513e33,creeper_wall_head:513e33,crimson_button:653147,crimson_door:72374f,crimson_fence:653147,crimson_fence_gate:653147,crimson_fungus:8d2c1e,crimson_hanging_sign:7a3957,crimson_hyphae:5d1a1e,crimson_nylium:831f1f,crimson_planks:653147,crimson_pressure_plate:653147,crimson_roots:7e082a,crimson_shelf:813453,crimson_sign:652f43,crimson_slab:653147,crimson_stairs:653147,crimson_stem:713246,crimson_trapdoor:683348,crimson_wall_hanging_sign:7a3957,crimson_wall_sign:652f43,crying_obsidian:210a3c,cut_copper:bf6b51,cut_copper_slab:bf6b51,cut_copper_stairs:bf6b51,cut_red_sandstone:b5621f,cut_red_sandstone_slab:b5621f,cut_sandstone:e0d6aa,cut_sandstone_slab:e0d6aa,cyan_banner:a2834f,cyan_bed:a2834f,cyan_candle:117c7c,cyan_candle_cake:f8dfd6,cyan_carpet:158a91,cyan_concrete:157788,cyan_concrete_powder:25949d,cyan_concrete_slab:157788,cyan_concrete_stairs:157788,cyan_glazed_terracotta:34777d,cyan_shulker_box:147987,cyan_stained_glass:4c7f99,cyan_stained_glass_pane:4c7f99,cyan_terracotta:575b5b,cyan_wall_banner:a2834f,cyan_wool:158a91,cyan_wool_slab:158a91,cyan_wool_stairs:158a91,damaged_anvil:484848,dandelion:94ac2b,dark_oak_button:432b14,dark_oak_door:4d3419,dark_oak_fence:432b14,dark_oak_fence_gate:432b14,dark_oak_hanging_sign:44382a,dark_oak_leaves:979797f,dark_oak_log:442d16,dark_oak_planks:432b14,dark_oak_pressure_plate:432b14,dark_oak_sapling:3d5b1f,dark_oak_shelf:423321,dark_oak_sign:402a14,dark_oak_slab:432b14,dark_oak_stairs:432b14,dark_oak_trapdoor:4b3217,dark_oak_wall_hanging_sign:44382a,dark_oak_wall_sign:402a14,dark_oak_wood:3c2f1a,dark_prismarine:345c4c,dark_prismarine_slab:345c4c,dark_prismarine_stairs:345c4c,daylight_detector:83745f,dead_brain_coral:867d79,dead_brain_coral_block:7c7672,dead_brain_coral_fan:857d79,dead_brain_coral_wall_fan:857d79,dead_bubble_coral:857d79,dead_bubble_coral_block:847c77,dead_bubble_coral_fan:8d8782,dead_bubble_coral_wall_fan:8d8782,dead_bush:6b4f29,dead_fire_coral:89807c,dead_fire_coral_block:847c78,dead_fire_coral_fan:7d7673,dead_fire_coral_wall_fan:7d7673,dead_horn_coral:8f8782,dead_horn_coral_block:867e7a,dead_horn_coral_fan:867e79,dead_horn_coral_wall_fan:867e79,dead_tube_coral:766f6c,dead_tube_coral_block:827b78,dead_tube_coral_fan:807a76,dead_tube_coral_wall_fan:807a76,decorated_pot:985e44,deepslate:575759,deepslate_brick_slab:474747,deepslate_brick_stairs:474747,deepslate_brick_wall:474747,deepslate_bricks:474747,deepslate_coal_ore:4a4a4c,deepslate_copper_ore:5c5d59,deepslate_diamond_ore:536a6b,deepslate_emerald_ore:4e6858,deepslate_gold_ore:73674e,deepslate_iron_ore:6b645f,deepslate_lapis_ore:505b73,deepslate_redstone_ore:69494b,deepslate_tile_slab:373737,deepslate_tile_stairs:373737,deepslate_tile_wall:373737,deepslate_tiles:373737,detector_rail:7b695a,diamond_block:62ede4,diamond_ore:798d8d,diorite:bdbcbd,diorite_slab:bdbcbd,diorite_stairs:bdbcbd,diorite_wall:bdbcbd,dirt:866043,dirt_path:947a41,dispenser:6e6e6e,dragon_egg:0d0910,dragon_head:513e33,dragon_wall_head:513e33,dried_ghast:9f9191,dried_kelp_block:26311e,dripstone_block:866c5d,dropper:6e6e6e,emerald_block:2acb58,emerald_ore:6c8874,enchanting_table:814b55,end_gateway:0f0b19,end_portal:0f0b19,end_portal_frame:5b7961,end_rod:d0c6bb,end_stone:dcdf9e,end_stone_brick_slab:dae0a2,end_stone_brick_stairs:dae0a2,end_stone_brick_wall:dae0a2,end_stone_bricks:dae0a2,ender_chest:0f0b19,exposed_chiseled_copper:9b7765,exposed_copper:a17e68,exposed_copper_bars:866c59,exposed_copper_bulb:876c5a,exposed_copper_chain:7e6654,exposed_copper_chest:a17e68,exposed_copper_door:a47b6a,exposed_copper_golem_statue:a17e68,exposed_copper_grate:a27e69,exposed_copper_lantern:96856a,exposed_copper_trapdoor:a17d69,exposed_cut_copper:9b7a65,exposed_cut_copper_slab:9b7a65,exposed_cut_copper_stairs:9b7a65,exposed_lightning_rod:9f7868,farmland:8f6747,fern:7c7d7ch,fire:d58e35,fire_coral:a7262f,fire_coral_block:a4232f,fire_coral_fan:9f232e,fire_coral_wall_fan:9f232e,firefly_bush:58532b,fletching_table:ad9b6f,flower_pot:7c4535,flowering_azalea:707a40,flowering_azalea_leaves:646f3d,frogspawn:6e5f57,frosted_ice:8cb5fd,furnace:6e6e6e,gilded_blackstone:382b26,glass:b0d6db,glass_pane:b0d6db,glow_item_frame:c0af79,glow_lichen:70837a,glowstone:ac8354,gold_block:f6d03e,gold_ore:91866b,golden_dandelion:a06625,granite:956756,granite_slab:956756,granite_stairs:956756,granite_wall:956756,grass_block:939393h,gravel:847f7f,gray_banner:a2834f,gray_bed:a2834f,gray_candle:505e61,gray_candle_cake:f8dfd6,gray_carpet:3f4448,gray_concrete:373a3e,gray_concrete_powder:4d5155,gray_concrete_slab:373a3e,gray_concrete_stairs:373a3e,gray_glazed_terracotta:535a5e,gray_shulker_box:373b3e,gray_stained_glass:4c4c4c,gray_stained_glass_pane:4c4c4c,gray_terracotta:3a2a24,gray_wall_banner:a2834f,gray_wool:3f4448,gray_wool_slab:3f4448,gray_wool_stairs:3f4448,green_banner:a2834f,green_bed:a2834f,green_candle:496015,green_candle_cake:f8dfd6,green_carpet:556e1c,green_concrete:495b24,green_concrete_powder:61772d,green_concrete_slab:495b24,green_concrete_stairs:495b24,green_glazed_terracotta:758e43,green_shulker_box:4f6520,green_stained_glass:667f33,green_stained_glass_pane:667f33,green_terracotta:4c532a,green_wall_banner:a2834f,green_wool:556e1c,green_wool_slab:556e1c,green_wool_stairs:556e1c,grindstone:8c8c8c,hanging_roots:a1735c,hay_block:a68b0c,heavy_core:52565e,heavy_weighted_pressure_plate:dcdcdc,honey_block:fbbc3a,honeycomb_block:e5941e,hopper:4c4a4c,horn_coral:d1ba3f,horn_coral_block:d8c842,horn_coral_fan:ceb73d,horn_coral_wall_fan:ceb73d,ice:92b8fe,infested_chiseled_stone_bricks:787778,infested_cobblestone:807f80,infested_cracked_stone_bricks:767676,infested_deepslate:575759,infested_mossy_stone_bricks:737969,infested_stone:7e7e7e,infested_stone_bricks:7a7a7a,iron_bars:898b88,iron_block:dcdcdc,iron_chain:333a4a,iron_door:c2c1c1,iron_ore:88817b,iron_trapdoor:cbcaca,item_frame:c0af79,jack_o_lantern:c67718,jigsaw:504651,jukebox:5e402f,jungle_button:a07351,jungle_door:a47855,jungle_fence:a07351,jungle_fence_gate:a07351,jungle_hanging_sign:957850,jungle_leaves:9d9a90f,jungle_log:966d47,jungle_planks:a07351,jungle_pressure_plate:a07351,jungle_sapling:305111,jungle_shelf:9c7a4a,jungle_sign:966d49,jungle_slab:a07351,jungle_stairs:a07351,jungle_trapdoor:996e4d,jungle_wall_hanging_sign:957850,jungle_wall_sign:966d49,jungle_wood:554419,kelp:588e2d,kelp_plant:57832b,ladder:7d6137,lantern:6b5c55,lapis_block:1f438c,lapis_ore:6b768d,large_amethyst_bud:a17ecb,large_fern:848484h,lava:d9691a,lava_cauldron:4a494a,leaf_litter:ababab,lectern:ae8a53,lever:807f80,light_blue_banner:a2834f,light_blue_bed:a2834f,light_blue_candle:238ac5,light_blue_candle_cake:f8dfd6,light_blue_carpet:3aafd9,light_blue_concrete:2489c7,light_blue_concrete_powder:4ab5d5,light_blue_concrete_slab:2489c7,light_blue_concrete_stairs:2489c7,light_blue_glazed_terracotta:5fa5d1,light_blue_shulker_box:31a4d4,light_blue_stained_glass:6699d8,light_blue_stained_glass_pane:6699d8,light_blue_terracotta:716d8a,light_blue_wall_banner:a2834f,light_blue_wool:3aafd9,light_blue_wool_slab:3aafd9,light_blue_wool_stairs:3aafd9,light_gray_banner:a2834f,light_gray_bed:a2834f,light_gray_candle:767970,light_gray_candle_cake:f8dfd6,light_gray_carpet:8e8e87,light_gray_concrete:7d7d73,light_gray_concrete_powder:9b9b94,light_gray_concrete_slab:7d7d73,light_gray_concrete_stairs:7d7d73,light_gray_glazed_terracotta:90a6a8,light_gray_shulker_box:7c7c73,light_gray_stained_glass:999999,light_gray_stained_glass_pane:999999,light_gray_terracotta:876b62,light_gray_wall_banner:a2834f,light_gray_wool:8e8e87,light_gray_wool_slab:8e8e87,light_gray_wool_stairs:8e8e87,light_weighted_pressure_plate:f6d03e,lightning_rod:c56f53,lilac:897c7f,lily_of_the_valley:7baf5f,lily_pad:868686,lime_banner:a2834f,lime_bed:a2834f,lime_candle:62ac17,lime_candle_cake:f8dfd6,lime_carpet:70b91a,lime_concrete:5ea918,lime_concrete_powder:7dbd2a,lime_concrete_slab:5ea918,lime_concrete_stairs:5ea918,lime_glazed_terracotta:a3c637,lime_shulker_box:64ad17,lime_stained_glass:7fcc19,lime_stained_glass_pane:7fcc19,lime_terracotta:687635,lime_wall_banner:a2834f,lime_wool:70b91a,lime_wool_slab:70b91a,lime_wool_stairs:70b91a,lodestone:939599,loom:8e775c,magenta_banner:a2834f,magenta_bed:a2834f,magenta_candle:a12e99,magenta_candle_cake:f8dfd6,magenta_carpet:be45b4,magenta_concrete:a9309f,magenta_concrete_powder:c154b9,magenta_concrete_slab:a9309f,magenta_concrete_stairs:a9309f,magenta_glazed_terracotta:d064c0,magenta_shulker_box:ae36a4,magenta_stained_glass:b24cd8,magenta_stained_glass_pane:b24cd8,magenta_terracotta:96586d,magenta_wall_banner:a2834f,magenta_wool:be45b4,magenta_wool_slab:be45b4,magenta_wool_stairs:be45b4,magma_block:8e3f1f,mangrove_button:763631,mangrove_door:71312f,mangrove_fence:763631,mangrove_fence_gate:763631,mangrove_hanging_sign:6f3835,mangrove_leaves:828181f,mangrove_log:67312a,mangrove_planks:763631,mangrove_pressure_plate:763631,mangrove_propagule:60af54,mangrove_roots:4b3c27,mangrove_shelf:6d2d2a,mangrove_sign:70372f,mangrove_slab:763631,mangrove_stairs:763631,mangrove_trapdoor:6f2f2a,mangrove_wall_hanging_sign:6f3835,mangrove_wall_sign:70372f,mangrove_wood:544329,medium_amethyst_bud:9e78ca,melon:6f911f,melon_stem:9a9a9a,moss_block:596e2d,moss_carpet:596e2d,mossy_cobblestone:6e765f,mossy_cobblestone_slab:6e765f,mossy_cobblestone_stairs:6e765f,mossy_cobblestone_wall:6e765f,mossy_stone_brick_slab:737969,mossy_stone_brick_stairs:737969,mossy_stone_brick_wall:737969,mossy_stone_bricks:737969,moving_piston:6e6961,mud:3c393d,mud_brick_slab:89684f,mud_brick_stairs:89684f,mud_brick_wall:89684f,mud_bricks:89684f,muddy_mangrove_roots:463b2d,mushroom_stem:cbc5ba,mycelium:6f6365,nether_brick_fence:2c161a,nether_brick_slab:2c161a,nether_brick_stairs:2c161a,nether_brick_wall:2c161a,nether_bricks:2c161a,nether_gold_ore:73372a,nether_portal:590cc0,nether_quartz_ore:76423e,nether_sprouts:149785,nether_wart:761316,nether_wart_block:730302,netherite_block:433d40,netherrack:622626,note_block:593b29,oak_button:a2834f,oak_door:8d6f42,oak_fence:a2834f,oak_fence_gate:a2834f,oak_hanging_sign:9c8153,oak_leaves:909090f,oak_log:977a49,oak_planks:a2834f,oak_pressure_plate:a2834f,oak_sapling:4e6b29,oak_shelf:917343,oak_sign:9a7c4a,oak_slab:a2834f,oak_stairs:a2834f,oak_trapdoor:7d6339,oak_wall_hanging_sign:9c8153,oak_wall_sign:9a7c4a,oak_wood:6d5533,observer:626262,obsidian:0f0b19,ochre_froglight:fbf5ce,open_eyeblossom:857d80,orange_banner:a2834f,orange_bed:a2834f,orange_candle:db6409,orange_candle_cake:f8dfd6,orange_carpet:f17614,orange_concrete:e06101,orange_concrete_powder:e38420,orange_concrete_slab:e06101,orange_concrete_stairs:e06101,orange_glazed_terracotta:9b935c,orange_poplar_leaves:bc5618f,orange_shulker_box:ea6a09,orange_stained_glass:d87f33,orange_stained_glass_pane:d87f33,orange_terracotta:a25426,orange_tulip:5d8e1f,orange_wall_banner:a2834f,orange_wool:f17614,orange_wool_slab:f17614,orange_wool_stairs:f17614,oxeye_daisy:b3ca8f,oxidized_chiseled_copper:54a284,oxidized_copper:52a385,oxidized_copper_bars:407b65,oxidized_copper_bulb:46846d,oxidized_copper_chain:3e7663,oxidized_copper_chest:52a385,oxidized_copper_door:52a085,oxidized_copper_golem_statue:52a385,oxidized_copper_grate:52a183,oxidized_copper_lantern:508c70,oxidized_copper_trapdoor:54a184,oxidized_cut_copper:509a7e,oxidized_cut_copper_slab:509a7e,oxidized_cut_copper_stairs:509a7e,oxidized_lightning_rod:4f9a80,packed_ice:8eb4fa,packed_mud:8e6b50,pale_hanging_moss:636862,pale_moss_block:6b7069,pale_moss_carpet:6b7069,pale_oak_button:e4dad8,pale_oak_door:d8d0cf,pale_oak_fence:e4dad8,pale_oak_fence_gate:e4dad8,pale_oak_hanging_sign:d1c9cb,pale_oak_leaves:757a73,pale_oak_log:c7bdbc,pale_oak_planks:e4dad8,pale_oak_pressure_plate:e4dad8,pale_oak_sapling:6e6a64,pale_oak_shelf:e4d9d8,pale_oak_sign:cec4c2,pale_oak_slab:e4dad8,pale_oak_stairs:e4dad8,pale_oak_trapdoor:e6dcdb,pale_oak_wall_hanging_sign:d1c9cb,pale_oak_wall_sign:cec4c2,pale_oak_wood:584e4b,pearlescent_froglight:f6f0f0,peony:57655e,petrified_oak_slab:a2834f,piglin_head:513e33,piglin_wall_head:513e33,pink_banner:a2834f,pink_bed:a2834f,pink_candle:d0668e,pink_candle_cake:f8dfd6,pink_carpet:ee8dac,pink_concrete:d6658f,pink_concrete_powder:e599b5,pink_concrete_slab:d6658f,pink_concrete_stairs:d6658f,pink_glazed_terracotta:eb9bb6,pink_petals:f7b5db,pink_shulker_box:e67a9e,pink_stained_glass:f27fa5,pink_stained_glass_pane:f27fa5,pink_terracotta:a24e4f,pink_tulip:639d4e,pink_wall_banner:a2834f,pink_wool:ee8dac,pink_wool_slab:ee8dac,pink_wool_stairs:ee8dac,piston:6e6961,piston_head:6e6961,pitcher_crop:c2a667,pitcher_plant:687e5d,player_head:513e33,player_wall_head:513e33,podzol:5c3f18,pointed_dripstone:81675a,polished_andesite:848786,polished_andesite_slab:848786,polished_andesite_stairs:848786,polished_basalt:636365,polished_blackstone:353139,polished_blackstone_brick_slab:302b32,polished_blackstone_brick_stairs:302b32,polished_blackstone_brick_wall:302b32,polished_blackstone_bricks:302b32,polished_blackstone_button:353139,polished_blackstone_pressure_plate:353139,polished_blackstone_slab:353139,polished_blackstone_stairs:353139,polished_blackstone_wall:353139,polished_cinnabar:993a37,polished_cinnabar_slab:993a37,polished_cinnabar_stairs:993a37,polished_cinnabar_wall:993a37,polished_deepslate:484949,polished_deepslate_slab:484949,polished_deepslate_stairs:484949,polished_deepslate_wall:484949,polished_diorite:c1c1c3,polished_diorite_slab:c1c1c3,polished_diorite_stairs:c1c1c3,polished_granite:9a6b59,polished_granite_slab:9a6b59,polished_granite_stairs:9a6b59,polished_sulfur:bcaa5b,polished_sulfur_slab:bcaa5b,polished_sulfur_stairs:bcaa5b,polished_sulfur_wall:bcaa5b,polished_tuff:626864,polished_tuff_slab:626864,polished_tuff_stairs:626864,polished_tuff_wall:626864,poplar_button:96897f,poplar_door:988c81,poplar_fence:96897f,poplar_fence_gate:96897f,poplar_hanging_sign:908780,poplar_log:887a6e,poplar_planks:96897f,poplar_pressure_plate:96897f,poplar_sapling:8f4f26,poplar_shelf:94877e,poplar_sign:8d7f74,poplar_slab:96897f,poplar_stairs:96897f,poplar_trapdoor:95887e,poplar_wall_hanging_sign:908780,poplar_wall_sign:8d7f74,poplar_wood:4f3d2b,poppy:814126,potatoes:3b8229,potent_sulfur:d3d161,potted_acacia_sapling:777618,potted_allium:9f89b8,potted_azalea_bush:657b30,potted_azure_bluet:a9cd7f,potted_bamboo:7c4535,potted_birch_sapling:80a150,potted_blue_orchid:2fa2a8,potted_brown_mushroom:9a755c,potted_cactus:7c4535,potted_cherry_sapling:a4768f,potted_closed_eyeblossom:6c6265,potted_cornflower:507993,potted_crimson_fungus:8d2c1e,potted_crimson_roots:7f0829,potted_dandelion:94ac2b,potted_dark_oak_sapling:3d5b1f,potted_dead_bush:6b4f29,potted_fern:7c7d7c,potted_flowering_azalea_bush:737846,potted_golden_dandelion:a06625,potted_jungle_sapling:305111,potted_lily_of_the_valley:7baf5f,potted_mangrove_propagule:7c4535,potted_oak_sapling:4e6b29,potted_open_eyeblossom:857d80,potted_orange_tulip:5d8e1f,potted_oxeye_daisy:b3ca8f,potted_pale_oak_sapling:6e6a64,potted_pink_tulip:639d4e,potted_poplar_sapling:8f4f26,potted_poppy:814126,potted_red_mushroom:d94b44,potted_red_tulip:5a8121,potted_spruce_sapling:2d3c25,potted_torchflower:65654d,potted_warped_fungus:4a6d58,potted_warped_roots:15897b,potted_white_tulip:5ea547,potted_wither_rose:292d17,powder_snow:f8fdfd,powder_snow_cauldron:4a494a,powered_rail:8a6e4a,prismarine:62a292,prismarine_brick_slab:63ac9e,prismarine_brick_stairs:63ac9e,prismarine_bricks:63ac9e,prismarine_slab:62a292,prismarine_stairs:62a292,prismarine_wall:62a292,pumpkin:c67718,pumpkin_stem:9a9a9a,purple_banner:a2834f,purple_bed:a2834f,purple_candle:69229f,purple_candle_cake:f8dfd6,purple_carpet:7a2aad,purple_concrete:64209c,purple_concrete_powder:8438b2,purple_concrete_slab:64209c,purple_concrete_stairs:64209c,purple_glazed_terracotta:6e3098,purple_shulker_box:67209c,purple_stained_glass:7f3fb2,purple_stained_glass_pane:7f3fb2,purple_terracotta:764656,purple_wall_banner:a2834f,purple_wool:7a2aad,purple_wool_slab:7a2aad,purple_wool_stairs:7a2aad,purpur_block:aa7eaa,purpur_pillar:ac80ab,purpur_slab:aa7eaa,purpur_stairs:aa7eaa,quartz_block:ece6df,quartz_bricks:ebe5de,quartz_pillar:ebe6df,quartz_slab:ece6df,quartz_stairs:ece6df,rail:7e7059,raw_copper_block:9a6a4f,raw_gold_block:dea92f,raw_iron_block:a6886b,red_banner:a2834f,red_bed:a2834f,red_candle:992724,red_candle_cake:f8dfd6,red_carpet:a12723,red_concrete:8e2121,red_concrete_powder:a83633,red_concrete_slab:8e2121,red_concrete_stairs:8e2121,red_glazed_terracotta:b63c35,red_mushroom:d94b44,red_mushroom_block:c82f2d,red_nether_brick_slab:460709,red_nether_brick_stairs:460709,red_nether_brick_wall:460709,red_nether_bricks:460709,red_poplar_leaves:9a2c27f,red_sand:bf6721,red_sandstone:b5621f,red_sandstone_slab:b5621f,red_sandstone_stairs:b5621f,red_sandstone_wall:bb631d,red_shrub:7a2316,red_shulker_box:8c1f1e,red_stained_glass:993333,red_stained_glass_pane:993333,red_terracotta:8f3d2f,red_tulip:5a8121,red_wall_banner:a2834f,red_wool:a12723,red_wool_slab:a12723,red_wool_stairs:a12723,redstone_block:b01905,redstone_lamp:5f371e,redstone_ore:8c6e6e,redstone_torch:65462c,redstone_wall_torch:65462c,redstone_wire:f0f0f0,reinforced_deepslate:50534f,repeater:a09d9c,repeating_command_block:816eab,resin_block:d96319,resin_brick_slab:ce5818,resin_brick_stairs:ce5818,resin_brick_wall:ce5818,resin_bricks:ce5818,resin_clump:df701b,respawn_anchor:221634,rooted_dirt:90684d,rose_bush:625426,sand:dbcfa3,sandstone:e0d6aa,sandstone_slab:e0d6aa,sandstone_stairs:e0d6aa,sandstone_wall:d8cb9c,scaffolding:aa8449,sculk:0d1c22,sculk_catalyst:0f2026,sculk_sensor:074654,sculk_shrieker:c7cdaa,sculk_vein:08313b,sea_lantern:acc8bf,sea_pickle:5a6128,seagrass:337e09,shelf_mushroom:cd9759,short_dry_grass:bb9f6c,short_grass:929192h,shroomlight:f19347,shulker_box:8b618b,skeleton_skull:513e33,skeleton_wall_skull:513e33,slime_block:70c05c,small_amethyst_bud:8463c0,small_dripleaf:5b732e,smithing_table:392527,smoker:555451,smooth_basalt:49484e,smooth_quartz:ede6e0,smooth_quartz_slab:ede6e0,smooth_quartz_stairs:ede6e0,smooth_red_sandstone:b5621f,smooth_red_sandstone_slab:b5621f,smooth_red_sandstone_stairs:b5621f,smooth_sandstone:e0d6aa,smooth_sandstone_slab:e0d6aa,smooth_sandstone_stairs:e0d6aa,smooth_stone:9f9f9f,smooth_stone_slab:9f9f9f,sniffer_egg:876944,snow:f9fefe,snow_block:f9fefe,soul_campfire:4f4b44,soul_fire:38ccd1,soul_lantern:476372,soul_sand:513e33,soul_soil:4c3a2f,soul_torch:6d735a,soul_wall_torch:6d735a,spawner:242e3f,sponge:c4c04b,spore_blossom:cf619f,spruce_button:735531,spruce_door:6a5031,spruce_fence:735531,spruce_fence_gate:735531,spruce_hanging_sign:6b5639,spruce_leaves:7e7e7es,spruce_log:6d502f,spruce_planks:735531,spruce_pressure_plate:735531,spruce_sapling:2d3c25,spruce_shelf:685330,spruce_sign:694d2c,spruce_slab:735531,spruce_stairs:735531,spruce_trapdoor:684f30,spruce_wall_hanging_sign:6b5639,spruce_wall_sign:694d2c,spruce_wood:3b2611,sticky_piston:6e6961,stone:7e7e7e,stone_brick_slab:7a7a7a,stone_brick_stairs:7a7a7a,stone_brick_wall:7a7a7a,stone_bricks:7a7a7a,stone_button:7e7e7e,stone_pressure_plate:7e7e7e,stone_slab:7e7e7e,stone_stairs:7e7e7e,stonecutter:7b776f,straw_bed:9b811a,stripped_acacia_log:a65b34,stripped_acacia_wood:af5d3c,stripped_bamboo_block:b29f49,stripped_birch_log:bfac74,stripped_birch_wood:c5b076,stripped_cherry_log:dda59e,stripped_cherry_wood:d79195,stripped_crimson_hyphae:89395a,stripped_crimson_stem:7a3853,stripped_dark_oak_log:422c17,stripped_dark_oak_wood:493924,stripped_jungle_log:a67b52,stripped_jungle_wood:ab8555,stripped_mangrove_log:6d2c2b,stripped_mangrove_wood:783630,stripped_oak_log:a0824d,stripped_oak_wood:b19056,stripped_pale_oak_log:ebe3e2,stripped_pale_oak_wood:f6eeed,stripped_poplar_log:988b81,stripped_poplar_wood:a5998c,stripped_spruce_log:715732,stripped_spruce_wood:745a34,stripped_warped_hyphae:3a9794,stripped_warped_stem:34817c,structure_block:443a46,sugar_cane:95c165h,sulfur:beaf66,sulfur_brick_slab:bba85b,sulfur_brick_stairs:bba85b,sulfur_brick_wall:bba85b,sulfur_bricks:bba85b,sulfur_slab:beaf66,sulfur_spike:b7aa5f,sulfur_stairs:beaf66,sulfur_wall:beaf66,sunflower:39871f,suspicious_gravel:827d7c,suspicious_sand:dacc9f,sweet_berry_bush:2b5a38,tall_dry_grass:c5ac7b,tall_grass:808080h,tall_seagrass:2e7604,target:e2aa9e,terracotta:985e44,test_block:84bf75,test_instance_block:7f7977,tinted_glass:2c272e,tnt:8f3e36,torch:8b7140,torchflower:65654d,torchflower_crop:1d6243,trapped_chest:a2834f,trial_spawner:3f515c,tripwire:818181,tripwire_hook:a2834f,tube_coral:3053c5,tube_coral_block:3157cf,tube_coral_fan:335cd1,tube_coral_wall_fan:335cd1,tuff:6c6d67,tuff_brick_slab:62675f,tuff_brick_stairs:62675f,tuff_brick_wall:62675f,tuff_bricks:62675f,tuff_slab:6c6d67,tuff_stairs:6c6d67,tuff_wall:6c6d67,turtle_egg:e4e3c0,twisting_vines:148f7c,twisting_vines_plant:14887a,vault:37464f,verdant_froglight:e5f4e4,vine:747474f,wall_torch:8b7140,warped_button:2b6963,warped_door:2d7f79,warped_fence:2b6963,warped_fence_gate:2b6963,warped_fungus:4a6d58,warped_hanging_sign:378786,warped_hyphae:3a3b4e,warped_nylium:2b7265,warped_planks:2b6963,warped_pressure_plate:2b6963,warped_roots:148a7c,warped_shelf:338d86,warped_sign:2b6562,warped_slab:2b6963,warped_stairs:2b6963,warped_stem:356e6e,warped_trapdoor:2f7870,warped_wall_hanging_sign:378786,warped_wall_sign:2b6562,warped_wart_block:177879,water:b1b1b1e,water_cauldron:4a494a,waxed_chiseled_copper:b8654a,waxed_copper_bars:9c5137,waxed_copper_block:c06c50,waxed_copper_bulb:9c5739,waxed_copper_chain:984f37,waxed_copper_chest:c06c50,waxed_copper_door:c16d53,waxed_copper_golem_statue:c06c50,waxed_copper_grate:c06c4f,waxed_copper_lantern:a06e4d,waxed_copper_trapdoor:bf6a50,waxed_cut_copper:bf6b51,waxed_cut_copper_slab:bf6b51,waxed_cut_copper_stairs:bf6b51,waxed_exposed_chiseled_copper:9b7765,waxed_exposed_copper:a17e68,waxed_exposed_copper_bars:866c59,waxed_exposed_copper_bulb:876c5a,waxed_exposed_copper_chain:7e6654,waxed_exposed_copper_chest:a17e68,waxed_exposed_copper_door:a47b6a,waxed_exposed_copper_golem_statue:a17e68,waxed_exposed_copper_grate:a27e69,waxed_exposed_copper_lantern:96856a,waxed_exposed_copper_trapdoor:a17d69,waxed_exposed_cut_copper:9b7a65,waxed_exposed_cut_copper_slab:9b7a65,waxed_exposed_cut_copper_stairs:9b7a65,waxed_exposed_lightning_rod:9f7868,waxed_lightning_rod:c56f53,waxed_oxidized_chiseled_copper:54a284,waxed_oxidized_copper:52a385,waxed_oxidized_copper_bars:407b65,waxed_oxidized_copper_bulb:46846d,waxed_oxidized_copper_chain:3e7663,waxed_oxidized_copper_chest:52a385,waxed_oxidized_copper_door:52a085,waxed_oxidized_copper_golem_statue:52a385,waxed_oxidized_copper_grate:52a183,waxed_oxidized_copper_lantern:508c70,waxed_oxidized_copper_trapdoor:54a184,waxed_oxidized_cut_copper:509a7e,waxed_oxidized_cut_copper_slab:509a7e,waxed_oxidized_cut_copper_stairs:509a7e,waxed_oxidized_lightning_rod:4f9a80,waxed_weathered_chiseled_copper:69976f,waxed_weathered_copper:6c996e,waxed_weathered_copper_bars:557b5e,waxed_weathered_copper_bulb:5c7f63,waxed_weathered_copper_chain:496d5c,waxed_weathered_copper_chest:6c996e,waxed_weathered_copper_door:6e976e,waxed_weathered_copper_golem_statue:6c996e,waxed_weathered_copper_grate:6a996f,waxed_weathered_copper_lantern:618765,waxed_weathered_copper_trapdoor:6d996e,waxed_weathered_cut_copper:6d916c,waxed_weathered_cut_copper_slab:6d916c,waxed_weathered_cut_copper_stairs:6d916c,waxed_weathered_lightning_rod:618e69,weathered_chiseled_copper:69976f,weathered_copper:6c996e,weathered_copper_bars:557b5e,weathered_copper_bulb:5c7f63,weathered_copper_chain:496d5c,weathered_copper_chest:6c996e,weathered_copper_door:6e976e,weathered_copper_golem_statue:6c996e,weathered_copper_grate:6a996f,weathered_copper_lantern:618765,weathered_copper_trapdoor:6d996e,weathered_cut_copper:6d916c,weathered_cut_copper_slab:6d916c,weathered_cut_copper_stairs:6d916c,weathered_lightning_rod:618e69,weeping_vines:690100,weeping_vines_plant:85100c,wet_sponge:abb546,wheat:098010,white_banner:a2834f,white_bed:a2834f,white_candle:d2d9da,white_candle_cake:f8dfd6,white_carpet:eaeced,white_concrete:cfd5d6,white_concrete_powder:e2e3e4,white_concrete_slab:cfd5d6,white_concrete_stairs:cfd5d6,white_glazed_terracotta:bcd4cb,white_shulker_box:d8dddd,white_stained_glass:ffffff,white_stained_glass_pane:ffffff,white_terracotta:d2b2a1,white_tulip:5ea547,white_wall_banner:a2834f,white_wool:eaeced,white_wool_slab:eaeced,white_wool_stairs:eaeced,wildflowers:edd675,wither_rose:292d17,wither_skeleton_skull:513e33,wither_skeleton_wall_skull:513e33,yellow_banner:a2834f,yellow_bed:a2834f,yellow_candle:d1a532,yellow_candle_cake:f8dfd6,yellow_carpet:f9c628,yellow_concrete:f1af15,yellow_concrete_powder:e9c737,yellow_concrete_slab:f1af15,yellow_concrete_stairs:f1af15,yellow_glazed_terracotta:eac059,yellow_poplar_leaves:d78628f,yellow_shulker_box:f8bd1d,yellow_stained_glass:e5e533,yellow_stained_glass_pane:e5e533,yellow_terracotta:ba8523,yellow_wall_banner:a2834f,yellow_wool:f9c628,yellow_wool_slab:f9c628,yellow_wool_stairs:f9c628,zombie_head:513e33,zombie_wall_head:513e33";
// ---------- carte du monde : dessin ----------
// Une région (512 × 512 blocs) devient une image d'un pixel par colonne, dessinée par carte.wasm (Rust, sources
// dans carte/) : bloc du dessus teinté selon le biome, relief ombré. Le Nether est vu sous son plafond de bedrock.
const TEINTES_BIOMES = {
  plains: ["91bd59", "77ab2f"], sunflower_plains: ["91bd59", "77ab2f"], meadow: ["83bb6d", "63a948"],
  forest: ["79c05a", "59ae30"], flower_forest: ["79c05a", "59ae30"], birch_forest: ["88bb67", "6ba941"],
  old_growth_birch_forest: ["88bb67", "6ba941"], dark_forest: ["507a32", "59ae30"], pale_garden: ["778272", "878d76"],
  taiga: ["86b783", "68a464"], old_growth_pine_taiga: ["86b87f", "68a55f"], old_growth_spruce_taiga: ["86b87f", "68a55f"],
  snowy_taiga: ["80b497", "60a17b"], snowy_plains: ["80b497", "60a17b"], ice_spikes: ["80b497", "60a17b"],
  snowy_slopes: ["80b497", "60a17b"], frozen_peaks: ["80b497", "60a17b"], jagged_peaks: ["80b497", "60a17b"],
  grove: ["80b497", "60a17b"], frozen_river: ["80b497", "60a17b"], snowy_beach: ["83b593", "64a278"],
  stony_peaks: ["9abe4b", "82ac1e"], windswept_hills: ["8ab689", "6da36b"], windswept_forest: ["8ab689", "6da36b"],
  windswept_gravelly_hills: ["8ab689", "6da36b"], stony_shore: ["8ab689", "6da36b"],
  swamp: ["6a7039", "6a7039"], mangrove_swamp: ["6a7039", "8db127"],
  jungle: ["59c93c", "30bb0b"], bamboo_jungle: ["59c93c", "30bb0b"], sparse_jungle: ["64c73f", "3eb80f"],
  savanna: ["bfb755", "aea42a"], savanna_plateau: ["bfb755", "aea42a"], windswept_savanna: ["bfb755", "aea42a"],
  desert: ["bfb755", "aea42a"], badlands: ["90814d", "9e814d"], eroded_badlands: ["90814d", "9e814d"],
  wooded_badlands: ["90814d", "9e814d"], beach: ["91bd59", "77ab2f"], river: ["8eb971", "71a74d"],
  ocean: ["8eb971", "71a74d"], deep_ocean: ["8eb971", "71a74d"], cherry_grove: ["b6db61", "b6db61"],
  mushroom_fields: ["55c93f", "2bbb0f"], lush_caves: ["8eb971", "71a74d"],
};
const EAUX_BIOMES = {
  warm_ocean: "43d5ee", lukewarm_ocean: "45adf2", deep_lukewarm_ocean: "45adf2", cold_ocean: "3d57d6",
  deep_cold_ocean: "3d57d6", frozen_ocean: "3938c9", deep_frozen_ocean: "3938c9", frozen_river: "3938c9",
  swamp: "617b64", mangrove_swamp: "3a7a6a", snowy_plains: "3d57d6", snowy_taiga: "3d57d6", cherry_grove: "5db7ef",
  meadow: "0e4ecf", lush_caves: "3f76e4",
};
let moteurCarte = null;
async function lireMoteurCarte() {
  if (moteurCarte) return moteurCarte;
  const { exports: e } = await WebAssembly.instantiate(carteWasm, {});
  const paires = (o) => Object.entries(o).map(([k, v]) => [k].concat(v).join(":")).join(",");
  e.regler(...donnerAuMoteur(e, [new TextEncoder().encode([TABLE_BLOCS, paires(TEINTES_BIOMES), paires(EAUX_BIOMES)].join("\n"))]));
  return (moteurCarte = e);
}
function donnerAuMoteur(e, morceaux) {
  const n = morceaux.reduce((t, o) => t + o.length, 0), p = e.alloue(n);
  let i = p;
  for (const o of morceaux) { new Uint8Array(e.memory.buffer, i, o.length).set(o); i += o.length; }
  return [p, n];
}
// L'image PNG que rend « dessiner » ou « assembler ». La mémoire du moteur ne rétrécit jamais : trop grosse, ou
// après une panne, il est jeté et relu au prochain appel.
const MEMOIRE_CARTE = 48 * 1048576;
async function imageCarte(action, morceaux, ...options) {
  const e = await lireMoteurCarte();
  try {
    const n = e[action](...donnerAuMoteur(e, morceaux), ...options);
    const image = new Uint8Array(e.memory.buffer, e.sortie(), n).slice();
    if (e.memory.buffer.byteLength > MEMOIRE_CARTE) moteurCarte = null;
    return image;
  } catch (err) {
    moteurCarte = null;
    throw err;
  }
}
// ---------- fin du dessin de la carte ----------

// La carte : régions de chaque dimension (l'empreinte de leur fichier nomme leur image, /public/tuile), point
// d'apparition, dernière position et lit de chaque joueur. Rien n'est repéré tout seul : les repères sont
// ceux des joueurs.
const REGEX_REGION = /^[^/]+\/(?:dimensions\/minecraft\/([a-z_]+)\/|(DIM-1\/|DIM1\/)?)region\/r\.(-?\d+)\.(-?\d+)\.mca$/;
async function cartePublique(env, id, s, masques) {
  const v = await etatDe(env, id);
  if ((s.jeu || "minecraft") !== "minecraft" || !v.generation) return null;
  const reperesLus = lireReperes(env, id);
  const r = await parGeneration("carte3", id, v.generation, async () => {
    const m = await manifestePublic(env, id, v.generation);
    const fichiers = (m && m.fichiers) || {};
    const monde = dossierMonde(fichiers);
    const resultat = { generation: v.generation, regions: {}, vues: {}, spawn: null, joueurs: [] };
    if (!monde) return resultat;
    let panne = false;   // R2 n'a pas répondu : montré quand même, mais relu la prochaine fois
    const octets = (h) => octetsDuMonde(env, id, h).catch(() => { panne = true; return null; });
    const niveauLu = (async () => { try {
      const o = fichiers[monde + "/level.dat"] && await octets(fichiers[monde + "/level.dat"].h);
      const data = ((o && lireNbt(await gunzip(o))) || {}).Data || {};
      const sp = data.spawn && Array.isArray(data.spawn.pos) ? data.spawn.pos : Number.isFinite(data.SpawnX) ? [data.SpawnX, data.SpawnY, data.SpawnZ] : null;
      if (sp) resultat.spawn = [sp[0], sp[1], sp[2]];
    } catch (e) {} })();
    const regions = regionsDuManifeste(fichiers);
    for (const [cle, h] of regions) {
      const [dim, x, z] = cle.split("/");
      (resultat.regions[dim] = resultat.regions[dim] || []).push([Number(x), Number(z), h.slice(0, 16)]);
    }
    for (const [cle, { h }] of vuesDesRegions(regions)) {
      const [dim, n, x, z] = cle.split("/"), d = resultat.vues[dim] = resultat.vues[dim] || {};
      (d[n] = d[n] || []).push([Number(x), Number(z), h]);
    }
    // Joueurs : dernière position et lit (respawn depuis 1.21.5, SpawnX… avant).
    const liste = fichesDe(fichiers, /^[^/]+\/(?:players\/data|playerdata)\/([0-9a-f-]{36})\.dat$/i);
    const lus = await tirerDesFichiers("positions", id, liste, async (h) => {
      try {
        const n = lireNbt(await gunzip(await octets(h))) || {}, j = {};
        if (Array.isArray(n.Pos) && n.Pos.length === 3) { j.pos = n.Pos.map((c) => Math.floor(c)); j.dim = dimCourte(n.Dimension) || "overworld"; }
        const lit = n.respawn && Array.isArray(n.respawn.pos) ? { pos: n.respawn.pos, dim: n.respawn.dimension }
          : Number.isFinite(n.SpawnX) ? { pos: [n.SpawnX, n.SpawnY, n.SpawnZ], dim: n.SpawnDimension } : null;
        if (lit) j.lit = { pos: lit.pos.slice(0, 3), dim: dimCourte(lit.dim) || "overworld" };
        return j.pos || j.lit ? j : null;
      } catch (e) { return undefined; }
    }, { max: 200, places: A_LA_FOIS - 2 });   // les repères et level.dat se lisent en même temps
    resultat.joueurs = liste.map(({ uuid }, i) => lus[i] && { uuid, ...lus[i] }).filter(Boolean).slice(0, 200);
    await niveauLu;
    return panne ? { douteux: true, valeur: resultat } : resultat;
  });
  const [reperes, tus] = await Promise.all([reperesLus, nomsCaches(env, id, s, v.generation)]);
  return { ...r, joueurs: r.joueurs.filter((j) => !masques.has(j.uuid)),
    reperes: tus.size ? reperes.map(({ par, ...x }) => (par && !tus.has(par.toLowerCase()) ? { ...x, par } : x)) : reperes };
}

// Les régions d'une génération (« dimension/rx/rz » → empreinte du fichier), lues une fois par
// instance : une carte demande des dizaines de tuiles d'un coup, et le manifeste d'un monde est gros.
const regionsGardees = new Map();   // id -> { generation, regions, vues, pregen }
const dimDuChemin = (x) => x[1] ? DIMS[x[1]] : x[2] === "DIM-1/" ? "the_nether" : x[2] === "DIM1/" ? "the_end" : "overworld";
function regionsDuManifeste(fichiers) {
  const monde = dossierMonde(fichiers), regions = new Map();
  for (const [chemin, f] of Object.entries(fichiers)) {
    const x = REGEX_REGION.exec(chemin);
    // 8192 octets : l'en-tête seul, aucun chunk.
    if (!x || !monde || !chemin.startsWith(monde + "/") || !f || (f.t || 1) <= 8192 || !/^[0-9a-f]{64}$/.test(f.h || "")) continue;
    const dim = dimDuChemin(x);
    if (dim) regions.set(dim + "/" + Number(x[3]) + "/" + Number(x[4]), f.h);
  }
  return regions;
}
// Vues de loin : une image pour 4 × 4 régions (n = 1), puis une pour 4 × 4 de ces vues (n = 2). Sans elles, la
// carte dézoomée d'un grand monde demandait des centaines d'images. « dimension/n/x/z » → { h, membres }.
function vuesDesRegions(regions) {
  const vues = new Map();
  let dessous = [...regions].map(([cle, h]) => { const [dim, x, z] = cle.split("/"); return { dim, x: Number(x), z: Number(z), h }; });
  for (const n of [1, 2]) {
    const niveau = new Map();
    for (const m of dessous) {
      const x = m.x >> 2, z = m.z >> 2, cle = m.dim + "/" + n + "/" + x + "/" + z;
      if (!niveau.has(cle)) niveau.set(cle, { dim: m.dim, x, z, membres: [] });
      niveau.get(cle).membres.push(m);
    }
    for (const [cle, v] of niveau) {
      v.membres.sort((a, b) => a.x - b.x || a.z - b.z);
      v.h = createHash("sha256").update("v1;" + v.membres.map((m) => m.x + "," + m.z + "," + m.h).join(";")).digest("hex").slice(0, 16);
      vues.set(cle, v);
    }
    dessous = [...niveau.values()];
  }
  return vues;
}
async function regionsDe(env, id, generation) {
  const memo = regionsGardees.get(id);
  if (memo && memo.generation === generation) return memo.regions;
  const m = await manifestePublic(env, id, generation);
  const fichiers = (m && m.fichiers) || {};
  const regions = regionsDuManifeste(fichiers), marque = fichiers[MARQUE_PREGEN];
  const pregen = marque && /^[0-9a-f]{64}$/.test(marque.h || "") ? marque.h : null;
  if (m) regionsGardees.set(id, { generation, regions, vues: null, pregen });   // un manifeste introuvable n'est pas gardé
  return regions;
}

async function vuesDe(env, id, generation) {
  const regions = await regionsDe(env, id, generation), memo = regionsGardees.get(id);
  if (!memo || memo.generation !== generation) return vuesDesRegions(regions);
  return (memo.vues = memo.vues || vuesDesRegions(regions));
}

// cloudex-pregeneration.json (Chunky) : le carré pré-généré et, par région, les chunks qui existaient avant
// (1 bit chacun). Les autres ne sont montrés que si quelqu'un y est passé : la carte dévoilerait sinon un
// terrain que personne n'a vu.
// Chunky déborde un peu de son carré (BORD_PREGEN blocs) : sans ça, un trait d'un chunk en dessinait le tour.
const BORD_PREGEN = 32;
const MARQUE_PREGEN = "cloudex-pregeneration.json";
const pregenLues = new Map();   // sha -> marque lue
async function filtrePregen(env, id, generation, rx, rz) {
  await regionsDe(env, id, generation);
  const memo = regionsGardees.get(id), h = memo && memo.generation === generation ? memo.pregen : null;
  if (!h) return null;
  let m = pregenLues.get(h);
  if (m === undefined) {
    m = (await jsonDuMonde(env, id, h)) || null;
    if (pregenLues.size > 20) pregenLues.clear();
    pregenLues.set(h, m);
  }
  const r = m && Number(m.rayon) + BORD_PREGEN, c = m && Array.isArray(m.centre) ? m.centre.map(Number) : null;
  if (!(r > BORD_PREGEN) || !c || !Number.isFinite(c[0]) || !Number.isFinite(c[1])) return null;
  let avant = null;
  const b64 = m.avant && m.avant[rx + "." + rz];
  if (typeof b64 === "string") { try { avant = Uint8Array.from(atob(b64), (x) => x.charCodeAt(0)); } catch (e) {} }
  const filtre = new Uint8Array(1024);
  let un = false;
  for (let k = 0; k < 1024; k++) {
    const x = (rx * 32 + (k & 31)) * 16, z = (rz * 32 + (k >> 5)) * 16;
    if (x + 15 < c[0] - r || x > c[0] + r || z + 15 < c[1] - r || z > c[1] + r) continue;
    if (avant && avant.length > k >> 3 && (avant[k >> 3] >> (k & 7)) & 1) continue;
    filtre[k] = 1; un = true;
  }
  return un ? filtre : null;
}

// L'image d'une région, rangée sous l'empreinte du fichier (<id>/tuiles/v2/<dim>/<sha>.png) et rendue au
// premier appel. h : les 16 premiers caractères de l'empreinte, donnés par /public/carte. S'il ne correspond
// pas, l'image du moment part quand même, mais celui qui relaie ne la garde pas sous cette adresse.
// n (1 ou 2) : une vue de loin (vuesDesRegions), rx et rz comptés dans son niveau.
async function tuilePublique(env, id, s, url) {
  const dim = DIMS[url.searchParams.get("dim")], rx = Number(url.searchParams.get("rx")), rz = Number(url.searchParams.get("rz"));
  const demande = url.searchParams.get("h"), n = url.searchParams.get("n") || "";
  if ((s.jeu || "minecraft") !== "minecraft" || !dim || !Number.isInteger(rx) || !Number.isInteger(rz) || !/^[12]?$/.test(n)
    || (demande !== null && !/^[0-9a-f]{16}$/.test(demande))) return json({ erreur: "tuile" }, 400);
  const v = await etatDe(env, id);
  if (!v.generation) return json({ erreur: "absent" }, 404);
  const vue = n ? (await vuesDe(env, id, v.generation)).get(dim + "/" + n + "/" + rx + "/" + rz) : null;
  const h = n ? vue && vue.h : (await regionsDe(env, id, v.generation)).get(dim + "/" + rx + "/" + rz);
  if (!h) return json({ erreur: "absent" }, 404);
  const exacte = demande === null || h.startsWith(demande);
  const rendre = (corps) => new Response(corps, { headers: { "content-type": "image/png", "cache-control": exacte ? "public, max-age=604800, immutable" : "no-store" } });
  const lire = () => n ? lireVue(env, id, n, vue) : env.SEAU.get(cleTuile(id, dim, h));
  const deja = await lire();
  if (deja) return rendre(deja.body);
  // Peu de rendus à la fois : une carte en demande des dizaines d'un coup, et ensemble ils dépassaient la
  // mémoire du Worker (la carte restait noire). Pas de promesse partagée entre requêtes ; une tuile rendue
  // pendant l'attente est reprise telle quelle.
  const tour = await attendreTourDeRendu();
  try {
    const rendue = await lire();
    if (rendue) return rendre(rendue.body);
    const image = n ? await dessinerVue(env, id, n, vue, v.generation, { limite: Date.now() + PREPARATION_MS }) : await dessinerTuile(env, id, dim, h, v.generation, rx, rz);
    if (image) return rendre(image);
    // Une vue de tout un monde jamais dessiné ne tient pas dans une requête : ce qui est fait est gardé, la
    // page redemande.
    return n ? json({ erreur: "attendre" }, 503) : json({ erreur: "absent" }, 404);
  } finally {
    rendusActifs.delete(tour);
  }
}
const cleTuile = (id, dim, h) => id + "/tuiles/v2/" + dim + "/" + h + ".png";
// Dessine la tuile d'une région et la range dans R2 (null : fichier de la région introuvable).
async function dessinerTuile(env, id, dim, h, generation, rx, rz) {
  const o = await octetsDuMonde(env, id, h);
  if (!o) return null;
  const filtre = dim === "overworld" ? await filtrePregen(env, id, generation, rx, rz) : null;
  const image = await imageCarte("dessiner", [filtre || new Uint8Array(1024), o], dim === "the_nether" ? 1 : 0);
  await env.SEAU.put(cleTuile(id, dim, h), image, { httpMetadata: { contentType: "image/png" } });
  return image;
}

// Une vue garde toujours la même clé, remplacée quand une de ses régions change ; son empreinte est à côté.
const cleVue = (id, n, v) => id + "/tuiles/vues/" + v.dim + "/" + n + "/" + v.x + "." + v.z + ".png";
const vueAJour = (o, vue) => !!o && (o.customMetadata || {}).h === vue.h;
async function lireVue(env, id, n, vue) {
  const o = await env.SEAU.get(cleVue(id, n, vue));
  return vueAJour(o, vue) ? o : null;
}
// Assemble une vue, en dessinant ce qui lui manque. null : pas fini à l'heure « suivi.limite ». suivi.faites compte les
// tuiles dessinées.
async function dessinerVue(env, id, n, vue, generation, suivi) {
  const morceaux = [];
  for (const m of vue.membres) {
    const range = n === "2" ? await lireVue(env, id, "1", m) : await env.SEAU.get(cleTuile(id, m.dim, m.h));
    let image = range && new Uint8Array(await range.arrayBuffer());
    if (!image) {
      if (Date.now() > suivi.limite) return null;
      image = n === "2" ? await dessinerVue(env, id, "1", m, generation, suivi) : await dessinerTuile(env, id, m.dim, m.h, generation, m.x, m.z);
      if (!image && n === "2") return null;
      if (!image) {
        // Fichier introuvable : la vue se fait sans cette région. Simple coupure de lecture : à redemander.
        if (await env.SEAU.head(id + "/objets/" + m.h)) return null;
        continue;
      }
      if (n === "1") suivi.faites = (suivi.faites || 0) + 1;
    }
    const tete = new Uint8Array([m.x & 3, m.z & 3, 0, 0, 0, 0]);
    new DataView(tete.buffer).setUint32(2, image.length);
    morceaux.push(tete, image);
  }
  const image = await imageCarte("assembler", morceaux);
  await env.SEAU.put(cleVue(id, n, vue), image, { httpMetadata: { contentType: "image/png" }, customMetadata: { h: vue.h } });
  return image;
}

// Tuiles dessinées d'avance (/tuiles/preparer) : l'appli donne les régions qu'elle vient d'envoyer. Quelques
// secondes par appel, une tuile à la fois, puis les vues de loin où elles sont ; l'appli renvoie ce qui reste.
const PREPARATION_MS = 8000, PREPARATION_MAX = 64;
async function routePreparer(req, env, salon) {
  const corps = await req.json().catch(() => ({}));
  const chemins = Array.isArray(corps && corps.chemins) ? corps.chemins.filter((c) => typeof c === "string" && c.length < 200).slice(0, PREPARATION_MAX) : [];
  return json(await preparerTuiles(env, salon, chemins));
}
async function preparerTuiles(env, id, chemins) {
  const v = await etatDe(env, id);
  if (!v.generation) return { ok: true, faites: 0, restants: [] };
  const regions = await regionsDe(env, id, v.generation), dessinees = [];
  const limite = Date.now() + PREPARATION_MS, restants = [];
  let faites = 0;
  for (const chemin of chemins) {
    if (Date.now() > limite) { restants.push(chemin); continue; }
    const x = REGEX_REGION.exec(chemin), dim = x && dimDuChemin(x);
    const rx = x && Number(x[3]), rz = x && Number(x[4]), h = dim && regions.get(dim + "/" + rx + "/" + rz);
    if (!h) continue;
    const cle = cleTuile(id, dim, h);
    dessinees.push({ chemin, dim, rx, rz });
    if (await env.SEAU.head(cle)) continue;
    const tour = await attendreTourDeRendu();
    try {
      if (!(await env.SEAU.head(cle)) && await dessinerTuile(env, id, dim, h, v.generation, rx, rz)) faites++;
    } finally {
      rendusActifs.delete(tour);
    }
  }
  if (!restants.length) {
    const vues = await vuesDe(env, id, v.generation), vuesFaites = new Set(), suivi = { limite, faites: 0 };
    for (const { chemin, dim, rx, rz } of dessinees) for (const [n, d] of [["1", 2], ["2", 4]]) {
      const cle = dim + "/" + n + "/" + (rx >> d) + "/" + (rz >> d), vue = vues.get(cle);
      if (!vue || vuesFaites.has(cle)) continue;
      vuesFaites.add(cle);
      const tour = await attendreTourDeRendu();
      try {
        if (!vueAJour(await env.SEAU.head(cleVue(id, n, vue)), vue) && !(await dessinerVue(env, id, n, vue, v.generation, suivi)) && !restants.includes(chemin)) restants.push(chemin);
      } finally {
        rendusActifs.delete(tour);
      }
    }
    faites += suivi.faites;   // l'appli continue tant qu'il en vient
  }
  return { ok: true, faites, restants };
}
// Une requête coupée (visiteur parti) ne rend jamais sa place : passé RENDU_PERDU ms, elle compte
// pour libre. L'attente se fait par minuterie, sans dépendre d'une autre requête.
const RENDUS_MAX = 2, RENDU_PERDU = 30000, ATTENTE_RENDU = 60000;
const rendusActifs = new Set();
async function attendreTourDeRendu() {
  const limite = Date.now() + ATTENTE_RENDU;
  for (;;) {
    const maintenant = Date.now();
    for (const t of rendusActifs) if (maintenant - t.debut > RENDU_PERDU) rendusActifs.delete(t);
    if (rendusActifs.size < RENDUS_MAX || maintenant > limite) {
      const t = { debut: maintenant };
      rendusActifs.add(t);
      return t;
    }
    await new Promise((r) => setTimeout(r, 150));
  }
}

// Repères notés à la main (maison, hub du Nether…) : <id>/reperes.json, lus par tous, changés
// par ceux qui ont le code du serveur (route /reperes).
const TYPES_REPERE = ["maison", "base", "portail", "hub", "ferme", "mine", "village", "autre"];
const listeReperes = (r) => (Array.isArray(r && r.reperes) ? r.reperes : []);
async function lireReperes(env, id) {
  return listeReperes(await lireJson(env.SEAU, id + "/reperes.json").catch(() => null));
}
// À chaque changement, la version d'avant part dans <id>/reperes-historique/<date>.json : un repère effacé par erreur
// se retrouve. Restent les REPERES_HISTORIQUE dernières, et la dernière de chacun des REPERES_JOURS derniers jours.
const REPERES_HISTORIQUE = 200, REPERES_JOURS = 30;
async function garderReperes(env, id, texte) {
  const prefixe = id + "/reperes-historique/";
  await env.SEAU.put(prefixe + Date.now() + ".json", texte, { httpMetadata: { contentType: "application/json" } });
  const cles = (await listerTout(env.SEAU, prefixe)).map((o) => o.key).sort();
  const jourDe = (k) => Math.floor(parseInt(k.slice(prefixe.length)) / 86400000), depuis = Math.floor(Date.now() / 86400000) - REPERES_JOURS;
  const vieilles = cles.filter((k, i) => i < cles.length - REPERES_HISTORIQUE && (jourDe(k) < depuis || jourDe(cles[i + 1]) === jourDe(k)));
  for (const k of vieilles) await env.SEAU.delete(k);
}
function repereValide(r) {
  if (!r || typeof r !== "object") return null;
  const nom = texteCourt(r.nom, 40);
  const coord = (v) => (Number.isFinite(Number(v)) && Math.abs(Number(v)) <= 30000000 ? Math.round(Number(v)) : null);
  const x = coord(r.x), y = r.y === "" || r.y == null ? null : coord(r.y), z = coord(r.z);
  const dim = DIMS[r.dim] || null;
  if (!nom || x == null || z == null || !dim) return null;
  return { nom, type: TYPES_REPERE.includes(r.type) ? r.type : "autre", dim, x, y, z, note: texteCourt(r.note || "", 120) || undefined };
}
async function routeReperes(req, env, salon, registre) {
  const s = registre.serveurs[salon];
  if (!s || (s.jeu || "minecraft") !== "minecraft") return json({ erreur: "absent" }, 404);
  if (req.method === "GET") return json({ id: salon, reperes: await lireReperes(env, salon) });
  if (req.method !== "POST") return json({ erreur: "methode" }, 405);
  const corps = await req.json().catch(() => ({}));
  // La page dit de quel serveur elle parle : un code d'un autre serveur ne change rien ici.
  if (corps.id !== salon) return json({ ok: false, erreur: "code" }, 403);
  if (corps.action === "verifier") return json({ ok: true, id: salon });
  // Deux changements en même temps : celui qui arrive second repart de la liste du premier.
  for (let essai = 0; essai < 5; essai++) {
    const objet = await env.SEAU.get(salon + "/reperes.json"), texte = objet ? await objet.text() : null;
    let lus = null;
    try { lus = texte && JSON.parse(texte); } catch (e) {}
    const reperes = listeReperes(lus), erreur = changerReperes(reperes, corps);
    if (erreur === "pareil") return json({ ok: true, reperes });
    if (erreur) return json({ ok: false, erreur }, erreur === "absent" ? 404 : 400);
    const si = !objet ? { onlyIf: SI_ABSENT() } : objet.etag ? { onlyIf: { etagMatches: objet.etag } } : {};
    if (await env.SEAU.put(salon + "/reperes.json", JSON.stringify({ reperes }), { httpMetadata: { contentType: "application/json" }, ...si }) === null) continue;
    if (texte) await garderReperes(env, salon, texte);
    return json({ ok: true, reperes });
  }
  return json({ ok: false, erreur: "occupe" }, 409);
}
// Applique le changement demandé à cette liste. Rend ce qui l'empêche, « pareil » s'il ne change rien.
function changerReperes(reperes, { action, repere, par }) {
  const qui = texteCourt(par, 40), i = reperes.findIndex((x) => x.id === (repere && repere.id));
  if (action === "supprimer") {
    if (i < 0) return "absent";
    reperes.splice(i, 1);
    return null;
  }
  if (action !== "ajouter" && action !== "modifier") return "action";
  const r = repereValide(repere);
  if (!r) return "repere";
  if (action === "ajouter") {
    if (reperes.length >= 200) return "trop";
    reperes.push({ id: crypto.randomUUID().slice(0, 8), ...r, par: qui || undefined, quand: Date.now() });
    return null;
  }
  if (i < 0) return "absent";
  if (Object.entries(r).every(([k, v]) => reperes[i][k] === v)) return "pareil";
  reperes[i] = { ...reperes[i], ...r, par: qui || reperes[i].par, quand: Date.now() };
  return null;
}

// La fiche d'un joueur Minecraft (playerdata/<uuid>.dat). Le coffre de l'Ender reste privé : « EnderItems »
// n'est jamais renvoyé.
async function fichePublique(env, id, s, uuid) {
  const v = await etatDe(env, id);
  if ((s.jeu || "minecraft") !== "minecraft" || !v.generation) return null;
  return parGeneration("joueur", id, v.generation + "/" + uuid, async () => {
    const absente = { douteux: true, valeur: null };   // pas gardée : le joueur peut arriver
    const m = await manifestePublic(env, id, v.generation);
    const fichiers = (m && m.fichiers) || {};
    const chemin = Object.keys(fichiers).find((c) => new RegExp("^[^/]+/(?:players/data|playerdata)/" + uuid + "\\.dat$", "i").test(c));
    if (!chemin) return absente;
    const brut = await octetsDuMonde(env, id, fichiers[chemin].h);
    if (!brut) return absente;
    const n = lireNbt(await gunzip(brut)) || {};
    const inventaire = [], equipement = {};
    for (const p of Array.isArray(n.Inventory) ? n.Inventory : []) {
      const o = objetPublic(p), slot = p && Number.isFinite(p.Slot) ? p.Slot : -1;
      if (!o) continue;
      const ancien = { 100: "feet", 101: "legs", 102: "chest", 103: "head", [-106]: "offhand" }[slot];
      if (ancien) equipement[ancien] = o;
      else if (slot >= 0 && slot < 36) inventaire.push({ slot, ...o });
    }
    for (const [k, p] of Object.entries(n.equipment && typeof n.equipment === "object" ? n.equipment : {})) {
      const o = objetPublic(p);
      if (o && ["head", "chest", "legs", "feet", "offhand"].includes(k)) equipement[k] = o;
    }
    let vieMax = 20;
    for (const a of Array.isArray(n.attributes) ? n.attributes : []) if (/max_health$/.test(a.id || a.Name || "")) vieMax = Number.isFinite(a.base) ? a.base : Number.isFinite(a.Base) ? a.Base : 20;
    const pos = Array.isArray(n.Pos) ? n.Pos.map((x) => Math.floor(x)) : null;
    return {
      uuid, generation: v.generation,
      vie: Number.isFinite(n.Health) ? Math.round(n.Health * 10) / 10 : 20, vieMax,
      faim: Number.isFinite(n.foodLevel) ? n.foodLevel : 20,
      niveau: Number.isFinite(n.XpLevel) ? n.XpLevel : 0, xp: Number.isFinite(n.XpP) ? n.XpP : 0,
      mode: Number.isFinite(n.playerGameType) ? n.playerGameType : 0,
      selection: Number.isFinite(n.SelectedItemSlot) ? n.SelectedItemSlot : 0,
      dimension: court(n.Dimension) || "overworld", pos,
      inventaire, equipement,
    };
  });
}

// Les UUID bannis du serveur (banned-players.json de la génération courante), en cache par génération.
async function bannisPublics(env, id, s) {
  if ((s.jeu || "minecraft") !== "minecraft") return [];
  const v = await etatDe(env, id);
  if (!v.generation) return [];
  return parGeneration("bannis", id, v.generation, async () => {
    const m = await manifestePublic(env, id, v.generation);
    const f = m && m.fichiers && m.fichiers["banned-players.json"];
    const [liste] = await tirerDesFichiers("bannis", id, f ? [f] : [], async (h) => {
      const l = await jsonDuMonde(env, id, h).catch(() => null);
      return Array.isArray(l) ? l.filter((b) => b && typeof b.uuid === "string").map((b) => b.uuid.toLowerCase()) : undefined;
    });
    return !m || (f && !liste) ? { douteux: true, valeur: [] } : liste || [];
  });
}

// Pseudos (en minuscules) des joueurs cachés d'un serveur Minecraft : là où la page nomme quelqu'un sans son UUID.
const masquesDe = (s) => (Array.isArray(s.joueursMasques) ? s.joueursMasques : []).map((u) => String(u).toLowerCase());
async function nomsCaches(env, id, s, generation) {
  const uuids = masquesDe(s);
  if (!uuids.length || !generation || (s.jeu || "minecraft") !== "minecraft") return new Set();
  return new Set(await parGeneration("noms-caches/" + createHash("sha256").update(uuids.join()).digest("hex").slice(0, 16), id, generation, async () => {
    const m = await manifestePublic(env, id, generation), f = m && m.fichiers && m.fichiers["usercache.json"];
    const liste = f ? await jsonDuMonde(env, id, f.h) : null;
    if (!m || (f && !Array.isArray(liste))) return { douteux: true, valeur: [] };
    return (liste || []).filter((e) => e && typeof e.name === "string" && uuids.includes(String(e.uuid).toLowerCase())).map((e) => e.name.toLowerCase());
  }).catch(() => []));
}
const sansCaches = (noms, tus) => noms.filter((n) => !tus.has(String(n).toLowerCase()));

async function routesPubliques(req, env, url) {
  if (req.method !== "GET") return json({ erreur: "methode" }, 405);
  const registre = await lireRegistre(env), etat = url.pathname === "/public/serveur";
  const id = etat ? serveurDeLaPage(registre, url.searchParams.get("id")) : url.searchParams.get("id");
  const s = serveurPublic(registre, id);
  if (!s) return json({ erreur: "absent" }, 404);
  if (etat) return json({ ...(await vuePublique(env, id, s)), adresse: pageDuServeur(registre, id) });
  if (url.pathname === "/public/icone") return iconePublique(env, id, s);
  if (url.pathname === "/public/pack") {
    const p = await env.COORD.get(env.COORD.idFromName(id)).fetch(new Request("https://coordinateur/pack", { headers: { "x-salon": id } })).then((r) => r.json());
    return (p.pack && p.pack.length) || p.modpack ? json({ nom: s.nom, ...p }) : json({ erreur: "absent" }, 404);
  }
  // joueursMasques (registre, par serveur) : UUID cachés de la vue publique (comptes en double de
  // l'admin…), plus les bannis du serveur (banned-players.json). Leurs fichiers restent dans le monde.
  const masques = new Set(masquesDe(s));
  if (url.pathname !== "/public/tuile") for (const u of await bannisPublics(env, id, s)) masques.add(u);
  if (url.pathname === "/public/progres") return json(await progresPublics(env, id, s, masques));
  if (url.pathname === "/public/morts") return json(await mortsPubliques(env, id, s, masques));
  if (url.pathname === "/public/semaine") return json(await semainePublique(env, id, s, masques));
  if (url.pathname === "/public/recap") {
    const r = await recapPublic(env, id, s, masques, url.searchParams.get("mois"));
    return r ? json(r) : json({ erreur: "absent" }, 404);
  }
  if (url.pathname === "/public/tuile") return tuilePublique(env, id, s, url);
  if (url.pathname === "/public/carte") {
    const c = await cartePublique(env, id, s, masques);
    return c ? json(c) : json({ erreur: "absent" }, 404);
  }
  if (url.pathname === "/public/joueurs") {
    const { fiches, palsDe, ...r } = await joueursPublics(env, id, s);
    if (masques.size && r.pvp) {
      r.pvp = { ...r.pvp, combats: r.pvp.combats.filter((c) => !c.e.flat().some((x) => masques.has(x.u))) };
      r.joueurs = r.joueurs.map((j) => ({ ...j, faces: Object.fromEntries(Object.entries(j.faces).filter(([u]) => !masques.has(u))) }));
    }
    const cache = (uid) => masques.has(String(uid || "").toLowerCase());
    if (masques.size && r.guildes) r.guildes = r.guildes.map((g) => ({ ...g, admin: cache(g.admin) ? null : g.admin, membres: g.membres.filter((u) => !cache(u)) }));
    if (masques.size && r.pals && r.pals.meilleurs) r.pals = { ...r.pals, meilleurs: r.pals.meilleurs.filter((p) => !cache(p.proprio)) };
    return json(masques.size && Array.isArray(r.joueurs) ? { ...r, joueurs: r.joueurs.filter((j) => !cache(j.uuid || j.uid)) } : r);
  }
  // Palworld : la fiche d'un joueur (UID du jeu, 32 chiffres hexadécimaux), lue avec les autres.
  if (url.pathname === "/public/joueur" && s.jeu === "palworld") {
    const uid = (url.searchParams.get("uuid") || "").toUpperCase();
    if (!/^[0-9A-F]{32}$/.test(uid)) return json({ erreur: "uuid" }, 400);
    if (masques.has(uid.toLowerCase())) return json({ erreur: "absent" }, 404);
    const r = await joueursPublics(env, id, s);
    const f = r.fiches && Object.prototype.hasOwnProperty.call(r.fiches, uid) ? r.fiches[uid] : null;
    return f ? json({ ...f, generation: r.generation }) : json({ erreur: "absent" }, 404);
  }
  // Palworld : les pals d'un joueur d'une espèce (alphas compris), pour le Paldex de sa fiche.
  if (url.pathname === "/public/pals" && s.jeu === "palworld") {
    const uid = (url.searchParams.get("uuid") || "").toUpperCase(), espece = url.searchParams.get("espece") || "";
    if (!/^[0-9A-F]{32}$/.test(uid) || !/^[A-Za-z][A-Za-z0-9_]{0,60}$/.test(espece)) return json({ erreur: "parametres" }, 400);
    if (masques.has(uid.toLowerCase())) return json({ erreur: "absent" }, 404);
    const r = await joueursPublics(env, id, s);
    const tous = r.palsDe && Object.prototype.hasOwnProperty.call(r.palsDe, uid) ? r.palsDe[uid] : null;
    if (!tous) return json({ erreur: "absent" }, 404);
    const cible = especeDe(espece).toLowerCase();
    return json({ espece, generation: r.generation, pals: tous.filter((p) => especeDe(p.espece).toLowerCase() === cible).slice(0, 300) });
  }
  if (url.pathname === "/public/joueur") {
    const uuid = (url.searchParams.get("uuid") || "").toLowerCase();
    if (!UUID_MC.test(uuid)) return json({ erreur: "uuid" }, 400);
    if (masques.has(uuid)) return json({ erreur: "absent" }, 404);
    // L'inventaire envoyé par le plugin (la page le prend s'il est plus récent que la sauvegarde du monde).
    const d = await inventaireDirect(env, id, uuid);
    const direct = d ? { quand: d.quand, inventaire: d.inventaire, equipement: d.equipement } : undefined;
    const fiche = await fichePublique(env, id, s, uuid);
    return fiche ? json({ ...fiche, direct }) : json({ erreur: "absent" }, 404);
  }
  return json({ erreur: "route" }, 404);
}

// Fichiers par contenu (/objet/<sha256>) ; null : ce n'est pas une de ces routes.
async function routeObjet(req, env, url, salon, admin) {
  // Région envoyée par différence (voir routeDifference) : jamais pour l'appli elle-même.
  const md = url.pathname.match(/^\/objet\/([0-9a-f]{64})\/(difference|troncons)$/);
  if (md) {
    if (salon === "appli") return json({ erreur: "salon" }, 400);
    const troncons = md[2] === "troncons";
    if (troncons && req.method === "GET") return routeDifferenceRecue(req, env, salon, md[1]);
    if (req.method !== "PUT" && (troncons || req.method !== "POST")) return json({ erreur: "methode" }, 405);
    return routeDifference(req, env, salon, md[1], troncons);
  }

  // Fichiers par contenu : directement entre l'appli et R2.
  const m = url.pathname.match(/^\/objet\/([0-9a-f]{64})$/);
  if (m) {
    const cle = salon + "/objets/" + m[1];
    if (req.method === "GET") {
      const o = await env.SEAU.get(cle);
      if (!o) return json({ erreur: "absent" }, 404);
      return new Response(o.body, { headers: { "content-length": String(o.size), "content-type": "application/gzip" } });
    }
    if (req.method === "PUT") {
      if (salon === "appli" && !admin) return json({ erreur: "admin" }, 403);
      const sha = (req.headers.get("x-sha256-gz") || "").toLowerCase();
      if (!/^[0-9a-f]{64}$/.test(sha)) return json({ erreur: "x-sha256-gz" }, 400);
      // Rangé par son contenu, un objet ne change plus : toutes les générations gardées le partagent.
      if (await env.SEAU.head(cle)) {
        if (req.body) await req.body.pipeTo(new WritableStream());
        return json({ ok: true, deja: true });
      }
      // Fichier vide : d'anciennes applis envoient 0 octet au lieu d'un gzip (défaut de GZipStream). On range
      // le gzip vide.
      if (m[1] === SHA_VIDE) {
        if (req.body) await req.body.pipeTo(new WritableStream());
        await env.SEAU.put(cle, GZIP_VIDE);
        return json({ ok: true });
      }
      // R2 refuse l'objet si les octets reçus ne correspondent pas au sha256 annoncé.
      try {
        await env.SEAU.put(cle, req.body, { sha256: sha });
      } catch (e) {
        return json({ erreur: "integrite", detail: String(e && e.message || e) }, 422);
      }
      if (!(await contenuConforme(env.SEAU, cle, m[1]))) {
        await env.SEAU.delete(cle);
        return json({ erreur: "contenu" }, 422);
      }
      return json({ ok: true });
    }
    return json({ erreur: "methode" }, 405);
  }
  return null;
}

// ------------------------------------------------------------------ requêtes

export default {
  fetch(req, env) { return direPerdu(this.traiter(req, env)); },
  async traiter(req, env) {
    lireReglages(env);
    const url = new URL(req.url);
    // Sans clé (voir en tête) : jamais transmis tel quel au Coordinateur.
    const sansCle = url.pathname.startsWith("/public/");
    // Routes sans clé appelées en direct (workers.dev) : limite d'appels par IP. Le site passe par
    // sa liaison de service (sans CF-Connecting-IP) et a déjà sa propre limite.
    if (sansCle && env.LIMITE_PUBLIC) {
      const ip = req.headers.get("cf-connecting-ip");
      if (ip) {
        const { success } = await env.LIMITE_PUBLIC.limit({ key: ip });
        if (!success) return json({ erreur: "trop" }, 429);
      }
    }
    if (sansCle) {
      // L'état du serveur, demandé toutes les 15 s, ne calcule rien. Un serveur inconnu ne réveille rien.
      const id = url.searchParams.get("id");
      return env.CALCUL_A_PART && url.pathname !== "/public/serveur" && serveurPublic(await lireRegistre(env), id)
        ? calculer(env, "page", id, req) : routesPubliques(req, env, url);
    }
    if (url.pathname.startsWith("/site/")) return routesSite(req, env, url);
    // Chemins internes d'un compte (canal.js) : jamais de l'extérieur.
    if (url.pathname.startsWith("/compte/")) return json({ erreur: "route" }, 404);
    const cleAdmin = await estAdmin(req, env), admin = !!cleAdmin;
    if (admin) await voirAdmin(req, env, cleAdmin);
    const code = req.headers.get("x-code");
    const demande = nomSalon(req);
    // Ancienne clé partagée (avant les codes) : seulement les salons qui existaient alors, et la
    // lecture de l'appli (mise à jour, puis /migration qui donne le code de son serveur). Les
    // serveurs créés depuis n'ont jamais eu besoin d'elle.
    const ancienneCle = !admin && !code && ANCIENS_SALONS.includes(demande) && await cleEgale(req.headers.get("x-cle"), env.CLE);

    // Avant toute lecture du registre : il n'y en a plus.
    if (admin && url.pathname === "/admin/registre/refaire" && req.method === "POST") return refaireRegistre(env, (await req.json().catch(() => null)) || {});

    // Qui parle, et à quel salon il a droit.
    let salon, registre = await lireRegistre(env);
    if (code) {
      let id = serveurDuCode(registre, code);
      // Code tout juste créé ou changé par l'admin : le cache de cette instance est peut-être ancien.
      // Un code déjà connu comme supprimé n'oblige pas à relire (les anciennes applis le sondent sans fin).
      if (!id && !serveurDuCode(registre, code, true)) id = serveurDuCode((registre = await lireRegistre(env, true)), code);
      const parti = id ? null : serveurDuCode(registre, code, true);
      // Serveur supprimé par l'admin : l'appli le retire de sa liste (les anciennes y voient un code
      // refusé). Il garde la lecture de l'appli, pour que les anciennes se mettent quand même à jour.
      if (parti && demande !== "appli") return json({ erreur: "supprime", id: parti, nom: registre.supprimes[parti].nom }, 401);
      // Un code n'existe pas sans registre : même vide, ce cloud n'est pas neuf.
      if (!id && !parti && registresNeufs.has(registre)) throw new RegistreAbsent();
      if (!id && !parti) return json({ erreur: "code" }, 401);
      salon = demande === "appli" ? "appli" : id;
    } else if (admin || ancienneCle) {
      const parti = ancienneCle && (registre.supprimes || {})[demande];
      if (parti) return json({ erreur: "supprime", id: demande, nom: parti.nom }, 401);
      if (ancienneCle && (registre.serveurs[demande] || {}).codeChange) return json({ erreur: "cle" }, 401);
      salon = demande;
    } else {
      return json({ erreur: "cle" }, 401);
    }
    if (salon === "registre") return json({ erreur: "salon" }, 400);

    if (url.pathname === "/admin/cles" && req.method === "GET") return admin ? json({ admins: await adminsConnus(env, cleAdmin) }) : json({ erreur: "admin" }, 403);
    if (url.pathname.startsWith("/admin/")) return admin ? routesAdmin(req, env, url).catch(refusConflit) : json({ erreur: "admin" }, 403);

    // Le lien permanent d'un PC, pour être piloté depuis le site (canal.js) : avec un vrai code, ou la clé d'admin (pas encore de serveur).
    if (url.pathname === "/canal") return admin || (code && salon !== "appli") ? canalPc(req, env) : json({ erreur: "code" }, 401);

    // Le serveur de ce code : nom, adresses, ports.
    if (url.pathname === "/serveur") {
      // Palworld : le mot de passe du jeu en vient, juste avant le lancement.
      if (code && (registre.serveurs[salon] || {}).jeu === "palworld") {
        registre = await lireRegistre(env, true);
        if (serveurDuCode(registre, code) !== salon) return json({ erreur: "code" }, 401);
      }
      const s = registre.serveurs[salon];
      return s ? json(await vueServeurEnJeu(env, salon, s, registre)) : json({ erreur: "absent" }, 404);
    }

    if (url.pathname === "/bedrock" && req.method === "POST") return routeBedrock(req, env, salon, admin);
    if (url.pathname === "/retours" && req.method === "POST") return routeRetours(req, env, salon, admin);

    // Une appli d'avant les codes d'accès récupère le code de son salon pour s'en servir ensuite.
    if (url.pathname === "/migration") {
      if (!ancienneCle) return json({ erreur: "cle" }, 401);
      const s = registre.serveurs[salon];
      return s ? json({ ok: true, ...vueServeur(salon, s, registre), code: s.code }) : json({ erreur: "absent" }, 404);
    }

    // Repères de la carte (page publique du serveur) : lus et changés avec le code du serveur.
    if (url.pathname === "/reperes") return salon === "appli" ? json({ erreur: "salon" }, 400) : routeReperes(req, env, salon, registre);

    // Inventaire d'un joueur envoyé par le plugin Cloudex (voir routeInventaire).
    if (url.pathname === "/inventaire") return salon === "appli" ? json({ erreur: "salon" }, 400) : routeInventaire(req, env, salon, registre);

    // Version publiée : lue avec le code du serveur, changée par l'admin (voir clePubliee).
    if (url.pathname === "/publiee") {
      if (req.method === "GET") return json((await lireJson(env.SEAU, clePubliee(salon))) || { version: 0, fichiers: {}, retires: [] });
      if (req.method !== "POST") return json({ erreur: "methode" }, 405);
      if (!admin) return json({ erreur: "admin" }, 403);
      const s = (await lireRegistre(env, true)).serveurs[salon];
      if (!s) return json({ erreur: "absent" }, 404);
      if ((s.jeu || "minecraft") !== "minecraft") return json({ erreur: "jeu" }, 400);
    }

    // Tuiles de la carte des régions qu'une appli vient de publier (voir preparerTuiles).
    if (url.pathname === "/tuiles/preparer" && req.method === "POST") {
      const s = registre.serveurs[salon];
      if (!s || (s.jeu || "minecraft") !== "minecraft") return json({ ok: true, faites: 0, restants: [] });
      return env.CALCUL_A_PART ? calculer(env, "page", salon, req) : routePreparer(req, env, salon);
    }

    // L'appli qui héberge : le DNS du serveur suit.
    if (url.pathname === "/dns" && req.method === "POST") {
      const corps = await req.json().catch(() => ({}));
      // Ce que l'hôte a lu chez Geyser ne se note que de qui peut héberger ; le reste ne change rien au registre.
      if (corps && ["bedrock", "bedrockIntegre", "console"].some((k) => corps[k] !== undefined) && !(await droitsDuServeur(env, salon, req.headers.get("x-compte"), admin)).heberger)
        corps.bedrock = corps.bedrockIntegre = corps.console = undefined;
      let bedrockNote = false;
      if (corps && corps.bedrock !== undefined) {
        const adr = adresseWarden(corps.bedrock);
        if (!adr) return json({ ok: false, erreur: "bedrock" }, 400);
        bedrockNote = await sansConflit(noterBedrock(env, salon, adr), false);
      }
      // Nouvelle adresse Bedrock : la synchro qui suit doit la mettre au registre tout de suite.
      if (corps && corps.bedrockIntegre === true && await sansConflit(noterBedrockIntegre(env, salon), false)) derniereSynchroDns.delete(salon);
      let consoleNote = false;
      if (corps && corps.console !== undefined) {
        const pseudo = pseudoXbox(corps.console);
        if (!pseudo) return json({ ok: false, erreur: "console" }, 400);
        consoleNote = await sansConflit(noterConsole(env, salon, pseudo), false);
      }
      const avant = derniereSynchroDns.get(salon);
      if (avant && Date.now() - avant.quand < 60000) return json({ ...avant.resultat, bedrockNote, consoleNote });
      let resultat;
      try { resultat = await synchroDns(env, salon); }
      catch (e) { resultat = { ok: false, erreur: "synchro", detail: String(e && e.message || e) }; }
      derniereSynchroDns.set(salon, { quand: Date.now(), resultat });
      return json({ ...resultat, bedrockNote, consoleNote });
    }

    // Fichiers par contenu, entiers ou par différence. Un fichier entier rendu ne calcule rien.
    if (url.pathname.startsWith("/objet/")) {
      const troncons = url.pathname.endsWith("/troncons"), calcul = req.method !== "GET" ? "envoi" : troncons ? "reception" : null;
      if (troncons && env.SANS_TRONCONS) {   // un secret les coupe chez tous, sans rien publier (LISEZ-MOI-admin.txt)
        if (req.body) await req.body.pipeTo(new WritableStream()).catch(() => {});
        return json({ erreur: "route" }, 404);   // comme un Worker d'avant : l'appli n'essaie plus jusqu'à sa fermeture
      }
      // Les tronçons sont toujours calculés à part : jusqu'à 2 s, que seul un Durable Object permet à toutes les offres.
      const r = (env.CALCUL_A_PART || troncons) && salon !== "appli" && calcul ? await calculer(env, calcul, salon, req) : await routeObjet(req, env, url, salon, admin);
      if (r) return r;
    }

    if (url.pathname === "/appli") {
      if (req.method === "GET") return json((await lireJson(env.SEAU, "appli/actuelle.json")) || { version: 0, fichiers: {} });
      if (req.method === "POST") {
        if (!admin) return json({ erreur: "admin" }, 403);
        const corps = await req.json();
        const fichiers = corps.fichiers || {};
        if (!manifesteValide(fichiers)) return json({ ok: false, erreur: "chemins" }, 400);
        const absents = await manquants(env.SEAU, "appli/objets/", [...hashesDe({ fichiers })]);
        if (absents.length) return json({ ok: false, manquants: absents }, 409);
        const actuelle = await lireJson(env.SEAU, "appli/actuelle.json");
        const version = ((actuelle && actuelle.version) || 0) + 1;
        const manifeste = { version, date: Date.now(), fichiers };
        const texte = JSON.stringify(manifeste);
        await env.SEAU.put("appli/versions/" + version + ".json", texte);
        await env.SEAU.put("appli/actuelle.json", texte);
        return json({ ok: true, version });
      }
      return json({ erreur: "methode" }, 405);
    }

    // Interne (synchroDns) : l'IP de l'hôte ne sort pas par cette route.
    if (url.pathname === "/direct/cible") return json({ erreur: "route" }, 404);
    // Réservé à cloudex-mcp, qui dit pour quel agent il parle.
    if (url.pathname === "/ia") return json({ erreur: "route" }, 404);
    // « appli » range les fichiers de l'appli, ce n'est pas un serveur.
    if (salon === "appli" && req.method !== "GET") return json({ erreur: "salon" }, 400);

    // Le Durable Object lit le salon dans X-Salon : on y met celui qu'on vient d'autoriser.
    const entetes = new Headers(req.headers);
    entetes.set("x-salon", salon);
    entetes.set("x-est-admin", admin ? "1" : "");
    entetes.set("x-fai", FAI[(req.cf || {}).asn] || "");
    entetes.set("x-site", registre.site || "");
    const stub = env.COORD.get(env.COORD.idFromName(salon));
    return stub.fetch(new Request(req, { headers: entetes }));
  },

  // Ménage quotidien : vieilles générations et objets plus référencés.
  async scheduled(evenement, env, ctx) {
    lireReglages(env);
    ctx.waitUntil(Promise.all([faireMenage(env), entretenirDns(env)].map((p) => direPerdu(p).then((r) => {
      if (r && r.status === 503) console.error("nuit : registre ou bucket effacé, rien n'est touché");
    }))));
  },
};

const faireMenage = (env) => env.CALCUL_A_PART ? calculer(env, "menage", "", new Request("https://coordinateur/menage")) : routeMenage(env);
// Registre effacé : lireRegistre lève une erreur avant que quoi que ce soit parte.
async function routeMenage(env) {
  await menage(env, await lireRegistre(env, true));
  return json({ ok: true });
}

// L'accès à un domaine Cloudflare s'éteint s'il ne sert pas : renouvelé même si personne n'héberge.
async function entretenirDns(env) {
  const domaines = Object.values((await lireRegistre(env)).domaines || {});
  for (const connexion of new Set(domaines.filter((d) => d.chez === "cloudflare").map((d) => d.connexion)))
    await appelDns(env, "jeton", { connexion, age: 5 * 86400000 }).catch(() => {});
}

// Une liste d'objets de R2 en une ligne (clés et dates de dépôt) : pour voir si elle a changé.
const signature = (objets) => objets.map((o) => o.key + "@" + o.uploaded.getTime()).sort().join(" ");

// garderJours : le choix d'avant, le même pour tous les serveurs.
const retoursDe = (registre, s) => RETOURS.includes(s.retours) ? s.retours
  : registre.garderJours > 0 ? RETOURS.find((n) => n >= registre.garderJours && n > 1) || Math.max(...RETOURS) : RETOURS_OFFICE;

// Compte aussi la place de chaque serveur (PLACE) : « monde », le monde actuel ; « versions », { retours: octets } pour
// chaque choix jusqu'à l'actuel ; « attente », ce qui n'est plus cité mais pas encore effacé.
async function menage(env, registre) {
  const seau = env.SEAU, place = {};
  const racines = await seau.list({ delimiter: "/" });
  const maintenant = Date.now();
  let rate = null;
  for (const prefixe of racines.delimitedPrefixes || []) {
    const salon = prefixe.replace(/\/$/, "");
    if (salon === "registre") continue;
    const retours = retoursDe(registre, registre.serveurs[salon] || (registre.supprimes || {})[salon] || {});
    // Offre gratuite : une requête par serveur, chacune avec ses propres limites.
    const compte = env.CALCUL_A_PART
      ? await calculer(env, "menage", salon, new Request("https://coordinateur/menage?" + new URLSearchParams({ dossier: salon, retours })))
        .then((r) => { if (!r.ok) throw new Error("ménage de " + salon + " : " + r.status); return r.json(); }).catch((e) => { rate = e; return null; })   // les autres serveurs quand même
      : await menageServeur(env, salon, retours);
    if (compte) place[salon] = compte;
  }
  delete place.appli;
  // Un serveur sauté (illisible aujourd'hui) garde son dernier compte.
  const avant = (await lireJson(seau, PLACE)) || {};
  await seau.put(PLACE, JSON.stringify({ date: maintenant, serveurs: { ...(avant.serveurs || {}), ...place } }));
  if (rate) throw rate;
}

// Le ménage d'un serveur (ou de l'appli) : la place qu'il prend, null si rien n'a pu être lu. enPartie : entre deux
// envois du monde, sans les tuiles de la carte.
async function menageServeur(env, salon, retours, enPartie) {
  const seau = env.SEAU, paliers = RETOURS.filter((n) => n <= retours), maintenant = Date.now();
  // Objets cités par une génération qui part : déjà publiés, ils n'attendent pas un jour comme un envoi en cours.
  const laches = new Set();
  let gardes = [], palierDe = () => -1, toutLu = true;   // -1 : dans le monde actuel
  // Avant le repère : comparer prend des minutes, et une génération publiée entre-temps ferait refuser l'effacement.
  let blocs = Infinity;
  if (salon !== "appli") try {
    const registre = await lireRegistre(env), s = registre.serveurs[salon] || (registre.supprimes || {})[salon];
    if (s && (s.jeu || "minecraft") === "minecraft") blocs = await releverBlocs(env, salon);
  } catch (e) { return null; }
  // Repère pris avant de lire les générations. Si la génération courante ou la date des personnages (serveurs
  // d'un jeu retiré) a bougé quand vient l'effacement, le Coordinateur le refuse. Illisible : on ne touche à
  // rien de ce serveur.
  let stub = null, repere = null, personnages = [];
  if (salon !== "appli") {
    try {
      stub = env.COORD.get(env.COORD.idFromName(salon));
      const r = await stub.fetch(new Request("https://coordinateur/personnages", { headers: { "x-salon": salon } }));
      if (!r.ok) return null;
      const j = await r.json();
      if (!Number.isInteger(j.generation)) return null;
      personnages = j.personnages || [];
      repere = { generation: j.generation, majPersonnages: j.majPersonnages || 0 };
    } catch (e) {
      return null;
    }
  }
  let versionsVues = null;
  if (salon === "appli") {
    const liste = await listerTout(seau, "appli/versions/");
    const versions = liste
      .map((o) => ({ cle: o.key, n: parseInt(o.key.split("/").pop()) }))
      .filter((v) => v.n > 0).sort((a, b) => b.n - a.n);
    gardes = versions.slice(0, GARDER_APPLI);
    const parties = new Set(versions.slice(GARDER_APPLI).map((v) => v.cle));
    for (const cle of parties) await seau.delete(cle);
    versionsVues = signature(liste.filter((o) => !parties.has(o.key)));
    gardes = gardes.map((v) => v.cle).concat("appli/actuelle.json");
  } else {
    // Les morts et les compteurs de ces générations d'abord : ils ne se retrouvent plus une fois effacées. S'il reste des
    // morts à lire, rien ne part cette nuit ; un jour pas encore relevé garde sa génération.
    let releve = 0;
    try {
      const registre = await lireRegistre(env), s = registre.serveurs[salon] || (registre.supprimes || {})[salon], jeu = s && (s.jeu || "minecraft");
      if (jeu === "minecraft") toutLu = await rattraperMorts(env, salon);
      releve = jeu === "minecraft" || jeu === "palworld" ? await rattraperReleves(env, salon, jeu).catch((e) => { console.error("ménage de " + salon + " : compteurs pas lus", e && e.message); return 0; }) : Infinity;
    } catch (e) {
      toutLu = false;
      console.error("ménage de " + salon + " : morts pas lues, rien n'est effacé", e && e.message);
    }
    const gens = (await listerTout(seau, salon + "/mondes/", { include: ["customMetadata"] }))
      .map((o) => ({ cle: o.key, n: parseInt(o.key.split("/").pop()), date: o.uploaded.getTime(), retour: estRetour(o) }))
      .filter((g) => g.n > 0).sort((a, b) => b.n - a.n);
    const garder = generationsAGarder(gens, maintenant, retours);
    for (const g of aRelever([...gens].reverse(), maintenant)) if (g.n > Math.min(releve, blocs)) garder.add(g.n);
    if (gens.some((g) => g.n === blocs)) garder.add(blocs);
    const partent = gens.filter((g) => !garder.has(g.n) && toutLu);
    for (const g of partent.filter((g) => maintenant - g.date < 86400000)) for (const h of hashesDe(await lireJson(seau, g.cle))) laches.add(h);
    // Par lots : une génération toutes les 2 min de jeu, des centaines par jour.
    const parties = partent.map((g) => g.cle);
    for (let i = 0; i < parties.length; i += 1000) await seau.delete(parties.slice(i, i + 1000));
    gardes = gens.filter((g) => garder.has(g.n)).map((g) => g.cle).concat(clePubliee(salon));
    const parPalier = paliers.map((n) => generationsAGarder(gens, maintenant, n));
    palierDe = (cle) => {
      const i = gens.length && cle === gens[0].cle ? -1 : parPalier.findIndex((g) => g.has(parseInt(cle.split("/").pop())));
      return i < 0 && cle !== (gens[0] || {}).cle && cle !== clePubliee(salon) ? paliers.length : i;   // gardée jusqu'au prochain relevé seulement
    };
  }

  const references = new Map();   // objet cité → le plus petit palier qui le garde
  const cleCourante = repere && repere.generation ? salon + "/mondes/" + repere.generation + ".json" : null;
  let courant = null;
  for (const cle of gardes) {
    const palier = palierDe(cle), m = await lireJson(seau, cle);
    if (cle === cleCourante) courant = m;
    for (const h of hashesDe(m)) if (!(references.get(h) <= palier)) references.set(h, palier);
  }
  for (const p of personnages) references.set(p.h, -1);
  const objets = await listerTout(seau, salon + "/objets/");
  if (cleCourante && (courant || !(await seau.head(cleCourante)))) {
    let manques = 1;
    // Manifeste courant effacé : plus rien ne dit quels objets il citait, aucun ne part avant la réparation.
    if (!courant) toutLu = false;
    else {
      const la = new Set(objets.map((o) => o.key.split("/").pop())), fichiers = courant.fichiers || {};
      const absents = await manquants(seau, salon + "/objets/", [...hashesDe(courant)].filter((h) => !la.has(h)), 100);
      manques = compterFichiers(fichiers, new Set(absents));
    }
    await stub.fetch(new Request("https://coordinateur/admin/manques", { method: "POST", headers: { "x-salon": salon, "content-type": "application/json" },
      body: JSON.stringify({ generation: repere.generation, manques }) })).catch(() => {});
  }
  const compte = { monde: 0, versions: Object.fromEntries(paliers.map((j) => [j, 0])), attente: 0 }, tailles = new Map();
  for (const o of objets) {
    const palier = references.get(o.key.split("/").pop());
    if (palier === undefined) { compte.attente += o.size; tailles.set(o.key, o.size); }
    else if (palier === paliers.length) compte.attente += o.size;
    else if (palier === -1) compte.monde += o.size;
    else paliers.forEach((j, i) => { if (i >= palier) compte.versions[j] += o.size; });
  }
  const aSupprimer = objets
    .filter((o) => { const h = o.key.split("/").pop(); return toutLu && !references.has(h) && (laches.has(h) || maintenant - o.uploaded.getTime() > 86400000); })
    .map((o) => o.key);
  for (let i = 0; i < aSupprimer.length; i += 1000) {
    const lot = aSupprimer.slice(i, i + 1000);
    if (salon === "appli") {
      // Deuxième passe : une version publiée depuis la liste cite peut-être un de ces objets.
      if (signature(await listerTout(seau, "appli/versions/")) !== versionsVues) break;
      await seau.delete(lot);
      continue;
    }
    // Les objets d'un serveur partent par son Coordinateur, qui refuse si une génération (ou un
    // personnage) est arrivée depuis le repère : le ménage de demain reprendra.
    try {
      const r = await stub.fetch(new Request("https://coordinateur/admin/menage", { method: "POST",
        headers: { "x-salon": salon, "content-type": "application/json" }, body: JSON.stringify({ ...repere, cles: lot }) }));
      if (!r.ok || !(await r.json()).ok) break;
    } catch (e) {
      break;
    }
    for (const cle of lot) compte.attente -= tailles.get(cle);
  }
  // Tuiles de la carte d'un ancien format, ou qu'aucune génération gardée ne cite : effacées un jour au moins après leur dessin. Une
  // tuile qui resservirait se redessine.
  if (salon !== "appli" && !enPartie) {
    const tuiles = (await listerTout(seau, salon + "/tuiles/"))
      .filter((o) => !o.key.startsWith(salon + "/tuiles/vues/") && !(o.key.startsWith(salon + "/tuiles/v2/") && references.has(o.key.split("/").pop().replace(/\.png$/, ""))) && maintenant - o.uploaded.getTime() > 86400000)
      .map((o) => o.key);
    for (let i = 0; i < tuiles.length; i += 1000) await seau.delete(tuiles.slice(i, i + 1000));
  }
  return compte;
}

// Qui joue et qui héberge, de quand à quand (en secondes). verrou.presents : [pseudo, arrivée] ; s.presences : ce qui est fini, pas encore rangé.
// <id>/presences/AAAA-MM.json : joueurs [pseudo, arrivée, départ] ; hotes [pseudo, début, fin, raison]. Une panne du Worker coupe une
// présence en deux morceaux qui se touchent.
function noterPresents(s, joueurs, t) {
  const v = s.verrou, ici = new Set(joueurs), avant = v.presents || [];
  v.partie = v.partie || t;
  for (const [qui, a] of avant) if (!ici.has(qui)) noterFini(s, { qui, a, d: t });
  const connus = new Map(avant);
  v.presents = [...ici].map((qui) => [qui, connus.has(qui) ? connus.get(qui) : t]);
}
function finirPartie(s, t, raison) {
  const v = s.verrou;
  if (!v || !v.partie) return;
  for (const [qui, a] of v.presents || []) noterFini(s, { qui, a, d: t });
  const r = raison || v.raison;
  noterFini(s, { hote: true, qui: v.pseudo, a: v.partie, d: t, ...(RAISONS_ARRET.includes(r) ? { raison: r } : {}) });
  delete v.partie; delete v.presents;
}
function noterFini(s, x) {
  s.presences = [...(s.presences || []), { ...x, a: Math.floor(x.a / 1000), d: Math.floor(x.d / 1000) }].slice(-500);   // R2 en panne : l'état tient dans 128 Ko
}

const estRetour = (o) => !!(o.customMetadata && o.customMetadata.retour);   // monde remis à une sauvegarde (publier)

// Générations gardées par le ménage, ou montrées (/mondes, sans la marge : celle qu'on vient de choisir ne part pas sous nos
// yeux). « gens » : { n, date, retour }, la plus récente d'abord. Rend l'ensemble des n gardés. Une toutes les 30 min sur les
// 2 dernières heures de jeu, puis une toutes les 2 h : la première de chaque tranche de numéros, fixe quand le jeu avance.
function generationsAGarder(gens, maintenant, retours, marge = true) {
  const plus = marge ? ENVOIS_HEURE / 2 : 0, recentes = GARDER_RECENTES * (marge ? 2 : 1);
  // Avec la marge, aussi celles qui étaient les dernières au début de « recentes » : relancer un serveur ne les efface pas aussitôt.
  const dernieres = [gens, marge && retours ? gens.filter((g) => maintenant - g.date >= recentes) : []].flatMap((l) => l.slice(0, GARDER_DERNIERES));
  const garder = new Set([...dernieres, ...gens.filter((g) => maintenant - g.date < recentes)].map((g) => g.n)), tranches = new Set();
  const premiere = (tranche) => !tranches.has(tranche) && !!tranches.add(tranche);
  if (!retours) return garder;
  for (let i = gens.length - 1; i >= 0; i--) {
    const g = gens[i], heures = (gens[0].n - g.n - plus) / ENVOIS_HEURE;
    const demie = premiere("d" + Math.floor(g.n / (ENVOIS_HEURE / 2))), deux = premiere("h" + Math.floor(g.n / (2 * ENVOIS_HEURE)));
    if (heures <= 6 && (deux || (demie && heures <= 2) || g.retour || (i && gens[i - 1].retour))) garder.add(g.n);   // un retour, et le monde d'avant
  }
  if (retours > 1) for (const g of gens) if (maintenant - g.date <= retours * 86400000 && premiere(new Date(g.date).toISOString().slice(0, 10))) garder.add(g.n);
  return garder;
}

export class Coordinateur {
  constructor(ctx, env) {
    lireReglages(env);
    this.ctx = ctx;
    this.env = env;
    this.s = null;
    // Réglages changés chez un autre hôte (/reglages) : en mémoire seulement. Une demande perdue (objet
    // relancé) n'est pas appliquée, et l'appli qui l'a faite le dit.
    this.demande = null;          // { n, jeton, quand, pseudo, valeurs, logo, fait }
    this.reglagesOuverts = 0;     // quelqu'un a les réglages ouverts jusqu'à cette heure : l'hôte signale plus souvent
  }

  async charger() {
    if (!this.s) {
      this.s = (await this.ctx.storage.get("etat")) ||
        { verrou: null, reserve: null, generation: 0, majMonde: 0, parQui: null };
    }
    const t = Date.now();
    if (this.s.verrou && t - this.s.verrou.signal > BAIL) {
      // L'hébergeur s'est tu sans libérer alors que son serveur a tourné : ce qu'il a joué depuis son dernier
      // envoi n'est que sur son PC. Noté jusqu'à ce qu'il revienne ou qu'un autre héberge quand même.
      const v = this.s.verrou;
      finirPartie(this.s, v.signal);
      // Pas de faux avertissement : monde publié par ce verrou dans la dernière minute avant de se taire
      // pendant l'arrêt (seul /liberer s'est perdu).
      const envoye = ["arret", "envoi"].includes(v.etat) && this.s.parJeton === v.jeton && v.signal - this.s.majMonde < 60 * 1000;
      if (SERVEUR_LANCE.includes(v.etat) && !envoye) this.s.coupure = { machine: v.machine, pseudo: v.pseudo, quand: v.signal,
        envoi: this.s.parJeton === v.jeton ? this.s.majMonde : v.depuis, ...(v.veille ? { veille: true } : {}) };
      else if (v.lance) this.s.arret = { pseudo: v.pseudo, quand: v.signal, raison: v.raison || null };
      // Sa place lui est gardée (voir rendrePlace) : une panne du cloud ou d'Internet de plus de 3 min ne doit
      // pas arrêter un serveur que personne n'a repris.
      this.s.silence = { verrou: v, generation: this.s.generation };
      this.s.verrou = null;
    }
    if (this.s.reserve && t > this.s.reserve.jusqua) this.s.reserve = null;
    // Un repreneur qui se tait plus d'une minute (battement toutes les 10 s) a disparu : sa candidature
    // tombe, et l'hébergeur garde le serveur allumé.
    const pm = this.s.verrou && this.s.verrou.passage;
    if (pm && pm.candidat && pm.candidat.bat && t - pm.candidat.vu > CANDIDAT_MUET) pm.candidat = null;
    const a = this.s.acces;
    if (a) {
      for (const [k, v] of Object.entries(a.applis)) if (t - v.quand > ACCES_APPLI) delete a.applis[k];
      for (const [k, r] of Object.entries(a.refuses)) if (r.fin && r.fin < t) debannirAcces(a, k, null, t);
      for (const [k, q] of Object.entries(a.prevenus || {})) if (t - q > ACCES_DEMANDE) delete a.prevenus[k];
      for (const [k, q] of Object.entries(a.ipsRefusees)) if (t - q > ACCES_REFUS_IP) delete a.ipsRefusees[k];
    }
    return this.s;
  }

  sauver() {
    if (this.s.acces) bornerAcces(this.s.acces);
    return this.ctx.storage.put("etat", this.s);
  }

  // L'hébergeur qui s'était tu redonne signe de vie avec son jeton : il retrouve sa place si personne ne l'a
  // prise ni réservée et que le monde du cloud n'a pas bougé ; après une longue panne, il lui faut encore la permission.
  // Sinon il l'a perdue, et son appli s'arrête.
  rendrePlace(s, jeton, droits) {
    const x = s.silence;
    if (s.verrou || !x || x.verrou.jeton !== jeton || s.reserve || s.generation !== x.generation) return;
    const pour = POUR[propre(POUR, x.verrou.pour) === undefined ? "heberger" : x.verrou.pour];
    if (pour && !droits[pour] && Date.now() - x.verrou.signal > PANNE_COURTE) return;
    const p = x.verrou.passage;   // toujours proposé chez l'hôte ; le repreneur, lui, se réinscrira
    s.verrou = { ...x.verrou, signal: Date.now(), passage: p ? { depuis: p.depuis, candidat: null } : null };
    // Son serveur tournait pendant la panne, sauf PC en veille.
    if (x.verrou.etat === "enligne") noterPresents(s, x.verrou.joueurs, x.verrou.veille ? Date.now() : x.verrou.signal);
    s.silence = null;
  }

  vue(s) {
    const v = s.verrou;
    return {
      maintenant: Date.now(),
      generation: s.generation,
      majMonde: s.majMonde,
      parQui: s.parQui,
      hebergeur: v ? {
        machine: v.machine, pseudo: v.pseudo, depuis: v.depuis, signal: v.signal,
        etat: v.etat, veille: v.veille || undefined, joueurs: v.joueurs, avancement: v.avancement || null, souci: v.souci || null,
        // Réglages du serveur qui tourne ({ valeurs, attente }) ; null : appli d'avant, ou pas en ligne.
        reglages: v.reglages || null,
        passage: v.passage ? { depuis: v.passage.depuis, candidat: v.passage.candidat } : null,
      } : null,
      reserve: s.reserve,
      // Connexion directe chez l'hôte (jamais son IP ici) : depuis quand, et à quel port.
      // injoignable : la box de l'hôte ne répond pas depuis Internet.
      direct: s.direct ? { depuis: s.direct.depuis, ...(s.direct.rates >= 2 ? { injoignable: true } : {}), ...(s.direct.ip.includes(":") ? { ipv6: true } : {}) } : null,
      // Dernier hébergeur coupé sans avoir envoyé son monde (voir charger) : quand, et son dernier envoi.
      coupure: s.coupure || null,
      // Dernier serveur éteint proprement : par qui, quand, pourquoi (/liberer).
      arret: s.arret || null,
      mods: vueMods(s.mods),
      modpacks: true,   // une appli n'en installe pas tant que ce Worker ne sait pas les relire
      genre: s.genre || undefined,   // « pvp » : la page du site n'est pas celle d'une survie (genreDe)
      acces: this.vueAcces(s),
      ...(s.manques ? { manques: s.manques } : {}),   // fichiers du monde effacés de R2
    };
  }

  // n : fichiers du monde de cette génération qui manquent dans R2. Rien si une autre a été publiée depuis.
  async noterManques(s, generation, n) {
    if (s.generation !== generation || (s.manques || 0) === n) return;
    if (n) s.manques = n; else delete s.manques;
    await this.sauver();
  }

  // ---- permissions (voir DROITS)

  // Celui qui appelle : { cle, admin }. La clé se tire du compte avec un sel gardé ici : l'admin la voit, et la phrase
  // ne doit pas pouvoir se retrouver à partir d'elle.
  async quiAppelle(s, req) {
    const admin = req.headers.get("x-est-admin") === "1", compte = req.headers.get("x-compte") || "";
    const parCle = admin && req.headers.get("x-admin") ? empreinteAdmin(req.headers.get("x-admin")) : null;
    if (!/^[0-9a-f]{64}$/.test(compte)) return { cle: null, admin };
    if (!s.droits) s.droits = { sel: crypto.randomUUID() + crypto.randomUUID(), tous: {}, gens: {} };
    if (!this.cles) this.cles = new Map();
    let cle = this.cles.get(compte);
    if (!cle) {
      cle = createHash("sha256").update("droits:" + s.droits.sel + ":" + compte).digest("hex").slice(0, 32);
      if (this.cles.size > 500) this.cles.clear();
      this.cles.set(compte, cle);
    }
    await this.suivrePhrase(s, cle, req.headers.get("x-compte-avant"));
    return { cle, admin, parCle };
  }
  // Phrase changée : ce que l'admin a réglé pour cette personne la suit, une fois, et l'ancienne phrase n'en a plus rien.
  async suivrePhrase(s, cle, avant) {
    if (!/^[0-9a-f]{64}$/.test(avant || "") || Object.hasOwn(s.droits.gens, cle)) return;
    const vieille = createHash("sha256").update("droits:" + s.droits.sel + ":" + avant).digest("hex").slice(0, 32);
    if (!Object.hasOwn(s.droits.gens, vieille)) return;
    s.droits.gens[cle] = s.droits.gens[vieille];
    delete s.droits.gens[vieille];
    await this.sauver();
  }
  // Un compte vu avec une clé d'admin qui sert encore. Sans empreinte : noté avant qu'elle existe.
  estChef(g) {
    return !!(g && g.admin) && (!g.parCle || Object.keys(this.env).some((nom) => CLE_ADMIN.test(nom) && this.env[nom] && empreinteAdmin(this.env[nom]) === g.parCle));
  }
  // Ses permissions, toutes données. Un autre PC du compte de l'admin les a aussi. La console sait bannir et
  // nommer opérateur : elle ne va pas sans « joueurs ».
  droitsDe(s, qui) {
    const d = s.droits || { tous: {}, gens: {} }, g = qui.cle ? propre(d.gens, qui.cle) : null, tout = qui.admin || this.estChef(g);
    const x = Object.fromEntries(Object.entries(DROITS).map(([k, office]) => [k, tout || (propre(g && g.droits, k) ?? propre(d.tous, k) ?? office)]));
    if (!x.joueurs) x.console = false;
    x.ia = propre(d.tous, "ia") === true;
    return x;
  }
  // Vu ici : l'admin le trouve dans sa liste. Pleine, elle perd d'abord ceux dont rien n'est réglé, venus le moins longtemps.
  noterPersonne(s, qui, pseudo) {
    if (!qui.cle) return;
    const gens = s.droits.gens, avant = propre(gens, qui.cle) || { droits: {}, depuis: Date.now() };
    gens[qui.cle] = { ...avant, pseudo: pseudo || avant.pseudo || null, vu: Date.now(), ...(qui.admin ? { admin: true, ...(qui.parCle ? { parCle: qui.parCle } : {}) } : {}) };
    const cles = Object.keys(gens).filter((k) => k !== qui.cle && !this.estChef(gens[k]) && !Object.keys(gens[k].droits).length)
      .sort((a, b) => (gens[a].vu - (gens[a].depuis || 0)) - (gens[b].vu - (gens[b].depuis || 0)) || gens[a].vu - gens[b].vu);
    for (const k of cles.slice(0, Math.max(0, Object.keys(gens).length - PERSONNES_MAX))) delete gens[k];
  }
  vueDroits(s, qui) {
    const d = s.droits || { tous: {}, gens: {} };
    return { ok: true, tous: this.droitsDe(s, { cle: null, admin: false }),
      gens: Object.entries(d.gens).sort((a, b) => b[1].vu - a[1].vu).map(([cle, g]) => ({ qui: cle, pseudo: g.pseudo, vu: g.vu, admin: this.estChef(g), moi: cle === qui.cle, propres: Object.keys(g.droits).filter((k) => Object.hasOwn(DROITS, k)), droits: this.droitsDe(s, { cle, admin: false }) })) };
  }

  // Qui peut entrer, pour l'appli (jamais les IP).
  vueAcces(s) {
    const a = s.acces;
    if (!a) return null;
    return {
      actif: a.actif,
      essais: (a.essais || []).filter((e) => Date.now() - e.quand < ACCES_DEMANDE),
      demandes: [],   // toujours vide : les applis en service la lisent
      joueurs: Object.values(a.joueurs).filter((j) => !j.renomme).sort((x, y) => x.pseudo.localeCompare(y.pseudo, "fr", { sensitivity: "base" }))
        .map((j) => ({
          pseudo: j.pseudo, bedrock: j.pseudo.startsWith("."), endroits: Object.keys(j.ips || {}).length,
          appli: Object.keys(j.ips || {}).some((ip) => cleConnexion(a.applis, ip) !== undefined), par: j.par || null, quand: j.quand || null,
          ...(j.peutEtre && Date.now() - j.peutEtreLe < ACCES_APPLI ? { peutEtre: j.peutEtre } : {}),
        })),
      refuses: Object.values(a.refuses).sort((x, y) => y.quand - x.quand).map((r) => ({ pseudo: r.pseudo, par: r.par || null, quand: r.quand, ...(r.motif ? { motif: r.motif } : {}) })),
    };
  }

  // Première fois : la liste part de ceux qui ont déjà joué ici (usercache.json, pseudos vus en jeu), sauf
  // les bannis. Rien n'est gardé si le monde ne se lit pas.
  async amorcerAcces(s, salon) {
    if (s.acces) return true;
    const noms = new Map();
    const ajouter = (n) => { if (typeof n === "string" && PSEUDO_ACCES.test(n)) noms.set(n.toLowerCase(), n); };
    let f = {};
    if (s.generation) {
      const m = await lireJson(this.env.SEAU, salon + "/mondes/" + s.generation + ".json").catch(() => undefined);
      if (m === undefined) return false;
      f = (m && m.fichiers) || {};
      const vus = f["usercache.json"] ? await jsonDuMonde(this.env, salon, f["usercache.json"].h) : [];
      for (const e of Array.isArray(vus) ? vus : []) if (e) ajouter(e.name);
    }
    for (const [k, n] of Object.entries(s.connus || {})) if (!propre(s.provisoires, k)) ajouter(n);
    const t = Date.now();
    const joueurs = {};
    for (const [k, n] of noms) joueurs[k] = { pseudo: n, ips: {}, par: "déjà venu", quand: t };
    const acces = { actif: true, joueurs, refuses: {}, demandes: {}, applis: {}, ipsRefusees: {} };
    await this.suivreListes(acces, salon, f);
    if (s.acces) return true;   // faite entre-temps par une autre demande
    if (s.verrou) reserverPseudos(acces, [s.verrou.pseudo], t);
    for (const [k, p] of Object.entries(s.provisoires || {}))
      if (!propre(joueurs, k) && !propre(acces.refuses, k)) joueurs[k] = { pseudo: p.pseudo, ips: { [p.ip]: p.quand }, par: null, quand: p.quand };
    delete s.provisoires;
    s.acces = acces;
    await this.sauver();
    return true;
  }

  // L'hôte, les admins et les opérateurs du dernier monde. Monde illisible : une erreur, plutôt que d'en oublier un.
  async pseudosDePouvoir(s, salon) {
    const m = s.generation ? await lireJson(this.env.SEAU, salon + "/mondes/" + s.generation + ".json") : null, f = m && m.fichiers && m.fichiers["ops.json"];
    const ops = f ? await jsonDuMonde(this.env, salon, f.h) : [];
    if (!Array.isArray(ops)) throw new Error("ops.json illisible");
    return new Set([s.verrou && s.verrou.pseudo, ...ops.map((x) => x && x.name), ...Object.values((s.droits || {}).gens || {}).filter((g) => this.estChef(g)).map((g) => g.pseudo)].filter(Boolean).map((x) => String(x).toLowerCase()));
  }

  // Opérateurs et bannis du jeu (commandes op, ban et pardon) : la garde les suit à chaque monde envoyé.
  async suivreListes(a, salon, fichiers) {
    const lues = a.listes || (a.listes = {}), t = Date.now();
    for (const [chemin, faire] of [["ops.json", (l) => reserverPseudos(a, l.map((x) => x.name), t)], ["banned-players.json", (l) => this.suivreBannis(a, l, t)],
      ["usercache.json", (l) => l.forEach((x) => { const j = propre(a.joueurs, x.name.toLowerCase()); if (j && !j.exact) Object.assign(j, { pseudo: x.name, exact: true }); })]]) {
      const h = fichiers[chemin] ? fichiers[chemin].h : null;
      // La majuscule d'un joueur déjà venu ne se lit qu'une fois : ensuite, elle se note à l'entrée.
      if (chemin === "usercache.json" && lues[chemin]) continue;
      if (h === (lues[chemin] || null)) continue;
      const l = h ? await jsonDuMonde(this.env, salon, h) : [];
      if (!Array.isArray(l)) continue;   // illisible : relu au prochain envoi
      faire(l.filter((x) => x && typeof x.name === "string" && PSEUDO_ACCES.test(x.name) && cleSure(x.name.toLowerCase())));
      lues[chemin] = h;
    }
  }

  suivreBannis(a, liste, t) {
    const bannis = new Set();
    for (const b of liste) {
      const cle = b.name.toLowerCase(), fin = dateUsercache(b.expires);
      if (fin && fin < t) continue;
      bannis.add(cle);
      if (!propre(a.refuses, cle)) bannirAcces(a, cle, b.name, t);
      const r = a.refuses[cle], motif = typeof b.reason === "string" && !/^Banned by an operator\.?$/.test(b.reason) ? b.reason.replace(/[\x00-\x1f§]+/g, " ").trim().slice(0, 100) : "";
      r.jeu = true;
      delete r.motif; delete r.fin;
      if (motif) r.motif = motif;
      if (fin) r.fin = fin;
    }
    for (const [cle, r] of Object.entries(a.refuses)) if ((r.jeu || r.par === "banni") && !bannis.has(cle)) debannirAcces(a, cle, null, t);
  }

  // Un pseudo jamais vu entre et se lie à cette connexion ; connu, il vient d'une connexion où il a joué ou d'une appli avec
  // le code. sansDemande : par l'IP nue de la box (robot). verifie : compte Mojang, undefined pour une garde d'avant.
  // Bedrock : Xbox dit qui il est, sa connexion ne se note pas ; l'appli de l'hôte l'ajoute à la liste.
  entree(s, pseudo, ipJoueur, sansDemande, verifie, bedrock) {
    const ip = prefixeIp(ipJoueur);   // IPv6 : l'adresse d'un PC change, son /64 reste
    const a = s.acces, t = Date.now(), cle = pseudo.toLowerCase();
    if (!a.actif) return { entre: true };
    const non = (raison, plus) => {
      const cas = (plus && plus.cas) || raison;
      // D'où il vient, pour « Laisser entrer » (/acces/cestmoi). À part de « essais », que les applis lisent.
      const recents = (x) => Object.fromEntries(Object.entries(x || {}).filter(([, q]) => t - q < ACCES_VENU).sort((x, y) => y[1] - x[1]).slice(0, ACCES_IPS));
      const autres = Object.entries(a.venus || {}).filter(([k]) => k !== cle).map(([k, x]) => [k, recents(x)]).filter(([, x]) => Object.keys(x).length).slice(-ACCES_ESSAIS + 1);
      a.venus = Object.fromEntries(raison === "pris" ? [...autres, [cle, recents({ ...propre(a.venus, cle), [ip]: t })]] : autres);
      // Les robots (IP nue) ne sont pas montrés à l'hôte.
      if (cas !== "adresse") a.essais = [{ pseudo, raison: cas, quand: t, ...(plus && plus.autre ? { autre: plus.autre } : {}) },
        ...(a.essais || []).filter((e) => e.pseudo !== pseudo)].slice(0, ACCES_ESSAIS);
      return { entre: false, raison, ...plus };
    };
    const refus = propre(a.refuses, cle);
    if (bedrock && refus) return non("refuse", refus.motif ? { motif: refus.motif } : undefined);
    if (refus) {
      // Un banni qui essaie d'ailleurs : cette connexion-là se ferme aussi, sauf si un autre y joue ou si une appli s'y est signalée.
      if (cleConnexion(refus.ips, ip) === undefined && cleConnexion(a.applis, ip) === undefined && !fermerConnexions(a, cle, [ip], t).length) {
        const essais = { ...(refus.essais || {}), [ip]: t };
        for (const vieille of Object.keys(essais).sort((x, y) => essais[y] - essais[x]).slice(ACCES_IPS)) delete essais[vieille];
        refus.essais = essais;
      }
      return non("refuse", refus.motif ? { motif: refus.motif } : undefined);
    }
    const j = propre(a.joueurs, cle), vue = j && cleConnexion(j.ips, ip);
    // Sa majuscule est celle de sa première entrée, sa connexion celle d'où il vient.
    const entrer = (par) => {
      const lui = j || (a.joueurs[cle] = { pseudo, ips: {}, par, quand: t });
      if (verifie === false && !lui.exact) { lui.pseudo = pseudo; lui.exact = true; }
      lui.ips[vue === undefined ? ip : vue] = t;
      for (const vieille of Object.keys(lui.ips).sort((x, y) => lui.ips[y] - lui.ips[x]).slice(ACCES_IPS)) delete lui.ips[vieille];
      if (a.essais) a.essais = a.essais.filter((e) => e.pseudo.toLowerCase() !== cle);
      if (a.venus) delete a.venus[cle];
      // Entré sous le bon pseudo : une erreur suivante est de nouveau signalée.
      for (const k of Object.keys(a.prevenus || {})) if (k.toLowerCase() === "=" + cle || ((propre(a.joueurs, k) || {}).renomme || "").toLowerCase() === cle) delete a.prevenus[k];
      return { entre: true };
    };
    // Compte vérifié : c'est bien lui, d'où qu'il vienne. Sa connexion n'est pas notée : la garde de Fabric et NeoForge demande
    // avant que Mojang ait répondu. Déjà notée, sa date suit.
    if (verifie === true && j) {
      if (vue !== undefined) j.ips[vue] = t;
      return { entre: true };
    }
    const banni = cleConnexion(a.ipsRefusees, ip), appli = cleConnexion(a.applis, ip) !== undefined;
    if (banni !== undefined && vue === undefined && !(j && (appli || bedrock))) {
      a.ipsRefusees[banni] = t;
      const lequel = Object.values(a.refuses).find((r) => r.ip === banni || cleConnexion(r.ips, ip) !== undefined || cleConnexion(r.essais, ip) !== undefined);
      return non("refuse", { cas: "connexion", ...(lequel ? { autre: lequel.pseudo } : {}) });
    }
    if (bedrock) {
      if (a.essais) a.essais = a.essais.filter((e) => e.pseudo.toLowerCase() !== cle);
      return { entre: true };
    }
    // Un avertissement se lit une fois, avant que Minecraft ne fasse un personnage neuf ; la fois d'après, le joueur entre.
    const prevenir = (k) => {
      a.prevenus = a.prevenus || {};
      const lu = propre(a.prevenus, k);
      delete a.prevenus[k];
      if (lu !== undefined && t - lu < AVIS_LU) return false;
      a.prevenus[k] = t;
      return true;
    };
    if (j) {
      if (vue === undefined && !appli && !(j.renomme && cleConnexion((propre(a.joueurs, j.renomme.toLowerCase()) || {}).ips, ip) !== undefined)) return non("pris", Object.keys(j.ips).length ? undefined : { cas: "garde" });
      if (j.renomme) {
        if (prevenir(cle)) return non("renomme", { autre: j.renomme });
        delete j.renomme;
      } else if (verifie === false && j.exact && j.pseudo !== pseudo) {
        if (prevenir("=" + pseudo)) return non("casse", { autre: j.pseudo });
        Object.assign(j, { peutEtre: j.pseudo, peutEtreLe: t, exact: false });
      }
      return entrer("appli");
    }
    if (sansDemande && !appli) return { entre: false, raison: "adresse" };
    // Un robot qui tape la bonne adresse ne remplit pas la liste : ACCES_NOUVEAUX_PAR_IP par jour.
    a.nouveaux = a.nouveaux || {};
    for (const [x, q] of Object.entries(a.nouveaux)) if (t - q.depuis > ACCES_DEMANDE) delete a.nouveaux[x];
    const n = propre(a.nouveaux, ip) || { depuis: t, nb: 0 };
    if (!appli && listePleine(s, t)) return non("plein", { cas: "complet" });
    if (n.nb >= ACCES_NOUVEAUX_PAR_IP && !appli) return non("plein");
    // Un joueur absent jouait sur cette connexion : c'est peut-être lui, sous un autre pseudo.
    if (verifie === false) {
      const enJeu = new Set(((s.verrou && s.verrou.joueurs) || []).map((x) => x.toLowerCase()));
      const avant = Object.entries(a.joueurs).filter(([k, x]) => !x.renomme && !k.startsWith(".") && !enJeu.has(k))
        .map(([, x]) => ({ x, quand: x.ips[cleConnexion(x.ips, ip)] || 0 })).filter((x) => t - x.quand < ACCES_MEME).sort((x, y) => y.quand - x.quand)[0];
      if (avant) { entrer(appli ? "appli" : null); Object.assign(a.joueurs[cle], { peutEtre: avant.x.pseudo, peutEtreLe: t }); }
    }
    if (!appli) { n.nb++; a.nouveaux[ip] = n; }
    return propre(a.joueurs, cle) ? { entre: true } : entrer(appli ? "appli" : null);
  }

  // Fin de la connexion directe : l'adresse est garée. Échec (Cloudflare injoignable) : l'alarme
  // réessaie dans une minute ; l'état reste noté pour ne pas laisser les joueurs chez un PC parti.
  async finDirect() {
    const d = this.s && this.s.direct;
    if (!d) return;
    try {
      const r = await synchroDns(this.env, d.salon, null);
      if (this.s.direct !== d) return;   // un autre hôte est arrivé entre-temps
      if (r.ok || r.erreur === "pas-de-dns") { this.s.direct = null; await this.sauver(); return; }
    } catch (e) { if (this.s.direct !== d) return; }
    // Noté « à défaire » : l'alarme ne fait plus que réessayer, et /dns ne revise plus la box.
    d.aDefaire = true;
    await this.sauver();
    await this.ctx.storage.setAlarm(Date.now() + 60 * 1000);
  }

  // Toutes les minutes pendant une connexion directe : l'adresse d'un hôte muet ou qui n'héberge plus est
  // garée. Son Minecraft est aussi redemandé depuis Internet : sans réponse deux minutes de suite, le DNS
  // garde la box et /etat dit « injoignable ».
  async alarm() {
    const s = await this.charger();
    if (!s.direct) return;
    const v = s.verrou;
    if (!s.direct.aDefaire && v && v.jeton === s.direct.jeton && Date.now() - v.signal <= HOTE_MUET) {
      const d = s.direct;
      // UDP (Palworld) : pas de test d'ici, l'essai d'avant le lancement fait foi.
      if (!d.udp) {
        const repond = await joignable(d.ip, d.port).catch(() => false);
        if (this.s.direct !== d) return;   // fini pendant la vérification
        d.rates = repond ? 0 : (d.rates || 0) + 1;
        await this.sauver();
      }
      await this.ctx.storage.setAlarm(Date.now() + 60 * 1000);
      return;
    }
    await this.finDirect();
  }

  // Le DNS vise l'hôte même si l'essai échoue : il n'y a pas d'autre chemin, et une règle posée à la main sur
  // la box peut tarder. « joignable » dit ce qu'il en est. IPv6 seulement si l'IPv4 ne laisse pas entrer. UDP
  // (Palworld) : l'essai fait en TCP avant de lancer (/direct/essai) fait foi.
  async viserHote(s, salon, corps, vue, t) {
    const { port, jeton } = corps, udp = corps.udp === true;
    // L'adresse vue d'ici passe avant celle que dit la box. Différentes : il faut que quelqu'un y réponde.
    const vue4 = ipv4Publique(vue) ? vue : null, ip4 = vue4 || (ipv4Publique(corps.ip) ? corps.ip : null);
    const desaccord = !!vue4 && ipv4Publique(corps.ip) && corps.ip !== vue4;
    const ip6 = !udp && (ipv6Publique(corps.ip6) ? corps.ip6 : !ip4 && ipv6Publique(vue) ? vue : null);
    // Celui d'avant ce lancement vaut jusqu'à l'arrêt, même si la box change d'IP ; pas d'essai (cloud muet
    // à ce moment-là) : rien ne dit que c'est bloqué.
    const essayeUdp = (ip) => {
      const e = s.essai && s.essai.port === port && (s.essai.jeton === jeton || (s.essai.ip === ip && t - s.essai.quand < DUREE_ESSAI)) ? s.essai : null;
      if (e) e.jeton = jeton;
      return e ? e.ok : !desaccord;
    };
    let ip = ip4 || ip6, repond = false;
    if (ip4) repond = udp ? essayeUdp(ip4) : await joignable(ip4, port);
    if (!repond && ip6 && await joignable(ip6, PORT_PC)) { ip = ip6; repond = true; }
    if (!ip || desaccord && !repond) {
      if (s.direct) await this.finDirect();
      return json({ ok: true, direct: false, raison: "ip" });
    }
    const v4 = !ip.includes(":"), portVise = v4 ? port : PORT_PC;   // aucune box ne traduit le port en IPv6
    // En plus du port du serveur : le port Bedrock (Geyser), pour l'appli.
    const pb = corps.portBedrock;
    const bedrock = v4 && !udp && !desaccord && portValide(pb) && pb >= 1024 && pb !== port && await signalisationJoignable(ip, pb) ? pb : 0;
    // Le verrou peut être parti pendant les essais : rien n'est écrit pour un hôte d'avant.
    if (!s.verrou || s.verrou.jeton !== jeton) return json({ ok: false, perdu: true, ...this.vue(s) }, 409);
    let r;
    try { r = await synchroDns(this.env, salon, { ip, port: portVise, udp }); }
    catch (e) { r = { ok: false, erreur: "dns" }; }
    const parti = !s.verrou || s.verrou.jeton !== jeton;
    if (r.ok || r.erreur === "dns") {
      const avant = s.direct && s.direct.jeton === jeton ? s.direct : null;
      s.direct = { salon, ip, port: portVise, udp, jeton, rates: repond ? 0 : 2, depuis: avant ? avant.depuis : t };
    }
    if (parti || !r.ok) await this.finDirect();
    if (parti) return json({ ok: false, perdu: true, ...this.vue(s) }, 409);
    if (!r.ok) return json({ ok: true, direct: false, raison: r.erreur });
    // L'hôte joue en local, la garde ne voit jamais sa connexion : notée ici, bannir quelqu'un de chez lui ne la ferme pas.
    const lui = s.acces && !udp && propre(s.acces.joueurs, String(s.verrou.pseudo).toLowerCase());
    if (lui && !lui.renomme) { lui.ips[prefixeIp(ip)] = t; delete s.acces.ipsRefusees[prefixeIp(ip)]; }
    await this.sauver();
    await this.ctx.storage.setAlarm(Date.now() + 60 * 1000);
    return json({ ok: true, direct: true, joignable: repond, ipv6: !v4, bedrock: bedrock > 0 });
  }

  // ---------------------------------------------------------------- jetons DNS (SALON_DNS seulement)

  // Connexions des domaines reliés (« c:<identifiant> » dans le stockage) : { chez, client, renouvellement, acces,
  // fin, quand } pour Cloudflare, { chez, jeton } pour deSEC, { chez, perdue } quand la personne a retiré l'accès.

  // Jeton d'une connexion, null si elle est perdue. age : renouvelé s'il a plus de tant (ms). Un seul
  // renouvellement à la fois : le jeton de renouvellement de Cloudflare ne sert qu'une fois.
  async jetonDns(id, age) {
    const c = await this.ctx.storage.get("c:" + id);
    if (!c || c.perdue) return null;
    if (c.chez === "desec") return c.jeton;
    if (c.acces && Date.now() < c.fin && !(age !== undefined && Date.now() - c.quand > age)) return c.acces;
    const enCours = this.renouvellements || (this.renouvellements = new Map());
    if (!enCours.has(id)) enCours.set(id, this.renouvelerDns(id, c).finally(() => enCours.delete(id)));
    return enCours.get(id);
  }

  async renouvelerDns(id, c) {
    const r = await fetch(this.env.API_OAUTH || "https://dash.cloudflare.com/oauth2/token", {
      method: "POST", headers: { "content-type": "application/x-www-form-urlencoded" },
      body: new URLSearchParams({ grant_type: "refresh_token", refresh_token: c.renouvellement, client_id: c.client }).toString(),
    });
    const d = await r.json().catch(() => ({}));
    if (d.error === "invalid_grant") { await this.perdreDns(id, c.chez); return null; }
    if (!d.access_token) throw new Error("Cloudflare ne renouvelle pas l'accès au domaine (" + (d.error || r.status) + ")");
    await this.ctx.storage.put("c:" + id, { ...c, renouvellement: d.refresh_token || c.renouvellement, acces: d.access_token,
      fin: Date.now() + Math.max(60, Number(d.expires_in) || 0) * 1000 - 60000, quand: Date.now() });
    return d.access_token;
  }

  perdreDns(id, chez) { return this.ctx.storage.put("c:" + id, { chez, perdue: true }); }

  // Cette connexion ouvre-t-elle le DNS de ce domaine ? Ce qu'il faut en noter dans le registre, null si
  // elle ne l'ouvre pas ; une panne passagère lève une erreur. neuf : l'accès gardé vient d'être refusé.
  // Sans zone (registre refait), elle se cherche par le nom du domaine.
  async voitDomaine(id, chez, domaine, zone, neuf) {
    const jeton = await this.jetonDns(id, neuf ? 60 * 1000 : undefined);
    if (!jeton) return null;
    try {
      if (chez !== "desec" && !zone) {
        const trouvee = (await apiZone(this.env, jeton, "", "GET", "?name=" + encodeURIComponent(domaine))).find((z) => z.name === domaine);
        if (!trouvee) return null;
        zone = trouvee.id;
      }
      if (chez === "desec") return { chez, ttl: (await desec(this.env, jeton, "GET", "/domains/" + domaine + "/")).minimum_ttl || 0, connexion: id };
      if ((await apiZone(this.env, jeton, zone, "GET", "")).name !== domaine) return null;
      await apiZone(this.env, jeton, zone, "GET", "/dns_records?per_page=1");
      return { chez, zone, connexion: id };
    } catch (e) {
      if (![400, 401, 403, 404].includes(e.statut)) throw e;
      if (e.statut === 401 && chez === "desec") await this.perdreDns(id, chez);
      return e.statut === 401 && chez !== "desec" && !neuf ? this.voitDomaine(id, chez, domaine, zone, true) : null;
    }
  }

  async routeDomaines(chemin, corps) {
    const connexions = async () => [...(await this.ctx.storage.list({ prefix: "c:" })).entries()].map(([k, c]) => ({ id: k.slice(2), ...c }));
    if (chemin === "jeton") {
      try {
        const jeton = await this.jetonDns(corps.connexion, corps.age);
        return json(jeton ? { jeton } : { erreur: "perdue" });
      } catch (e) { return json({ erreur: "renouvellement", detail: String(e && e.message || e) }); }
    }
    if (chemin === "perdre") { await this.perdreDns(String(corps.connexion), corps.chez); return json({ ok: true }); }
    if (chemin === "perdues") return json({ perdues: (await connexions()).filter((c) => c.perdue).map((c) => c.id) });
    if (chemin === "retrouver") {
      const siennes = (await connexions()).filter((c) => !c.perdue), domaines = {};
      for (const domaine of corps.domaines) for (const c of siennes) {
        const bon = await this.voitDomaine(c.id, c.chez, domaine).catch(() => null);
        if (bon) { domaines[domaine] = bon; break; }
      }
      return json({ domaines });
    }
    if (chemin !== "relier") return json({ erreur: "route" }, 404);
    const { chez, domaine, zone, jeton, domaines } = corps;
    let essais = (await connexions()).filter((c) => c.chez === chez && !c.perdue).map((c) => c.id);
    if (jeton) {
      const id = crypto.randomUUID();
      await this.ctx.storage.put("c:" + id, chez === "desec" ? { chez, jeton } : { chez, client: String(corps.client || ""), renouvellement: jeton });
      essais = [id];
    }
    let panne = null;
    for (const id of essais) {
      let bon = null;
      try { bon = await this.voitDomaine(id, chez, domaine, zone); } catch (e) { panne = String(e && e.message || e); }
      if (!bon) continue;
      // Les autres domaines dont la connexion est perdue reprennent celle-ci, si elle les ouvre aussi.
      const notes = { [domaine]: bon }, perdues = (await connexions()).filter((c) => c.perdue).map((c) => c.id);
      for (const [nom, d] of Object.entries(domaines || {}))
        if (nom !== domaine && d.chez === chez && perdues.includes(d.connexion)) {
          const repris = await this.voitDomaine(id, chez, nom, d.zone).catch(() => null);
          if (repris) notes[nom] = repris;
        }
      return json({ ok: true, domaines: notes });
    }
    // Panne : l'accord Cloudflare tout neuf reste pour la prochaine fois (l'appli retire elle-même celui de deSEC).
    if (jeton && !(panne && chez === "cloudflare")) await this.ctx.storage.delete("c:" + essais[0]);
    if (panne) return json({ ok: false, erreur: "dns", detail: panne });
    return json({ ok: false, erreur: jeton ? "domaine-refus" : "connexion" });
  }

  // Instance d'un compte (« #compte:… », canal.js) : que des liens et des connexions au site, aucun serveur.
  get compte() {
    return this.compteSite || (this.compteSite = new CompteSite(this.ctx, async (codes, frais) => {
      const registre = await lireRegistre(this.env, frais);
      if (codes.length && registresNeufs.has(registre)) throw new RegistreAbsent();
      const vus = new Map();
      for (const code of codes) { const id = serveurDuCode(registre, code); if (id && !vus.has(id)) vus.set(id, { id, code }); }
      return [...vus.values()];
    }, (pc, h) => noterPc(this.env, pc, h)));
  }
  get jeu() { return this.lienJeu || (this.lienJeu = new LienJeu(this.ctx)); }
  lienDe(ws) { return LienJeu.est(ws) ? this.jeu : this.compte; }
  webSocketMessage(ws, m) { return this.lienDe(ws).message(ws, m); }
  webSocketClose(ws) { return this.lienDe(ws).fermee(ws); }
  webSocketError(ws) { return this.lienDe(ws).fermee(ws); }

  fetch(req) { return direPerdu(this.traiter(req)); }
  async traiter(req) {
    const url = new URL(req.url);
    if (url.pathname.startsWith("/compte/")) return this.compte.fetch(req, url);
    const salon = nomSalon(req);
    // Jamais appelés de l'extérieur : le Worker garde pour lui tout /admin/….
    if (url.pathname.startsWith(CALCUL + "/")) {
      url.pathname = url.pathname.slice(CALCUL.length);
      if (url.pathname.startsWith("/public/")) return routesPubliques(req, this.env, url);
      if (url.pathname === "/tuiles/preparer") return routePreparer(req, this.env, salon);
      if (url.pathname === "/morts") return json({ fini: (await majMorts(this.env, salon, 20000)).fini });
      if (url.pathname === "/blocs") return blocsDeRegion(this.env, salon, url.searchParams);
      if (url.pathname === "/releves") return json(await releverJours(this.env, salon, url.searchParams.get("jeu"), 15000));
      if (url.pathname === "/menage") {
        const dossier = url.searchParams.get("dossier");   // tel quel : nomSalon le changerait
        if (dossier === null) return routeMenage(this.env);
        if (url.searchParams.has("retours")) return json(await menageServeur(this.env, dossier, Number(url.searchParams.get("retours"))));
        const registre = await lireRegistre(this.env, true), chez = registre.serveurs[dossier];
        return json(chez ? await menageServeur(this.env, dossier, retoursDe(registre, chez), true) : null);
      }
      return (await routeObjet(req, this.env, url, salon, false)) || json({ erreur: "route" }, 404);
    }
    if (url.pathname.startsWith("/admin/domaines/")) return this.routeDomaines(url.pathname.slice(16), await req.json().catch(() => ({})));
    const s = await this.charger();
    const t = Date.now();
    const corps = req.method === "POST" ? await req.json().catch(() => ({})) : {};
    const tient = () => s.verrou && corps.jeton && s.verrou.jeton === corps.jeton;
    const perdu = () => json({ ok: false, perdu: true, ...this.vue(s) }, 409);
    // Une ligne : ni caractère de contrôle, ni sens d'écriture forcé.
    const texte = (v, n) => String(v == null ? "" : v).slice(0, n).replace(/[\p{Cc}\u2028-\u202e\u2066-\u2069]+/gu, " ");
    const qui = await this.quiAppelle(s, req), droits = this.droitsDe(s, qui);
    if (corps.jeton) this.rendrePlace(s, corps.jeton, droits);
    // Place prise pour un entretien (« pour ») : elle ne sert à héberger qu'à qui en a la permission.
    const entretien = () => (s.verrou.pour || "heberger") !== "heberger" && !droits.heberger;
    const refus = (droit, plus) => json({ ok: false, refusDroit: droit, ...this.vue(s), droits, ...plus }, 409);

    if (["/etat", "/direct/entree"].includes(url.pathname) || url.pathname.startsWith("/acces/")) {
      const pret = await this.amorcerAcces(s, salon).catch(() => false);
      if (!pret && url.pathname.startsWith("/acces/")) return json({ ok: false, erreur: "acces" }, 503);
    }

    switch (url.pathname) {
      case "/etat":
        // domaine et site : réglages de l'installation, que l'appli garde. version : celle des Workers d'une
        // installation guidée, que l'appli de l'admin remet à jour. x-site : le site mis sur un domaine de la
        // personne, lu au registre.
        return json({ ...this.vue(s), droits, domaine: DOMAINE || null, site: req.headers.get("x-site") || SITE || null, version: VERSION || undefined });

      // Ce que peut celui qui appelle (routeBedrock).
      case "/droits":
        return json({ droits });

      // Le plugin de l'hôte ouvre le lien par où passent les agents (LienJeu).
      case "/ia/lien":
        if ((req.headers.get("upgrade") || "").toLowerCase() !== "websocket") return json({ erreur: "websocket" }, 426);
        return s.verrou && s.verrou.jeton === req.headers.get("x-jeton") ? this.jeu.ouvrir(s.verrou.jeton) : perdu();

      // L'agent d'un joueur, par cloudex-mcp (X-Compte : le compte relié) : { quoi, … } va au plugin. « etat » : peut-il lire, peut-il construire.
      case "/ia": {
        const prise = s.verrou && this.jeu.prise(s.verrou.jeton), { quoi, ...reste } = corps;
        const g = s.droits && propre(s.droits.gens, qui.cle), chef = qui.admin || this.estChef(g);
        if (quoi === "etat") return json({ ok: true, ia: droits.ia || chef, construit: droits.ia, direct: !!prise, heberge: !!s.verrou });
        if (!["blocs", "entites", "joueurs", "construire", "constructions", "annuler"].includes(quoi)) return json({ ok: false, erreur: "quoi" }, 400);
        if (!droits.ia && (!chef || ["construire", "annuler"].includes(quoi))) return json({ ok: false, erreur: "ia" }, 409);
        if (!prise) return json({ ok: false, erreur: "direct", heberge: !!s.verrou }, 409);
        return json(await this.jeu.demander(prise, { ...reste, quoi, pour: (g && g.pseudo) || "", admin: chef }));
      }

      // Admin seulement (vérifié par le Worker). POST { qui, droits } : « qui » de la liste, ou « tous » ; une permission à
      // null redevient celle de tout le monde (pour « tous », celle d'office). { qui, admin: false } : n'est plus admin, sauf si
      // ce compte rappelle avec la clé.
      case "/admin/droits": {
        if (req.method !== "POST") return json(this.vueDroits(s, qui));
        if (!s.droits) s.droits = { sel: crypto.randomUUID() + crypto.randomUUID(), tous: {}, gens: {} };
        const g = corps.qui === "tous" ? null : propre(s.droits.gens, corps.qui);
        if (corps.qui !== "tous" && !g) return json({ ok: false, erreur: "absent" }, 404);
        if (g && corps.admin === false) {
          delete g.admin; delete g.parCle;
          await this.sauver();
          return json(this.vueDroits(s, qui));
        }
        if (this.estChef(g)) return json({ ok: false, erreur: "admin" }, 409);
        const neufs = corps.droits && typeof corps.droits === "object" ? Object.entries(corps.droits) : [], table = g ? g.droits : s.droits.tous;
        if (!neufs.length || neufs.some(([k, v]) => !Object.hasOwn(DROITS, k) || (g && k === "ia") || (v !== null && typeof v !== "boolean"))) return json({ ok: false, erreur: "droits" }, 400);
        for (const [k, v] of neufs) if (v === null) delete table[k]; else table[k] = v;
        await this.sauver();
        return json(this.vueDroits(s, qui));
      }

      // Le pack des joueurs d'un serveur moddé, pour /public/pack.
      case "/pack":
        return json(s.mods ? { logiciel: s.mods.logiciel, minecraft: s.mods.minecraft, chargeur: s.mods.chargeur, pack: s.mods.pack, ...(chezLesJoueurs(s.mods) ? { modpack: s.mods.modpack } : {}) } : { pack: [] });

      // Connexion directe : le plugin Cloudex de l'hôte (avec le code du serveur) demande si un joueur
      // Java qui se connecte peut entrer. bedrock: true : un joueur Bedrock (Floodgate), dont le pseudo commence par un point.
      case "/direct/entree": {
        const pseudo = corps.pseudo, ip = corps.ip, bedrock = corps.bedrock === true;
        if (typeof pseudo !== "string" || !PSEUDO_ACCES.test(pseudo) || pseudo.startsWith(".") !== bedrock || !cleSure(pseudo)) return json({ erreur: "pseudo" }, 400);
        if (!ipValide(ip)) return json({ erreur: "ip" }, 400);
        // L'adresse tapée par le joueur (plugin récent) : un robot vise l'IP nue de la box. Plugin d'avant
        // (sans « nom ») : on ne sait pas, un pseudo jamais vu reste dehors.
        const registre = await lireRegistre(this.env);
        // Personne n'héberge : la réponse reste la même, mais seul qui gère les joueurs change la liste. Un hôte muet
        // (panne) héberge encore.
        const garde = s.verrou || s.silence || droits.joueurs, parNotreNom = nomDuServeur(corps.nom, Object.keys(registre.domaines || {}));
        // Liste pas encore faite (monde illisible pour l'instant) : on laisse entrer, comme avant.
        if (!s.acces) {
          if (garde && parNotreNom && !bedrock && noterProvisoire(s, pseudo, prefixeIp(ip), t)) await this.sauver();
          return json({ entre: true, provisoire: true });
        }
        // Un habitué entre même si toutes les places sont prises (plugins) : des robots ne le laissent pas dehors.
        const lui = propre(s.acces.joueurs, pseudo.toLowerCase());
        const r = this.entree(garde ? s : structuredClone(s), pseudo, ip, !parNotreNom, typeof corps.verifie === "boolean" ? corps.verifie : undefined, bedrock);
        const habitue = !!lui && (bedrock || corps.verifie === true || cleConnexion(s.acces.applis, prefixeIp(ip)) !== undefined || !dePassage(lui, voisins(lui, compterReseaux(s.acces))));
        if (garde) await this.sauver();
        return json(r.entre ? { ...r, ...(habitue ? { habitue } : {}) } : { ...r, message: messageEntree(r, pseudo, (registre.serveurs[salon] || {}).nom) });
      }

      // L'hôte reçoit les joueurs Java chez lui : port ouvert sur sa box (« port »), IPv4 de sa box
      // (« ip », sinon celle d'où vient l'appel). « fin » : arrêt, l'adresse est garée.
      case "/direct": {
        if (!tient()) return perdu();
        if (corps.fin === true) {
          await this.finDirect();
          return json({ ok: true, direct: false });
        }
        if (entretien()) return refus("heberger");
        const port = corps.port;
        if (!Number.isInteger(port) || port < 1024 || port > 65535) return json({ erreur: "port" }, 400);
        const vue = req.headers.get("cf-connecting-ip") || "";
        const registre = await lireRegistre(this.env);
        const place = placeDe(registre, registre.serveurs[salon]);
        if (!place) return json({ ok: true, direct: false, raison: "pas-de-dns" });
        // Jamais essayé ailleurs qu'aux ports de l'emplacement.
        if (port !== (corps.udp === true ? place.bedrock : place.java)) { await this.finDirect(); return json({ ok: true, direct: false, raison: "port" }); }
        return this.viserHote(s, salon, { ...corps, portBedrock: corps.portBedrock === place.bedrock ? place.bedrock : 0 }, vue, t);
      }

      // Avant d'héberger, sans rien réserver : le port du serveur est-il ouvert chez celui qui appelle ?
      // Seulement vers l'IP d'où vient l'appel, aux ports de ce serveur (voir motRecu).
      case "/direct/essai": {
        const ip = req.headers.get("cf-connecting-ip") || "";
        const registre = await lireRegistre(this.env);
        const place = placeDe(registre, registre.serveurs[salon]);
        if (!place || ![place.java, place.bedrock, ...(ip.includes(":") ? [PORT_PC] : [])].includes(corps.port)) return json({ ok: false, erreur: "port" }, 400);
        if (typeof corps.mot !== "string" || !/^[0-9a-f]{32}$/.test(corps.mot)) return json({ ok: false, erreur: "mot" }, 400);
        if (!ipv4Publique(ip) && !ipv6Publique(ip)) return json({ ok: false, erreur: "ip" }, 400);
        const repond = await motRecu(ip, corps.port, corps.mot);
        if (!ip.includes(":")) { s.essai = { ip, port: corps.port, ok: repond, quand: t }; await this.sauver(); }
        return json({ ok: true, joignable: repond, ip, fai: req.headers.get("x-fai") || null });
      }

      // Pour synchroDns (route /dns) : la cible de la connexion directe en cours.
      case "/direct/cible":
        return json({ direct: s.direct && !s.direct.aDefaire && s.verrou && s.verrou.jeton === s.direct.jeton ? { ip: s.direct.ip, port: s.direct.port, udp: !!s.direct.udp } : null });

      // Le site demande si une IP est reconnue (routesSite) : appli vue là, ou joueur accepté depuis là.
      case "/acces/reconnu":
        return json({ reconnu: connexionReconnue(s.acces, texte(corps.ip, 45)) });

      case "/acces/cestmoi": {
        const a = s.acces, g = s.droits && propre(s.droits.gens, qui.cle);
        // Un inconnu peut taper ce pseudo aussi : la connexion de la page, sinon la seule qui a essayé. Plusieurs : aucune.
        const venuDe = (k) => {
          const l = Object.entries((a && propre(a.venus, k)) || {}).filter(([, q]) => t - q < ACCES_VENU).map(([ip, quand]) => ({ ip, quand, ici: memeConnexion(ip, corps.ip) })).sort((x, y) => y.quand - x.quand);
          return l.find((x) => x.ici) || (l.length > 1 ? { quand: l[0].quand, ici: false, plusieurs: true } : l[0]);
        };
        if (corps.pseudo === undefined) return json({ ok: true, essais: Object.keys((a && a.venus) || {}).filter((k) => propre(a.joueurs, k)).map((k) => ({ k, v: venuDe(k) })).filter((x) => x.v)
          .map(({ k, v }) => ({ pseudo: a.joueurs[k].pseudo, quand: v.quand, ici: v.ici, ...(v.plusieurs ? { plusieurs: true } : {}) })).sort((x, y) => y.quand - x.quand) });
        const cle = texte(corps.pseudo, 17).toLowerCase(), j = a && propre(a.joueurs, cle), v = venuDe(cle);
        if (v && v.plusieurs) return json({ ok: false, erreur: "plusieurs" }, 409);
        // « quand » : celui que la page a montré. Un autre a pu essayer depuis.
        if (!j || !v || v.quand !== corps.quand) return json({ ok: false, erreur: "essai" }, 409);
        if (cleConnexion(a.ipsRefusees, v.ip) !== undefined) return json({ ok: false, erreur: "banni" }, 409);
        // L'hôte et les opérateurs ont les commandes du jeu : le lien ne suffit pas pour prendre leur pseudo.
        if (!this.estChef(g) && (await this.pseudosDePouvoir(s, salon)).has(cle)) return json({ ok: false, erreur: "garde" }, 409);
        j.ips[v.ip] = t;
        for (const vieille of Object.keys(j.ips).sort((x, y) => j.ips[y] - j.ips[x]).slice(ACCES_IPS)) delete j.ips[vieille];
        delete a.venus[cle];
        a.essais = (a.essais || []).filter((e) => e.pseudo.toLowerCase() !== cle);
        await this.sauver();
        return json({ ok: true });
      }

      // « Mes serveurs » du site (mesServeurs) : reconnu comme ci-dessus, et l'état du serveur s'il l'est.
      case "/acces/mien": {
        const reconnu = connexionReconnue(s.acces, texte(corps.ip, 45));
        return json({ reconnu, vue: reconnu ? this.vue(s) : null });
      }

      // Le code vient de changer (oublierConnexions). Un joueur entre toujours en jeu depuis les
      // connexions où il a joué, mais ni elles ni les applis vues avec l'ancien code n'ouvrent plus rien d'autre.
      case "/admin/oublier": {
        const a = s.acces;
        if (a) {
          a.applis = {};
          a.oubli = t;
          for (const j of [...Object.values(a.joueurs), ...Object.values(a.refuses)]) j.oublie = true;
          await this.sauver();
        }
        return json({ ok: true });
      }

      // L'appli se signale depuis sa connexion (en IPv4, puis en IPv6 si elle en a) : la garde à l'entrée
      // et le site la reconnaissent.
      case "/acces/jeton": {
        const ipAppli = req.headers.get("cf-connecting-ip") || "";
        if (ipValide(ipAppli) && !(t - s.acces.oubli < ACCES_OUBLI)) s.acces.applis[prefixeIp(ipAppli)] = { quand: t, pseudo: texte(corps.pseudo, 40) || null };
        this.noterPersonne(s, qui, texte(corps.pseudo, 40));
        await this.sauver();
        return json({ ok: true });
      }

      // L'appli qui héberge voit arriver un joueur qui n'est pas sur la liste (Bedrock, compte Xbox
      // vérifié) : il y entre tout seul, sauf s'il a été refusé ou banni.
      case "/acces/demande": {
        const pseudo = texte(corps.pseudo, 17);
        if (!PSEUDO_ACCES.test(pseudo) || !cleSure(pseudo)) return json({ ok: false, erreur: "pseudo" }, 400);
        const a = s.acces, cle = pseudo.toLowerCase();
        if (propre(a.refuses, cle)) return json({ ok: true, refuse: true, ...this.vue(s) });
        if (!propre(a.joueurs, cle) && (s.verrou || s.silence || droits.joueurs)) {
          if (listePleine(s, t)) return json({ ok: false, erreur: "plein" }, 409);
          a.joueurs[cle] = { pseudo, ips: {}, par: null, quand: t };
          await this.sauver();
        }
        return json({ ok: true, accepte: true, ...this.vue(s) });
      }

      // Accepter, refuser ou retirer un joueur (n'importe quelle appli qui a le code).
      case "/acces/decider": {
        if (!droits.joueurs) return refus("joueurs");
        const pseudo = texte(corps.pseudo, 17), cle = pseudo.toLowerCase(), par = texte(corps.par, 40) || null;
        const a = s.acces;
        if (!PSEUDO_ACCES.test(pseudo) || !cleSure(pseudo)) return json({ ok: false, erreur: "pseudo" }, 400);
        const d = propre(a.demandes, cle), connu = propre(a.joueurs, cle), refuse = propre(a.refuses, cle);
        // La page Joueurs du site bannit et débannit : la garde suit.
        const decision = corps.decision;
        let partage = [];
        if (decision === "bannir") {
          // Banni serveur éteint : le monde envoyé l'a déjà fait refuser, sans dire par qui.
          if (refuse) { partage = fermerConnexions(a, cle, Object.keys(refuse.ips || {}), t); refuse.par = refuse.par || par; }
          else partage = bannirAcces(a, cle, d ? d.pseudo : pseudo, t, { par });
        } else if (decision === "debannir") debannirAcces(a, cle, par, t);
        // Le personnage de « ancien » vient de passer à « pseudo » (MemeJoueur.cs) : ses connexions aussi. L'ancien pseudo reste
        // pris et renvoie au nouveau.
        else if (decision === "renommer") {
          const ancien = texte(corps.ancien, 17), cleA = ancien.toLowerCase(), av = propre(a.joueurs, cleA);
          if (!PSEUDO_ACCES.test(ancien) || !cleSure(ancien)) return json({ ok: false, erreur: "pseudo" }, 400);
          if (refuse || propre(a.refuses, cleA)) return json({ ok: false, erreur: "banni" }, 409);
          const lui = { pseudo, ips: { ...((av && av.ips) || {}), ...((connu && connu.ips) || {}) }, par: (av && av.par) || (connu && connu.par) || par, quand: t, exact: true };
          if ((av && av.oublie) || (connu && connu.oublie)) lui.oublie = true;
          for (const vieille of Object.keys(lui.ips).sort((x, y) => lui.ips[y] - lui.ips[x]).slice(ACCES_IPS)) delete lui.ips[vieille];
          a.joueurs[cle] = lui;
          if (cleA !== cle) a.joueurs[cleA] = { pseudo: ancien, ips: {}, par: null, quand: t, renomme: pseudo };
          for (const x of Object.values(a.joueurs)) if (x !== lui && x.renomme && x.renomme.toLowerCase() === cleA) x.renomme = pseudo;
        } else if (decision === "accepter") {
          if (!connu && listePleine(s, t)) return json({ ok: false, erreur: "plein" }, 409);
          const j = connu || (a.joueurs[cle] = { pseudo: d ? d.pseudo : (refuse || {}).pseudo || pseudo, ips: {}, par, quand: t });
          if (d && d.ip) { j.ips[d.ip] = t; delete a.ipsRefusees[d.ip]; }
          const r = refuse;
          if (r && r.ip) delete a.ipsRefusees[r.ip];
          // Joueur retiré puis repris : ses connexions lui reviennent.
          if (r && r.ips) for (const ip of Object.keys(r.ips)) { j.ips[ip] = r.ips[ip]; delete a.ipsRefusees[ip]; }
          if (r && r.oublie) j.oublie = true;
          for (const ip of Object.keys((r && r.essais) || {})) delete a.ipsRefusees[ip];
          delete a.demandes[cle];
          delete a.refuses[cle];
        } else if (decision === "refuser") {
          a.refuses[cle] = { pseudo: d ? d.pseudo : (connu || {}).pseudo || pseudo, par, quand: t, ip: d ? d.ip : null, ...(connu ? { ips: { ...connu.ips } } : {}), ...avantRefus(connu) };
          if (d && d.ip && !Object.values(a.joueurs).some((j) => j.ips && j.ips[d.ip])) a.ipsRefusees[d.ip] = t;
          delete a.demandes[cle];
          // Un joueur connu qui se connecte d'ailleurs : « Non » ne le retire pas de la liste.
          if (d && d.sorte === "endroit") delete a.refuses[cle]; else delete a.joueurs[cle];
        } else if (decision === "retirer") {
          // Sans demande à accepter, un joueur retiré rentrerait tout seul : il passe dans les refusés
          // (« Accepter » l'y reprend).
          if (connu) bannirAcces(a, cle, pseudo, t, { par });
          else delete a.refuses[cle];
        } else return json({ ok: false, erreur: "decision" }, 400);
        await this.sauver();
        // partage : ceux qui jouent sur la même connexion que le banni, laissée ouverte pour eux.
        return json({ ok: true, ...this.vue(s), ...(partage.length ? { partage } : {}) });
      }

      case "/prendre": {
        const machine = texte(corps.machine, 64);
        if (!machine) return json({ erreur: "machine" }, 400);
        // Même pour reprendre sa propre place après un plantage. Une appli d'avant ne dit pas pourquoi elle la prend.
        const but = propre(POUR, corps.pour) === undefined ? "heberger" : corps.pour, pour = POUR[but];
        if (pour && !droits[pour]) return refus(pour, corps.pour ? {} : { reserve: RESERVE_PERMISSION });
        if (!s.verrou && tropVieille(s, corps)) return json({ ok: false, ...this.vue(s), version: true, reserve: RESERVE_A_JOUR }, 409);
        // Reprendre son propre verrou (après un plantage) demande le jeton qu'on avait :
        // l'identifiant de machine est visible de tous dans /etat.
        if (s.verrou && (s.verrou.machine !== machine || s.verrou.jeton !== corps.ancien))
          return json({ ok: false, occupe: true, ...this.vue(s) }, 409);
        if (s.reserve && s.reserve.machine !== machine) return json({ ok: false, reserve: true, ...this.vue(s) }, 409);
        // Un autre que l'hébergeur coupé : l'appli (qui le dit par « coupureConnue ») fait confirmer,
        // car il partirait d'un monde plus ancien. Les applis d'avant passent, comme avant.
        if (s.coupure && s.coupure.machine !== machine && corps.coupureConnue === true && corps.malgreCoupure !== true)
          return json({ ok: false, ...this.vue(s), refusCoupure: true }, 409);
        // L'avertissement ne tombe que quand un serveur tourne de nouveau (/signal), à une publication, ou
        // quand l'hôte coupé a rattrapé son monde (/liberer avec « ajour ») : une préparation peut encore
        // échouer.
        if (s.verrou) finirPartie(s, s.verrou.signal);
        s.verrou = {
          machine, pseudo: texte(corps.pseudo, 40) || "?", jeton: crypto.randomUUID(),
          depuis: t, signal: t, etat: "synchro", joueurs: [], passage: null, pour: but,
        };
        s.reserve = s.silence = null;
        finirMods(s);
        noterConnus(s, [s.verrou.pseudo]);
        if (s.acces) reserverPseudos(s.acces, [s.verrou.pseudo], t);
        this.noterPersonne(s, qui, s.verrou.pseudo);
        await this.sauver();
        // Connexion directe d'un hébergeur d'avant (coupé sans /liberer) : son adresse part.
        if (s.direct) await this.finDirect();
        return json({ ok: true, jeton: s.verrou.jeton, ...this.vue(s), droits });
      }

      case "/signal": {
        if (!tient()) return perdu();
        if (entretien() && ETATS_HEBERGEMENT.includes(corps.etat)) return refus("heberger");
        s.verrou.signal = t;
        if (typeof corps.etat === "string") s.verrou.etat = texte(corps.etat, 20);
        if (s.verrou.etat !== "enligne") finirMods(s);
        // Un serveur tourne de nouveau : celui de l'hôte coupé (son monde a été rattrapé avant : envoyé
        // ou mis de côté), ou celui d'un autre qui a confirmé (ou d'une appli d'avant).
        if (SERVEUR_LANCE.includes(s.verrou.etat)) { s.coupure = s.arret = null; s.verrou.lance = true; }
        // Pourquoi il s'arrête (redit par /liberer, qui peut se perdre), et PC mis en veille juste après ce signal.
        if (RAISONS_ARRET.includes(corps.raison)) s.verrou.raison = corps.raison;
        s.verrou.veille = corps.veille === true;
        // Avancement de la préparation ou de l'envoi (étape et pourcentage), pour la page du serveur et
        // les autres PC ; absent du signal : effacé (la barre de l'hôte a disparu).
        const av = corps.avancement;
        s.verrou.avancement = av && typeof av === "object" && typeof av.texte === "string"
          ? { texte: texte(av.texte, 40), part: Number.isFinite(av.part) ? Math.max(0, Math.min(100, Math.round(av.part))) : 0 } : null;
        // Diagnostic de l'adresse chez l'hôte (on ne le joint pas) ; absent du signal : effacé.
        const so = corps.souci;
        s.verrou.souci = so && typeof so === "object" && typeof so.texte === "string"
          ? { code: texte(so.code, 20), texte: texte(so.texte, 120) } : null;
        if (Array.isArray(corps.joueurs)) {
          s.verrou.joueurs = corps.joueurs.slice(0, 100).map((j) => texte(j, 40));
          noterConnus(s, s.verrou.joueurs);
          // Un joueur du réseau de l'hôte ne passe pas par la garde : son pseudo est retenu ici.
          if (s.acces && s.verrou.etat === "enligne") reserverPseudos(s.acces, s.verrou.joueurs, t);
        }
        if (s.verrou.etat === "enligne") noterPresents(s, s.verrou.joueurs, t);
        else finirPartie(s, t);
        const rg = corps.reglages;
        s.verrou.reglages = rg && typeof rg === "object" && JSON.stringify(rg).length < 4000 ? rg : null;
        await this.sauver();
        this.rangerPresences(s, salon);
        // Un réglage changé par un autre PC : donné à l'hôte jusqu'à ce qu'il réponde (reglagesFaits).
        const d = this.demande && this.demande.jeton === s.verrou.jeton ? this.demande : null, faits = corps.reglagesFaits;
        if (d && faits && faits.n === d.n) d.fait = { erreur: faits.erreur ? texte(faits.erreur, 200) : null,
          redemarrage: Array.isArray(faits.redemarrage) ? faits.redemarrage.slice(0, 60).map((k) => texte(k, 40)) : [] };
        if (d) d.prise = true;
        return json({ ok: true, ...this.vue(s), droits, ...(t < this.reglagesOuverts ? { reglagesOuverts: true } : {}),
          ...(d && !d.fait ? { demandeReglages: { n: d.n, pseudo: d.pseudo, valeurs: d.valeurs, ...(d.logo === undefined ? {} : { logo: d.logo }) } } : {}) });
      }

      // Réglages changés pendant qu'un autre héberge (Reglages.cs) : l'appli de l'hôte les applique à son
      // prochain signal.
      // POST { valeurs, logo, pseudo } rend le numéro de la demande ; GET ?n= dit si elle est faite ; POST { annule: n } la retire si
      // l'hôte ne l'a pas prise ; POST { regarde: true } : quelqu'un a les réglages ouverts.
      case "/reglages": {
        const d = this.demande;
        if (req.method !== "POST" || corps.annule) {
          const n = Number(corps.annule || url.searchParams.get("n"));
          if (!d || d.n !== n) return json({ ok: false, erreur: "demande" }, 404);
          if (corps.annule && !d.fait && !d.prise) this.demande = null;
          return json({ ok: true, fait: d.fait, prise: !!d.prise });
        }
        if (corps.regarde) { this.reglagesOuverts = t + REGLAGES_OUVERTS; return json({ ok: true }); }
        if (!droits.reglages) return json({ ok: false, raison: "droit" }, 409);
        if (!s.verrou || s.verrou.etat !== "enligne") return json({ ok: false, raison: "eteint" }, 409);
        if (!s.verrou.reglages) return json({ ok: false, raison: "ancien" }, 409);
        if (d && !d.fait && d.jeton === s.verrou.jeton && t - d.quand < DEMANDE_REGLAGES) return json({ ok: false, raison: "occupe" }, 409);
        const valeurs = corps.valeurs && typeof corps.valeurs === "object" ? corps.valeurs : {};
        const logo = typeof corps.logo === "string" ? corps.logo : undefined;
        if (JSON.stringify(valeurs).length > 2000 || (logo || "").length > 70000) return json({ ok: false, raison: "taille" }, 413);
        this.demande = { n: Math.max(t, d ? d.n + 1 : 0), jeton: s.verrou.jeton, quand: t, pseudo: texte(corps.pseudo, 40) || null, valeurs, logo, fait: null };
        this.reglagesOuverts = t + REGLAGES_OUVERTS;
        return json({ ok: true, n: this.demande.n });
      }

      case "/passer": {
        if (!tient()) return perdu();
        s.verrou.passage = corps.actif ? { depuis: t, candidat: null } : null;
        await this.sauver();
        return json({ ok: true, ...this.vue(s) });
      }

      case "/candidater": {
        const machine = texte(corps.machine, 64);
        if (!s.verrou || !s.verrou.passage) return json({ ok: false, raison: "pas-de-passage", ...this.vue(s) }, 409);
        if (s.verrou.machine === machine) return json({ ok: false, raison: "hebergeur", ...this.vue(s) }, 409);
        if (corps.maj !== true && tropVieille(s, corps)) return json({ ok: false, raison: "version", ...this.vue(s) }, 409);
        const c = s.verrou.passage.candidat;
        if (!c && !droits.heberger) return json({ ok: false, raison: "droit", ...this.vue(s), droits }, 409);
        if (c && c.machine !== machine) return json({ ok: false, raison: "deja-pris", ...this.vue(s) }, 409);
        // precharge : le repreneur récupère le monde pendant que le serveur tourne ; pret : la génération
        // qu'il a déjà. maj : il dit où il en est, sans jamais se réinscrire (il a pu renoncer entre-temps).
        if (corps.maj === true && !c) return json({ ok: false, raison: "pas-candidat", ...this.vue(s) }, 409);
        const pret = Number.isFinite(corps.pret) ? corps.pret : null;
        // battement : l'appli du repreneur rappelle toutes les 10 s tant qu'elle attend (charger()
        // retire un repreneur muet). Une appli d'avant ne l'envoie pas : elle n'est jamais retirée.
        if (c) {
          c.vu = t;
          if (corps.battement === true) c.bat = true;
          if (typeof corps.precharge === "boolean") c.precharge = corps.precharge;
          if (pret !== null) c.pret = pret;
        } else {
          s.verrou.passage.candidat = { machine, pseudo: texte(corps.pseudo, 40) || "?", depuis: t, vu: t, bat: corps.battement === true,
            precharge: corps.precharge === true, pret: pret || 0 };
        }
        await this.sauver();
        return json({ ok: true, ...this.vue(s) });
      }

      case "/renoncer": {
        const machine = texte(corps.machine, 64);
        const p = s.verrou && s.verrou.passage;
        if (p && p.candidat && p.candidat.machine === machine) p.candidat = null;
        if (s.reserve && s.reserve.machine === machine) s.reserve = null;
        await this.sauver();
        return json({ ok: true, ...this.vue(s) });
      }

      case "/liberer": {
        if (!tient()) return perdu();
        const c = s.verrou.passage && s.verrou.passage.candidat;
        s.reserve = corps.passer && c ? { machine: c.machine, pseudo: c.pseudo, jusqua: t + RESERVE } : null;
        // « ajour » : ce PC et le cloud ont le même monde (rattrapage fini) : plus rien à attendre de lui.
        if (corps.ajour === true && s.coupure && s.coupure.machine === s.verrou.machine) s.coupure = null;
        // Pourquoi le serveur s'est éteint, pour ceux qui y jouaient (page du site). Une appli d'avant ne le dit pas.
        if (s.verrou.lance && !s.reserve) s.arret = { pseudo: s.verrou.pseudo, quand: t, raison: RAISONS_ARRET.includes(corps.raison) ? corps.raison : s.verrou.raison || null };
        finirPartie(s, t, corps.raison);
        s.verrou = null;
        finirMods(s);
        if (s.elaguee !== s.generation) this.elaguer(s, salon);
        await this.sauver();
        this.rangerPresences(s, salon, true);
        await this.finDirect();
        return json({ ok: true, ...this.vue(s) });
      }

      case "/monde": {
        if (req.method === "GET") {
          const gen = parseInt(url.searchParams.get("generation") || s.generation);
          if (!gen) return json({ generation: 0, fichiers: {} });
          const m = await lireJson(this.env.SEAU, salon + "/mondes/" + gen + ".json");
          return m ? json(m) : json({ erreur: "absent" }, 404);
        }
        const r = await this.publier(s, salon, corps);
        if (!r.ok || !s.manques) return r;
        // publier ne regarde que les objets nouveaux : ceux qui manquaient sont peut-être revenus, ou plus cités.
        const generation = s.generation, fichiers = corps.fichiers || {};
        await manquants(this.env.SEAU, salon + "/objets/", [...hashesDe({ fichiers })], 300)
          .then((absents) => this.noterManques(s, generation, compterFichiers(fichiers, new Set(absents)))).catch(() => {});
        return json({ ok: true, ...this.vue(s) });
      }

      // Fichiers du monde effacés à la main dans R2, et ce qui peut les remplacer (« Réparer » de l'appli).
      case "/monde/manques": {
        if (req.method !== "POST") return json({ erreur: "methode" }, 405);
        const voulus = corps.fichiers == null ? null : corps.fichiers, generation = s.generation;
        if (voulus && (typeof voulus !== "object" || !manifesteValide(voulus, voulus))) return json({ ok: false, erreur: "chemins" }, 400);
        const r = await manquesDuMonde(this.env.SEAU, salon, generation, voulus);
        if (!voulus) await this.noterManques(s, generation, Math.max(Object.keys(r.manquants).length, r.manifeste ? 0 : 1));
        return json({ ok: true, generation, ...r });
      }

      // Ce que le ménage de nuit a vu manquer (interne, comme /admin/menage).
      case "/admin/manques":
        await this.noterManques(s, corps.generation, corps.manques);
        return json({ ok: true });

      // Personnages envoyés par les joueurs d'un jeu retiré : plus rien n'en écrit, mais le ménage
      // les lit pour ne pas effacer ceux d'une partie gardée.
      case "/personnages":
        return json({ personnages: Object.values(s.personnages || {}), majPersonnages: s.majPersonnages || 0, generation: s.generation });

      case "/mondes": {
        // « par » : qui l'a envoyée (absente des plus anciennes).
        const gens = (await listerTout(this.env.SEAU, salon + "/mondes/", { include: ["customMetadata"] }))
          .map((o) => ({ generation: parseInt(o.key.split("/").pop()), date: o.uploaded.getTime(), taille: o.size,
            par: (o.customMetadata && o.customMetadata.par) || null, retour: estRetour(o) }))
          .filter((g) => g.generation > 0).sort((a, b) => b.generation - a.generation);
        // Celles que le ménage gardera seulement : entre deux ménages, la liste ne se remplit pas
        // d'un point toutes les 2 min.
        const retours = await this.retours(salon);
        if (!retours) return json({ generations: [], retours });
        const gardees = generationsAGarder(gens.map((g) => ({ n: g.generation, date: g.date, retour: g.retour })), Date.now(), retours, false);
        return json({ generations: gens.filter((g) => gardees.has(g.generation)).map(({ retour, ...g }) => g), retours });
      }

      // Le choix « Retours en arrière » vient de changer (routeRetours).
      case "/admin/elaguer":
        this.elaguer(s, salon, true);
        return json({ ok: true });

      // Ménage, appelé par le Worker seulement. N'efface que si rien n'a été publié depuis le
      // repère, et dans le même tour que publier : aucune génération ne peut citer un objet au moment où il
      // part.
      case "/admin/menage": {
        let reponse;
        await this.ctx.blockConcurrencyWhile(async () => {
          if (s.generation !== corps.generation || (s.majPersonnages || 0) !== corps.majPersonnages) { reponse = json({ ok: false, change: true }); return; }
          // Une version publiée depuis le repère cite peut-être un de ces objets.
          const publies = hashesDe(await lireJson(this.env.SEAU, clePubliee(salon)));
          const cles = (Array.isArray(corps.cles) ? corps.cles : []).filter((c) => typeof c === "string" && c.startsWith(salon + "/objets/")
            && !publies.has(c.split("/").pop())).slice(0, 1000);
          if (cles.length) await this.env.SEAU.delete(cles);
          reponse = json({ ok: true, effaces: cles.length });
        });
        return reponse;
      }

      // Admin seulement (vérifié par le Worker). { fichiers } remplace la version publiée, { fin: true } n'en
      // laisse plus. « retires » :
      // { chemin, h } des jars publiés avant et plus maintenant ; l'appli ne les efface que s'ils sont restés tels que publiés.
      case "/publiee": {
        let reponse;
        await this.ctx.blockConcurrencyWhile(async () => {
          const avant = (await lireJson(this.env.SEAU, clePubliee(salon))) || { version: 0, fichiers: {}, retires: [] };
          const fichiers = corps.fin === true ? {} : corps.fichiers;
          if (!fichiers || typeof fichiers !== "object" || !manifesteValide(fichiers)) { reponse = json({ ok: false, erreur: "chemins" }, 400); return; }
          const chemins = Object.keys(fichiers), refuses = chemins.filter(nonPubliable);
          if (refuses.length) { reponse = json({ ok: false, erreur: "donnees", refuses: refuses.slice(0, 20) }, 400); return; }
          if (corps.fin !== true && !chemins.length || chemins.length > PUBLIEE_MAX) { reponse = json({ ok: false, erreur: "nombre" }, 400); return; }
          const absents = await manquants(this.env.SEAU, salon + "/objets/", [...hashesDe({ fichiers })]);
          if (absents.length) { reponse = json({ ok: false, manquants: absents }, 409); return; }
          const ici = new Set(chemins.map((c) => c.toLowerCase()));
          const publies = new Map([...avant.retires, ...(avant.anciens || [])].map((x) => [x.chemin, x.h]));
          for (const [c, f] of Object.entries(avant.fichiers)) publies.set(c, f.h);
          const jars = [...publies].filter(([c]) => /^plugins\/([^/]+\.jar|NE-PAS-METTRE-A-JOUR\.txt)$/i.test(c) && !ici.has(c.toLowerCase()))
            .map(([chemin, h]) => ({ chemin, h }));
          // Après « fin », ils ne servent qu'à la prochaine version publiée.
          const publiee = { version: avant.version + 1, date: t, fichiers, ...(corps.fin === true ? { retires: [], anciens: jars } : { retires: jars }) };
          await this.env.SEAU.put(clePubliee(salon), JSON.stringify(publiee));
          reponse = json({ ok: true, ...publiee });
        });
        return reponse;
      }

      // Admin seulement. Revient à la dernière génération dont le manifeste existe encore (0 s'il n'y en a
      // plus). Rien n'est effacé, la prochaine publication prend le numéro suivant.
      case "/admin/reparer": {
        if (s.verrou) return json({ ok: false, occupe: true, ...this.vue(s) }, 409);
        if (!s.generation || await this.env.SEAU.head(salon + "/mondes/" + s.generation + ".json"))
          return json({ ok: true, inchange: true, ...this.vue(s) });
        const gens = (await listerTout(this.env.SEAU, salon + "/mondes/"))
          .map((o) => parseInt(o.key.split("/").pop())).filter((g) => g > 0 && g < s.generation);
        const gen = gens.length ? Math.max(...gens) : 0;
        const m = gen ? await lireJson(this.env.SEAU, salon + "/mondes/" + gen + ".json") : null;
        const avant = s.generation;
        s.derniere = Math.max(s.derniere || 0, avant);   // un numéro ne sert jamais deux fois
        s.generation = gen;
        const liste = m && m.fichiers && m.fichiers[LISTE_MODS];
        s.mods = liste ? await modsDuMonde(this.env, salon, liste.h) : null;
        delete s.modsApres;
        s.majMonde = m ? m.date : 0;
        s.parQui = m ? m.par : null;
        s.parJeton = null;
        s.reserve = null;
        await this.sauver();
        return json({ ok: true, avant, ...this.vue(s) });
      }
    }
    return json({ erreur: "route" }, 404);
  }

  // Seul le détenteur du verrou publie, à partir de la génération courante, et tous les fichiers cités
  // doivent déjà être dans R2. Une base plus ancienne passe si la génération courante vient du même verrou :
  // sa réponse s'était perdue.
  async publier(s, salon, corps) {
    let reponse;
    await this.ctx.blockConcurrencyWhile(async () => {
      if (!s.verrou || s.verrou.jeton !== corps.jeton) { reponse = json({ ok: false, perdu: true, ...this.vue(s) }, 409); return; }
      if (corps.base !== s.generation && s.parJeton !== corps.jeton) { reponse = json({ ok: false, conflit: true, ...this.vue(s) }, 409); return; }
      const fichiers = corps.fichiers || {};
      if (Object.keys(fichiers).length > MANIFESTE_FICHIERS || JSON.stringify(fichiers).length > MANIFESTE_MAX) { reponse = json({ ok: false, erreur: "trop-de-fichiers" }, 413); return; }
      const avant = s.generation ? await lireJson(this.env.SEAU, salon + "/mondes/" + s.generation + ".json") : null;
      if (!manifesteValide(fichiers, avant && avant.fichiers)) { reponse = json({ ok: false, erreur: "chemins" }, 400); return; }
      // Une génération sans monde ne remplace jamais une génération qui en a un : chaque PC
      // effacerait le sien en la récupérant (dossier du serveur disparu chez celui qui publie).
      if (avant && aUnMonde(avant.fichiers) && !aUnMonde(fichiers)) { reponse = json({ ok: false, erreur: "monde-absent" }, 400); return; }
      const connus = hashesDe(avant);
      const nouveaux = [...hashesDe({ fichiers })].filter((h) => !connus.has(h));
      const absents = await manquants(this.env.SEAU, salon + "/objets/", nouveaux);
      if (absents.length) { reponse = json({ ok: false, manquants: absents }, 409); return; }
      const liste = fichiers[LISTE_MODS];
      // Pendant une partie, le pack reste celui des mods qui tournent : une liste changée en jeu ne sert qu'au
      // prochain démarrage, et le monde repart après l'arrêt.
      const mods = !liste ? null : [s.mods, s.modsApres].find((m) => m && m.h === liste.h && m.logiciel !== "inconnu") || await modsDuMonde(this.env, salon, liste.h);
      const enJeu = mods && s.mods && s.mods !== mods && s.mods.logiciel !== "inconnu" && s.verrou.etat === "enligne";
      const t = Date.now();
      const gen = Math.max(s.generation, s.derniere || 0) + 1;
      const manifeste = { generation: gen, base: s.generation, date: t, par: s.verrou.pseudo, fichiers };
      await this.env.SEAU.put(salon + "/mondes/" + gen + ".json", JSON.stringify(manifeste),
        { customMetadata: { par: String(s.verrou.pseudo || "").slice(0, 64), ...(s.verrou.pour === "sauvegardes" ? { retour: "1" } : {}) } });
      s.generation = gen;
      s.genre = genreDe(fichiers);
      if (enJeu) s.modsApres = mods;
      else { s.mods = mods; delete s.modsApres; }
      s.majMonde = t;
      s.parQui = s.verrou.pseudo;
      s.parJeton = s.verrou.jeton;
      s.verrou.signal = t;
      s.coupure = null;   // le monde du cloud a changé : l'avertissement ne vaut plus
      if (s.acces) await this.suivreListes(s.acces, salon, fichiers).catch(() => {});   // relu au prochain envoi
      if (gen - (s.elaguee || 0) >= ELAGUER_TOUTES) this.elaguer(s, salon);
      await this.sauver();
      reponse = json({ ok: true, ...this.vue(s) });
    });
    return reponse;
  }

  // Les présences finies partent dans R2, par paquets : toutes les 20 min, ou « vite » quand l'hôte s'arrête. Jamais attendu : pendant un
  // appel à R2, une autre requête peut changer l'hôte.
  async rangerPresences(s, salon, vite) {
    const lot = (s.presences || []).slice(), t = Date.now();
    if (!lot.length || this.range || (!vite && t - (s.presencesLe || 0) < 20 * 60000)) return;
    this.range = true;
    s.presencesLe = t;
    try {
      for (const mois of new Set(lot.map((x) => jourDeJeu(x.a * 1000).slice(0, 7)))) {
        const cle = salon + "/presences/" + mois + ".json", f = (await lireJson(this.env.SEAU, cle)) || { v: 1, joueurs: [], hotes: [] };
        const deja = new Set([...f.joueurs, ...f.hotes].map((x) => JSON.stringify(x)));   // un rangement coupé avant d'être noté recommence
        for (const { hote, qui, a, d, raison } of lot.filter((x) => jourDeJeu(x.a * 1000).startsWith(mois))) {
          const x = [qui, a, d, ...(raison ? [raison] : [])];
          if (!deja.has(JSON.stringify(x))) (hote ? f.hotes : f.joueurs).push(x);
        }
        await this.env.SEAU.put(cle, JSON.stringify(f));
      }
      const faites = new Set(lot);
      s.presences = s.presences.filter((x) => !faites.has(x));
      await this.sauver();
    } catch (e) { console.error("présences de " + salon + " pas rangées", e && e.message); }
    this.range = false;
  }

  // Le ménage de ce serveur sans attendre la nuit : une partie de quelques heures laisse des Go de versions. À part
  // (calculer), et sans faire attendre celui qui publie. noter : la place comptée remplace celle de la nuit.
  elaguer(s, salon, noter) {
    s.elaguee = s.generation;
    calculer(this.env, "menage", salon, new Request("https://coordinateur/menage?" + new URLSearchParams({ dossier: salon })))
      .then((r) => (r.ok ? r.json() : null)).then(async (compte) => {
        const place = noter && compte && await lireJson(this.env.SEAU, PLACE);
        if (place) await this.env.SEAU.put(PLACE, JSON.stringify({ ...place, serveurs: { ...place.serveurs, [salon]: compte } }));
      }).catch((e) => console.error("ménage de " + salon + " en partie", e && e.message));
  }

  // Le choix « Retours en arrière » de ce serveur ; 0 : désactivés.
  async retours(salon) {
    const registre = await lireRegistre(this.env);
    return retoursDe(registre, registre.serveurs[salon] || {});
  }
}

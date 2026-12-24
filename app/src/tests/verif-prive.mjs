// Rien de privé dans ce dépôt public : ni le domaine de l'admin, ni un pseudo de ses potes, ni le nom d'un de leurs serveurs.
// Les noms cherchés n'y sont que sous forme d'empreintes : en ajouter un, node verif-prive.mjs --empreinte <nom>.
// Lit les fichiers suivis par git (noms compris), jars à part ; une classe Java se lit dans ses sources.
// Usage : node verif-prive.mjs <racine du dépôt>
import { createHash } from "node:crypto";
import { execFileSync } from "node:child_process";
import { readFileSync } from "node:fs";
import { join } from "node:path";

const simple = (t) => t.normalize("NFD").replace(/[^\p{L}\p{N}]/gu, "").toLowerCase();
const empreinte = (m) => createHash("sha256").update("cloudex:" + m).digest("hex").slice(0, 20);
const PRIVES = new Set([
  "2fd17b9484130d700b0b", "3383d5d6744747c3fec9", "4a5ff7430447c0b6e664", "4e988123a598ec441a30",
  "5cdffd2cb32a5b46df1e", "5e670ef0fd0c4507093d", "63212a6a1c623521a2ac", "7a21162139ab58abac73",
  "7da7e2258639454e2e36", "8ad0afcac446ccce4c9b", "b181835073eec798ca64", "c589a7e68292b7d0f8bb",
  "dd7bed9d6fe07c418553", "e6d930af83f20ef0ba71", "ed2a2e441f87ffe89f07", "f17c490f05dcd12dcc15",
  "f9ea6ab01251fd40a68c", "fb901236ca7cc54e4060",
]);
const racine = process.argv[2], vus = new Map();
const prive = (m) => { if (!vus.has(m)) vus.set(m, PRIVES.has(empreinte(m))); return vus.get(m); };
// Un nom s'écrit d'un bloc ou coupé en quatre au plus (« un_deux », « un-deux-trois »). Collé à d'autres lettres, il
// n'est pas vu, sauf derrière un « \\n » de chaîne de texte.
function cherche(texte) {
  const sans = texte.replace(/\\[nrt]/g, " ");
  if (sans !== texte && cherche(sans)) return true;
  const mots = (texte.match(/[\p{L}\p{N}]+/gu) || []).map(simple);
  return mots.some((_, i) => {
    for (let n = 1, nom = ""; n <= 4 && i + n <= mots.length; n++) {
      nom += mots[i + n - 1];
      if (nom.length > 40) return false;
      if (nom.length > 3 && prive(nom)) return true;
    }
    return false;
  });
}
if (process.argv[2] === "--empreinte") {
  const nom = process.argv.slice(3).join(" "), h = empreinte(simple(nom));
  PRIVES.add(h); vus.clear();
  if (!cherche(nom)) { console.log("trop court, ou coupé en plus de quatre : il ne serait jamais trouvé"); process.exit(1); }
  console.log(h); process.exit(0);
}
let fautes = 0;
const suivis = execFileSync("git", ["-C", racine, "ls-files", "-z"], { maxBuffer: 1 << 26 }).toString().split("\0").filter(Boolean);
for (const f of suivis) {
  if (cherche(f)) { console.log("ECHEC " + f + " : nom de fichier privé"); fautes++; }
  let octets;
  try { octets = readFileSync(join(racine, f)); } catch { continue; }   // effacé, pas encore commité
  if (octets.subarray(0, 8000).includes(0)) continue;
  octets.toString().split("\n").forEach((l, i) => { if (cherche(l)) { console.log("ECHEC " + f + ":" + (i + 1) + " : un nom privé"); fautes++; } });
}
if (!fautes) console.log("OK    " + suivis.length + " fichiers, aucun nom privé");
process.exit(fautes ? 1 : 0);

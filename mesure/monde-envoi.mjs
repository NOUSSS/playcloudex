// Monde de N régions d'après de vraies (Paper) : chaque région a son fichier entities et poi. Les 60 premières sont de vraies
// copies distinctes ; les autres sont des liens vers le même fichier de même taille (leur contenu n'est jamais relu).
// node monde.mjs <source world Paper> <sortie> <N>
import fs from "node:fs"; import path from "node:path"; import { createHash } from "node:crypto";
const [src, sortie, n] = process.argv.slice(2), N = Number(n), REELS = process.env.REELS ? Number(process.env.REELS) : Math.min(60, N), DEC = Number(process.env.DECALAGE || 0);
fs.rmSync(sortie, { recursive: true, force: true }); for (const d of ["region", "entities", "poi"]) fs.mkdirSync(path.join(sortie, "world", d), { recursive: true });
const vraies = fs.readdirSync(path.join(src, "region")).filter((f) => fs.statSync(path.join(src, "region", f)).size > 5e6 && fs.existsSync(path.join(src, "entities", f)));
if (!vraies.length) throw new Error("aucune vraie région"); const cote = Math.ceil(Math.sqrt(N)), liste = [], index = [];
for (let i = 0; i < N; i++) { const nom = "r." + (i % cote - (cote >> 1) + DEC) + "." + (Math.floor(i / cote) - (cote >> 1)) + ".mca", v = vraies[i % vraies.length]; liste.push("world/region/" + nom);
  for (const d of ["region", "entities", "poi"]) { const s = path.join(src, d, v), c = path.join(sortie, "world", d, nom); if (!fs.existsSync(s)) continue;
    if (i < REELS) { const b = fs.readFileSync(s); if (b.length > 8192) b.writeUInt32BE(i + 1, 8188); fs.writeFileSync(c, b); }
    else { const ln = path.join(sortie + "-liens", d + v); if (!fs.existsSync(ln)) { fs.mkdirSync(sortie + "-liens", { recursive: true }); fs.copyFileSync(s, ln); } fs.linkSync(ln, c);
      const st = fs.statSync(ln, { bigint: true }), t = st.size;
      index.push(JSON.stringify("world/" + d + "/" + nom) + `:{"t":${t},"d":${st.mtimeNs / 100n + 621355968000000000n},"h":"${createHash("sha256").update(d + nom).digest("hex")}"}`); } } }
fs.rmSync(sortie + "-etat", { recursive: true, force: true }); fs.mkdirSync(sortie + "-etat"); fs.writeFileSync(sortie + "-etat/index.json", "{" + index.join(",") + "}");
fs.writeFileSync(sortie + "-region.json", JSON.stringify(liste)); console.log(N, "régions,", vraies.length, "modèles");

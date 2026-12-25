// Réécrit K tronçons (110) dans M régions, comme Paper à chaque sauvegarde : le NBT change de quelques octets (LastUpdate),
// le tronçon recompressé (zlib 6) prend de nouveaux secteurs libres. node muter.mjs <monde> <M> <graine> [K]
import fs from "node:fs"; import zlib from "node:zlib"; import path from "node:path";
const [monde, M, graine, K = 110] = process.argv.slice(2).map((x, i) => i ? Number(x) : x);
const liste = JSON.parse(fs.readFileSync(monde + "-region.json")).slice(0, M);
for (const rel of liste) for (const [sous, k] of [["region", K], ["entities", 20]]) {
  const f = path.join(monde, rel.replace("/region/", "/" + sous + "/")); if (!fs.existsSync(f)) continue;
  let r = fs.readFileSync(f); const la = []; for (let i = 0; i < 1024; i++) if (r.readUInt32BE(4 * i)) la.push(i);
  const pris = new Uint8Array(Math.ceil(r.length / 4096) + 40000); pris[0] = pris[1] = 1;
  for (const i of la) { const v = r.readUInt32BE(4 * i); for (let s = 0; s < (v & 255); s++) pris[(v >>> 8) + s] = 1; }
  const depart = Math.floor(la.length / 3);
  for (const i of la.slice(depart, depart + k)) {
    const v = r.readUInt32BE(4 * i), o = (v >>> 8) * 4096, n = r.readUInt32BE(o); if (r[o + 4] !== 2) continue;
    const nbt = zlib.inflateSync(r.subarray(o + 5, o + 4 + n)); let p = nbt.indexOf("LastUpdate"); p = p < 0 ? nbt.length - 20 : p + 10; nbt.writeUInt32BE(graine * 2400, p + 4);
    const z = zlib.deflateSync(nbt, { level: 6 }), ns = Math.ceil((z.length + 5) / 4096);
    let d = 2; for (let libre = 0; ; d++) { libre = pris[d] ? 0 : libre + 1; if (libre === ns) { d -= ns - 1; break; } }
    if ((d + ns) * 4096 > r.length) r = Buffer.concat([r, Buffer.alloc((d + ns) * 4096 - r.length)]);
    for (let s = 0; s < ns; s++) pris[d + s] = 1; for (let s = 0; s < (v & 255); s++) pris[(v >>> 8) + s] = 0;
    r.fill(0, d * 4096, (d + ns) * 4096); r.writeUInt32BE(z.length + 1, d * 4096); r[d * 4096 + 4] = 2; z.copy(r, d * 4096 + 5); r.writeUInt32BE((d << 8 | ns) >>> 0, 4 * i); r.writeUInt32BE(1.8e9 + graine * 120, 4096 + 4 * i);
  }
  fs.writeFileSync(f, r);
}
// les petits fichiers qui changent toujours
for (const n of ["world/level.dat", "world/playerdata/a.dat", "world/stats/a.json", "world/advancements/a.json", "world/data/raids.dat", "plugins/Cloudex/fiche.json"]) { fs.mkdirSync(path.dirname(path.join(monde, n)), { recursive: true }); fs.writeFileSync(path.join(monde, n), Buffer.concat([Buffer.from(n + graine), Buffer.alloc(6000, "x" + graine)])); }

// Coût de chaque étape de routeDifference dans le vrai workerd (miniflare) : processeur du processus workerd.
// node micro-workerd.mjs <region.mca> [réps]
import { createRequire } from "node:module"; import fs from "node:fs"; import { execSync } from "node:child_process";
const { Miniflare } = createRequire(process.env.MF + "/x.js")("miniflare");
let r = fs.readFileSync(process.argv[2]); r = Buffer.concat([r, Buffer.alloc((4096 - r.length % 4096) % 4096)]); const N = Number(process.argv[3] || 5);
const script = `import * as zlib from "node:zlib"; import { createHash } from "node:crypto"; const C = zlib.constants;
let f, g1, gl;
const hexDe = (t) => [...new Uint8Array(t)].map((b) => b.toString(16).padStart(2, "0")).join("");
async function lireBorne(flux) { const m = []; let t = 0; for await (const v of flux) { m.push(v); t += v.length; } const o = new Uint8Array(t); let p = 0; for (const x of m) { o.set(x, p); p += x.length; } return [o, m.length]; }
${fs.readFileSync(process.env.CANDIDAT || "/tmp/chasse/envoi2-outils/candidat.js", "utf8")}
const E = {
  rien: () => 0,
  gz1: () => (g1 = zlib.gzipSync(f, { level: 1 })).length, gz0: () => zlib.gzipSync(f, { level: 0 }).length,
  rle: () => zlib.gzipSync(f, { level: 1, strategy: C.Z_RLE }).length, huff: () => zlib.gzipSync(f, { level: 1, strategy: C.Z_HUFFMAN_ONLY }).length,
  gz1gros: () => zlib.gzipSync(f, { level: 1, chunkSize: 16 << 20 }).length,
  leger: () => (gl = gzipLeger(f)).length,
  flux: async () => (await lireBorne(new Response(f).body.pipeThrough(new CompressionStream("gzip"))))[0].length,
  gunzip1: async () => (await lireBorne(new Response(g1).body.pipeThrough(new DecompressionStream("gzip"))))[1],
  gunzipL: async () => (await lireBorne(new Response(gl).body.pipeThrough(new DecompressionStream("gzip"))))[1],
  gunzipSync1: () => zlib.gunzipSync(g1).length, gunzipSyncL: () => zlib.gunzipSync(gl).length,
  sha: async () => (await crypto.subtle.digest("SHA-256", f)).byteLength, shaNode: () => createHash("sha256").update(f).digest().length,
  conforme1: async () => { const e = new crypto.DigestStream("SHA-256"); await new Response(g1).body.pipeThrough(new DecompressionStream("gzip")).pipeTo(e); return hexDe(await e.digest).slice(0, 8); },
  conformeL: async () => { const e = new crypto.DigestStream("SHA-256"); await new Response(gl).body.pipeThrough(new DecompressionStream("gzip")).pipeTo(e); return hexDe(await e.digest).slice(0, 8); },
  empreintes: () => { const n = Math.ceil(f.length / 4096), e = new Uint8Array(n * 8); for (let i = 0; i < n; i++) e.set(createHash("sha256").update(f.subarray(i * 4096, (i + 1) * 4096)).digest().subarray(0, 8), i * 8); return n; },
  gunzipAB: async () => (await new Response(new Response(g1).body.pipeThrough(new DecompressionStream("gzip"))).arrayBuffer()).byteLength,
  gunzipBYOB: async () => { const l = new Response(g1).body.pipeThrough(new DecompressionStream("gzip")).getReader({ mode: "byob" }); let t = 0; for (;;) { const { done, value } = await l.readAtLeast(1 << 20, new Uint8Array(1 << 20)); if (value) t += value.length; if (done) return t; } },
  gunzipBloc: () => zlib.gunzipSync(g1, { chunkSize: f.length + 64 }).length, gunzipBlocL: () => zlib.gunzipSync(gl, { chunkSize: f.length + 64 }).length,
  fluxNode: async () => { const g = zlib.createGunzip({ chunkSize: 1 << 20 }), h = createHash("sha256"); g.end(gl); for await (const m of g) h.update(m); return h.digest("hex").slice(0, 8); },
  parBouts: async () => { const h = createHash("sha256"); await new Promise((ok, non) => { const g = zlib.createGunzip({ chunkSize: 1 << 20 }); g.on("data", (m) => h.update(m)); g.on("end", ok); g.on("error", non); g.end(gl); }); return h.digest("hex").slice(0, 8); },
  actuel: async () => hexDe(await crypto.subtle.digest("SHA-256", zlib.gunzipSync(gl, { chunkSize: f.length + 64, maxOutputLength: 2 * f.length + 65536 }))).slice(0, 8),
  crc: () => zlib.crc32 ? zlib.crc32(f) : "absent",
};
export default { async fetch(q) { const u = new URL(q.url); if (q.method === "PUT") { f = new Uint8Array(await q.arrayBuffer()); return new Response("ok"); }
  const n = u.searchParams.get("n"), e = E[u.pathname.slice(1)]; let x; try { for (let i = 0; i < n; i++) x = await e(); } catch (y) { return new Response("ERREUR " + y.stack); } return new Response(String(x)); } }`;
const mf = new Miniflare({ modules: true, script, compatibilityDate: "2026-06-01", compatibilityFlags: ["nodejs_compat"] }); await mf.ready;
const cpu = () => 0;
await mf.dispatchFetch("http://x/", { method: "PUT", body: r }); console.log("région", (r.length / 1048576).toFixed(2), "Mo");
const n = 5; const etapes = (process.env.ETAPES || "rien gz1 gz1gros gz0 rle huff leger flux gunzip1 gunzipL gunzipSync1 gunzipSyncL sha shaNode conforme1 conformeL empreintes crc").split(" ");
for (const e of etapes) { const t = [], h = []; let x; for (let i = 0; i < N; i++) { const c = cpu(), d = performance.now(); x = await (await mf.dispatchFetch("http://x/" + e + "?n=" + n)).text(); h.push((performance.now() - d) / n); t.push((cpu() - c) / n); }
  t.sort((a, b) => a - b); h.sort((a, b) => a - b); console.log(e.padEnd(12), "horloge", h[N >> 1].toFixed(1).padStart(6), "ms [" + h[0].toFixed(0) + "-" + h[N - 1].toFixed(0) + "]  processeur", t[N >> 1].toFixed(0).padStart(4), "ms  →", x.slice(0, 300)); }
await mf.dispose();

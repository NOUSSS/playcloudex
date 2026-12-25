// node monde.mjs <dossier des objets> <suffixe> <liste> <nombre> <octets>
import fs from "node:fs"; import zlib from "node:zlib"; import crypto from "node:crypto";
const [d, suffixe, liste, n, t] = process.argv.slice(2); fs.mkdirSync(d, { recursive: true }); const l = [];
for (let i = 0; i < +n; i++) { const b = crypto.randomBytes(+t), h = crypto.createHash("sha256").update(b).digest("hex"); fs.writeFileSync(`${d}/${h}${suffixe}`, zlib.gzipSync(b)); l.push(`${h} ${t}`); }
fs.writeFileSync(liste, l.join("\n"));

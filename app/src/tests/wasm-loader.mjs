import { timingSafeEqual } from "node:crypto";
import { register } from "node:module";
register("./wasm-hooks.mjs", import.meta.url);
crypto.subtle.timingSafeEqual ??= timingSafeEqual;
// crypto.DigestStream (propre aux Workers) : l'empreinte de tout ce qui y passe.
crypto.DigestStream ??= class extends WritableStream {
  constructor(algo) { const morceaux = []; let fini; const digest = new Promise((r) => { fini = r; });
    super({ write(m) { morceaux.push(m); }, async close() { fini(await crypto.subtle.digest(algo, Buffer.concat(morceaux))); } }); this.digest = digest; }
};

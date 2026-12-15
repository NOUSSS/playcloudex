// Hooks Node : `import x from "./y.wasm"` donne un WebAssembly.Module, comme dans un Worker.
import { readFileSync } from "node:fs";
import { fileURLToPath } from "node:url";
// `import { connect } from "cloudflare:sockets"` : une fausse prise, que le banc règle par
// globalThis.connecterFactice (sinon la connexion échoue, comme un port fermé).
export async function resolve(specifieur, context, nextResolve) {
  if (specifieur === "cloudflare:sockets") return { url: "cloudex-banc:sockets", shortCircuit: true };
  return nextResolve(specifieur, context);
}
export async function load(url, context, nextLoad) {
  if (url === "cloudex-banc:sockets") {
    return {
      format: "module",
      shortCircuit: true,
      source: "export function connect(a) { if (globalThis.connecterFactice) return globalThis.connecterFactice(a);" +
        " const non = Promise.reject(new Error('pas de prise dans Node')); non.catch(() => {});" +
        " return { opened: non, close: async () => {} }; }",
    };
  }
  if (url.endsWith(".wasm")) {
    const chemin = fileURLToPath(url);
    return {
      format: "module",
      shortCircuit: true,
      source: `import { readFileSync } from "node:fs";\nexport default new WebAssembly.Module(readFileSync(${JSON.stringify(chemin)}));`,
    };
  }
  return nextLoad(url, context);
}

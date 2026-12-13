// Hooks Node : `import x from "./y.wasm"` donne un WebAssembly.Module, comme dans un Worker.
import { readFileSync } from "node:fs";
import { fileURLToPath } from "node:url";
export async function load(url, context, nextLoad) {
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

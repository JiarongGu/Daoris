// The page's layer check: a layer imports only the layers below it, `core` imports no layer, and only the atoms make elements (JSX or a DOM call).
// `node src/Daoris.Page/check-layers.ts` prints each violation and exits 1; tools/rebuild-checks.ts runs it.
import { readdirSync, readFileSync } from "node:fs";
import { dirname, join, relative, resolve } from "node:path";

// Lowest first. `core` and `gen` stand beside the ladder: any layer may import them, and core imports only itself and gen.
const ladder = ["atoms", "molecules", "organisms", "templates", "places"];
const shared = ["core", "gen"];
const making = /\b(createElement|createElementNS|createDocumentFragment|innerHTML|outerHTML|insertAdjacentHTML|DOMParser)\b/g;
// A lowercase JSX tag: `<div`, not a generic (`useState<string>`) or a comparison.
const jsx = /(?<![\w$)\]])<([a-z][\w-]*)(?=[\s>/])/g;
const importing = /(?:\bfrom\s*|\bimport\s*\(?\s*)["']([^"']+)["']/g;

function files(dir: string): string[] {
  return readdirSync(dir, { withFileTypes: true, recursive: true })
    .filter((e) => e.isFile() && /\.tsx?$/.test(e.name))
    .map((e) => join(e.parentPath, e.name));
}

const layerOf = (src: string, file: string) => relative(src, file).replaceAll("\\", "/").split("/")[0];

export function violations(src: string): string[] {
  const found: string[] = [];
  for (const file of files(src)) {
    const name = relative(src, file).replaceAll("\\", "/");
    const layer = layerOf(src, file);
    const text = readFileSync(file, "utf8");
    if (layer !== "atoms" && layer !== "gen") {
      for (const api of new Set([...text.matchAll(making), ...text.matchAll(jsx)].map((m) => m[1]))) found.push(`${name} makes the element ${api}: only the atoms do`);
    }
    for (const m of text.matchAll(importing)) {
      if (!m[1].startsWith(".")) continue;
      const target = relative(src, resolve(dirname(file), m[1])).replaceAll("\\", "/");
      const into = target.split("/")[0];
      if (layer === "core" && !shared.includes(into)) found.push(`${name} imports ${target}: core imports no layer`);
      else if (ladder.includes(layer) && ladder.includes(into) && ladder.indexOf(into) > ladder.indexOf(layer)) found.push(`${name} imports ${target}: a layer imports only the layers below it`);
    }
  }
  return found;
}

if (import.meta.main) {
  const found = violations(join(import.meta.dirname, "src"));
  for (const line of found) console.log(line);
  console.log(found.length === 0 ? "layers: ok" : `layers: ${found.length} violation(s)`);
  process.exit(found.length === 0 ? 0 : 1);
}

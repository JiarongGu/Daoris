// The page's layer check: a layer imports only the layers below it, `core` imports no layer, only the atoms make elements (JSX or a DOM call), and no file but `core` judges (a state, a wait, an act).
// `node src/Daoris.Page/check-layers.ts` prints each violation and exits 1; tools/rebuild-checks.ts runs it.
import { readdirSync, readFileSync } from "node:fs";
import { dirname, join, relative, resolve } from "node:path";

// Lowest first. `core` and `gen` stand beside the ladder: any layer may import them, and core imports only itself and gen.
const ladder = ["atoms", "molecules", "organisms", "templates", "places"];
const shared = ["core", "gen"];
const making = /\b(createElement|createElementNS|createDocumentFragment|innerHTML|outerHTML|insertAdjacentHTML|DOMParser)\b/g;
// A lowercase JSX tag: `<div`, not a generic (`useState<string>`) or a comparison.
const jsx = /(?<![\w$)\]])<([a-z][\w-]*)(?=[\s>/])/g;
// What only C# judges: a state compared with a state's name, a wait or a deadline read against the clock, an act looked for among a row's acts. The page draws
// each as the row gives it; `core` formats instants and is not read for this.
const states = "Idle|Working|Waiting|NeedsYou|Done|Failed|Off";
const judging: [RegExp, string][] = [
  [new RegExp(`[=!]==?\\s*["'](?:${states})["']|["'](?:${states})["']\\s*[=!]==?|\\bcase\\s+["'](?:${states})["']`), "judges a state"],
  [/\bDate\.now\b|\bnew\s+Date\b|\bperformance\.now\b|\.(?:deadline|since)\b\s*[<>]/, "judges a wait or a deadline"],
  [/\.acts\s*\.\s*(?:some|find|filter|every|includes|indexOf|length)\b|\.verb\s*[!=]==?/, "judges an act"],
];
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
    if (layer !== "core" && layer !== "gen") for (const [pattern, what] of judging) if (pattern.test(text)) found.push(`${name} ${what}: only C# judges, the page draws what the row says`);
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

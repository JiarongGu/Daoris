// The page's layer check: a layer imports only the layers below it, `core` imports no layer, only the atoms and the gallery make elements (JSX or a DOM call), no file but `core`
// judges (a state, a wait, an act), only `core/clock.ts` reads the clock, shared code imports no components, and no shipped file reaches the gallery (by a relative path with or without the extension, from the
// root the dev server serves, or through a glob). `node src/Daoris.Page/check-layers.ts` prints each violation and exits 1; its test holds the page as it stands to it.
import { readdirSync, readFileSync } from "node:fs";
import { dirname, join, matchesGlob, relative, resolve } from "node:path";

// Lowest first. `core` and `gen` stand beside the ladder: any layer may import them, and core imports only itself and gen.
const ladder = ["atoms", "molecules", "organisms", "assistant", "templates", "places"];
// The views can draw with the component library. The record stays independent of it.
const component = /^@daoris\/ui\/(?!style\.css$)/;
const shared = ["core", "gen"];
// The gallery (`gallery/` and each `*.fixture.tsx` beside what it shows) runs under the dev server alone: it may import any layer and make elements, keeps the clock rule (fixed
// ISO times, and the clock held still), and no shipped file reaches it, so it never reaches the build.
const isGallery = (name: string) => /^gallery(?:\/|$)/.test(name) || /\.fixture(?:\.tsx)?$/.test(name);
// The page's one clock: any other file of core tells time by its `now()`, so the gallery can hold it at one instant.
const clock = "core/clock.ts";
const reading = /\bDate\.now\b|\bnew\s+Date\s*\(\s*\)|\bperformance\.now\b/;
const globbing = /import\.meta\.glob\s*(?:<[^>]*>)?\s*\(\s*(\[[^\]]*\]|["'][^"']*["'])/g;

/// Where a specifier points under `src`: from the file, or from the root the dev server serves (`/gallery/…`); a package is none of the page's files.
function pointsAt(src: string, file: string, spec: string): string | undefined {
  if (spec.startsWith(".")) return relative(src, resolve(dirname(file), spec)).replaceAll("\\", "/");
  return spec.startsWith("/") ? spec.slice(1).replace(/^src\//, "") : undefined;
}

/// Whether a glob's patterns (a `!` one leaves out) take a file of the page, written as the file that globs would write it.
function globs(patterns: string[], src: string, file: string, target: string): boolean {
  const from = relative(dirname(file), join(src, target)).replaceAll("\\", "/");
  const as = (p: string) => (p.startsWith("/") ? `/${target}` : from.startsWith(".") ? from : `./${from}`);
  const takes = (p: string) => matchesGlob(as(p), p.replace(/^\/src\//, "/"));
  return patterns.some((p) => !p.startsWith("!") && takes(p)) && !patterns.some((p) => p.startsWith("!") && takes(p.slice(1)));
}
const making = /\b(createElement|createElementNS|createDocumentFragment|innerHTML|outerHTML|insertAdjacentHTML|DOMParser)\b/g;
// A lowercase JSX tag, which only a `.tsx` file can hold (markup written into a file being saved is words): `<div`, not a generic (`useState<string>`) or a comparison.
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
    .filter((e) => e.isFile() && /\.tsx?$/.test(e.name) && !/\.test\.ts$/.test(e.name))
    .map((e) => join(e.parentPath, e.name));
}

const layerOf = (src: string, file: string) => relative(src, file).replaceAll("\\", "/").split("/")[0];

export function violations(src: string): string[] {
  const found: string[] = [];
  const all = files(src);
  const gallery = all.map((file) => relative(src, file).replaceAll("\\", "/")).filter(isGallery);
  for (const file of all) {
    const name = relative(src, file).replaceAll("\\", "/");
    const layer = isGallery(name) ? "gallery" : layerOf(src, file);
    const text = readFileSync(file, "utf8");
    if (layer !== "atoms" && layer !== "gen" && layer !== "gallery") {
      for (const api of new Set([...text.matchAll(making), ...(name.endsWith(".tsx") ? text.matchAll(jsx) : [])].map((m) => m[1]))) found.push(`${name} makes the element ${api}: only the atoms do`);
    }
    if (layer !== "core" && layer !== "gen") for (const [pattern, what] of judging) if (pattern.test(text)) found.push(`${name} ${what}: only C# judges, the page draws what the row says`);
    if (layer === "core" && name !== clock && reading.test(text)) found.push(`${name} reads the clock: only ${clock} does, and the rest tells time by its now()`);
    if (layer !== "gallery") {
      for (const g of text.matchAll(globbing)) {
        const reached = gallery.find((target) => globs([...g[1].matchAll(/["']([^"']+)["']/g)].map((p) => p[1]), src, file, target));
        if (reached) found.push(`${name} globs ${reached}: only the gallery imports the gallery`);
      }
    }
    for (const m of text.matchAll(importing)) {
      if (component.test(m[1]) && shared.includes(layer)) found.push(`${name} imports ${m[1]}: records do not draw components`);
      const target = pointsAt(src, file, m[1]);
      if (target === undefined) continue;
      if (name === "core/translate.ts" && ["../locales/en.json", "../locales/zh-Hans.json"].includes(target)) continue;
      const into = target.split("/")[0];
      if (isGallery(target) && layer !== "gallery") found.push(`${name} imports ${target}: only the gallery imports the gallery`);
      if (isGallery(target) || layer === "gallery") continue;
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

// The page's stylesheet check: only `tokens.css` holds a value (a colour, a face, a size, a weight, a length, a line height, a radius, a duration); every other stylesheet names a role.
// A length outside it may be 0, a one-pixel hairline or a percentage. Every sheet, tokens.css too, names a role alone (a `var()` has no fallback, which would hold a value or
// hide a missing role). Only tokens.css defines or registers roles. Surfaces lay out their own Box regions.
// `node src/Daoris.Page/check-css.ts` prints each violation and exits 1; the page's tests run it over the page as it stands.
import { readdirSync, readFileSync } from "node:fs";
import { join, relative } from "node:path";
import { parse, type Rule } from "postcss";
import ts from "typescript";

const rules: [RegExp, string][] = [
  [/#[0-9a-fA-F]{3,8}\b|\b(?:rgb|rgba|hsl|hsla|hwb|oklch|oklab)\(/, "a colour"],
  [/^font-family:(?!\s*var\()/, "a font face"],
  [/^font-size:(?!\s*(?:var\(|inherit|100%))/, "a font size"],
  [/^font-weight:(?!\s*var\()|^font:(?=.*(?<![\w-])(?:[1-9]00|bold|bolder|lighter)(?![\w-]))/, "a font weight"],
  [/^border(?:-[a-z]+)*-radius:(?!(?:\s*(?:var\([^)]*\)|0|50%))+\s*$)/, "a radius"],
  [/^(?:transition|animation)(?:-duration)?:[^;]*(?<![\w-])\d*\.?\d+m?s\b/, "a duration"],
  [/^line-height:(?!\s*(?:var\(|inherit|normal|initial|unset))/, "a line height"],
];

// A length: a number with a unit, other than the one-pixel hairline (0, a percentage and a share of the viewport carry no size of their own). A media query's breakpoint cannot name a role and is not read.
const length = /(?<![\w.#-])-?\d*\.?\d+(?:px|rem|em|ch|ex|pt|cm|mm|in)\b/g;
const holdsLength = (declaration: string) =>
  /^-{0,2}[a-z][\w-]*\s*:/.test(declaration) && [...declaration.matchAll(length)].some((m) => m[0] !== "1px" && m[0] !== "-1px");

function sources(dir: string): string[] {
  return readdirSync(dir, { withFileTypes: true, recursive: true })
    .filter((e) => e.isFile() && /\.(css|tsx)$/.test(e.name))
    .map((e) => join(e.parentPath, e.name));
}

const uncommented = (file: string) => readFileSync(file, "utf8").replace(/\/\*[\s\S]*?\*\//g, "");
const reads = /var\(\s*(--[\w-]+)\s*(,)?/g;

const layout = new Set([
  "display", "position", "inset", "top", "bottom", "left", "right", "z-index",
  "width", "min-width", "max-width", "height", "min-height", "max-height", "overflow",
  "flex", "flex-direction", "flex-wrap", "align-items", "align-self", "justify-content",
  "grid-template-columns", "grid-template-rows", "grid-column", "grid-row", "gap", "row-gap", "column-gap",
  "margin", "margin-top", "margin-bottom", "margin-left", "margin-right", "margin-inline-start",
]);

type Element = ts.JsxOpeningElement | ts.JsxSelfClosingElement;

function attribute(node: Element, name: string) {
  for (const attr of node.attributes.properties) {
    if (!ts.isJsxAttribute(attr) || !ts.isIdentifier(attr.name) || attr.name.text !== name) continue;
    const init = attr.initializer;
    const value = init && ts.isJsxExpression(init) ? init.expression : init;
    return value && ts.isStringLiteralLike(value) ? value.text : null;
  }
  return undefined;
}

// Regions have their own DOM attribute. Component classes, including
// interpolated variants, can never match a region selector.
const containers = new Set(["div", "span", "section", "header", "article", "nav", "main"]);
const components = /^(atoms|molecules)\//;

// Ownership depends on both the name and the kind of element. A spread
// could supply another region or turn the Box into a disclosure control.
function regionOf(node: Element, source: string, found: string[]) {
  const box = ts.isIdentifier(node.tagName) && node.tagName.text === "Box";
  const root = source === "atoms/box.tsx" && ts.isIdentifier(node.tagName) && node.tagName.text === "As";
  if (!root && node.attributes.properties.some(ts.isJsxSpreadAttribute))
    found.push(`${source} cannot spread props that could carry a region`);
  if (!root && attribute(node, "data-region") !== undefined)
    found.push(`${source} must use a Box region`);

  const name = attribute(node, "region");
  if (name === undefined) return;
  if (!name || !/^[a-z][\w-]*$/.test(name)) {
    found.push(`${source} needs a literal region name`);
    return;
  }

  const tag = attribute(node, "as");
  const structural = tag === undefined || tag !== null && containers.has(tag);
  return {
    selector: `[data-region="${name}"]`,
    eligible: box && structural && !components.test(source),
  };
}

function regionOwners(src: string, files: string[], found: string[]) {
  const owners = new Map<string, string | null>();
  for (const file of files) {
    if (!file.endsWith(".tsx")) continue;
    const source = relative(src, file).replaceAll("\\", "/");
    const sheet = file.replace(/\.tsx$/, ".css");
    const visit = (node: ts.Node) => {
      if (ts.isJsxOpeningElement(node) || ts.isJsxSelfClosingElement(node)) {
        const region = regionOf(node, source, found);
        if (region) {
          const { selector, eligible } = region;
          const exclusive = !owners.has(selector) || owners.get(selector) === sheet;
          owners.set(selector, eligible && exclusive ? sheet : null);
        }
      }
      ts.forEachChild(node, visit);
    };
    visit(ts.createSourceFile(file, readFileSync(file, "utf8"), ts.ScriptTarget.Latest));
  }
  return owners;
}

export function violations(src: string): string[] {
  const found: string[] = [];
  const tokens = new Set<string>(), atoms = new Set<string>();
  const all = sources(src);
  const owners = regionOwners(src, all, found);
  const files = all.filter(file => file.endsWith(".css")).map(file => ({
    file, name: relative(src, file).replaceAll("\\", "/"), root: parse(uncommented(file), { from: file }),
  }));
  for (const { name, root } of files) {
    if (name === "tokens.css") {
      root.walkDecls(/^--/, d => { tokens.add(d.prop); });
      root.walkAtRules("property", rule => { tokens.add(rule.params); });
    }
    if (name.startsWith("atoms/")) root.walkRules(rule => {
      for (const role of rule.selector.match(/\.[\w-]+/g) ?? []) atoms.add(role);
    });
  }
  for (const { file, name, root } of files) {
    const surface = name !== "tokens.css" && !components.test(name);
    const invalid = new Set<Rule>();
    root.walkAtRules(rule => {
      if (surface && rule.name !== "media" || name !== "tokens.css" && rule.name.toLowerCase() === "property")
        found.push(`${name} cannot use @${rule.name} ${rule.params}`);
    });
    root.walkRules(rule => {
      if (name === "atoms/box.css" && rule.selectors.some(s => !/^\[data-[\w-]+(?:="[^"]+")?\](?::focus-visible|:first-child)?$/.test(s)))
        found.push(`${name} must select a Box attribute (${rule.selector})`);
      if (surface && (rule.parent?.type === "rule" || rule.selectors.some(s => owners.get(s) !== file))) {
        found.push(`${name} must select only its own regions (${rule.selector})`);
        invalid.add(rule);
      }
      if (!surface && /\[\s*data-region\b/i.test(rule.selector))
        found.push(`${name} targets a surface region (${rule.selector})`);
      if (name.startsWith("molecules/") && rule.selector.match(/\.[\w-]+/g)?.some(c => atoms.has(c)))
        found.push(`${name} targets an atom (${rule.selector})`);
    });
    root.walkDecls(d => {
      const declaration = (d.prop + ": " + d.value).replace(/\s+/g, " ");
      if (name === "atoms/box.css" && /^(?:color|font(?:-.*)?|line-height|letter-spacing|text-.*)$/i.test(d.prop))
        found.push(`${name} cannot set inherited type (${d.prop})`);
      if (name !== "tokens.css" && d.prop.startsWith("--"))
        found.push(`${name} defines ${d.prop}: only tokens.css defines tokens`);
      else if (surface && (d.parent?.type !== "rule" || !invalid.has(d.parent) && !layout.has(d.prop)))
        found.push(`${name} cannot set ${d.prop} on a surface`);
      const stripped = declaration.replace(/var\([^)]*\)/g, "var()");
      const broken = name === "tokens.css" ? [] : rules.filter(([pattern]) => pattern.test(pattern.source.startsWith("#") ? declaration : stripped));
      for (const [, what] of broken) found.push(`${name} holds ${what} (${declaration}): only tokens.css holds a value`);
      if (broken.length === 0 && name !== "tokens.css" && holdsLength(stripped)) found.push(`${name} holds a length (${declaration}): only tokens.css holds a value`);
      const named = [...declaration.matchAll(reads)];
      if (named.some((m) => m[2])) found.push(`${name} gives a var() a fallback (${declaration}): a role is named alone`);
      for (const role of new Set(named.map((m) => m[1]).filter((p) => !tokens.has(p))))
        found.push(`${name} names ${role}, which tokens.css does not define (${declaration})`);
    });
  }
  return found;
}

type Palette = Record<string, string>;

/// The palettes of tokens.css: light and dark by the system, and the two a person may choose, each as its custom properties.
export function palettes(css: string): { light: Palette; dark: Palette; lightChosen: Palette; darkChosen: Palette } {
  const blocks: { selector: string; props: Palette }[] = [];
  for (const m of css.replace(/\/\*[\s\S]*?\*\//g, "").matchAll(/([^{}]+)\{([^{}]*)\}/g)) {
    const props: Palette = {};
    for (const d of m[2].split(";")) {
      const i = d.indexOf(":");
      if (i > 0 && d.trim().startsWith("--")) props[d.slice(0, i).trim().replace(/^--/, "")] = d.slice(i + 1).trim();
    }
    blocks.push({ selector: m[1].trim().replace(/\s+/g, " "), props });
  }
  const pick = (selector: string) => blocks.find((b) => b.selector === selector)?.props ?? {};
  return {
    light: blocks.find((b) => b.selector === ":root")?.props ?? {},
    dark: pick(':root:not([data-theme="light"])'),
    lightChosen: pick(':root[data-theme="light"]'),
    darkChosen: pick(':root[data-theme="dark"]'),
  };
}

function luminance(hex: string): number {
  const v = [1, 3, 5].map((i) => parseInt(hex.slice(i, i + 2), 16) / 255).map((c) => (c <= 0.04045 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4));
  return 0.2126 * v[0] + 0.7152 * v[1] + 0.0722 * v[2];
}

/// The WCAG contrast ratio of two `#rrggbb` colours.
export function contrast(a: string, b: string): number {
  const [hi, lo] = [luminance(a), luminance(b)].sort((x, y) => y - x);
  return (hi + 0.05) / (lo + 0.05);
}

if (import.meta.main) {
  const found = violations(join(import.meta.dirname, "src"));
  for (const line of found) console.log(line);
  console.log(found.length === 0 ? "css: ok" : `css: ${found.length} violation(s)`);
  process.exit(found.length === 0 ? 0 : 1);
}

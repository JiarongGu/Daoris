// The page's stylesheet check: only `tokens.css` holds a value (a colour, a face, a size, a weight, a length, a line height, a radius, a duration); every other stylesheet names a role.
// A length outside it may be 0, a one-pixel hairline or a percentage. Every sheet, tokens.css too, names a role alone (a `var()` has no fallback, which would hold a value or
// hide a missing role) and only a role that is defined: in tokens.css, or in the sheet that reads it (declared, or registered with `@property`). A property another component's
// sheet defines stays a failure on purpose, since a sheet styles only itself; a property a script sets is declared in the sheet that reads it, a default or an `@property`.
// `node src/Daoris.Page/check-css.ts` prints each violation and exits 1; the page's tests run it over the page as it stands.
import { readdirSync, readFileSync } from "node:fs";
import { join, relative } from "node:path";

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

function sheets(dir: string): string[] {
  return readdirSync(dir, { withFileTypes: true, recursive: true })
    .filter((e) => e.isFile() && e.name.endsWith(".css"))
    .map((e) => join(e.parentPath, e.name));
}

const uncommented = (file: string) => readFileSync(file, "utf8").replace(/\/\*[\s\S]*?\*\//g, "");
// The custom properties a sheet defines (declared, or registered with `@property`), and each `var()` it reads: the name, and the comma of a fallback where one follows.
const defined = (text: string) => new Set([...text.matchAll(/(--[\w-]+)\s*:|@property\s+(--[\w-]+)/g)].map((m) => m[1] ?? m[2]));
const reads = /var\(\s*(--[\w-]+)\s*(,)?/g;

export function violations(src: string): string[] {
  const found: string[] = [];
  const tokens = defined(uncommented(join(src, "tokens.css")));
  const files = sheets(src);
  // Include every modifier a shared sheet defines. A surface can set a grid
  // column or align a control, but its treatment belongs to the component.
  const atoms = new Set<string>(), shared = new Set<string>();
  const classes = (selector: string) => selector.match(/\.[\w-]+/g) ?? [];
  for (const file of files) {
    if (!/^(atoms|molecules)[\\/]/.test(relative(src, file))) continue;
    const into = relative(src, file).startsWith("atoms") ? atoms : shared;
    for (const [, selector] of uncommented(file).matchAll(/([^{}]+)\{/g))
      for (const name of classes(selector)) into.add(name);
  }
  for (const file of files) {
    const name = relative(src, file).replaceAll("\\", "/");
    const text = uncommented(file);
    if (/^(organisms|templates|places|molecules)\//.test(name)) {
      for (const [, selector, body] of text.matchAll(/([^{}]+)\{([^{}]*)\}/g)) {
        const targets = classes(selector).some(c => atoms.has(c) || !name.startsWith("molecules/") && shared.has(c));
        const element = /(?:^|[\s>+~,(])(?:p|h[1-6]|span|button|time|svg|label|input|textarea|select|\*)(?![\w-])/i;
        if (!targets && !element.test(selector) && !/\[(?:aria-current|disabled|class)\b/i.test(selector)) continue;
        for (const property of body.matchAll(/(?:^|;)\s*((?:(?:border|background|margin|padding|outline)(?:-[\w-]+)?|color|fill|stroke|(?:row-|column-)?gap|letter-spacing|word-spacing))\s*:/gi))
          found.push(name + " changes " + property[1] + " on a shared component (" + selector.trim() + ")");
      }
    }
    const own = defined(text);
    for (const raw of text.split(/[;{}]/)) {
      const declaration = raw.trim().replace(/\s+/g, " ");
      const stripped = declaration.replace(/var\([^)]*\)/g, "var()");
      const broken = name === "tokens.css" ? [] : rules.filter(([pattern]) => pattern.test(pattern.source.startsWith("#") ? declaration : stripped));
      for (const [, what] of broken) found.push(`${name} holds ${what} (${declaration}): only tokens.css holds a value`);
      if (broken.length === 0 && name !== "tokens.css" && holdsLength(stripped)) found.push(`${name} holds a length (${declaration}): only tokens.css holds a value`);
      const named = [...declaration.matchAll(reads)];
      if (named.some((m) => m[2])) found.push(`${name} gives a var() a fallback (${declaration}): a role is named alone`);
      for (const role of new Set(named.map((m) => m[1]).filter((p) => !tokens.has(p) && !own.has(p))))
        found.push(`${name} names ${role}, which neither tokens.css nor this sheet defines (${declaration})`);
    }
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

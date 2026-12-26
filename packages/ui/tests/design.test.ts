// DESIGN.md in force: what a sheet may write out, and what has to come from tokens.css.
import assert from "node:assert/strict";
import { globSync, readFileSync } from "node:fs";
import { dirname, resolve } from "node:path";
import { test } from "vitest";

const read = (file: string) => readFileSync(file, "utf8").replace(/\/\*[\s\S]*?\*\//g, comment => comment.replace(/[^\n]/g, " "));
const sheets = globSync("{src,pages}/**/*.css").map(file => file.replaceAll("\\", "/")).filter(file => !file.endsWith("/tokens.css"));
const tokens = new Set([...read("src/foundation/tokens.css").matchAll(/(--du-[\w-]+)\s*:/g)].map(([, name]) => name));
const own = sheets.filter(file => !/demo/.test(file));

const declarations = function* (files: string[]) {
  for (const file of files) {
    const text = read(file);
    for (const match of text.matchAll(/(?<=[{;]\s*)([\w-]+)\s*:\s*([^;{}]+)(?=[;}])/g)) yield { prop: match[1]!, value: match[2]!.trim(), at: `${file}:${text.slice(0, match.index).split("\n").length}` };
  }
};
const outside = (value: string) => value.replace(/var\([^()]*\)/g, "");
const faults = (files: string[], wrong: (prop: string, value: string) => boolean) => [...declarations(files)].filter(({ prop, value }) => wrong(prop, value)).map(({ prop, value, at }) => `${at} ${prop}: ${value}`);

test("sizes, weights and times come from the shared steps", () => {
  const written: [RegExp, (value: string) => boolean][] = [
    // Room left for something that floats above may be any size, and so may what follows the size of the letters.
    [/^(gap|row-gap|column-gap|padding(-.*)?|margin(-.*)?)$/, value => [...outside(value).matchAll(/(\d*\.?\d+)px/g)].some(([, n]) => Number(n) > 1 && Number(n) < 64)],
    [/^border(-.*)?-radius$/, value => /(?<![\w.])(?!0\b)\d*\.?\d+px/.test(outside(value)) && !/calc/.test(value)],
    [/^font-size$/, value => /^\d*\.?\d+(px|rem)$/.test(value)],
    [/^font-weight$/, value => /^\d+$|bold/.test(value)],
    [/^line-height$/, value => /^\d*\.\d+$/.test(value)],
    [/^transition(-duration)?$/, value => /(?<![\w.])\d*\.?\d+m?s\b/.test(outside(value)) && !/\b[01]m?s\b/.test(value)],
    [/^z-index$/, value => Math.abs(Number(value)) > 9],
    [/./, value => /\d(rem)\b/.test(value)],
  ];
  assert.deepEqual(faults(own, (prop, value) => written.some(([on, wrong]) => on.test(prop) && wrong(value))), []);
});

test("colours come from the shared ones", () => {
  const spectrum = "linear-gradient(to right, #f00"; // the hue slider shows the colours themselves
  assert.deepEqual(faults(own, (prop, value) => /#[0-9a-f]{3,8}\b|\b(rgba?|hsla?|oklch)\(/i.test(value) && !value.startsWith(spectrum) && !/^(-webkit-)?mask/.test(prop)), []);
});

test("a shared value is named without a copy behind it, and every name is there", () => {
  const known = new Set(tokens), motions = new Set<string>();
  for (const file of globSync("{src,pages}/**/*.{css,ts,tsx}")) {
    const text = readFileSync(file, "utf8");
    for (const [, name] of text.matchAll(file.endsWith(".css") ? /[\s;{](--[\w-]+)\s*:/g : /["'](--[\w-]+)["']/g)) known.add(name!);
    for (const [, name] of text.matchAll(/@keyframes\s+([\w-]+)/g)) motions.add(name!);
  }
  assert.deepEqual(faults(sheets, (_, value) => [...value.matchAll(/var\((--[\w-]+)\s*(,?)/g)].some(([, name, copy]) => (copy && tokens.has(name!)) || (name!.startsWith("--du-") && !known.has(name!)))), []);
  assert.deepEqual(faults(sheets, (prop, value) => /^animation(-name)?$/.test(prop) && [...outside(value).matchAll(/\bdu-[\w-]+/g)].some(([name]) => !motions.has(name))), []);
});

test("a layout changes at one of six widths", () => {
  const steps = new Set(["0", "240px", "340px", "420px", "560px", "720px", "719.98px", "960px"]);
  assert.deepEqual(own.flatMap(file => [...read(file).matchAll(/@(?:container|media)[^{]*?(?:min|max)-width:\s*([\d.]+\w*)/g)].filter(([, width]) => !steps.has(width!)).map(([rule]) => `${file} ${rule}`)), []);
});

test("what a component says stands in its group's table", () => {
  const tables = /\/(demo|words?|english|common|[\w-]*words|labels)(\/|\.tsx?$)|\.stories\./, data = ["calendar/core/lunar.ts", "calendar/core/moments.ts", "calendar/core/zones.ts", "foundation/search.ts", "developer/diff/StatusMark.tsx"];
  const said = globSync("src/**/*.{ts,tsx}").map(name => name.replaceAll("\\", "/")).filter(name => !tables.test(name) && !data.some(own => name.endsWith(own)))
    .flatMap(file => readFileSync(file, "utf8").replace(/\/\*[\s\S]*?\*\//g, comment => comment.replace(/[^\n]/g, "")).split("\n").flatMap((line, at) => /["'`>][^"'`]*[\u4e00-\u9fff]/.test(line.replace(/(^|\s)\/\/.*$/, "")) ? [`${file}:${at + 1}`] : []));
  assert.deepEqual(said, []);
});

test("where a class stands is said in one sheet", () => {
  // Two sheets that both place the same class fight, and which wins hangs on what was loaded last.
  const places = new Map<string, Set<string>>();
  for (const file of own) {
    const text = read(file).replace(/@(?:media|container|supports)[^{]*\{(?:[^{}]*\{[^{}]*\})*[^{}]*\}/g, "");
    for (const [, names, body] of text.matchAll(/([^{}]+)\{([^{}]*)\}/g)) if (/(^|;)\s*(display|position)\s*:/.test(body!))
      for (const name of names!.split(",").map(one => one.trim())) if (/^\.du-[\w-]+$/.test(name)) places.set(name, (places.get(name) ?? new Set()).add(file));
  }
  assert.deepEqual([...places].filter(([, files]) => files.size > 1).map(([name, files]) => `${name} ${[...files].join(" ")}`), []);
});

test("a component brings the sheets it draws with, and only its own group's", () => {
  const group = (file: string) => file.split("/")[1], wrong: string[] = [];
  for (const file of globSync("src/**/*.{ts,tsx}").map(name => name.replaceAll("\\", "/")).filter(name => !/\/demo\//.test(name)))
    for (const [, path] of readFileSync(file, "utf8").matchAll(/^import "(\.[^"]+\.css)";/gm)) {
      const sheet = resolve(dirname(file), path!).replaceAll("\\", "/"), at = sheet.slice(sheet.indexOf("/src/") + 1);
      if (group(at) !== group(file) && group(at) !== "foundation") wrong.push(`${file} ${path}`);
    }
  assert.deepEqual(wrong, []);
});

test("a sheet holds rules and nothing between them", () => {
  assert.deepEqual(sheets.filter(file => {
    let rest = read(file), before;
    do { before = rest; rest = rest.replace(/[^{};]*\{[^{}]*\}/g, ""); } while (rest !== before);
    return rest.replace(/@[^{};]*;/g, "").trim() !== "";
  }), []);
});

test("a rule that looks inside with :has() names what it draws", () => {
  // `:has(…) > *` makes the browser go over the whole page again for every line an answer grows by.
  assert.deepEqual(sheets.flatMap(file => [...read(file).matchAll(/([^{};]+)\{/g)].flatMap(([, names]) => names!.split(/,(?![^(]*\))/)).map(one => one.trim()).filter(one => {
    let flat = one, before;
    do { before = flat; flat = flat.replace(/:(?:is|where)\(([^()]*)\)/g, "$1").replace(/\([^()]*\)/g, ""); } while (flat !== before);
    const parts = flat.split(/\s*[>+~]\s*|\s+/);
    return parts.slice(0, -1).some(part => part.includes(":has")) && !/[.#[\w]/.test(parts.at(-1)!.replace(/::?[\w-]+/g, ""));
  }).map(one => `${file} ${one}`)), []);
});

test("a variable is a shared one, or marked as a component's own", () => {
  assert.deepEqual(sheets.flatMap(file => [...read(file).matchAll(/(?<![\w-])--(?!du-|_)[a-z][\w-]*/g)].map(([name]) => `${file} ${name}`)), []);
});

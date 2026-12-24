// Code the units hold twice: a run of `window` normalised lines found in two places of their production files.
// The fix for a new one is to extract the shared shape; tools/duplicates.json holds only the pairs right by design.
// See docs/rebuild/00-loop-kit.md.
import { createHash } from "node:crypto";
import { existsSync, readFileSync } from "node:fs";
import { join } from "node:path";
import { production } from "./size-census.ts";

export const window = 8;

export type Place = { file: string; from: number; to: number };
export type Block = { places: [Place, Place]; lines: number; anchor: string };
export type Known = { places: [string, string]; anchor: string; reason: string };
type Line = { text: string; at: number };

// Each line trimmed, its whitespace collapsed; blank lines, comments alone and lines of braces or brackets alone are dropped.
export function normalise(source: string): Line[] {
  const kept: Line[] = [];
  let comment = false;
  source.split("\n").forEach((raw, i) => {
    const text = raw.trim().replace(/\s+/g, " ");
    const opens = !comment && text.startsWith("/*");
    if (comment || opens) comment = !text.includes("*/", opens ? 2 : 0);
    else if (!text.startsWith("//") && !/^[{}()[\];, ]*$/.test(text)) kept.push({ text, at: i + 1 });
  });
  return kept;
}

const anchorOf = (text: string) => createHash("sha256").update(text).digest("hex").slice(0, 8);
const push = <K, V>(map: Map<K, V[]>, key: K, value: V) => (map.get(key) ?? map.set(key, []).get(key)!).push(value);

// Every block of at least n lines found in two places: two files, or one file n or more lines apart. Overlapping windows of
// one pair of places merge into one block.
export function blocks(root: string, n = window): Block[] {
  const ids = new Map<string, number>();
  const files = production(root).map((file) => {
    const source = normalise(readFileSync(join(root, file), "utf8"));
    // A partial class shares imports with its other parts. Keep resource declarations and using statements.
    const lines = file.endsWith(".cs") ? source.filter(l => !/^(?:global )?using (?:static )?[\w.]+;$/.test(l.text)) : source;
    return { file, lines, ids: lines.map((l) => ids.get(l.text) ?? ids.set(l.text, ids.size).size - 1) };
  });
  const seen = new Map<string, [number, number][]>();
  files.forEach((f, a) => { for (let i = 0; i + n <= f.ids.length; i++) push(seen, f.ids.slice(i, i + n).join(","), [a, i]); });
  const runs = new Map<string, number[]>();
  for (const places of seen.values()) {
    for (let x = 0; x < places.length; x++) {
      for (let y = x + 1; y < places.length; y++) {
        const [[a, i], [b, j]] = [places[x], places[y]];
        if (a !== b || j - i >= n) push(runs, `${a} ${b} ${j - i}`, i);
      }
    }
  }
  const place = (f: number, from: number, to: number): Place => ({ file: files[f].file, from: files[f].lines[from].at, to: files[f].lines[to].at });
  const found: Block[] = [];
  for (const [key, starts] of runs) {
    const [a, b, shift] = key.split(" ").map(Number);
    starts.sort((x, y) => x - y).forEach((s, k) => {
      if (k > 0 && starts[k - 1] === s - 1) return;
      let e = s;
      while (starts[k + e - s + 1] === e + 1) e++;
      const last = e + n - 1;
      found.push({ places: [place(a, s, last), place(b, s + shift, last + shift)], lines: last - s + 1, anchor: anchorOf(files[a].lines[s].text) });
    });
  }
  return found.sort((x, y) => y.lines - x.lines || show(x).localeCompare(show(y)));
}

const keyOf = (files: string[], anchor: string) => `${[...files].sort().join(" ")} ${anchor}`;
const show = (b: Block) => b.places.map((p) => `${p.file}:${p.from}-${p.to}`).join("  ");

// The blocks the list does not hold, and the list's entries that no longer occur.
export function judge(root: string) {
  const at = join(root, "tools", "duplicates.json");
  const known: Known[] = existsSync(at) ? JSON.parse(readFileSync(at, "utf8")).known : [];
  const all = blocks(root);
  const held = new Set(known.map((k) => keyOf(k.places, k.anchor)));
  const occurs = new Set(all.map((b) => keyOf(b.places.map((p) => p.file), b.anchor)));
  return { all, fresh: all.filter((b) => !held.has(keyOf(b.places.map((p) => p.file), b.anchor))), stale: known.filter((k) => !occurs.has(keyOf(k.places, k.anchor))) };
}

// Returns the exit code.
export function run(root: string): number {
  const { all, fresh, stale } = judge(root);
  for (const b of all) if (!fresh.includes(b)) console.log(`known  ${b.lines} lines  ${show(b)}  (${b.anchor})`);
  for (const b of fresh) console.log(`NEW    ${b.lines} lines  ${show(b)}  (${b.anchor}): extract the shared shape`);
  for (const k of stale) console.log(`STALE  ${k.places.join("  ")}  (${k.anchor}) no longer occurs: remove it from tools/duplicates.json`);
  console.log(`duplicates ${all.length} blocks of ${window} or more lines, ${fresh.length} new, ${stale.length} stale`);
  return fresh.length + stale.length === 0 ? 0 : 1;
}

if (import.meta.main) process.exit(run(process.cwd()));

// Counts the lines of each unit's code against its ceiling. See docs/rebuild/00-loop-kit.md.
import { readdirSync, readFileSync, writeFileSync, existsSync, statSync } from "node:fs";
import { join } from "node:path";

// enforced: false marks a unit whose old code still stands; its ceiling binds from its cut-over.
export type Unit = { id: string; enforced?: boolean; paths: string[]; tests: string[]; ceiling: { production: number; tests: number } };
export type CutOver = { unit: string; at: string; total: number };
export type Config = { units: Unit[]; cutOvers: CutOver[] };
export type Row = { id: string; production: number; tests: number; over: boolean; unit: Unit };

const codeFile = /\.(cs|ts|tsx|mjs)$/;
const testFile = /\.test\.(ts|tsx|mjs)$/;
const skipped = new Set(["node_modules", "bin", "obj", "dist", ".git"]);

function* files(dir: string): Generator<string> {
  if (!existsSync(dir)) return;
  if (statSync(dir).isFile()) { if (codeFile.test(dir)) yield dir; return; }
  for (const e of readdirSync(dir, { withFileTypes: true })) {
    if (skipped.has(e.name)) continue;
    const p = join(dir, e.name);
    if (e.isDirectory()) yield* files(p);
    else if (codeFile.test(e.name)) yield p;
  }
}

function lines(file: string): number {
  const text = readFileSync(file, "utf8");
  return text.length === 0 ? 0 : text.split("\n").length - (text.endsWith("\n") ? 1 : 0);
}

const sum = (dirs: string[], root: string, keep: (f: string) => boolean = () => true) =>
  dirs.reduce((n, d) => { for (const f of files(join(root, d))) if (keep(f)) n += lines(f); return n; }, 0);

export function loadConfig(root: string): Config {
  return JSON.parse(readFileSync(join(root, "tools", "units.json"), "utf8"));
}

export function census(root: string, config: Config = loadConfig(root)) {
  const rows: Row[] = config.units.map((unit) => {
    const production = sum(unit.paths, root, (f) => !testFile.test(f));
    const tests = sum(unit.paths, root, (f) => testFile.test(f)) + sum(unit.tests, root);
    return { id: unit.id, production, tests, unit, over: unit.enforced !== false && (production > unit.ceiling.production || tests > unit.ceiling.tests) };
  });
  return { rows, total: sum(["src", "tools"], root) };
}

export function format(rows: Row[], total: number): string {
  const out = rows.map((r) => `${r.id.padEnd(10)} production ${r.production}/${r.unit.ceiling.production}  tests ${r.tests}/${r.unit.ceiling.tests}${r.over ? "  OVER" : ""}`);
  return [...out, `total      ${total}`].join("\n");
}

// Returns the exit code; a successful cut-over is appended to tools/units.json.
export function run(root: string, cutOverUnit?: string, commit = ""): number {
  const config = loadConfig(root);
  const { rows, total } = census(root, config);
  console.log(format(rows, total));
  let code = rows.some((r) => r.over) ? 1 : 0;
  if (cutOverUnit) {
    const last = config.cutOvers.at(-1);
    if (last && total >= last.total) {
      console.log(`cut-over refused: total ${total} did not fall below ${last.total} (${last.unit})`);
      code = 1;
    }
    if (code === 0) {
      config.cutOvers.push({ unit: cutOverUnit, at: commit, total });
      writeFileSync(join(root, "tools", "units.json"), JSON.stringify(config, null, 2) + "\n");
    }
  }
  return code;
}

if (import.meta.main) {
  const args = process.argv.slice(2);
  const i = args.indexOf("--cut-over");
  const at = args.indexOf("--at");
  process.exit(run(process.cwd(), i >= 0 ? args[i + 1] : undefined, at >= 0 ? args[at + 1] : ""));
}

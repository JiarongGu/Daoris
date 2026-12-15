// Counts the lines of each unit's code against its ceiling. See docs/rebuild/00-loop-kit.md.
import { readFileSync, writeFileSync, existsSync } from "node:fs";
import { spawnSync } from "node:child_process";
import { join } from "node:path";

// ceiling.ratio, where set, is the unit's tests against its production the look-back holds it to: tests grow with the code, never faster (owner 12-05).
export type Unit = { id: string; references?: string[] | "any"; paths: string[]; tests: string[]; ceiling: { production: number; tests: number; ratio?: number } };
export type CutOver = { unit: string; at: string; total: number };
// onChange: the units whose test projects the checks' test step runs only when a branch changes them (tools/rebuild-checks.ts `selection`).
// core and system: the units that never reference the system layer, and that layer (tools/references-census.ts).
export type Config = { testStub?: string; units: Unit[]; cutOvers: CutOver[]; sleeps?: number; onChange?: string[]; core?: string[]; system?: string };
export type Row = { id: string; production: number; tests: number; over: boolean; unit: Unit };

const codeFile = /\.(cs|ts|tsx|mjs)$/;
const testFile = /\.test\.(ts|tsx|mjs)$/;

export const slnx = "Daoris.Rebuild.slnx";
export const projectsOf = (dir: string) => [...readFileSync(join(dir, slnx), "utf8").matchAll(/<Project\s+Path="([^"]+)"/g)].map((m) => m[1].replaceAll("\\", "/"));

// Only files git tracks count: untracked files and build output never do. The one listing the tools share: `keep` picks files by name, `paths` limits git's search.
export function tracked(root: string, keep: RegExp = codeFile, paths: string[] = []): string[] {
  const r = spawnSync("git", ["ls-files", "-z", ...(paths.length ? ["--", ...paths] : [])], { cwd: root, encoding: "utf8", timeout: 60000, maxBuffer: 256 * 1024 * 1024 });
  if (r.status !== 0) throw new Error(`git ls-files failed in ${root}: ${r.stderr}`);
  return r.stdout.split("\0").filter((f) => keep.test(f) && existsSync(join(root, f)));
}

export const under = (file: string, dir: string) => {
  const d = dir.replaceAll("\\", "/");
  return d.endsWith("/") ? file.startsWith(d) : file === d || file.startsWith(d + "/");
};

function lines(file: string): number {
  const text = readFileSync(file, "utf8");
  return text.length === 0 ? 0 : text.split("\n").length - (text.endsWith("\n") ? 1 : 0);
}

const sum = (list: string[], dirs: string[], root: string, keep: (f: string) => boolean = () => true) =>
  list.reduce((n, f) => (dirs.some((d) => under(f, d)) && keep(f) ? n + lines(join(root, f)) : n), 0);

// Whether a file is a unit's production, as the rows count it and the land's tests-first rule reads it.
export const isProductionFile = (config: Config) => (f: string) =>
  !testFile.test(f) && config.units.some((u) => u.paths.some((d) => under(f, d))) && !config.units.some((u) => u.tests.some((d) => under(f, d)));

// The production files of every unit; the duplicates census reads these.
export const production = (root: string, config: Config = loadConfig(root)) => tracked(root).filter(isProductionFile(config));

export function loadConfig(root: string): Config {
  return JSON.parse(readFileSync(join(root, "tools", "units.json"), "utf8"));
}

export function census(root: string, config: Config = loadConfig(root)) {
  const list = tracked(root);
  const isProduction = isProductionFile(config);
  const rows: Row[] = config.units.map((unit) => {
    const production = sum(list, unit.paths, root, isProduction);
    const tests = sum(list, unit.paths, root, (f) => testFile.test(f)) + sum(list, unit.tests, root);
    const outgrown = unit.ceiling.ratio !== undefined && production > 0 && tests / production > unit.ceiling.ratio;
    return { id: unit.id, production, tests, unit, over: production > unit.ceiling.production || tests > unit.ceiling.tests || outgrown };
  });
  return { rows, total: sum(list, ["src", "tests", "tools"], root) };
}

export function format(rows: Row[], total: number): string {
  const ratio = (r: Row) => (r.unit.ceiling.ratio === undefined || r.production === 0 ? "" : `  ratio ${(r.tests / r.production).toFixed(2)}/${r.unit.ceiling.ratio.toFixed(2)}`);
  const out = rows.map((r) => `${r.id.padEnd(10)} production ${r.production}/${r.unit.ceiling.production}  tests ${r.tests}/${r.unit.ceiling.tests}${ratio(r)}${r.over ? "  OVER" : ""}`);
  return [...out, `total      ${total}`].join("\n");
}

// Returns the exit code; a successful cut-over is appended to tools/units.json. A unit over its ceiling is printed OVER and stops
// nothing: the ceilings are the look-back's signal (owner 12-07: no hard limits; look back after a while).
export function run(root: string, cutOverUnit?: string, commit = ""): number {
  const config = loadConfig(root);
  const { rows, total } = census(root, config);
  console.log(format(rows, total));
  let code = 0;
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

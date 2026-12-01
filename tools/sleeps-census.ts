// Counts the sleeps and real timers in the units' test files against the ceiling in tools/units.json, which only falls.
// A test waits on the event it means (a fact appended, a turn ended, a completion source), never on time; see ROADMAP.md, Flakes.
import { existsSync, readFileSync } from "node:fs";
import { spawnSync } from "node:child_process";
import { join } from "node:path";
import { loadConfig } from "./size-census.ts";

// A wait for cancellation alone (`Task.Delay(Timeout.Infinite, ct)`) is not a sleep and is not counted.
const waits = /\bTask\.Delay\s*\((?!\s*Timeout\.Infinite)|\bThread\.Sleep\s*\(|\bnew\s+PeriodicTimer\b|\bnew\s+(System\.Threading\.|System\.Timers\.)?Timer\s*\(/g;

const under = (file: string, dir: string) => (dir.endsWith("/") ? file.startsWith(dir) : file === dir || file.startsWith(dir + "/"));

export function count(root: string): number {
  const config = loadConfig(root);
  const dirs = config.units.flatMap((u) => u.tests).map((d) => d.replaceAll("\\", "/"));
  const r = spawnSync("git", ["ls-files", "-z"], { cwd: root, encoding: "utf8", timeout: 60000, maxBuffer: 256 * 1024 * 1024 });
  if (r.status !== 0) throw new Error(`git ls-files failed in ${root}: ${r.stderr}`);
  return r.stdout.split("\0")
    .filter((f) => f.endsWith(".cs") && dirs.some((d) => under(f, d)) && existsSync(join(root, f)))
    .reduce((n, f) => n + (readFileSync(join(root, f), "utf8").match(waits)?.length ?? 0), 0);
}

// Returns the exit code.
export function run(root: string): number {
  const ceiling = loadConfig(root).sleeps;
  const n = count(root);
  if (ceiling === undefined) {
    console.log(`sleeps in tests ${n}: tools/units.json records no "sleeps" ceiling`);
    return 1;
  }
  console.log(`sleeps in tests ${n}/${ceiling}${n > ceiling ? "  OVER" : n < ceiling ? "  (lower the ceiling to " + n + ")" : ""}`);
  return n > ceiling ? 1 : 0;
}

if (import.meta.main) process.exit(run(process.cwd()));

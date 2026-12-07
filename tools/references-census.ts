// Project references as the layering rule: each unit's projects may reference only what this table allows; and one feed publishes
// rows. See docs/rebuild/07-boundaries.md and docs/rebuild/09-rows.md.
import { existsSync, readFileSync, readdirSync, statSync } from "node:fs";
import { join, relative } from "node:path";
import { loadConfig, type Unit } from "./size-census.ts";

const table: Record<string, string[]> = {
  kernel: [],
  agents: ["kernel"],
  copies: ["kernel"],
  access: ["kernel"],
  work: ["kernel", "access"],
  delivery: ["kernel", "agents", "copies"],
  lines: ["kernel", "agents", "copies", "delivery", "work", "access"],
  plugins: ["kernel"],
  map: ["kernel", "copies"],
  views: ["kernel"],
  doctrine: [],
};

// A unit the table does not name is not judged: the host composes every unit.
const anything = (id: string) => !(id in table);

// What a unit's projects may reference: the table's row, named by unit id.
export const allowed = (id: string): string[] => table[id] ?? [];

type Scope = Pick<Unit, "id" | "paths" | "tests">;

const projectOf = (folder: string) => folder.replaceAll("\\", "/").replace(/\/$/, "").split("/").at(-1)!;

// The files under a folder (or the one file a unit names) with the extension, past what a build writes (obj, bin).
function filesOf(root: string, dir: string, extension: string): string[] {
  const at = join(root, dir);
  if (!existsSync(at)) return [];
  if (!statSync(at).isDirectory()) return at.endsWith(extension) ? [at] : [];
  return readdirSync(at, { withFileTypes: true, recursive: true })
    .filter((e) => e.isFile() && e.name.endsWith(extension) && !/[\\/](obj|bin)([\\/]|$)/.test(e.parentPath))
    .map((e) => join(e.parentPath, e.name));
}

const csprojs = (root: string, dir: string) => filesOf(root, dir, ".csproj");

// The one feed: a row change made or channelled in the units' production code anywhere but here is a second feed.
const feed = "src/Daoris.Kernel/Rows/RowFeed.cs";
const publishes = /Channel<RowChange>|<RowChange>\(|new (Upserted|Removed)\(/;

// Each line of the units' production code that publishes rows itself: one line each, naming the file and the line.
export function feeds(root: string, units: Pick<Unit, "paths">[]): string[] {
  const found: string[] = [];
  for (const file of units.flatMap((u) => u.paths.flatMap((p) => filesOf(root, p, ".cs")))) {
    const name = relative(root, file).replaceAll("\\", "/");
    if (name === feed) continue;
    readFileSync(file, "utf8").split("\n").forEach((line, i) => {
      if (publishes.test(line)) found.push(`${name}:${i + 1} publishes rows itself: a row source publishes through the kernel's RowFeed (docs/rebuild/09-rows.md)`);
    });
  }
  return found;
}

const referencesOf = (file: string) =>
  [...readFileSync(file, "utf8").matchAll(/<ProjectReference\s+Include="([^"]+)"/g)].map((m) => m[1].replaceAll("\\", "/").split("/").at(-1)!.replace(/\.csproj$/, ""));

const stub = "Daoris.Agents.Stub";

// Each reference a project of a unit holds that the unit may not: one line each, naming both projects.
export function violations(root: string, all: Scope[]): string[] {
  const units = all.filter((u) => u.paths.length > 0);   // a planned unit has no project yet
  const named = new Map(units.map((u) => [projectOf(u.paths[0]), u.id]));
  const found: string[] = [];
  for (const unit of units) {
    if (anything(unit.id)) continue;
    const mine = projectOf(unit.paths[0]);
    const may = new Set(allowed(unit.id).flatMap((id) => [...named].filter(([, n]) => n === id).map(([p]) => p)));
    for (const [dir, isTest] of [...unit.paths.map((p) => [p, false] as const), ...unit.tests.map((p) => [p, true] as const)]) {
      for (const file of csprojs(root, dir)) {
        const name = file.replaceAll("\\", "/").split("/").at(-1)!.replace(/\.csproj$/, "");
        for (const ref of referencesOf(file)) {
          if (ref === name || ref === stub && isTest || isTest && ref === mine || may.has(ref)) continue;
          found.push(`${name} references ${ref}, which the ${unit.id} unit may not (it may reference: ${[...may].join(", ") || "nothing"})`);
        }
      }
    }
  }
  return found;
}

export function run(root: string): number {
  const units = loadConfig(root).units;
  const found = [...violations(root, units), ...feeds(root, units)];
  for (const line of found) console.log(line);
  return found.length === 0 ? 0 : 1;
}

if (import.meta.main) process.exit(run(process.cwd()));

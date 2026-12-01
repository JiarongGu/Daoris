// Project references as the layering rule: each unit's projects may reference only what this table allows.
// See docs/rebuild/07-boundaries.md.
import { existsSync, readFileSync, readdirSync } from "node:fs";
import { join } from "node:path";
import { loadConfig, type Unit } from "./size-census.ts";

const table: Record<string, string[]> = {
  kernel: [],
  agents: ["kernel"],
  copies: ["kernel"],
  work: ["kernel"],
  delivery: ["kernel", "agents", "copies"],
  lines: ["kernel", "agents", "copies", "delivery", "work"],
  plugins: ["kernel"],
};

// A unit the table does not name is not judged: the host composes every unit.
const anything = (id: string) => !(id in table);

// What a unit's projects may reference: the table's row, named by unit id.
export const allowed = (id: string): string[] => table[id] ?? [];

type Scope = Pick<Unit, "id" | "paths" | "tests">;

const projectOf = (folder: string) => folder.replaceAll("\\", "/").replace(/\/$/, "").split("/").at(-1)!;

function csprojs(root: string, dir: string): string[] {
  const at = join(root, dir);
  if (!existsSync(at)) return [];
  return readdirSync(at, { withFileTypes: true, recursive: true })
    .filter((e) => e.isFile() && e.name.endsWith(".csproj") && !/[\\/](obj|bin)([\\/]|$)/.test(e.parentPath))
    .map((e) => join(e.parentPath, e.name));
}

const referencesOf = (file: string) =>
  [...readFileSync(file, "utf8").matchAll(/<ProjectReference\s+Include="([^"]+)"/g)].map((m) => m[1].replaceAll("\\", "/").split("/").at(-1)!.replace(/\.csproj$/, ""));

const stub = "Daoris.Agents.Stub";

// Each reference a project of a unit holds that the unit may not: one line each, naming both projects.
export function violations(root: string, units: Scope[]): string[] {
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
  const found = violations(root, loadConfig(root).units);
  for (const line of found) console.log(line);
  return found.length === 0 ? 0 : 1;
}

if (import.meta.main) process.exit(run(process.cwd()));

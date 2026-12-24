// Project references as the layering rule: each unit's projects may reference only what its `references` in tools/units.json allow
// (docs/rebuild/00-loop-kit.md).
import { existsSync, readdirSync, statSync } from "node:fs";
import { basename, join, relative } from "node:path";
import { projectItems } from "./rebuild-checks.ts";
import { loadConfig, under, type Config, type Unit } from "./size-census.ts";

type Scope = Pick<Unit, "id" | "references" | "testReferences" | "paths" | "tests">;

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

// Each reference a project of a unit holds that the unit may not: one line each, naming both projects. The table is the units' own
// `references` in tools/units.json: "any" for a unit that composes the others (the host), and a unit without the field fails, so a
// field left out never skips a unit. The system layer (`system`, design 52: the real processes behind the kernel's ports) is also open to
// the test projects of a unit outside the `core`, whose tests run against the real thing; a core unit's projects and tests never reference
// it, whatever its row lists.
export function violations(root: string, config: { units: Scope[]; testStub?: string; core?: string[]; system?: string }): string[] {
  const { units, testStub, core = [], system } = config;
  const named = new Map(units.flatMap(u => u.paths.map(path => [projectOf(path), u.id] as const)));
  const layer = [...named].find(([, id]) => id === system)?.[0];
  const found: string[] = [];
  for (const unit of units) {
    if (unit.references === "any") continue;
    if (!unit.references) {
      found.push(`the ${unit.id} unit declares no references in tools/units.json: list the units it may reference, or "any" for one that composes the others`);
      continue;
    }
    for (const [dir, isTest] of [...unit.paths.map((p) => [p, false] as const), ...unit.tests.map((p) => [p, true] as const)]) {
      const ids = new Set(isTest ? [...unit.references, ...unit.testReferences ?? []] : unit.references);
      const may = new Set([...named].filter(([, id]) => ids.has(id)).map(([project]) => project));
      for (const file of csprojs(root, dir)) {
        const name = file.replaceAll("\\", "/").split("/").at(-1)!.replace(/\.csproj$/, "");
        const project = relative(root, file).replaceAll("\\", "/");
        if (!isTest && unit.tests.some(folder => under(project, folder))) continue;
        for (const path of projectItems(root, project).references) {
          const ref = basename(path, ".csproj");
          if (ref === layer && core.includes(unit.id)) {
            found.push(`${name} references ${ref}, the system layer, which no project or test project of a core unit references (core in tools/units.json)`);
            continue;
          }
          if (named.get(ref) === unit.id || isTest && (ref === testStub || ref === layer) || may.has(ref)) continue;
          found.push(`${name} references ${ref}, which the ${unit.id} unit may not (it may reference: ${[...may].join(", ") || "nothing"})`);
        }
      }
    }
  }
  return found;
}

export function run(root: string): number {
  const config: Config = loadConfig(root);
  const found = violations(root, config);
  for (const line of found) console.log(line);
  return found.length === 0 ? 0 : 1;
}

if (import.meta.main) process.exit(run(process.cwd()));

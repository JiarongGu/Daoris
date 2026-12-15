// Project references as the layering rule: each unit's projects may reference only what its `references` in tools/units.json allow; and one feed publishes
// rows. See docs/rebuild/07-boundaries.md and docs/rebuild/09-rows.md.
import { existsSync, readFileSync, readdirSync, statSync } from "node:fs";
import { basename, dirname, join, relative, resolve } from "node:path";
import { loadConfig, projectsOf, slnx, type Config, type Unit } from "./size-census.ts";

type Scope = Pick<Unit, "id" | "references" | "paths" | "tests">;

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
  [...readFileSync(file, "utf8").matchAll(/<ProjectReference\s+Include="([^"]+)"/g)].map((m) => m[1].replaceAll("\\", "/"));

// Each reference a project of a unit holds that the unit may not: one line each, naming both projects. The table is the units' own
// `references` in tools/units.json: "any" for a unit that composes the others (the host), and a unit without the field fails, so a
// field left out never skips a unit. The system layer (`system`, design 52: the real processes behind the kernel's ports) is also open to
// the test projects of a unit outside the `core`, whose tests run against the real thing; a core unit's projects and tests never reference
// it, whatever its row lists.
export function violations(root: string, config: { units: Scope[]; testStub?: string; core?: string[]; system?: string }): string[] {
  const { units, testStub, core = [], system } = config;
  const built = existsSync(join(root, slnx)) ? new Set(projectsOf(root)) : null;
  const named = new Map(units.map((u) => [projectOf(u.paths[0]), u.id]));
  const layer = [...named].find(([, id]) => id === system)?.[0];
  const found: string[] = [];
  for (const unit of units) {
    if (unit.references === "any") continue;
    if (!unit.references) {
      found.push(`the ${unit.id} unit declares no references in tools/units.json: list the units it may reference, or "any" for one that composes the others`);
      continue;
    }
    const mine = projectOf(unit.paths[0]);
    const may = new Set(unit.references.flatMap((id) => [...named].filter(([, n]) => n === id).map(([p]) => p)));
    for (const [dir, isTest] of [...unit.paths.map((p) => [p, false] as const), ...unit.tests.map((p) => [p, true] as const)]) {
      for (const file of csprojs(root, dir)) {
        const name = basename(file, ".csproj");
        const outside = built && !built.has(relative(root, file).replaceAll("\\", "/"));
        for (const path of referencesOf(file)) {
          const ref = basename(path, ".csproj");
          // A unit waiting outside the solution keeps its links to removed projects until its own rewrite.
          if (outside && !named.has(ref) && !existsSync(resolve(dirname(file), path))) continue;
          if (ref === layer && core.includes(unit.id)) {
            found.push(`${name} references ${ref}, the system layer, which no project or test project of a core unit references (core in tools/units.json)`);
            continue;
          }
          if (ref === name || ref === testStub && isTest || isTest && ref === mine || isTest && ref === layer || may.has(ref)) continue;
          found.push(`${name} references ${ref}, which the ${unit.id} unit may not (it may reference: ${[...may].join(", ") || "nothing"})`);
        }
      }
    }
  }
  return found;
}

export function run(root: string): number {
  const config: Config = loadConfig(root);
  const found = [...violations(root, config), ...feeds(root, config.units)];
  for (const line of found) console.log(line);
  return found.length === 0 ? 0 : 1;
}

if (import.meta.main) process.exit(run(process.cwd()));

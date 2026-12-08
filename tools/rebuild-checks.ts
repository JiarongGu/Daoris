// The check set for one landing. See docs/rebuild/00-loop-kit.md.
import { spawnSync } from "node:child_process";
import { spawnTimed } from "./timed.mjs";
import { appendFileSync, existsSync, mkdirSync, readdirSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { basename, dirname, join, posix, relative, resolve } from "node:path";
import { acquireLock, checksVersion, isClean, treeOf, writeReceipt } from "./receipt.ts";
import { loadConfig, under, type Config, type Unit } from "./size-census.ts";

const kitDir = import.meta.dirname;
const slnx = "Daoris.Rebuild.slnx";
/** The doctrine executable the solution's build makes, from a tree's root. */
export const doctrineDll = join("src", "Daoris.Doctrine", "bin", "Debug", "net10.0", "daoris.dll");
const hasTests = (dir: string) => /\.Tests\b/.test(readFileSync(join(dir, slnx), "utf8"));

// timeoutMs: the step's own bound where the default would not do. The test step's guards a hang only: each test carries its own bounds,
// and another project's load on the same machine can make the whole suite several times slower without anything being wrong.
// before: tidied ahead of the step; account: what is printed after it, green or red. Neither can fail the step.
type Step = { name: string; cmd: string[]; when?: () => boolean; passes?: (out: string) => boolean; timeoutMs?: number; before?: () => void; account?: (ms: number) => string };

/** Where the test step's trx files go (VSTest's logger, one a project): each run's own folder under the tree's ignored `_fixtures/`, so no file an earlier
 *  run left can join the account and VSTest always gets a fresh folder; the earlier runs' folders are removed before it, as far as they will go. */
const timing = (dir: string) => join(dir, "_fixtures", "test-timing");
const trxIn = (folder: string) => (existsSync(folder) ? readdirSync(folder).filter((f) => f.endsWith(".trx")).map((f) => readFileSync(join(folder, f), "utf8")) : []);

type Skipped = { project: string; unit: string };

// What every test run reads: the test settings every test project shares and the solution's list of projects. A change to one runs every test project. The
// build inputs every project shares (`.props`, `.targets`, BannedSymbols.txt, global.json) are judged by the build step, and tools/units.json, which every
// slice's ceiling commit changes, by the censuses: neither runs an on-change suite (owner 12-09).
const shared = [/^src\/xunit\.runner\.json$/, /\.runsettings$/, /\.slnx?$/];

/** What a test project builds from beyond its own folder, read from its .csproj: each file it links (`Compile Include`) and the folder of each project it
 *  references (the stub agent it starts among them), as repository paths. A referenced project's own references are not followed, so a kernel change runs
 *  no on-change suite. */
export const projectInputs = (root: string) => (project: string): string[] =>
  [...readFileSync(join(root, project), "utf8").matchAll(/<(Compile|ProjectReference)\s+Include="([^"]+)"/g)].map(([, kind, path]) => {
    const target = posix.normalize(posix.join(posix.dirname(project), path.replaceAll("\\", "/")));
    return kind === "ProjectReference" ? posix.dirname(target) + "/" : target;
  });

/** The projects the test step runs (owner 12-08: the slow suites off the land): every project of the solution but the test projects of a unit `onChange` in
 *  tools/units.json names, where the branch changed nothing that project builds from: its own folder, its unit's paths and tests, and the files and projects
 *  its .csproj takes (<paramref name="inputsOf"/>). The shared test settings or the solution's project list, or no list of changes (`--all`, or no merge base
 *  with main), runs every project. A change elsewhere (the kernel, a build input every project shares, the ceilings) runs no on-change suite: the whole set
 *  runs at the route's phase ends. */
export function selection(config: Pick<Config, "onChange"> & { units: Pick<Unit, "id" | "paths" | "tests">[] }, projects: string[], changed: string[] | null,
  inputsOf: (project: string) => string[]): { run: string[]; skipped: Skipped[] } {
  if (changed === null || changed.some((f) => shared.some((input) => input.test(f)))) return { run: projects, skipped: [] };
  const skipped = projects.flatMap((project) => {
    const unit = config.units.find((u) => config.onChange?.includes(u.id) && u.tests.some((d) => under(project, d)));
    if (!unit) return [];
    const inputs = [posix.dirname(project) + "/", ...unit.paths, ...unit.tests, ...inputsOf(project)];
    return changed.some((f) => inputs.some((input) => under(f, input))) ? [] : [{ project, unit: unit.id }];
  });
  return { run: projects.filter((p) => !skipped.some((s) => s.project === p)), skipped };
}

/** The time account's lines for the test projects the selection left out, each with its unit and why. */
export const skippedLines = (skipped: Skipped[]) =>
  skipped.map((s) => `  skipped ${basename(s.project, ".csproj")}: ${s.unit} is onChange (tools/units.json) and the branch changes nothing under it`);

const projectsOf = (dir: string) => [...readFileSync(join(dir, slnx), "utf8").matchAll(/<Project\s+Path="([^"]+)"/g)].map((m) => m[1].replaceAll("\\", "/"));

/** The files the branch changed since its merge base with main, uncommitted and untracked ones included, a rename as both its names; null where
 *  there is no merge base or git could not say. */
function changedFiles(dir: string): string[] | null {
  const git = (...args: string[]) => spawnSync("git", ["-c", "core.quotePath=false", ...args], { cwd: dir, encoding: "utf8", timeout: 60_000 });
  const base = git("merge-base", "main", "HEAD");
  if (base.status !== 0) return null;
  const said = [git("diff", "--name-only", "-z", "--no-renames", base.stdout.trim()), git("ls-files", "-z", "--others", "--exclude-standard")];
  return said.every((r) => r.status === 0) ? said.flatMap((r) => r.stdout.split("\0").filter(Boolean)) : null;
}

export function steps(dir: string, all = false): Step[] {
  const sln = existsSync(join(dir, slnx));
  const page = existsSync(join(dir, "src", "Daoris.Page", "tsconfig.json"));
  const results = join(timing(dir), String(Date.now()));
  // The selection goes to the test step as one solution filter over the solution, so its projects still run side by side.
  const picked = sln ? selection(loadConfig(dir), projectsOf(dir), all ? null : changedFiles(dir), projectInputs(dir)) : { run: [], skipped: [] };
  const filter = join(results, "selected.slnf");
  const target = picked.skipped.length > 0 ? filter : slnx;
  const writeFilter = () => {
    if (target !== filter) return;
    mkdirSync(results, { recursive: true });
    writeFileSync(filter, JSON.stringify({ solution: { path: relative(results, join(dir, slnx)).replaceAll("\\", "/"), projects: picked.run } }, null, 2));
  };
  return [
    { name: "build", cmd: ["dotnet", "build", slnx, "-warnaserror"], when: () => sln },
    {
      name: "test", cmd: ["dotnet", "test", target, "--no-build", "--logger", "trx", "--results-directory", results], when: () => sln && hasTests(dir), timeoutMs: 20 * 60_000,
      before: () => { try { rmSync(timing(dir), { recursive: true, force: true }); } finally { writeFilter(); } },
      account: (ms) => [timeAccount(trxIn(results), ms), ...skippedLines(picked.skipped)].join("\n"),
    },
    // The page: its types come from the .NET records (the desktop's build writes them and builds the page), so it follows the build.
    { name: "page-version", cmd: [process.execPath, join(kitDir, "shenora-version.ts"), dir], when: () => page },
    { name: "page", cmd: [process.execPath, join("src", "Daoris.Page", "node_modules", "typescript", "bin", "tsc"), "-p", join("src", "Daoris.Page")], when: () => page },
    { name: "layers", cmd: [process.execPath, join("src", "Daoris.Page", "check-layers.ts")], when: () => page },
    { name: "page-tests", cmd: [process.execPath, "--test", join("src", "Daoris.Page") + "/"], when: () => page },
    { name: "census", cmd: [process.execPath, join(kitDir, "size-census.ts")] },
    { name: "references", cmd: [process.execPath, join(kitDir, "references-census.ts")] },
    { name: "sleeps", cmd: [process.execPath, join(kitDir, "sleeps-census.ts")] },
    { name: "duplicates", cmd: [process.execPath, join(kitDir, "duplicates-census.ts")] },
    { name: "decisions", cmd: [process.execPath, join(kitDir, "decision-status.ts"), "--check"] },
    // The doctrine executable the solution's build made: managed parts, private names, links, the brief's budget (D381).
    {
      name: "doctrine",
      cmd: ["dotnet", doctrineDll, "check"],
      when: () => sln,
      passes: (out) => /^passed names:/m.test(out),
    },
    { name: "kit-tests", cmd: [process.execPath, "--test", "tools/rebuild/"] },
  ];
}

/// What a red step prints: each failed test's block (its name, message and the head of its stack, which `dotnet test` writes before the later
/// projects' summaries and skips bury it), then the step's last 40 lines.
export function redExcerpt(out: string): string {
  const lines = out.split("\n");
  const failed = lines.flatMap((line, at) => (/^\s+Failed \S/.test(line) ? [lines.slice(at, at + 12).join("\n")] : []));
  return [...failed, ...(failed.length > 0 ? ["..."] : []), lines.slice(-40).join("\n")].join("\n");
}

const attributes = (tag = "") => Object.fromEntries([...tag.matchAll(/(\w+)="([^"]*)"/g)].map(([, name, value]) =>
  [name, value.replaceAll("&quot;", '"').replaceAll("&apos;", "'").replaceAll("&lt;", "<").replaceAll("&gt;", ">").replaceAll("&amp;", "&")]));
const seconds = (span = "0") => span.split(":").reduce((total, part) => total * 60 + Number(part), 0);

/// The test step's time account, a signal and never a limit: its wall time against the five-minute target (ROADMAP), each project's run (start to
/// finish, slowest first) and the ten slowest tests, read from the step's trx files. A project whose host ended before any result is named from the
/// assembly xunit said it started, with no results; a file without a run's times or a project's name is passed over.
export function timeAccount(trx: string[], wallMs: number, targetMs = 300_000): string {
  const projects: { name: string; s: number; tests: number }[] = [];
  const tests: { name: string; s: number }[] = [];
  for (const text of trx) {
    const times = attributes(text.match(/<Times\s[^>]*>/)?.[0]);
    const name = attributes(text.match(/<TestMethod\s[^>]*>/)?.[0]).codeBase?.split(/[\\/]/).at(-1)!.replace(/\.dll$/i, "") ?? text.match(/Starting:\s+([\w.-]+)/)?.[1];
    if (!times.start || !times.finish || !name) continue;
    const results = [...text.matchAll(/<UnitTestResult\s[^>]*>/g)].map((m) => attributes(m[0]));
    projects.push({ name, s: (Date.parse(times.finish) - Date.parse(times.start)) / 1000, tests: results.length });
    tests.push(...results.map((r) => ({ name: r.testName, s: seconds(r.duration) })));
  }
  const line = (s: number, what: string) => `${s.toFixed(1).padStart(8)}s  ${what}`;
  return [
    `time account (a signal, not a limit): the test step took ${(wallMs / 1000).toFixed(1)}s against the ${targetMs / 1000}s target`,
    ...projects.sort((a, b) => b.s - a.s).map((p) => line(p.s, `${p.name} (${p.tests > 0 ? `${p.tests} tests` : "no results"})`)),
    "  the ten slowest tests:",
    ...tests.sort((a, b) => b.s - a.s).slice(0, 10).map((t) => line(t.s, t.name)),
  ].join("\n");
}

export function check(dir: string, stepTimeoutMs = 300_000, all = false): { ok: boolean; red?: string; wall: number; ran: string[]; times: { name: string; ms: number }[] } {
  const started = Date.now();
  const ran: string[] = [];
  const times: { name: string; ms: number }[] = [];
  for (const step of steps(dir, all)) {
    if (step.when && !step.when()) continue;
    try { step.before?.(); } catch (e) { console.log(`${step.name}: not tidied before it (${(e as Error).message})`); }
    const t = Date.now();
    const r = spawnTimed(step.cmd[0], step.cmd.slice(1), { cwd: dir, encoding: "utf8", timeout: step.timeoutMs ?? stepTimeoutMs });
    const out = (r.stdout ?? "") + (r.stderr ?? "");
    const green = r.status === 0 && (step.passes?.(out) ?? true);
    const ms = Date.now() - t;
    console.log(`${green ? "ok  " : "RED "} ${step.name} ${(ms / 1000).toFixed(1)}s`);
    if (step.account) try { console.log(step.account(ms)); } catch (e) { console.log(`no time account: ${(e as Error).message}`); }
    ran.push(step.name);
    times.push({ name: step.name, ms });
    if (!green) {
      console.log(redExcerpt(out));
      return { ok: false, red: step.name, wall: Date.now() - started, ran, times };
    }
  }
  return { ok: true, wall: Date.now() - started, ran, times };
}

/// The checks, and a receipt when they are green on a worktree that was clean at the start and at the end with the same tree: a receipt never covers files no commit held.
export function runWithReceipt(dir: string, run: () => ReturnType<typeof check> = () => check(dir)): ReturnType<typeof check> {
  const before = { tree: treeOf(dir), clean: isClean(dir), version: checksVersion(dir) };
  const result = run();
  if (result.ok) {
    const file = before.clean && treeOf(dir) === before.tree ? writeReceipt(dir, result.times, before.version) : null;
    console.log(file ? `receipt written for tree ${before.tree.slice(0, 10)}` : "no receipt: the worktree was not clean, or the tree changed during the run");
  }
  return result;
}

if (import.meta.main) {
  const args = process.argv.slice(2);
  const d = args.indexOf("--dir");
  const dir = resolve(d >= 0 ? args[d + 1] : ".");
  // One full run at a time on the machine: two together slow each other more than twice over. The wait is bounded and said.
  const wait = Number(process.env.DAORIS_CHECKS_WAIT_MS ?? 20 * 60_000);
  const branch = spawnSync("git", ["rev-parse", "--abbrev-ref", "HEAD"], { cwd: dir, encoding: "utf8", timeout: 30_000 }).stdout.trim();
  let release: () => void;
  try { release = acquireLock(dir, { branch, waitMs: wait, say: console.log }); } catch (e) { console.log(`${(e as Error).message}; set DAORIS_CHECKS_WAIT_MS to wait longer`); process.exit(1); }
  let result: ReturnType<typeof check>;
  try { result = runWithReceipt(dir, () => check(dir, undefined, args.includes("--all"))); } finally { release(); }
  const head = spawnSync("git", ["rev-parse", "HEAD"], { cwd: dir, encoding: "utf8", timeout: 30_000 }).stdout.trim();
  const v = args.indexOf("--verdicts");
  const verdicts = v >= 0 ? resolve(args[v + 1]) : join(dir, "local", "land", "verdicts.jsonl");
  mkdirSync(dirname(verdicts), { recursive: true });
  appendFileSync(verdicts,
    JSON.stringify({ commit: head, steps: result.ran, wallMs: result.wall, verdict: result.ok ? "green" : `red:${result.red}` }) + "\n");
  console.log(result.ok ? `green in ${(result.wall / 1000).toFixed(1)}s` : `red at ${result.red}`);
  process.exit(result.ok ? 0 : 1);
}

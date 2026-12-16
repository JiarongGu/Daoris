// The check set for one landing. See docs/rebuild/00-loop-kit.md.
import { spawnSync } from "node:child_process";
import { spawnTimed } from "./timed.mjs";
import { appendFileSync, existsSync, mkdirSync, readdirSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { basename, dirname, join, normalize, posix, relative, resolve } from "node:path";
import { acquireLock, checksVersion, isClean, treeOf, writeReceipt } from "./receipt.ts";
import { under } from "./size-census.ts";

const kitDir = import.meta.dirname;
const slnx = "Daoris.Rebuild.slnx";
/** The doctrine executable the solution's build makes, from a tree's root. */
export const doctrineDll = join("src", "Daoris.Doctrine", "bin", "Debug", "net10.0", "daoris.dll");
type Options = { all?: boolean; e2e?: boolean };
type Choice = { name: string; run: boolean; reason: string };

// timeoutMs: the step's own bound where the default would not do. The test step's guards a hang only: each test carries its own bounds,
// and another project's load on the same machine can make the whole suite several times slower without anything being wrong.
// before: tidied ahead of the step; account: what is printed after it, green or red. Neither can fail the step.
type Step = Choice & { cmd: string[]; projects?: Choice[]; passes?: (out: string) => boolean; timeoutMs?: number; before?: () => void; account?: (ms: number) => string };

/** Where the test step's trx files go (VSTest's logger, one a project): each run's own folder under the tree's ignored `_fixtures/`, so no file an earlier
 *  run left can join the account and VSTest always gets a fresh folder; the earlier runs' folders are removed before it, as far as they will go. */
const timing = (dir: string) => join(dir, "_fixtures", "test-timing");
const trxIn = (folder: string) => (existsSync(folder) ? readdirSync(folder).filter((f) => f.endsWith(".trx")).map((f) => readFileSync(join(folder, f), "utf8")) : []);

// Read each project once. Keep globs as patterns so a deleted file still matches.
export function projectInputs(root: string) {
  const graph = new Map<string, { files: string[]; references: string[] }>();
  function read(project: string) {
    const folder = posix.dirname(project);
    const files = [folder + "/"], references: string[] = [];
    const xml = readFileSync(join(root, project), "utf8").replace(/<!--[\s\S]*?-->/g, "");
    const items = /<(ProjectReference|Compile|Content|None|EmbeddedResource|AdditionalFiles|PageInput)\b[^>]*?\bInclude="([^"]+)"/g;
    for (const [, kind, paths] of xml.matchAll(items)) {
      for (const path of paths.split(";")) {
        if (path.includes("$(")) continue; // generated build outputs
        const target = posix.join(folder, path.trim().replaceAll("\\", "/"));
        (kind === "ProjectReference" ? references : files).push(target);
      }
    }
    const inputs = { files, references };
    graph.set(project, inputs);
    return inputs;
  }
  return (project: string) => {
    const projects = new Set([project]), files: string[] = [];
    for (const path of projects) {
      const inputs = graph.get(path) ?? read(path);
      files.push(...inputs.files);
      for (const ref of inputs.references) projects.add(ref);
    }
    return files;
  };
}

// Shared test settings and the solution affect every ordinary suite. The build judges shared build settings.
const shared = /^src\/xunit\.runner\.json$|\.(runsettings|slnx?)$/;
const matches = (file: string, input: string) => /[*?]/.test(input) ? posix.matchesGlob(file, input) : under(file, input);

export function selection(options: Options, projects: string[], changed: string[] | null, inputsOf: (project: string) => string[]) {
  const common = changed?.find((file) => shared.test(file));
  function choose(name: string, inputs: () => string[]): Choice {
    if (options.all) return { name, run: true, reason: "--all" };
    if (name.endsWith(".E2E.Tests.csproj"))
      return { name, run: !!options.e2e, reason: options.e2e ? "--e2e" : "requires --e2e or --all" };
    if (!changed) return { name, run: true, reason: "no change list" };
    if (common) return { name, run: true, reason: "shared input " + common + " changed" };
    const paths = inputs();
    const hit = changed.find((file) => paths.some((path) => matches(file, path)));
    return { name, run: !!hit, reason: hit ? hit + " changed" : "nothing it builds from changed" };
  }
  const generator = projects.find((p) => p.endsWith("/Daoris.Views.Generator.csproj"));
  return {
    projects: projects.filter((p) => p.endsWith(".Tests.csproj")).map((p) => choose(p, () => inputsOf(p))),
    page: choose("page-tests", () => ["src/Daoris.Page/", ...(generator ? inputsOf(generator) : [])]),
    kit: choose("kit-tests", () => ["tools/"]),
  };
}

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

export function steps(dir: string, options: Options = {}): Step[] {
  const sln = existsSync(join(dir, slnx));
  const page = existsSync(join(dir, "src", "Daoris.Page", "tsconfig.json"));
  const always = { run: true, reason: "always" };
  const solutionStep = sln ? always : { run: false, reason: "no solution" };
  const pageStep = page ? always : { run: false, reason: "no page" };
  const results = join(timing(dir), String(Date.now()));
  // The selection goes to the test step as one solution filter over the solution, so its projects still run side by side.
  const picked = selection(options, sln ? projectsOf(dir) : [], options.all ? null : changedFiles(dir), projectInputs(dir));
  const projects = picked.projects.filter((p) => p.run).map((p) => p.name);
  const filter = join(results, "selected.slnf");
  const target = picked.projects.length === projects.length ? slnx : filter;
  const writeFilter = () => {
    if (target !== filter) return;
    mkdirSync(results, { recursive: true });
    // The SDK looks up filter entries with native separators, even when the solution uses forward slashes.
    const solution = { path: relative(results, join(dir, slnx)), projects: projects.map(normalize) };
    writeFileSync(filter, JSON.stringify({ solution }, null, 2));
  };
  return [
    { name: "build", cmd: ["dotnet", "build", slnx, "-warnaserror"], ...solutionStep },
    {
      name: "test", cmd: ["dotnet", "test", target, "--no-build", "--logger", "trx", "--results-directory", results], timeoutMs: 20 * 60_000,
      projects: picked.projects, run: projects.length > 0, reason: `${projects.length} of ${picked.projects.length} test projects selected`,
      before: () => { try { rmSync(timing(dir), { recursive: true, force: true }); } finally { writeFilter(); } },
      account: (ms) => timeAccount(trxIn(results), ms, picked.projects),
    },
    { name: "page-version", cmd: [process.execPath, join(kitDir, "shenora-version.ts"), dir], ...pageStep },
    { name: "page", cmd: [process.execPath, join("src", "Daoris.Page", "node_modules", "typescript", "bin", "tsc"), "-p", join("src", "Daoris.Page")], ...pageStep },
    { name: "layers", cmd: [process.execPath, join("src", "Daoris.Page", "check-layers.ts")], ...pageStep },
    { ...picked.page, ...(!page && pageStep), cmd: [process.execPath, "--test", join("src", "Daoris.Page") + "/"] },
    { name: "census", cmd: [process.execPath, join(kitDir, "size-census.ts")], ...always },
    { name: "references", cmd: [process.execPath, join(kitDir, "references-census.ts")], ...always },
    { name: "sleeps", cmd: [process.execPath, join(kitDir, "sleeps-census.ts")], ...always },
    { name: "duplicates", cmd: [process.execPath, join(kitDir, "duplicates-census.ts")], ...always },
    { name: "decisions", cmd: [process.execPath, join(kitDir, "decision-status.ts"), "--check"], ...always },
    // The doctrine executable the solution's build made: managed parts, private names, links, the brief's budget (D6).
    {
      name: "doctrine",
      cmd: ["dotnet", doctrineDll, "check"],
      ...solutionStep,
      passes: (out) => /^passed names:/m.test(out),
    },
    { ...picked.kit, cmd: [process.execPath, "--test", "tools/rebuild/"] },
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
export function timeAccount(trx: string[], wallMs: number, suites: Choice[] = [], targetMs = 300_000): string {
  const skipped = suites.filter((s) => !s.run).map((s) => `  skipped ${basename(s.name, ".csproj")}  ${s.reason}`);
  if (skipped.length && skipped.length === suites.length) return skipped.join("\n");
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
    ...(tests.length ? ["  the ten slowest tests:"] : []),
    ...tests.sort((a, b) => b.s - a.s).slice(0, 10).map((t) => line(t.s, t.name)),
    ...skipped,
  ].join("\n");
}

const describe = (s: Choice) => `${s.run ? "run " : "skip"} ${basename(s.name, ".csproj")}  ${s.reason}`;

export function check(dir: string, stepTimeoutMs = 300_000, options: Options = {}): { ok: boolean; red?: string; wall: number; ran: string[]; times: { name: string; ms: number }[] } {
  const started = Date.now();
  const ran: string[] = [];
  const times: { name: string; ms: number }[] = [];
  for (const step of steps(dir, options)) {
    if (!step.run) {
      console.log(describe(step));
      if (step.projects?.length) console.log(timeAccount([], 0, step.projects));
      continue;
    }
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
  const options = { all: args.includes("--all"), e2e: args.includes("--e2e") };
  if (args.includes("--plan")) {
    for (const step of steps(dir, options)) {
      console.log(describe(step));
      for (const project of step.projects ?? []) console.log("  " + describe(project));
    }
    process.exit(0);
  }
  // One full run at a time on the machine: two together slow each other more than twice over. The wait is bounded and said.
  const wait = Number(process.env.DAORIS_CHECKS_WAIT_MS ?? 20 * 60_000);
  const branch = spawnSync("git", ["rev-parse", "--abbrev-ref", "HEAD"], { cwd: dir, encoding: "utf8", timeout: 30_000 }).stdout.trim();
  let release: () => void;
  try { release = acquireLock(dir, { branch, waitMs: wait, say: console.log }); } catch (e) { console.log(`${(e as Error).message}; set DAORIS_CHECKS_WAIT_MS to wait longer`); process.exit(1); }
  let result: ReturnType<typeof check>;
  try { result = runWithReceipt(dir, () => check(dir, undefined, options)); } finally { release(); }
  const head = spawnSync("git", ["rev-parse", "HEAD"], { cwd: dir, encoding: "utf8", timeout: 30_000 }).stdout.trim();
  const v = args.indexOf("--verdicts");
  const verdicts = v >= 0 ? resolve(args[v + 1]) : join(dir, "local", "land", "verdicts.jsonl");
  mkdirSync(dirname(verdicts), { recursive: true });
  appendFileSync(verdicts,
    JSON.stringify({ commit: head, steps: result.ran, wallMs: result.wall, verdict: result.ok ? "green" : `red:${result.red}` }) + "\n");
  console.log(result.ok ? `green in ${(result.wall / 1000).toFixed(1)}s` : `red at ${result.red}`);
  process.exit(result.ok ? 0 : 1);
}

// The check set for one landing. See docs/rebuild/00-loop-kit.md.
import { spawnSync } from "node:child_process";
import { spawnTimed } from "./timed.mjs";
import { appendFileSync, existsSync, mkdirSync, readdirSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { basename, dirname, join, normalize, posix, relative, resolve } from "node:path";
import { acquireLock, checksVersion, findReceipt, isClean, mergeBase, treeOf, writeReceipt } from "./receipt.ts";
import { under } from "./size-census.ts";

const kitDir = import.meta.dirname;
const slnx = "Daoris.Rebuild.slnx";
/** The doctrine executable the solution's build makes, from a tree's root. */
export const doctrineDll = join("src", "Daoris.Doctrine", "bin", "Debug", "net10.0", "daoris.dll");
type Options = { all?: boolean; e2e?: boolean; recheck?: boolean };
type Choice = { name: string; run: boolean; reason: string };

// timeoutMs: the step's own bound where the default would not do. The test step's guards a hang only: each test carries its own bounds,
// and another project's load on the same machine can make the whole suite several times slower without anything being wrong.
// before: tidied ahead of the step; account: what is printed after it, green or red. Neither can fail the step.
type Step = Choice & { cmd: string[]; projects?: Choice[]; passes?: (out: string) => boolean; timeoutMs?: number; before?: () => void; account?: (ms: number) => string };

/** Where the test step's trx files go (VSTest's logger, one a project): each run's own folder under the tree's ignored `_fixtures/`, so no file an earlier
 *  run left can join the account and VSTest always gets a fresh folder; the earlier runs' folders are removed before it, as far as they will go. */
const timing = (dir: string) => join(dir, "_fixtures", "test-timing");
const trxIn = (folder: string) => (existsSync(folder) ? readdirSync(folder).filter((f) => f.endsWith(".trx")).map((f) => readFileSync(join(folder, f), "utf8")) : []);

// Keep the solution's spelling for the SDK and Git's for the plan. Only comparison keys fold case.
const repoPath = (path: string) => posix.normalize(path.replaceAll("\\", "/"));
const pathKey = (path: string) => process.platform === "win32" ? repoPath(path).toLowerCase() : repoPath(path);
const endsWith = (path: string, suffix: string) => pathKey(path).endsWith(pathKey(suffix));

// Read each project once. Keep globs as patterns so a deleted file still matches.
export function projectInputs(root: string) {
  const graph = new Map<string, { files: string[]; references: string[] }>();
  function source(path: string) {
    try { return readFileSync(join(root, path), "utf8").replace(/<!--[\s\S]*?-->/g, ""); }
    catch (e) { if ((e as NodeJS.ErrnoException).code !== "ENOENT") throw e; return ""; }
  }
  function read(project: string) {
    const folder = posix.dirname(project);
    const files = [folder + "/"], references: string[] = [];
    // Includes in directly imported props are relative to the importing project, just as in MSBuild.
    const xml = source(project).replace(/<Import\s+Project="([^"$]+\.props)"[^>]*>/g, (_, path) => {
      const input = repoPath(folder + "/" + path);
      files.push(input);
      return source(input);
    });
    const items = /<(ProjectReference|Compile|Content|None|EmbeddedResource|AdditionalFiles|PageInput)\b[^>]*?\bInclude="([^"]+)"/g;
    for (const [, kind, paths] of xml.matchAll(items)) {
      for (const path of paths.split(";")) {
        if (path.includes("$(")) continue; // generated build outputs
        const target = repoPath(folder + "/" + path.trim());
        (kind === "ProjectReference" ? references : files).push(target);
      }
    }
    const inputs = { files, references };
    graph.set(pathKey(project), inputs);
    return inputs;
  }
  return (project: string) => {
    const projects = new Map([[pathKey(project), repoPath(project)]]), files: string[] = [];
    for (const [key, path] of projects) {
      const inputs = graph.get(key) ?? read(path);
      files.push(...inputs.files);
      for (const ref of inputs.references) projects.set(pathKey(ref), ref);
    }
    return files;
  };
}

// These settings also govern test host timeouts, runtime assets and the kit's planted build under the bans.
const shared = new Set(["Directory.Build.props", "Directory.Packages.props", "global.json", "src/BannedSymbols.txt", "src/xunit.runner.json"].map(pathKey));
const sharedPattern = /^(src|tests)\/[^/]*\.props$|\.(runsettings|slnx?)$/;
const matches = (file: string, input: string) => /[*?]/.test(input) ? posix.matchesGlob(file, input) : under(file, input);
const windowsSources = new Map([
  ["copies", /^src\/Daoris\.Copies[./]/i],
  ["land", /^(src\/Daoris\.(Copies\/Land\/|Delivery\/Land\.cs$)|tools\/land\.ts$)/i],
  ["map", /^src\/Daoris\.(Map|Copies)\//i],
  ["plugins", /^src\/Daoris\.Plugins\//i],
]);

const leanProjects = ["src/Daoris.Kernel/Daoris.Kernel.csproj", "src/Daoris.Capture/Daoris.Capture.csproj",
  "src/Daoris.Desktop/Daoris.Desktop.csproj", "tests/Daoris.Kernel.Tests/Daoris.Kernel.Tests.csproj",
  "tests/Daoris.Desktop.Tests/Daoris.Desktop.Tests.csproj", "src/Daoris.Host/Daoris.Host.csproj"];

export function selection(options: Options, projects: string[], changed: string[] | null, inputsOf: (project: string) => string[]) {
  const changes = changed?.map((file) => ({ file, key: pathKey(file) }));
  const common = changes?.find(({ key }) => shared.has(key) || sharedPattern.test(key))?.file;
  function choose(name: string, inputs: () => string[]): Choice {
    if (options.all) return { name, run: true, reason: "--all" };
    if (endsWith(name, ".E2E.Tests.csproj"))
      return { name, run: !!options.e2e, reason: options.e2e ? "--e2e" : "requires --e2e or --all" };
    if (!changes) return { name, run: true, reason: "no change list" };
    const boundary = name.match(/\/Daoris\.([^/]+)\.Windows\.Tests\.csproj$/i)?.[1];
    const sources = windowsSources.get(boundary?.toLowerCase() ?? "");
    if (sources) {
      // Follow every linked test input while keeping production changes within this boundary.
      const tests = [pathKey(posix.dirname(name)), ...inputs().filter(p => /^tests\//i.test(p)).map(pathKey)];
      const file = changes.find(({ key }) => /^src\/Daoris\.Hal[./]/i.test(key) || sources.test(key) ||
        tests.some(path => matches(key, path)))?.file;
      return { name, run: !!file, reason: file ? file + " changed" : boundary + " boundary unchanged" };
    }
    if (common) return { name, run: true, reason: "shared input " + common + " changed" };
    const paths = inputs().map(pathKey);
    const file = changes.find(({ key }) => paths.some((path) => matches(key, path)))?.file;
    return { name, run: !!file, reason: file ? file + " changed" : "nothing it builds from changed" };
  }
  const generator = projects.find((p) => endsWith(p, "/Daoris.Views.Generator.csproj"));
  return {
    projects: projects.filter((p) => endsWith(p, ".Tests.csproj")).map((p) => choose(p, () => inputsOf(p))),
    page: choose("page-tests", () => ["src/Daoris.Page/", "tools/timed.mjs", "tools/rebuild/fixture.ts", ...(generator ? inputsOf(generator) : [])]),
    // The lean suite (tools/rebuild/lean-bin.test.mjs) evaluates and builds these projects, so a change to one is a change to it.
    kit: choose("kit-tests", () => ["tools/", ...leanProjects]),
  };
}

const projectsOf = (dir: string) => [...readFileSync(join(dir, slnx), "utf8").matchAll(/<Project\s+Path="([^"]+)"/g)].map((m) => repoPath(m[1]));

/** Capture the base with the diff that selects suites, including uncommitted files and both names of a rename.
 *  A failed diff runs every ordinary suite but cannot certify a base. */
function changes(dir: string, options: Options) {
  const base = mergeBase(dir);
  if (options.all) return { base, files: null };
  if (!base) return { base: null, files: null };
  const git = (...args: string[]) => spawnSync("git", ["-c", "core.quotePath=false", ...args], { cwd: dir, encoding: "utf8", timeout: 60_000 });
  const said = [git("diff", "--name-only", "-z", "--no-renames", base), git("ls-files", "-z", "--others", "--exclude-standard")];
  const files = said.every((r) => r.status === 0) ? said.flatMap((r) => r.stdout.split("\0").filter(Boolean)) : null;
  return { base: files?.length ? base : null, files };
}

// Use the same worker budget for MSBuild and the processes it starts.
export function buildOptions() {
  const count = process.env.DOTNET_PROCESSOR_COUNT;
  return ["--disable-build-servers", ...(count && /^[1-9]\d*$/.test(count) ? [`-m:${count}`] : [])];
}

export function steps(dir: string, options: Options = {}, files = changes(dir, options).files): Step[] {
  const sln = existsSync(join(dir, slnx));
  const page = existsSync(join(dir, "src", "Daoris.Page", "tsconfig.json"));
  const always = { run: true, reason: "always" };
  const solutionStep = sln ? always : { run: false, reason: "no solution" };
  const pageStep = page ? always : { run: false, reason: "no page" };
  const results = join(timing(dir), String(Date.now()));
  // The selection goes to the test step as one solution filter over the solution, so its projects still run side by side.
  const picked = selection(options, sln ? projectsOf(dir) : [], files, projectInputs(dir));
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
    { name: "build", cmd: ["dotnet", "build", slnx, "-warnaserror", ...buildOptions()], ...solutionStep },
    {
      name: "test", cmd: ["dotnet", "test", target, "--no-build", ...buildOptions(), "--logger", "trx", "--results-directory", results], timeoutMs: 20 * 60_000,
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
    { ...picked.kit, timeoutMs: 15 * 60_000, cmd: [process.execPath, "--test", "tools/rebuild/"] },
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

type CheckResult = { ok: boolean; red?: string; wall: number; ran: string[]; times: { name: string; ms: number }[] };

export function check(dir: string, stepTimeoutMs = 300_000, options: Options = {}, files?: string[] | null): CheckResult {
  const started = Date.now();
  const ran: string[] = [];
  const times: { name: string; ms: number }[] = [];
  for (const step of steps(dir, options, files)) {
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

// An explicit window request always runs, since a default receipt for the same diff omits the windows.
export function runWithReceipt(dir: string, run?: () => CheckResult, options: Options = {}): CheckResult {
  const tree = treeOf(dir), clean = isClean(dir);
  const { base, files } = changes(dir, options);
  const key = clean && base ? { tree, base, version: checksVersion(dir), all: options.all } : null;
  if (key && !options.recheck && !options.e2e) {
    const receipt = findReceipt(dir, key);
    if (receipt) {
      console.log("reused the receipt made " + receipt.madeAt + " on " + receipt.branch);
      return { ok: true, wall: 0, ran: [], times: [] };
    }
  }
  const result = run ? run() : check(dir, undefined, options, files);
  if (result.ok) {
    if (!base) console.log(files ? "no receipt: no changes" : "no receipt: no change list");
    else if (key && writeReceipt(dir, key, result.times)) console.log(`receipt written for tree ${tree.slice(0, 10)} from ${base.slice(0, 10)}`);
    else console.log("no receipt: the worktree was not clean, or the tree changed during the run");
  }
  return result;
}

if (import.meta.main) {
  const args = process.argv.slice(2);
  const d = args.indexOf("--dir");
  const dir = resolve(d >= 0 ? args[d + 1] : ".");
  const options = { all: args.includes("--all"), e2e: args.includes("--e2e"), recheck: args.includes("--recheck") };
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
  let result: CheckResult;
  try { result = runWithReceipt(dir, undefined, options); } finally { release(); }
  const head = spawnSync("git", ["rev-parse", "HEAD"], { cwd: dir, encoding: "utf8", timeout: 30_000 }).stdout.trim();
  const v = args.indexOf("--verdicts");
  const verdicts = v >= 0 ? resolve(args[v + 1]) : join(dir, "local", "land", "verdicts.jsonl");
  mkdirSync(dirname(verdicts), { recursive: true });
  appendFileSync(verdicts,
    JSON.stringify({ commit: head, steps: result.ran, wallMs: result.wall, verdict: result.ok ? "green" : `red:${result.red}` }) + "\n");
  console.log(result.ok ? `green in ${(result.wall / 1000).toFixed(1)}s` : `red at ${result.red}`);
  process.exit(result.ok ? 0 : 1);
}

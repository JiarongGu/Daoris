// The checks of one checkout: what each suite reads, which of them the change and the earlier green runs leave to run, and that run.
// See docs/rebuild/00-loop-kit.md.
import { appendFileSync, existsSync, mkdirSync, readdirSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { availableParallelism } from "node:os";
import { basename, dirname, join, normalize, posix, relative, resolve } from "node:path";
import { parseArgs } from "node:util";
import { acquireLock, contentHash, findGreen, hash, keepGreen, listing, readTree, type Listing, type Tree } from "./receipt.ts";
import { under } from "./size-census.ts";
import { runTimed } from "./timed.mjs";
import { carriedFiles } from "./worktree-setup.mjs";

const kitDir = import.meta.dirname;
const documents = "packages/documents/", ui = "packages/ui/";
const slnx = "Daoris.Rebuild.slnx", pageDir = "src/Daoris.Page/", doctrineProject = "src/Daoris.Doctrine/Daoris.Doctrine.csproj";
/** The doctrine executable its build makes, from a tree's root. */
export const doctrineDll = join("src", "Daoris.Doctrine", "bin", "Debug", "net10.0", "daoris.dll");

export type Options = { all?: boolean; e2e?: boolean; recheck?: boolean };
type Reads = string | RegExp;
/** One verdict: a project's build, a project's tests, one tool test file, or one check of the whole tree. */
export type Suite = { name: string; reads: Reads[]; window: boolean; run: boolean; reason: string; key: string };

// Keep the solution's spelling for the SDK and Git's for the plan. Only comparison keys fold case.
const repoPath = (path: string) => posix.normalize(path.replaceAll("\\", "/"));
const pathKey = (path: string) => process.platform === "win32" ? repoPath(path).toLowerCase() : repoPath(path);
const label = (suite: Suite) => basename(suite.name, ".csproj");

/** A file's text, and none for one that is not there: what it would have named is then not known, but its own path still is. */
function textOf(root: string, path: string): string {
  try { return readFileSync(join(root, path), "utf8"); }
  catch (e) { if (!["ENOENT", "EISDIR"].includes((e as NodeJS.ErrnoException).code!)) throw e; return ""; }
}

export function solutionProjects(root: string) {
  return [...textOf(root, slnx).matchAll(/<Project\s+Path="([^"]+)"/g)].map(([, path]) => repoPath(path));
}

export function solutionFilter(root: string, file: string, projects: string[]) {
  mkdirSync(dirname(file), { recursive: true });
  // The SDK looks up filter entries with native separators, even when the solution uses forward slashes.
  const solution = { path: relative(dirname(file), join(root, slnx)), projects: projects.map(project => normalize(project)) };
  writeFileSync(file, JSON.stringify({ solution }, null, 2));
  return file;
}

export function projectItems(root: string, project: string) {
  const source = (path: string) => textOf(root, path).replace(/<!--[\s\S]*?-->/g, "");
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
  return { files, references };
}

// Read each project once. Keep globs as patterns so a deleted file still matches.
export function projectGraph(root: string, solution: string[]) {
  const spelling = new Map(solution.map(path => [pathKey(path), path]));
  const cache = new Map<string, ReturnType<typeof projectItems>>();
  function items(path: string) {
    const key = pathKey(path);
    if (!cache.has(key)) cache.set(key, projectItems(root, path));
    return cache.get(key)!;
  }
  function dependencies(roots: string[]) {
    const projects = new Map(roots.map(path => [pathKey(path), repoPath(path)]));
    for (const path of projects.values()) {
      for (const ref of items(path).references) {
        const key = pathKey(ref);
        if (!projects.has(key)) projects.set(key, spelling.get(key) ?? ref);
      }
    }
    return [...projects.values()];
  }
  return { items, dependencies };
}

/** A module and all it imports by a relative path, however far. */
function moduleReads(root: string, file: string): string[] {
  const found = new Set([file]);
  for (const each of found)
    for (const [, path] of textOf(root, each).matchAll(/\b(?:from|import)\s*\(?\s*["'](\.[^"']+)["']/g)) found.add(posix.join(posix.dirname(each), path));
  return [...found];
}

/** What node tests read: all they import, the package that says how node loads it, and the files each opens or starts itself, which show in no import: it names
 *  them in a "// reads:" line. */
const testReads = (root: string, tests: string[]) => ["package.json", ...tests.flatMap((file) =>
  [...moduleReads(root, file), ...[...textOf(root, file).matchAll(/^\/\/ reads: (.+)$/gm)].flatMap(([, list]) => list.trim().split(/\s+/))])];

/** The files of a list an input names: a file, a folder, a pattern or an expression. Each input is matched once, however many suites share it. */
function finder(paths: string[]) {
  const keyed = paths.map((path) => ({ path, key: pathKey(path) })), found = new Map<Reads, string[]>();
  return (input: Reads) => {
    const known = found.get(input);
    if (known) return known;
    const name = typeof input === "string" ? pathKey(input) : input;
    const hit = keyed.filter(({ key }) => typeof name !== "string" ? name.test(key) : /[*?]/.test(name) ? posix.matchesGlob(key, name) : under(key, name)).map(({ path }) => path);
    found.set(input, hit);
    return hit;
  };
}

const everything = /^/, readsAll = (reads: Reads[]) => reads.includes(everything);
// What every project reads without naming it: the files MSBuild, NuGet and the compiler look for above a project, and the two the shared props name.
const shared = /^((src|tests)\/)?([^/]*\.(props|targets|rsp|runsettings|slnx?)|\.(editorconfig|globalconfig)|nuget\.config|global\.json)$|^src\/(BannedSymbols\.txt|xunit\.runner\.json)$/i;
// The suites that start real programs follow the code that meets those programs and their own tests, not all they link: the ordinary suites judge the rest on
// stand-ins. Their build follows everything, as any project's does.
const windows = ["src/Core/Daoris.Hal/", "src/Daoris.Hal.Windows/", "src/Packages/Daoris.Hal.Windows.Processes/"];
const service = [...windows, "src/Daoris.Hal.Protocol/", "src/Daoris.Hal.Service/"];
const git = "src/Packages/Daoris.Hal.Git/", repositories = "src/Packages/Daoris.Repositories/", passages = "src/Packages/Daoris.Passages/";
const boundaries: Record<string, Reads[]> = {
  "Daoris.Hal.Git.Windows.Tests": [...windows, git],
  "Daoris.Copies.Windows.Tests": [...service, git, repositories, passages, "src/Daoris.Copies/"],
  "Daoris.Land.Windows.Tests": [...service, git, repositories, "src/Daoris.Copies/Land/"],
  "Daoris.Map.Windows.Tests": [...service, git, repositories, "src/Daoris.Map/"],
  "Daoris.Plugins.Windows.Tests": [...service, /^src\/Daoris\.Plugins(\.[^/]+)?\//i, "examples/plugins/"],
};

/** Every suite of a tree by its step, in the order they run, with whether the change since main reaches it. */
export function selection(root: string, { files, changed }: Pick<Tree, "files" | "changed">, options: Options = {}): Record<string, Suite[]> {
  const reached = finder(changed ?? []), paths = [...files.keys()];
  const page = files.has(pageDir + "tsconfig.json"), solution = files.has(slnx);
  const projects = solution ? solutionProjects(root) : [];
  const graph = projectGraph(root, projects);
  const inputs = (project: string) => graph.dependencies([project]).flatMap(path => graph.items(path).files);
  function suite(name: string, reads: Reads[], { window = false, follows = reads } = {}): Suite {
    const choice = (run: boolean, reason: string) => ({ name, reads, window, run, reason, key: "" });
    if (options.all) return choice(true, "--all");
    if (window) return choice(!!options.e2e, options.e2e ? "--e2e" : "requires --e2e or --all");
    if (readsAll(reads)) return choice(true, "reads the whole tree");
    if (!changed) return choice(true, "no change list");
    const [file] = follows.flatMap(reached);
    return choice(!!file, file ? file + " changed" : "nothing it reads changed");
  }
  const whole = (name: string, there = true) => there ? [suite(name, [everything])] : [];
  const built = (project: string) => suite(project, [shared, ...inputs(project)]);
  function tested(project: string) {
    const own = boundaries[basename(project, ".csproj")];
    const files = inputs(project);
    const follows = own && [...own, posix.dirname(project) + "/", ...files.filter((input) => /^tests\//i.test(input))];
    return suite(project, [shared, ...files], { window: /\.E2E\.Tests\.csproj$/i.test(project), follows });
  }
  const pageTests = paths.filter((path) => path.startsWith(pageDir) && /\.test\.ts$/.test(path));
  const readers = [documents + "package.json", documents + "src/"];
  return {
    "page-version": whole("page-version", page), census: whole("census"), references: whole("references"), sleeps: whole("sleeps"),
    duplicates: whole("duplicates"), decisions: whole("decisions"),
    build: projects.map(built),
    doctrine: whole("doctrine", solution),
    test: projects.filter((project) => /\.Tests\.csproj$/i.test(project)).map(tested),
    // Vite resolves the component alias and loads groups dynamically in the page suites.
    "page-tests": page ? [suite("page-tests", [pageDir, ui + "src/", ...readers, ...testReads(root, pageTests)])] : [],
    "documents-tests": files.has(documents + "package.json") ? [suite("documents-tests", readers)] : [],
    "ui-tests": files.has(ui + "package.json") ? [suite("ui-tests", [ui + "src/", ui + "tests/"])] : [],
    "kit-tests": paths.filter((path) => /^tools\/rebuild\/[^/]+\.test\.(ts|mjs)$/.test(path)).map((path) => suite(path, testReads(root, [path]))),
  };
}

/** The hash of all that decides a verdict: the files the suite reads, node and this runner. A check of the whole tree also depends on every tool, the
 *  carried files git ignores, and which files git tracks yet, since it asks git for them. */
function keys(dir: string) {
  const contents = (root: string, files: string[]) => files.filter((file) => existsSync(join(root, file))).sort().map((file) => file + " " + contentHash(join(root, file)));
  const runner = hash(process.version, ...contents(kitDir, moduleReads(kitDir, "rebuild-checks.ts")));
  return ({ files, untracked }: Listing) => {
    const find = finder([...files.keys()]);
    const around = hash(...contents(kitDir, readdirSync(kitDir).filter((file) => /\.(ts|mjs)$/.test(file))), ...contents(dir, carriedFiles(dir)), ...untracked);
    return (step: string, { name, reads }: Suite) => hash(runner, step, name, readsAll(reads) ? around : "",
      ...[...new Set(reads.flatMap(find))].sort().map((file) => file + " " + files.get(file)));
  };
}

// Every command's bound guards a hang only: each test carries its own bounds, and another project's load on the same machine can make a step several times
// slower without anything being wrong.
const HANG_MS = 20 * 60_000;
type Say = (line: string) => void;
type Ran = { status: number; stdout: string; stderr: string };
export type Run = (cmd: string, args: string[], options: { cwd: string; timeout: number; env?: NodeJS.ProcessEnv }) => Promise<Ran>;
/** What a step found: whether it passed, the suites it proved green, what it prints when red, and its times. */
type Found = { ok: boolean; green: Suite[]; said: string; account?: string };
type Step = { name: string; suites: Suite[]; judge: (due: Suite[], run: Run) => Promise<Found> };

// The worker budget a machine shared with other builds is given, for MSBuild and the processes it starts as for the tool tests.
const budget = () => /^[1-9]\d*$/.test(process.env.DOTNET_PROCESSOR_COUNT ?? "") ? Number(process.env.DOTNET_PROCESSOR_COUNT) : null;
export const buildOptions = () => ["--disable-build-servers", ...(budget() ? ["-m:" + budget()] : [])];
const workers = () => budget() ?? Math.max(1, availableParallelism() - 1);

/** The steps of a checkout with what is left to each, and the way to keep what a run of them proves. */
export async function plan(dir: string, options: Options = {}) {
  const tree = await readTree(dir);
  const picked = selection(dir, tree, options), keyFrom = keys(dir), keyOf = keyFrom(tree), proof = tree.branch === "HEAD";
  const place = (step: string, suite: Suite) => step + "/" + label(suite);
  for (const [step, suites] of Object.entries(picked)) for (const suite of suites) {
    suite.key = keyOf(step, suite);
    if (!suite.run || options.recheck || (options.e2e && suite.window)) continue;   // an explicit window request always opens the window
    const green = findGreen(dir, place(step, suite), suite.key, proof);
    if (green) Object.assign(suite, { run: false, reason: "green on " + (green.branch === "HEAD" ? "a proof's copy" : green.branch) + " at " + green.madeAt });
  }
  // What runs from a build's output needs that build in this checkout, whoever proved it compiles.
  const needed = (project: string, reason: string) => { for (const own of picked.build) if (own.name === project && !own.run) Object.assign(own, { run: true, reason }); };
  for (const suite of picked.test) if (suite.run) needed(suite.name, "its tests run");
  if (picked.doctrine[0]?.run) needed(doctrineProject, "the doctrine check runs it");

  const one = (cmd: string[], passes = (_said: string) => true) => async (due: Suite[], run: Run): Promise<Found> => {
    const r = await run(cmd[0], cmd.slice(1), { cwd: dir, timeout: HANG_MS });
    const said = r.stdout + r.stderr, ok = r.status === 0 && passes(said);
    return { ok, green: ok ? due : [], said: redExcerpt(said) };
  };
  const tool = (name: string, ...args: string[]) => one([process.execPath, join(kitDir, name), ...args]);

  // Each run has its own folder under the tree's ignored _fixtures/, so no file an earlier run left joins its account. The earlier ones go as far as they can.
  const timing = join(dir, "_fixtures", "test-timing"), results = join(timing, String(Date.now()));
  /** One solution filter over the projects a step takes, so they still build and run side by side. */
  function filter(step: string, due: Suite[]): string {
    if (!existsSync(results)) try { rmSync(timing, { recursive: true, force: true }); } catch { /* a program holds one: the new folder is apart from it */ }
    return solutionFilter(dir, join(results, step + ".slnf"), due.map(suite => suite.name));
  }

  // A project is green by its own result file, so one red project costs the others nothing.
  async function test(due: Suite[], run: Run): Promise<Found> {
    const started = Date.now();
    const r = await run("dotnet", ["test", filter("test", due), "--no-build", ...buildOptions(), "--logger", "trx", "--results-directory", results], { cwd: dir, timeout: HANG_MS });
    const trx = readdirSync(results).filter((file) => file.endsWith(".trx")).map((file) => readFileSync(join(results, file), "utf8"));
    const passed = trx.filter(completed).map(projectOf);
    return { ok: r.status === 0, green: due.filter((suite) => passed.includes(label(suite))), said: redExcerpt(r.stdout + r.stderr), account: timeAccount(trx, Date.now() - started) };
  }

  // One process a file: its exit is its verdict.
  async function kit(due: Suite[], run: Run): Promise<Found> {
    const waiting = [...due], green: Suite[] = [], said: string[] = [], times: [number, string][] = [];
    await Promise.all(Array.from({ length: workers() }, async () => {
      for (let suite; (suite = waiting.shift());) {
        const started = Date.now();
        const r = await run(process.execPath, [suite.name], { cwd: dir, timeout: HANG_MS });
        times.push([(Date.now() - started) / 1000, label(suite)]);
        if (r.status === 0) green.push(suite); else said.push(suite.name + ":\n" + redExcerpt(r.stdout + r.stderr));
      }
    }));
    return { ok: green.length === due.length, green, said: said.join("\n"), account: times.sort(([a], [b]) => b - a).map(([s, file]) => s.toFixed(1).padStart(8) + "s  " + file).join("\n") };
  }

  const judges: Record<string, Step["judge"]> = {
    "page-version": tool("shenora-version.ts", dir), census: tool("size-census.ts"), references: tool("references-census.ts"), sleeps: tool("sleeps-census.ts"),
    duplicates: tool("duplicates-census.ts"), decisions: tool("decision-status.ts", "--check"),
    build: (due, run) => one(["dotnet", "build", filter("build", due), "-warnaserror", ...buildOptions()])(due, run),
    // The doctrine executable that build made: managed parts, private names, links, the brief's budget (D6).
    doctrine: one(["dotnet", doctrineDll, "check"], (said) => /^passed names:/m.test(said)),
    test,
    "page-tests": one([process.execPath, "--test", "--test-concurrency=" + workers(), pageDir]),
    "documents-tests": one([process.execPath, "--test", "--test-concurrency=" + workers(), documents + "src"]),
    "ui-tests": one([process.execPath, "--test", "--test-concurrency=" + workers(), ui + "tests/*.test.ts"]),
    "kit-tests": kit,
  };

  /** Keeps the green verdicts of a run, each only while what its suite read is still what it was. */
  async function keep(made: { step: string; suite: Suite }[], say: Say) {
    if (!made.length) return;
    const now = keyFrom(await listing(dir)), madeAt = new Date().toISOString();
    const [same, moved] = [true, false].map((held) => made.filter(({ step, suite }) => (now(step, suite) === suite.key) === held));
    if (moved.length) say("no receipt for " + moved.map(({ suite }) => label(suite)).join(", ") + ": what it reads changed during the run");
    try { for (const { step, suite } of same) keepGreen(dir, place(step, suite), { key: suite.key, madeAt, branch: tree.branch }); }
    catch (e) { say("receipts not kept: " + (e as Error).message); }
  }
  return { tree, keep, steps: Object.entries(picked).map(([name, suites]): Step => ({ name, suites, judge: judges[name] })) };
}

/// What a red step prints: each failed test's block (its name, message and the head of its stack, which `dotnet test` writes before the later projects'
/// summaries and skips bury it, and node names again at its end), then the step's last 40 lines.
export function redExcerpt(out: string): string {
  const lines = out.split("\n"), again = lines.findIndex((line) => line.startsWith("✖ failing tests:"));
  const failed = lines.flatMap((line, at) => (/^\s+Failed \S/.test(line) || (again >= 0 && at > again && line.startsWith("✖ ")) ? [lines.slice(at, at + 12).join("\n")] : []));
  return [...failed, ...(failed.length > 0 ? ["..."] : []), lines.slice(-40).join("\n")].join("\n");
}

const attributes = (tag = "") => Object.fromEntries([...tag.matchAll(/(\w+)="([^"]*)"/g)].map(([, name, value]) =>
  [name, value.replaceAll("&quot;", '"').replaceAll("&apos;", "'").replaceAll("&lt;", "<").replaceAll("&gt;", ">").replaceAll("&amp;", "&")]));
const seconds = (span = "0") => span.split(":").reduce((total, part) => total * 60 + Number(part), 0);

const completed = (trx: string) => attributes(trx.match(/<ResultSummary\s[^>]*>/)?.[0]).outcome === "Completed";
/** The project a result file is about: its tests' assembly or, when the host ended before any result, the one xunit said it started. */
const projectOf = (trx: string) =>
  attributes(trx.match(/<TestMethod\s[^>]*>/)?.[0]).codeBase?.split(/[\\/]/).at(-1)!.replace(/\.dll$/i, "") ?? trx.match(/Starting:\s+([\w.-]+)/)?.[1];

/// The test step's time account, a signal and never a limit: its wall time against the five-minute target (ROADMAP), each project's run (start to
/// finish, slowest first) and the ten slowest tests, read from the step's trx files. A file without a run's times or a project's name is passed over.
export function timeAccount(trx: string[], wallMs: number, targetMs = 300_000): string {
  const projects: { name: string; s: number; tests: number }[] = [];
  const tests: { name: string; s: number }[] = [];
  for (const text of trx) {
    const times = attributes(text.match(/<Times\s[^>]*>/)?.[0]), name = projectOf(text);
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
  ].join("\n");
}

/** A step's choices in words, one line a reason: every suite that runs is named, a long list that need not is counted. */
export function describe({ name, suites }: Pick<Step, "name" | "suites">, run?: boolean): string[] {
  const groups = Map.groupBy(suites.filter((suite) => run === undefined || suite.run === run), (suite) => (suite.run ? "run  " : "skip ") + name + "\0" + suite.reason);
  return [...groups].map(([choice, list]) => {
    const [step, reason] = choice.split("\0");
    const who = list[0].name === name ? "" : " " + (!list[0].run && list.length > 3 ? list.length + " suites" : list.map(label).join(", "));
    return step + who + "  " + reason;
  });
}

export type Result = { red: string[]; wall: number; steps: Record<string, number> };

/** Runs what a plan leaves to do, past a red one too: one run names everything there is to mend, and keeps what it proved. */
export async function check({ steps, keep }: Awaited<ReturnType<typeof plan>>, run: Run = runTimed, say: Say = console.log): Promise<Result> {
  const started = Date.now(), result: Result = { red: [], wall: 0, steps: {} };
  let made: { step: string; suite: Suite }[] = [];
  for (const step of steps) {
    const due = step.suites.filter((suite) => suite.run);
    for (const line of describe(step, false)) say(line);
    if (!due.length) continue;
    if (["doctrine", "test"].includes(step.name) && result.red.includes("build")) { say("not run " + step.name + ": it needs the build"); continue; }
    const at = Date.now();
    const found = await step.judge(due, run);
    const ms = result.steps[step.name] = Date.now() - at;
    say((found.ok ? "ok   " : "RED  ") + step.name + " " + (ms / 1000).toFixed(1) + "s" + (due[0].name === step.name ? "" : "  " + due.length + " of " + step.suites.length));
    if (found.account) say(found.account);
    if (!found.ok) { result.red.push(step.name); say(found.said); }
    made.push(...found.green.map((suite) => ({ step: step.name, suite })));
    const silent = due.filter((suite) => !found.green.includes(suite));
    if (found.ok && silent.length) say("no receipt for " + silent.map(label).join(", ") + ": no results came from it");
    // After a long step at once, so that a run ended later loses none of it.
    if (ms > 5_000) { await keep(made, say); made = []; }
  }
  await keep(made, say);
  return { ...result, wall: Date.now() - started };
}

const usage = `Usage: node tools/rebuild-checks.ts [--plan] [--dir <checkout>] [--verdicts <file>] [--all] [--e2e] [--recheck]
  --plan       Show the selected suites and why, without running them.
  --dir        Select the checkout (default: current directory).
  --verdicts   Append the run result to this file.
  --all        Select all suites, including window tests. Green results still count.
  --e2e        Run window tests even with a green result.
  --recheck    Ignore previous green results.
  --help, -h   Show this help without opening a checkout.`;

async function main(args: string[]): Promise<number> {
  let options;
  try {
    options = parseArgs({ args, options: {
      help: { type: "boolean", short: "h" }, plan: { type: "boolean" },
      dir: { type: "string" }, verdicts: { type: "string" },
      all: { type: "boolean" }, e2e: { type: "boolean" }, recheck: { type: "boolean" },
    } }).values;
  } catch (error) {
    console.error((error as Error).message + "\n" + usage);
    return 2;
  }
  if (options.help) { console.log(usage); return 0; }
  const dir = resolve(options.dir ?? ".");
  let planned = await plan(dir, options);
  if (options.plan) {
    for (const step of planned.steps) for (const line of describe(step)) console.log(line);
    return 0;
  }
  const due = () => planned.steps.flatMap((step) => step.suites).filter((suite) => suite.run).length;
  // One run at a time on the machine: two together slow each other more than twice over. The wait is bounded and said, and nothing to run waits for no one.
  let release = () => {}, waited = false;
  if (due()) try {
    release = acquireLock(dir, { branch: planned.tree.branch, waitMs: Number(process.env.DAORIS_CHECKS_WAIT_MS ?? 20 * 60_000), say: (line) => { waited = true; console.log(line); } });
  } catch (e) { console.log((e as Error).message + "; set DAORIS_CHECKS_WAIT_MS to wait longer"); return 1; }
  let result: Result, left: number;
  try {
    if (waited) planned = await plan(dir, options);   // the run it waited for may have proved some of this
    left = due();
    result = await check(planned);
  } finally { release(); }
  const verdict = result.red.length ? "red:" + result.red.join(",") : "green";
  const verdicts = resolve(options.verdicts ?? join(dir, "local", "land", "verdicts.jsonl"));
  mkdirSync(dirname(verdicts), { recursive: true });
  appendFileSync(verdicts, JSON.stringify({ commit: planned.tree.head, steps: result.steps, wallMs: result.wall, verdict }) + "\n");
  const all = planned.steps.reduce((sum, step) => sum + step.suites.length, 0);
  console.log(result.red.length ? "red at " + result.red.join(", ") : "green in " + (result.wall / 1000).toFixed(1) + "s, " + left + " of " + all + " suites run");
  return result.red.length ? 1 : 0;
}

if (import.meta.main) process.exit(await main(process.argv.slice(2)));

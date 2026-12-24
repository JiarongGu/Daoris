// reads: tools/sleeps-census.ts
import assert from "node:assert/strict";
import { cpSync, existsSync, readFileSync, writeFileSync } from "node:fs";
import { basename, join } from "node:path";
import { describe, test } from "node:test";
import { greensFile } from "../receipt.ts";
import { check, plan, type Options, type Run } from "../rebuild-checks.ts";
import { runTimed } from "../timed.mjs";
import { commit, git, repository, write } from "./fixture.ts";

const tools = join(import.meta.dirname, "..");
const solution = ["src/Lib/Lib.csproj", "src/Daoris.Doctrine/Daoris.Doctrine.csproj", "tests/A.Tests/A.Tests.csproj", "tests/B.Tests/B.Tests.csproj", "tests/W.E2E.Tests/W.E2E.Tests.csproj"];
const scratch = await repository({
  ".gitignore": "_fixtures/\nlocal/\n", "daoris.json": '{ "copies": { "carry": ["local/names.txt"] } }',
  "Daoris.Rebuild.slnx": `<Solution>${solution.map((path) => `<Project Path="${path}" />`).join("")}</Solution>`,
  ...Object.fromEntries(solution.map((path) => [path, "<Project/>"])),
  "tests/A.Tests/A.Tests.csproj": '<Project><ProjectReference Include="../../src/Lib/Lib.csproj" /></Project>', "src/Lib/Code.cs": "one", "tests/B.Tests/T.cs": "one",
  "src/Daoris.Page/tsconfig.json": "{}", "src/Daoris.Page/x.test.ts": "",
  "tools/a.mjs": "", "tools/b.mjs": "", "tools/rebuild/a.test.mjs": 'import "../a.mjs";', "tools/rebuild/b.test.mjs": 'import "../b.mjs";',
});

test("help and mistaken flags stop before reading a checkout or starting any suite", async () => {
  const ask = (flag: string) => runTimed(process.execPath, [join(tools, "rebuild-checks.ts"), "--dir", join(tools, "absent"), flag], { timeout: 10_000 });
  const help = await ask("--help");
  assert.equal(help.status, 0);
  assert.match(help.stdout, /--plan/);
  const typo = await ask("--plna");
  assert.equal(typo.status, 2);
  assert.match(typo.stderr, /--plna/);
});

/** The suites by what they judge. The seven checks of the whole tree are counted: they run together or not at all, unless one was red. */
function sorted(names: string[]) {
  const of = (kind: string) => names.filter((name) => name.startsWith(kind + " ")).map((name) => name.slice(kind.length + 1)).sort();
  return { whole: of("whole").length, builds: of("build"), tests: of("test") };
}
const nothing = { whole: 0, builds: [], tests: [] };
const kinds: Record<string, string> = { build: "build", test: "test", "page-tests": "test", "kit-tests": "test" };

/** What a run would be left to do. */
const left = async (dir: string, options: Options = {}) => sorted((await plan(dir, options)).steps.flatMap((step) =>
  step.suites.filter((suite) => suite.run).map((suite) => `${kinds[step.name] ?? "whole"} ${basename(suite.name, ".csproj")}`)));

/** Runs what is left with each command answered here: a suite named in `red` fails, and `during` happens while the solution's tests run. */
async function go(dir: string, options: Options = {}, red: string[] = [], during = () => {}) {
  const ran: string[] = [], commands: string[][] = [], said: string[] = [];
  const run: Run = async (cmd, args) => {
    commands.push([cmd, ...args]);
    const filtered = cmd === "dotnet" && ["build", "test"].includes(args[0]);
    const names = filtered ? JSON.parse(readFileSync(args[1], "utf8")).solution.projects.map((path: string) => `${args[0]} ${basename(path, ".csproj")}`)
      : [args[0] === "--test" ? "test page-tests" : (args[0].startsWith("tools/rebuild/") ? "test " : "whole ") + basename(args[0])];
    ran.push(...names);
    if (args[0] === "test") {
      during();
      for (const name of names) write(args[args.indexOf("--results-directory") + 1], { [name + ".trx"]:
        `<Times start="2026-12-22T10:00:00Z" finish="2026-12-22T10:00:01Z" /><ResultSummary outcome="${red.includes(name) ? "Failed" : "Completed"}" /><TestMethod codeBase="C:\\x\\${name.slice(5)}.dll" />` });
    }
    const failed = names.filter((name: string) => red.includes(name));
    return { status: failed.length ? 1 : 0, stdout: "passed names: none\n", stderr: failed.map((name: string) => `${name} says why`).join("\n") };
  };
  const { red: reds } = await check(await plan(dir, options), run, (line) => said.push(line));
  return { red: reds, ran: sorted(ran), commands, said: said.join("\n") };
}

// Each test has a repository of its own, so they share the time git takes.
describe("checks", { concurrency: 4 }, () => {
  test("a run leaves the next one only what a change since reaches, and a commit of what it judged is no change", async () => {
    const { tree } = scratch();
    write(tree, { "src/Lib/Code.cs": "two", "tools/a.mjs": "// two" });
    assert.deepEqual((await go(tree)).ran, { whole: 7, builds: ["A.Tests", "Daoris.Doctrine", "Lib"], tests: ["A.Tests", "a.test.mjs"] });
    assert.deepEqual(await left(tree), nothing);
    await commit(tree, "the same content");
    assert.deepEqual(await left(tree), nothing);
    write(tree, { "tools/a.mjs": "// two\r\n" });
    assert.deepEqual((await left(tree)).tests, ["a.test.mjs"]);
    await go(tree);
    write(tree, { "tools/a.mjs": "// two\n" });
    assert.deepEqual(await left(tree), nothing, "a line ending is git's to set");
  });

  test("a new file is judged by the checks that ask git for its files only once git tracks it", async () => {
    const { tree } = scratch();
    write(tree, { "tools/rebuild/c.test.mjs": "" });
    assert.deepEqual((await go(tree)).ran, { whole: 7, builds: ["Daoris.Doctrine"], tests: ["c.test.mjs"] });
    await commit(tree, "tracked");
    assert.deepEqual(await left(tree), { whole: 7, builds: ["Daoris.Doctrine"], tests: [] });
  });

  test("main moving costs only what reads its change, and a suite passed over as unchanged since main has proved nothing", async () => {
    const { main, tree } = scratch();
    await commit(tree, "a's test", { "tools/rebuild/a.test.mjs": 'import "../a.mjs"; // two' });
    await go(tree);
    await commit(main, "elsewhere", { "src/Lib/Code.cs": "two" });
    await git(tree, "rebase", "-q", "main");
    assert.deepEqual((await left(tree)).tests, []);
    await commit(main, "what a's test imports", { "tools/a.mjs": "// main's" });
    await git(tree, "rebase", "-q", "main");
    assert.deepEqual((await go(tree)).ran.tests, ["a.test.mjs"]);
    // The branch changes b and takes it back. Once main holds the change, taking it back is what the branch changes.
    await commit(tree, "b", { "tools/b.mjs": "// two" });
    await commit(tree, "b as it was", { "tools/b.mjs": "" });
    await go(tree);
    await git(main, "merge", "-q", "--ff-only", "rw/x~1");
    assert.deepEqual((await left(tree)).tests, ["b.test.mjs"]);
  });

  test("--all adds just what was passed over, --recheck repeats and an explicit window request opens the window again", async () => {
    const { tree } = scratch();
    write(tree, { "tools/a.mjs": "// two" });
    await go(tree);
    assert.deepEqual((await go(tree, { all: true })).ran, { whole: 0, builds: ["A.Tests", "B.Tests", "Lib", "W.E2E.Tests"],
      tests: ["A.Tests", "B.Tests", "W.E2E.Tests", "b.test.mjs", "page-tests"] });
    assert.deepEqual([await left(tree), await left(tree, { all: true })], [nothing, nothing]);
    assert.deepEqual(await left(tree, { e2e: true }), { whole: 0, builds: ["W.E2E.Tests"], tests: ["W.E2E.Tests"] });
    assert.deepEqual(await left(tree, { recheck: true }), { whole: 7, builds: ["Daoris.Doctrine"], tests: ["a.test.mjs"] });
  });

  // Delivery proves a commit in a detached copy. A builder's checkout can hold ignored files that no commit carries.
  test("a proof takes no builder's word, the next proof keeps what the first proved, and the branch takes either's", async () => {
    const { base, main, tree } = scratch(), proof = join(base, "proof");
    await commit(tree, "a", { "tools/a.mjs": "// two" });
    await go(tree);
    await git(main, "worktree", "add", "-q", "--detach", proof, "rw/x");
    assert.deepEqual((await go(proof)).ran.tests, ["a.test.mjs"]);
    await go(tree, { recheck: true });
    assert.deepEqual(await left(proof), nothing, "a builder's later run does not replace a proof's");
    await commit(tree, "a correction elsewhere", { "tools/b.mjs": "// two" });
    await git(proof, "checkout", "-q", "--detach", "rw/x");
    assert.deepEqual((await go(proof)).ran.tests, ["b.test.mjs"]);
    assert.deepEqual(await left(tree), nothing);
  });

  test("one run names every red, and the next repeats only those", async () => {
    const { tree } = scratch();
    write(tree, { "src/Lib/Code.cs": "two", "tests/B.Tests/T.cs": "two", "tools/a.mjs": "// two", "tools/b.mjs": "// two" });
    const first = await go(tree, {}, ["whole size-census.ts", "test B.Tests", "test b.test.mjs"]);
    assert.deepEqual(first.red, ["census", "test", "kit-tests"]);
    for (const why of [/whole size-census\.ts says why/, /test B\.Tests says why/, /tools\/rebuild\/b\.test\.mjs:\n[^]*test b\.test\.mjs says why/]) assert.match(first.said, why);
    assert.deepEqual((await go(tree)).ran, { whole: 1, builds: ["B.Tests"], tests: ["B.Tests", "b.test.mjs"] });
    assert.deepEqual(await left(tree), nothing);
  });

  test("a red build stops what runs from it and nothing else", async () => {
    const { tree } = scratch();
    write(tree, { "src/Lib/Code.cs": "two", "tools/a.mjs": "// two" });
    const { red, ran, said } = await go(tree, {}, ["build Lib"]);
    assert.deepEqual([red, ran.whole, ran.tests], [["build"], 6, ["a.test.mjs"]]);
    assert.match(said, /not run doctrine: it needs the build\n[^]*not run test: it needs the build/);
    assert.deepEqual(await left(tree), { whole: 1, builds: ["A.Tests", "Daoris.Doctrine", "Lib"], tests: ["A.Tests"] });
  });

  test("what a suite reads that changes during the run leaves that suite unproven", async () => {
    const { tree } = scratch();
    write(tree, { "src/Lib/Code.cs": "two", "tests/B.Tests/T.cs": "two" });
    const { red, said } = await go(tree, {}, [], () => write(tree, { "src/Lib/Code.cs": "three" }));
    assert.deepEqual(red, []);
    assert.match(said, /no receipt for .*A\.Tests.*: what it reads changed during the run/);
    write(tree, { "src/Lib/Code.cs": "two" });
    assert.deepEqual((await left(tree)).tests, ["A.Tests"]);
  });

  test("a receipt that is broken, a week old or of another content proves nothing", async () => {
    const { tree } = scratch();
    write(tree, { "tools/a.mjs": "// two" });
    await go(tree);
    const file = greensFile(tree, "kit-tests/a.test.mjs"), kept = readFileSync(file, "utf8"), [green] = JSON.parse(kept);
    const aged = (days: number) => JSON.stringify([{ ...green, madeAt: new Date(Date.now() - days * 24 * 60 * 60_000).toISOString() }]);
    for (const text of [kept.slice(0, 20), "{}", "[null]", aged(8), JSON.stringify([{ ...green, key: "another" }])]) {
      writeFileSync(file, text);
      assert.deepEqual((await left(tree)).tests, ["a.test.mjs"], text);
    }
    writeFileSync(file, aged(6));
    assert.deepEqual((await left(tree)).tests, []);
  });

  test("the private names git ignores are read by the checks of the whole tree", async () => {
    const { tree } = scratch();
    write(tree, { "tools/a.mjs": "// two", "local/names.txt": "one\n" });
    await go(tree);
    write(tree, { "local/names.txt": "one\ntwo\n" });
    assert.deepEqual(await left(tree), { whole: 7, builds: ["Daoris.Doctrine"], tests: [] });
  });

  test("another version of a tool counts where it judges: a census for the whole tree, the runner for every suite", async () => {
    const { base, tree } = scratch(), kit = join(base, "kit");
    write(tree, { "tools/a.mjs": "// two" });
    await go(tree);
    cpSync(tools, kit, { recursive: true, filter: (path) => basename(path) !== "rebuild" });
    const runs = async () => (await runTimed(process.execPath, [join(kit, "rebuild-checks.ts"), "--dir", tree, "--plan"], { cwd: base, timeout: 60_000 })).stdout.match(/^run {2}\S+/gm)?.length ?? 0;
    const later = (file: string) => write(kit, { [file]: readFileSync(join(kit, file), "utf8") + "// later\n" });
    assert.equal(await runs(), 0);
    later("sleeps-census.ts");
    assert.equal(await runs(), 8);   // with the build its doctrine check needs
    later("receipt.ts");
    assert.equal(await runs(), 9);
  });

  test("a build and a test start no server, keep the given processor count, and give the SDK a filter it can read", async (t) => {
    const before = process.env.DOTNET_PROCESSOR_COUNT;
    t.after(() => { if (before) process.env.DOTNET_PROCESSOR_COUNT = before; else delete process.env.DOTNET_PROCESSOR_COUNT; });
    process.env.DOTNET_PROCESSOR_COUNT = "3";
    const { tree } = scratch();
    write(tree, { "tests/A.Tests/New.cs": "" });
    const { commands } = await go(tree);
    const [build, tests] = ["build", "test"].map((name) => commands.find((command) => command[1] === name)!);
    for (const command of [build, tests]) for (const option of ["--disable-build-servers", "-m:3"]) assert.ok(command.includes(option), command.join(" "));
    // It can reject a project path even when the JSON matches the solution text.
    const list = await runTimed("dotnet", ["sln", tests[2], "list"], { cwd: tree, timeout: 60_000 });
    assert.equal(list.status, 0, list.stdout + list.stderr);
    assert.match(list.stdout, /A\.Tests\.csproj/);
    assert.doesNotMatch(list.stdout, /B\.Tests\.csproj/);
  });

  test("--plan names an untracked tool test and writes nothing, whoever holds the checks lock", async () => {
    const { base, main } = scratch(), lock = JSON.stringify({ pid: process.pid, branch: "busy" });
    write(base, { "main/.git/daoris-checks/run.lock": lock, "main/tools/rebuild/new.test.ts": "" });
    const said = await runTimed(process.execPath, [join(tools, "rebuild-checks.ts"), "--dir", main, "--plan"], { cwd: base, timeout: 60_000 });
    assert.equal(said.status, 0, said.stderr);
    assert.match(said.stdout, /^run {2}kit-tests new\.test\.ts {2}tools\/rebuild\/new\.test\.ts changed$/m);
    assert.match(said.stdout, /^skip page-tests {2}nothing it reads changed$/m);
    assert.match(said.stdout, /^skip test W\.E2E\.Tests {2}requires --e2e or --all$/m);
    assert.equal(await git(main, "status", "--porcelain", "--ignored"), "?? tools/rebuild/new.test.ts");
    assert.ok(!existsSync(join(main, ".git/daoris-checks/greens")));
  });
});

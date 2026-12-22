import { test } from "node:test";
import assert from "node:assert/strict";
import { existsSync, mkdirSync, rmSync, writeFileSync, readFileSync } from "node:fs";
import childProcess, { spawnSync } from "node:child_process";
import { syncBuiltinESMExports } from "node:module";
import { join } from "node:path";
import { land, parseArgs } from "../land.ts";
import { check, runWithReceipt, steps } from "../rebuild-checks.ts";
import { checksVersion, findReceipt, receiptFile, treeOf, writeReceipt } from "../receipt.ts";
import { fixture, git } from "./fixture.ts";

Object.assign(process.env, {
  GIT_AUTHOR_NAME: "t", GIT_AUTHOR_EMAIL: "t@t", GIT_COMMITTER_NAME: "t", GIT_COMMITTER_EMAIL: "t@t",
  GIT_CONFIG_COUNT: "1", GIT_CONFIG_KEY_0: "commit.gpgsign", GIT_CONFIG_VALUE_0: "false",
});
const ok = [process.execPath, "-e", "", "--"];

function commit(dir: string, file: string, text: string, message: string) {
  mkdirSync(join(dir, file, ".."), { recursive: true });
  writeFileSync(join(dir, file), text);
  git(dir, "add", "-A");
  git(dir, "commit", "-m", message);
}

const trailer = "\n\nCo-Authored-By: Someone <s@example.com>";

function expected(main: string, tree: string) {
  return { candidate: git(tree, "rev-parse", "HEAD"), tree: treeOf(tree), head: git(main, "rev-parse", "HEAD"), line: "main" };
}

test("expected mode refuses drift before and during checks, even at the same tree", () => {
  const { main, tree } = scratch();
  commit(tree, "a.txt", "candidate", "change" + trailer);
  const proof = expected(main, tree);
  for (const field of ["candidate", "tree", "head", "line"]) {
    const wrong = { ...proof, [field]: field === "line" ? "other" : "1".repeat(40) };
    assert.equal(land("rw/x", { main, expected: wrong, checks: ok }).ok, false, field);
    assert.equal(git(main, "rev-parse", "HEAD"), proof.head);
  }
  const move = [process.execPath, "-e", "require('node:child_process').execFileSync('git', JSON.parse(process.argv[1]), {timeout:30000})",
    JSON.stringify(["-C", tree, "commit", "--allow-empty", "-m", "later" + trailer]), "--"];
  assert.equal(land("rw/x", { main, expected: proof, checks: move }).ok, false);
  assert.equal(git(main, "rev-parse", "HEAD"), proof.head);
  const next = expected(main, tree);
  assert.notEqual(next.candidate, proof.candidate);
  assert.ok(land("rw/x", { main, expected: next, checks: ok }).ok);
  assert.equal(git(main, "rev-parse", "HEAD"), next.candidate);
});

test("expected mode never rebases and a partial expectation cannot select ordinary mode", () => {
  const { main, tree } = scratch();
  commit(tree, "new", "candidate", "change" + trailer);
  commit(main, "a.txt", "advanced", "line");
  const proof = expected(main, tree);
  const cli = spawnSync(process.execPath, [join(import.meta.dirname, "../land.ts"), "rw/x", "--expected-candidate", proof.candidate],
    { cwd: main, timeout: 30_000 });
  assert.equal(cli.status, 2);
  assert.equal(land("rw/x", { main, expected: proof, checks: ok }).ok, false);
  assert.deepEqual(expected(main, tree), proof);
});

test("a rewind to another ancestor at the actual fast-forward cannot satisfy the old expectation", (t) => {
  const { main, tree } = scratch();
  const ancestor = git(main, "rev-parse", "HEAD");
  git(main, "commit", "--allow-empty", "-m", "line");
  git(tree, "merge", "--ff-only", "main");
  commit(tree, "a.txt", "new", "task" + trailer);
  const proof = expected(main, tree);
  // Interpose on the timed runner only. Every Git operation, including the competing update, is real.
  const spawn = childProcess.spawnSync;
  let moved = false;
  t.mock.method(childProcess, "spawnSync", (file, args, options) => {
    if (!moved && args[2] === "git" && ["merge", "update-ref"].includes(args[3])) {
      moved = true;
      git(main, "update-ref", "refs/heads/main", ancestor, proof.head);
    }
    return spawn(file, args, options);
  });
  syncBuiltinESMExports();
  t.after(() => { t.mock.restoreAll(); syncBuiltinESMExports(); });
  const result = land("rw/x", { main, expected: proof, checks: ok });
  assert.ok(moved);
  assert.equal(result.ok, false);
  assert.equal(git(main, "rev-parse", "main"), ancestor);
  assert.equal(git(main, "status", "--porcelain"), "");
});

test("only the command admitted under Delivery's lock can use it and leaves it held through proof", () => {
  const { main, tree } = scratch();
  commit(tree, "a.txt", "new", "change" + trailer);
  const proof = expected(main, tree);
  const lock = JSON.stringify({ pid: process.pid, branch: "rw/x", token: "held" });
  mkdirSync(join(landLock(main), ".."), { recursive: true });
  writeFileSync(landLock(main), lock);
  try {
    process.env.DAORIS_LAND_LOCK = "another";
    assert.equal(land("rw/x", { main, expected: proof, checks: ok }).ok, false);
    process.env.DAORIS_LAND_LOCK = "held";
    assert.equal(land("rw/x", { main, checks: ok }).ok, false);
    const result = land("rw/x", { main, expected: proof, checks: ok });
    assert.ok(result.ok, result.message);
    assert.equal(readFileSync(landLock(main), "utf8"), lock);
    assert.equal(git(main, "status", "--porcelain"), "");
    assert.equal(git(main, "rev-parse", "main"), proof.candidate);
  } finally { delete process.env.DAORIS_LAND_LOCK; }
});

test("a matching expectation cannot automate an empty or configuration change", () => {
  const { main, tree } = scratch();
  const head = git(main, "rev-parse", "HEAD");
  git(tree, "commit", "--allow-empty", "-m", "empty" + trailer);
  assert.equal(land("rw/x", { main, expected: expected(main, tree), checks: ok }).ok, false);
  commit(tree, "daoris.json", "{}", "configuration" + trailer);
  assert.equal(land("rw/x", { main, expected: expected(main, tree), checks: ok }).ok, false);
  assert.equal(git(main, "rev-parse", "HEAD"), head);
});

// A main repository with one commit, and a worktree on branch rw/x.
function scratch() {
  const base = fixture("land");
  const main = join(base, "main");
  const tree = join(base, "tree");
  mkdirSync(main);
  git(main, "init", "-b", "main");
  writeFileSync(join(main, ".gitignore"), "local/\n");
  commit(main, "a.txt", "one\n", "init");
  git(main, "worktree", "add", "-b", "rw/x", tree);
  return { main, tree };
}

// A unit declared in the main checkout's tools/units.json, so the land tool knows production from tests.
function declareUnit(main: string) {
  mkdirSync(join(main, "tools"), { recursive: true });
  writeFileSync(join(main, "tools", "units.json"),
    JSON.stringify({ units: [{ id: "u", paths: ["src/U/"], tests: ["tests/U.Tests/"], ceiling: { production: 100, tests: 100 } }], cutOvers: [] }));
  git(main, "add", "-A");
  git(main, "commit", "-m", "units" + trailer);
}

test("a slice whose first commit touches production is refused: its tests come first", () => {
  const { main, tree } = scratch();
  declareUnit(main);
  commit(tree, "src/U/a.cs", "code\n", "feat: code" + trailer);
  commit(tree, "tests/U.Tests/t.cs", "test\n", "test: t" + trailer);
  const r = land("rw/x", { main, checks: ok });
  assert.equal(r.ok, false);
  assert.match(r.message, /tests first/);
  assert.match(r.message, /src\/U\/a\.cs/);
});

test("one history read and only the first file list suffice to land a branch with tests first", () => {
  const { main, tree } = scratch();
  declareUnit(main);
  commit(tree, "tests/U.Tests/t.cs", "test\n", "test: t" + trailer);
  commit(tree, "src/U/a.cs", "code\n", "feat: code" + trailer);
  const r = land("rw/x", { main, checks: ok });
  assert.equal(r.ok, true, r.message);
  const log = readFileSync(join(main, "local", "land", "rw-x.log"), "utf8").split("$ git merge --ff-only")[0];
  assert.equal(log.match(/^\$ git log /gm)?.length, 1);
  assert.equal(log.match(/^\$ git diff-tree /gm)?.length, 1);
});

// The land lock is the checks' lock by another name: a holder whose pid is gone is taken over, a live one is named in the refusal.
const landLock = (main: string) => join(main, ".git", "daoris-checks", "land.lock");

test("a land lock whose holder is gone is taken over, and one held by a live land refuses naming it", () => {
  const { main } = scratch();
  mkdirSync(join(main, ".git", "daoris-checks"), { recursive: true });
  writeFileSync(landLock(main), JSON.stringify({ pid: spawnSync(process.execPath, ["-e", ""], { timeout: 30_000 }).pid, branch: "rw/dead" }));
  assert.equal(land("rw/x", { main, checks: ok }).ok, true);
  writeFileSync(landLock(main), JSON.stringify({ pid: process.pid, branch: "rw/other" }));
  const r = land("rw/x", { main, checks: ok });
  assert.equal(r.ok, false);
  assert.match(r.message, /land lock.*rw\/other/);
});

test("a dirty main checkout refuses", () => {
  const { main } = scratch();
  writeFileSync(join(main, "a.txt"), "dirty\n");
  const r = land("rw/x", { main, checks: ok });
  assert.equal(r.ok, false);
  assert.match(r.message, /uncommitted/);
});

test("a worktree with uncommitted files refuses, so the checks never judge what main would not get", () => {
  const { main, tree } = scratch();
  writeFileSync(join(tree, "new.txt"), "forgotten\n");
  const r = land("rw/x", { main, checks: ok });
  assert.equal(r.ok, false);
  assert.match(r.message, /worktree .* uncommitted/);
});

test("a branch that already holds main lands as it stands, its merges not replayed", () => {
  const { main, tree } = scratch();
  commit(tree, "a.txt", "branch\n", "feat: branch" + trailer);
  commit(main, "a.txt", "main\n", "main change" + trailer);
  git(tree, "merge", "-X", "ours", "-m", "merge main" + trailer, "main");   // a replay of "feat: branch" onto main would conflict
  const r = land("rw/x", { main, checks: ok });
  assert.equal(r.ok, true, r.message);
  assert.equal(git(main, "rev-parse", "HEAD"), git(tree, "rev-parse", "HEAD"));
});

test("a branch without a worktree refuses", () => {
  const { main } = scratch();
  assert.match(land("rw/none", { main, checks: ok }).message, /no worktree/);
});

test("a commit without the Co-Authored-By line refuses and names it", () => {
  const { main, tree } = scratch();
  commit(tree, "b.txt", "b\n", "feat: bare");
  commit(tree, "b.txt", "later", "a different message\n\nsecond paragraph" + trailer);
  const r = land("rw/x", { main, checks: ok });
  assert.equal(r.ok, false);
  assert.match(r.message, /feat: bare.*no Co-Authored-By|bare\)/);
});

test("a rebase conflict aborts and names the files", () => {
  const { main, tree } = scratch();
  commit(tree, "a.txt", "branch\n", "feat: branch" + trailer);
  commit(main, "a.txt", "main\n", "main change");
  const r = land("rw/x", { main, checks: ok });
  assert.equal(r.ok, false);
  assert.match(r.message, /conflicts in: a\.txt/);
  assert.equal(git(tree, "status", "--porcelain"), "");
});

test("red checks refuse, green checks fast-forward main", () => {
  const { main, tree } = scratch();
  commit(tree, "b.txt", "b\n", "feat: b" + trailer);
  const before = git(main, "rev-parse", "HEAD");
  assert.match(land("rw/x", { main, checks: [process.execPath, "-e", "process.exit(1)", "--"] }).message, /checks are red/);
  assert.equal(git(main, "rev-parse", "HEAD"), before);
  const dry = land("rw/x", { main, checks: ok, dryRun: true });
  assert.equal(dry.ok, true, dry.message);
  assert.equal(git(main, "rev-parse", "HEAD"), before);
  const r = land("rw/x", { main, checks: ok });
  assert.equal(r.ok, true, r.message);
  assert.equal(git(main, "rev-parse", "HEAD"), git(tree, "rev-parse", "HEAD"));
  assert.match(readFileSync(join(main, "b.txt"), "utf8"), /b/);
});

test("an unchanged checkout without a solution runs just the censuses and decisions", () => {
  const { main } = scratch();
  const names = steps(main).filter((s) => s.run).map((s) => s.name);
  assert.deepEqual(names, ["census", "references", "sleeps", "duplicates", "decisions"]);
  assert.equal(typeof check, "function");
});

function plan(main: string) {
  const r = spawnSync(process.execPath, [join(import.meta.dirname, "..", "rebuild-checks.ts"), "--dir", main, "--plan"], {
    encoding: "utf8", timeout: 30_000, env: { ...process.env, DAORIS_CHECKS_WAIT_MS: "0" },
  });
  assert.equal(r.status, 0, r.stdout + r.stderr);
  return r.stdout;
}

test("--plan sees an untracked tool and skips unrelated suites without taking the checks lock or writing results", () => {
  const { main } = scratch();
  const lock = join(main, ".git", "daoris-checks", "run.lock");
  mkdirSync(join(lock, ".."), { recursive: true });
  writeFileSync(lock, JSON.stringify({ pid: process.pid, branch: "busy" }));
  mkdirSync(join(main, "tools"));
  writeFileSync(join(main, "tools", "new.ts"), "");
  const out = plan(main);
  assert.match(out, /run +kit-tests.*tools\/new\.ts/);
  assert.match(out, /skip +page-tests/);
  assert.equal(git(main, "status", "--porcelain", "--ignored"), "?? tools/");
});

function solution(first = "<Project/>") {
  const { main } = scratch();
  const a = "tests/A.Tests/A.Tests.csproj", b = "tests/B.Tests/B.Tests.csproj";
  commit(main, a, first, "a");
  commit(main, b, "<Project/>", "b");
  commit(main, "Daoris.Rebuild.slnx", '<Solution><Project Path="' + a + '"/><Project Path="' + b + '"/></Solution>', "solution");
  return main;
}

test("--plan still follows the folder of an absent project without selecting unrelated tests", () => {
  const main = solution('<Project><ProjectReference Include="../../src/Gone/Gone.csproj" /></Project>');
  mkdirSync(join(main, "src/Gone"), { recursive: true });
  writeFileSync(join(main, "src/Gone/Source.cs"), "");
  const out = plan(main);
  assert.match(out, /run +A\.Tests.*src\/Gone\/Source\.cs/);
  assert.match(out, /skip +B\.Tests/);
});

test("an empty selection starts no test host and a partial selection passes only the chosen projects to dotnet", () => {
  const main = solution();
  const testStep = () => steps(main).find((s) => s.name === "test")!;
  assert.equal(testStep().run, false);
  writeFileSync(join(main, "tests/A.Tests/New.cs"), "");
  const step = testStep();
  assert.ok(step.run);
  step.before!();
  // Let the SDK read the filter. It can reject a project path even when the JSON matches the solution text.
  const list = spawnSync("dotnet", ["sln", step.cmd[2], "list"], { cwd: main, encoding: "utf8", timeout: 30_000 });
  assert.equal(list.status, 0, list.stdout + list.stderr);
  assert.match(list.stdout, /A\.Tests\.csproj/);
  assert.doesNotMatch(list.stdout, /B\.Tests\.csproj/);
  assert.match(step.account!(0), /skipped B\.Tests/);
});

// A fast-forward can keep the same tree and tool while the merge base, and hence the test selection, changes.
const red = [process.execPath, "-e", "process.exit(1)", "--"];
const result = (ok: boolean) => ({ ok, wall: 1, ran: ["build"], times: [{ name: "build", ms: 1 }] });
const key = (dir: string, version = checksVersion(dir)) => ({ tree: treeOf(dir), base: git(dir, "merge-base", "main", "HEAD"), version });
const made = (tree: string, version?: string) => writeReceipt(tree, key(tree, version), result(true).times);

test("with no changes only a full run can certify the tree", () => {
  const { tree } = scratch();
  runWithReceipt(tree, () => result(true));
  assert.equal(existsSync(receiptFile(tree, treeOf(tree))), false);
  runWithReceipt(tree, () => result(true), { all: true });
  assert.ok(runWithReceipt(tree, () => result(false), { all: true }).ok);
});

test("a check reuses its merge base's receipt but an explicit window run or recheck still runs", () => {
  const { tree } = scratch();
  commit(tree, "tools/land.ts", "change", "tool" + trailer);
  runWithReceipt(tree, () => result(true));
  assert.equal(findReceipt(tree, key(tree))?.base, git(tree, "merge-base", "main", "HEAD"));
  const fail = () => result(false);
  assert.ok(runWithReceipt(tree, fail).ok);
  assert.equal(runWithReceipt(tree, fail, { e2e: true }).ok, false);
  assert.equal(runWithReceipt(tree, fail, { recheck: true }).ok, false);
});

test("main advancing during a run changes the selection even on the same fast-forward tree", () => {
  const { main, tree } = scratch();
  commit(tree, "tools/timed.mjs", "temporary", "timer" + trailer);
  git(tree, "rm", "tools/timed.mjs");
  commit(tree, "tools/land.ts", "change", "replace timer" + trailer);
  // The initial diff only selects kit-tests. From the new base the timer deletion selects page-tests too.
  runWithReceipt(tree, () => { git(main, "merge", "--ff-only", "rw/x~1"); return result(true); });
  assert.match(land("rw/x", { main, checks: red }).message, /checks are red/);
  assert.equal(runWithReceipt(tree, () => result(false)).ok, false);
});

test("a full run covers the ordinary selection and the fast-forward, never the other way round", () => {
  const { main, tree } = scratch();
  commit(tree, "tools/land.ts", "change", "tool" + trailer);
  made(tree);
  assert.equal(runWithReceipt(tree, () => result(false), { all: true }).ok, false);
  runWithReceipt(tree, () => result(true), { all: true });
  const fail = () => result(false);
  assert.ok(runWithReceipt(tree, fail, { all: true }).ok);
  assert.ok(runWithReceipt(tree, fail).ok);
  assert.equal(runWithReceipt(tree, fail, { all: true, recheck: true }).ok, false);
  const landed = land("rw/x", { main, checks: red });
  assert.ok(landed.ok, landed.message);
  assert.match(landed.message, /reused the receipt/);
});

test("a green receipt on a fast-forward tree is reused: the checks do not run, and the message says when it was made", () => {
  const { main, tree } = scratch();
  commit(tree, "b.txt", "b\n", "feat: b" + trailer);
  assert.ok(made(tree));
  const r = land("rw/x", { main, checks: red });
  assert.equal(r.ok, true, r.message);
  assert.match(r.message, /reused the receipt made \d{4}-/);
  assert.equal(git(main, "rev-parse", "HEAD"), git(tree, "rev-parse", "HEAD"));
});

test("--recheck runs the checks despite a receipt", () => {
  const { main, tree } = scratch();
  commit(tree, "b.txt", "b\n", "feat: b" + trailer);
  made(tree);
  assert.match(land("rw/x", { main, checks: red, recheck: true }).message, /checks are red/);
});

// Delivery's proof is a detached worktree of the same tree: its --recheck run, not the builder's, is what its land reuses.
test("a green --recheck in a detached proof of the same tree replaces the builder's receipt, and the land reuses the proof's", () => {
  const { main, tree } = scratch();
  commit(tree, "b.txt", "b\n", "feat: b" + trailer);
  runWithReceipt(tree, () => result(true));
  assert.equal(findReceipt(tree, key(tree))?.branch, "rw/x");
  const proof = join(tree, "..", "proof");
  git(main, "worktree", "add", "--detach", proof, "rw/x");
  let runs = 0;
  assert.ok(runWithReceipt(proof, () => { runs++; return result(true); }, { recheck: true }).ok);
  assert.equal(runs, 1);
  const mine = findReceipt(tree, key(tree));
  assert.equal(mine?.branch, "HEAD");
  const r = land("rw/x", { main, expected: expected(main, tree), checks: red });
  assert.equal(r.ok, true, r.message);
  assert.ok(r.message.includes(`reused the receipt made ${mine!.madeAt} on HEAD`), r.message);
});

test("a receipt is refused after main moved: the tree it judged is not the one that lands", () => {
  const { main, tree } = scratch();
  commit(tree, "b.txt", "b\n", "feat: b" + trailer);
  made(tree);
  commit(main, "c.txt", "c\n", "main change" + trailer);
  assert.match(land("rw/x", { main, checks: red }).message, /checks are red/);
});

test("a dirty tree gets no receipt", () => {
  const { tree } = scratch();
  commit(tree, "b.txt", "b\n", "feat: b" + trailer);
  writeFileSync(join(tree, "b.txt"), "dirty\n");
  assert.equal(made(tree), null);
});

test("a receipt of another tool version is refused", () => {
  const { main, tree } = scratch();
  commit(tree, "b.txt", "b\n", "feat: b" + trailer);
  made(tree, "an-older-tool");
  assert.match(land("rw/x", { main, checks: red }).message, /checks are red/);
});

test("a corrupt receipt is no receipt: the checks run", () => {
  const { main, tree } = scratch();
  commit(tree, "b.txt", "b\n", "feat: b" + trailer);
  writeFileSync(made(tree)!, '{"tree": ');
  assert.equal(findReceipt(tree, key(tree)), null);
  assert.match(land("rw/x", { main, checks: red }).message, /checks are red/);
});

test("the version holds the private-name list the checks read outside the tree", () => {
  const { main } = scratch();
  writeFileSync(join(main, "daoris.json"), JSON.stringify({ copies: { carry: ["local/names.txt"] } }));
  mkdirSync(join(main, "local"), { recursive: true });
  writeFileSync(join(main, "local", "names.txt"), "one\n");
  const before = checksVersion(main);
  writeFileSync(join(main, "local", "names.txt"), "one\ntwo\n");
  assert.notEqual(checksVersion(main), before);
});

test("what lands is the sha the land judged: a branch that moves meanwhile does not land its late commit", () => {
  const { main, tree } = scratch();
  commit(tree, "b.txt", "b\n", "feat: b" + trailer);
  const judged = git(tree, "rev-parse", "HEAD");
  const moves = "const {spawnSync}=require('node:child_process');const d=process.argv[process.argv.indexOf('--dir')+1];"
    + "require('node:fs').writeFileSync(d+'/c.txt','c');spawnSync('git',['add','-A'],{cwd:d});spawnSync('git',['commit','-m','late\\n\\nCo-Authored-By: S <s@e.com>'],{cwd:d});";
  const r = land("rw/x", { main, checks: [process.execPath, "-e", moves, "--"] });
  assert.equal(r.ok, true, r.message);
  assert.equal(git(main, "rev-parse", "HEAD"), judged);
});

test("a red run, a run that began dirty and a run that changed the tree write no receipt", () => {
  const { tree } = scratch();
  commit(tree, "b.txt", "b\n", "feat: b" + trailer);
  const none = () => assert.equal(findReceipt(tree, key(tree)), null);
  runWithReceipt(tree, () => result(false));
  none();
  writeFileSync(join(tree, "d.txt"), "dirty\n");
  runWithReceipt(tree, () => { rmSync(join(tree, "d.txt")); return result(true); });
  none();
  runWithReceipt(tree, () => { commit(tree, "e.txt", "e\n", "feat: e" + trailer); return result(true); });
  none();
  runWithReceipt(tree, () => result(true));
  assert.ok(findReceipt(tree, key(tree)));
});

test("Delivery's declared command puts --push before the branch and the expected form still lands and pushes", () => {
  const { main, tree } = scratch();
  const remote = join(main, "..", "origin.git");
  git(main, "init", "--bare", "-b", "main", remote);
  git(main, "remote", "add", "origin", remote);
  git(main, "push", "origin", "main");
  commit(tree, "new", "candidate", "change" + trailer);
  const proof = expected(main, tree);
  const call = ["--push", "rw/x", "--expected-candidate", proof.candidate, "--expected-tree", proof.tree, "--expected-head", proof.head, "--line", "main"];
  const parsed = parseArgs(call);
  assert.ok(!("usage" in parsed));
  if ("usage" in parsed) return;
  assert.equal(parsed.push, true);
  assert.equal(parsed.branch, "rw/x");
  assert.deepEqual(parsed.expected, proof);
  assert.ok(land(parsed.branch, { main, expected: parsed.expected, push: parsed.push, checks: ok }).ok);
  assert.equal(git(remote, "rev-parse", "main"), proof.candidate);
  assert.ok("usage" in parseArgs([...call, "--extra"]));
  assert.ok("usage" in parseArgs(["--push", "--push", ...call.slice(1)]));
  assert.ok("usage" in parseArgs(call.slice(0, 4)));
});

test("the build and test steps leave no build server running", () => {
  const main = solution();
  for (const name of ["build", "test"]) assert.ok(steps(main).find((s) => s.name === name)!.cmd.includes("--disable-build-servers"), name);
});

test("the plain form with --push parses with push true, and a refused push after the land says so with main moved", () => {
  const plain = parseArgs(["rw/x", "--push"]);
  assert.ok(!("usage" in plain) && plain.push && plain.branch === "rw/x" && plain.expected === undefined);
  const { main, tree } = scratch();
  const remote = join(main, "..", "origin.git");
  git(main, "init", "--bare", "-b", "main", remote);
  git(main, "remote", "add", "origin", remote);
  git(main, "push", "origin", "main");
  commit(tree, "new", "candidate", "change" + trailer);
  const proof = expected(main, tree);
  writeFileSync(join(remote, "hooks", "pre-receive"), "#!/bin/sh\nexit 1\n", { mode: 0o755 });
  const result = land("rw/x", { main, expected: proof, push: true, checks: ok });
  assert.equal(result.ok, false);
  assert.match(result.message, /landed locally, push failed/);
  assert.equal(git(main, "rev-parse", "HEAD"), proof.candidate);
});

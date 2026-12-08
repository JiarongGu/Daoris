import { test } from "node:test";
import assert from "node:assert/strict";
import { existsSync, mkdirSync, mkdtempSync, rmSync, writeFileSync, readFileSync } from "node:fs";
import { spawnSync } from "node:child_process";
import { join } from "node:path";
import { land } from "../land.ts";
import { check, runWithReceipt, steps } from "../rebuild-checks.ts";
import { checksVersion, findReceipt, treeOf, writeReceipt } from "../receipt.ts";

Object.assign(process.env, {
  GIT_AUTHOR_NAME: "t", GIT_AUTHOR_EMAIL: "t@t", GIT_COMMITTER_NAME: "t", GIT_COMMITTER_EMAIL: "t@t",
  GIT_CONFIG_COUNT: "1", GIT_CONFIG_KEY_0: "commit.gpgsign", GIT_CONFIG_VALUE_0: "false",
});
const fixtures = join(import.meta.dirname, "..", "..", "_fixtures");
const ok = [process.execPath, "-e", "", "--"];

function git(cwd: string, ...args: string[]) {
  const r = spawnSync("git", args, { cwd, encoding: "utf8", timeout: 60_000 });
  assert.equal(r.status, 0, r.stderr);
  return r.stdout.trim();
}

function commit(dir: string, file: string, text: string, message: string) {
  mkdirSync(join(dir, file, ".."), { recursive: true });
  writeFileSync(join(dir, file), text);
  git(dir, "add", "-A");
  git(dir, "commit", "-m", message);
}

const trailer = "\n\nCo-Authored-By: Someone <s@example.com>";

// A main repository with one commit, and a worktree on branch rw/x.
function scratch() {
  mkdirSync(fixtures, { recursive: true });
  const base = mkdtempSync(join(fixtures, "land-"));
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

test("a slice whose first commit holds its tests alone lands", () => {
  const { main, tree } = scratch();
  declareUnit(main);
  commit(tree, "tests/U.Tests/t.cs", "test\n", "test: t" + trailer);
  commit(tree, "src/U/a.cs", "code\n", "feat: code" + trailer);
  const r = land("rw/x", { main, checks: ok });
  assert.equal(r.ok, true, r.message);
});

// The land lock is the checks' lock by another name: a holder whose pid is gone is taken over, a live one is named in the refusal.
const landLock = (main: string) => join(main, ".git", "daoris-checks", "land.lock");

test("a land lock whose holder is gone is taken over, and one held by a live land refuses naming it", () => {
  const { main } = scratch();
  mkdirSync(join(main, ".git", "daoris-checks"), { recursive: true });
  writeFileSync(landLock(main), JSON.stringify({ pid: spawnSync(process.execPath, ["-e", ""]).pid, branch: "rw/dead" }));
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

test("the check set skips the dotnet build and test steps while the solution is absent", () => {
  const { main } = scratch();
  const names = steps(main).filter((s) => !s.when || s.when()).map((s) => s.name);
  assert.deepEqual(names, ["census", "references", "sleeps", "duplicates", "decisions", "kit-tests"]);
  assert.equal(typeof check, "function");
});

// A receipt is the builder's green run on a tree (tools/receipt.ts); the land reuses it only for that tree, on a fast-forward, from the same tool.
const red = [process.execPath, "-e", "process.exit(1)", "--"];
const made = (tree: string, version?: string) => writeReceipt(tree, [{ name: "build", ms: 1 }], version);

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
  assert.equal(findReceipt(tree, treeOf(tree), checksVersion(tree)), null);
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

// A branch that changes the checks brings its own: here a tools/rebuild-checks.ts that leaves a mark in the tree's ignored folder and passes, or fails.
function ownChecks(tree: string, passes: boolean) {
  commit(tree, ".gitignore", "local/\nbin/\n", "chore: ignore bin" + trailer);
  commit(tree, "tools/rebuild-checks.ts", "const d = process.argv[process.argv.indexOf('--dir') + 1];\nconst fs = process.getBuiltinModule('node:fs');\n"
    + `fs.mkdirSync(d + '/local', { recursive: true });\nfs.writeFileSync(d + '/local/own-checks-ran', '');\nprocess.exit(${passes ? 0 : 1});\n`, "feat: the checks change" + trailer);
}

test("a branch that changes the checks is judged by its own, and its commit messages still go through the name scan", () => {
  const { main, tree } = scratch();
  ownChecks(tree, true);
  const scan = join(tree, "src", "Daoris.Doctrine", "bin", "Debug", "net10.0", "daoris.dll");   // not a doctrine build: the scan that runs it fails
  mkdirSync(join(scan, ".."), { recursive: true });
  writeFileSync(scan, "not an assembly");
  const r = land("rw/x", { main });
  assert.ok(existsSync(join(tree, "local", "own-checks-ran")), r.message);
  assert.match(r.message, /names something private/);
});

test("a receipt from the branch's own checks is reused, and one from main's is not", () => {
  const { main, tree } = scratch();
  ownChecks(tree, false);
  made(tree);
  assert.match(land("rw/x", { main }).message, /checks are red/);
  made(tree, checksVersion(main, join(tree, "tools")));
  const r = land("rw/x", { main });
  assert.equal(r.ok, true, r.message);
  assert.match(r.message, /reused the receipt/);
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
  const result = (ok: boolean) => ({ ok, wall: 1, ran: ["build"], times: [{ name: "build", ms: 1 }] });
  const none = () => assert.equal(findReceipt(tree, treeOf(tree), checksVersion(tree)), null);
  runWithReceipt(tree, () => result(false));
  none();
  writeFileSync(join(tree, "d.txt"), "dirty\n");
  runWithReceipt(tree, () => { rmSync(join(tree, "d.txt")); return result(true); });
  none();
  runWithReceipt(tree, () => { commit(tree, "e.txt", "e\n", "feat: e" + trailer); return result(true); });
  none();
  runWithReceipt(tree, () => result(true));
  assert.ok(findReceipt(tree, treeOf(tree), checksVersion(tree)));
});

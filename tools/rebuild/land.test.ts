import { test } from "node:test";
import assert from "node:assert/strict";
import { mkdirSync, mkdtempSync, writeFileSync, readFileSync } from "node:fs";
import { spawnSync } from "node:child_process";
import { join } from "node:path";
import { land } from "../land.ts";
import { check, steps } from "../rebuild-checks.ts";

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
    JSON.stringify({ units: [{ id: "u", paths: ["src/U/"], tests: ["src/U.Tests/"], ceiling: { production: 100, tests: 100 } }], cutOvers: [] }));
  git(main, "add", "-A");
  git(main, "commit", "-m", "units" + trailer);
}

test("a slice whose first commit touches production is refused: its tests come first", () => {
  const { main, tree } = scratch();
  declareUnit(main);
  commit(tree, "src/U/a.cs", "code\n", "feat: code" + trailer);
  commit(tree, "src/U.Tests/t.cs", "test\n", "test: t" + trailer);
  const r = land("rw/x", { main, checks: ok });
  assert.equal(r.ok, false);
  assert.match(r.message, /tests first/);
  assert.match(r.message, /src\/U\/a\.cs/);
});

test("a slice whose first commit holds its tests alone lands", () => {
  const { main, tree } = scratch();
  declareUnit(main);
  commit(tree, "src/U.Tests/t.cs", "test\n", "test: t" + trailer);
  commit(tree, "src/U/a.cs", "code\n", "feat: code" + trailer);
  const r = land("rw/x", { main, checks: ok });
  assert.equal(r.ok, true, r.message);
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

test("the test step's bound guards a hang, not the machine's load: at least twenty minutes, longer than any other step's", () => {
  const all = steps(join(import.meta.dirname, "..", ".."));
  const test = all.find((s) => s.name === "test")!;
  assert.ok((test.timeoutMs ?? 0) >= 20 * 60_000);
  for (const s of all.filter((s) => s.name !== "test")) assert.ok((s.timeoutMs ?? 300_000) < test.timeoutMs!);
});

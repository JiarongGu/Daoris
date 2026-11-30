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
  assert.deepEqual(names, ["census", "private-names", "kit-tests"]);
  assert.equal(typeof check, "function");
});

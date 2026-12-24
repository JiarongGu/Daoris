import assert from "node:assert/strict";
import { cpSync, mkdirSync, mkdtempSync, rmSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { after } from "node:test";
import { runTimed } from "../timed.mjs";

// Register before setup can fail. The hook belongs to the current test, or the suite for a shared tree.
export function fixture(prefix: string, files: Record<string, string | number> = {}) {
  const fixtures = join(import.meta.dirname, "..", "..", "_fixtures");
  mkdirSync(fixtures, { recursive: true });
  const dir = mkdtempSync(join(fixtures, prefix + "-"));
  after(() => rmSync(dir, { recursive: true, force: true, maxRetries: 3 }));
  write(dir, files);
  return dir;
}

export function write(dir: string, files: Record<string, string | number>) {
  for (const [path, text] of Object.entries(files)) {
    mkdirSync(join(dir, path, ".."), { recursive: true });
    writeFileSync(join(dir, path), typeof text === "number" ? "x\n".repeat(text) : text);
  }
}

export async function git(cwd: string, ...args: string[]) {
  const run = await runTimed("git", args, { cwd, timeout: 60_000 });
  assert.equal(run.status, 0, `git ${args.join(" ")}: ${run.stderr}`);
  return run.stdout.trim();
}

export async function commit(dir: string, message: string, files: Record<string, string> = {}) {
  write(dir, files);
  await git(dir, "add", "-A");
  await git(dir, "commit", "-q", "--allow-empty", "-m", message);
}

/** A main checkout of one commit and a worktree on the branch rw/x. Git makes them once a test file; each call copies them, which starts no process. */
export async function repository(files: Record<string, string>) {
  const made = fixture("repository", { config: "[commit]\n\tgpgsign = false\n[core]\n\tautocrlf = false\n\thideDotFiles = false\n[gc]\n\tauto = 0\n[init]\n\ttemplateDir =\n" });
  // What this process starts, the tools under test among it, sees this machine's settings no more than another machine's.
  Object.assign(process.env, { GIT_CONFIG_GLOBAL: join(made, "config"), GIT_CONFIG_NOSYSTEM: "1",
    GIT_AUTHOR_NAME: "t", GIT_AUTHOR_EMAIL: "t@t", GIT_COMMITTER_NAME: "t", GIT_COMMITTER_EMAIL: "t@t" });
  const first = join(made, "copy", "main");
  write(first, files);
  await git(first, "init", "-q", "-b", "main");
  await commit(first, "start");
  await git(first, "worktree", "add", "-q", "-b", "rw/x", join(made, "copy", "tree"));
  return () => {
    const base = fixture("copy"), main = join(base, "main"), tree = join(base, "tree");
    cpSync(join(made, "copy"), base, { recursive: true });
    // The two name each other by their full paths.
    const slashed = (...path: string[]) => join(base, ...path).replaceAll("\\", "/") + "\n";
    write(base, { "tree/.git": "gitdir: " + slashed("main", ".git", "worktrees", "tree"), "main/.git/worktrees/tree/gitdir": slashed("tree", ".git") });
    return { base, main, tree };
  };
}

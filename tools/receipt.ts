// A green run of the checks, kept by tree, and the one-run-at-a-time lock. See docs/rebuild/00-loop-kit.md.
// Both live in the repository's common git directory, which every worktree shares and git never tracks.
import { spawnSync } from "node:child_process";
import { createHash } from "node:crypto";
import { existsSync, mkdirSync, readdirSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { join, resolve } from "node:path";

export type Receipt = { tree: string; version: string; madeAt: string; branch: string; steps: { name: string; ms: number }[] };

const git = (dir: string, ...args: string[]) => spawnSync("git", args, { cwd: dir, encoding: "utf8", timeout: 30_000 }).stdout.trim();
const home = (dir: string) => join(resolve(dir, git(dir, "rev-parse", "--git-common-dir")), "daoris-checks");

/** The tool's version: a hash of the tool files the checks and the land run (not their tests). */
export function toolVersion(): string {
  const hash = createHash("sha1");
  for (const f of readdirSync(import.meta.dirname).filter((n) => /\.(ts|mjs)$/.test(n) && !/\.test\./.test(n)).sort())
    hash.update(f + "\0").update(readFileSync(join(import.meta.dirname, f)));
  return hash.digest("hex").slice(0, 12);
}

export const treeOf = (dir: string) => git(dir, "rev-parse", "HEAD^{tree}");
export const isClean = (dir: string) => git(dir, "status", "--porcelain") === "";

/** Writes the receipt of a green run on HEAD's tree; none when the worktree is dirty, since the run would have judged files no commit holds. */
export function writeReceipt(dir: string, steps: Receipt["steps"], version = toolVersion()): string | null {
  if (!isClean(dir)) return null;
  const tree = treeOf(dir);
  const file = join(home(dir), "receipts", `${tree}.json`);
  mkdirSync(join(home(dir), "receipts"), { recursive: true });
  const receipt: Receipt = { tree, version, madeAt: new Date().toISOString(), branch: git(dir, "rev-parse", "--abbrev-ref", "HEAD"), steps };
  writeFileSync(file, JSON.stringify(receipt, null, 2));
  return file;
}

/** The receipt for this tree from this tool version, or null. */
export function findReceipt(dir: string, tree: string, version = toolVersion()): Receipt | null {
  const file = join(home(dir), "receipts", `${tree}.json`);
  if (!existsSync(file)) return null;
  const r: Receipt = JSON.parse(readFileSync(file, "utf8"));
  return r.tree === tree && r.version === version ? r : null;
}

export type LockOptions = { branch: string; waitMs: number; say?: (line: string) => void; now?: () => number; sleep?: (ms: number) => void };

const alive = (pid: number) => { try { process.kill(pid, 0); return true; } catch (e) { return (e as NodeJS.ErrnoException).code === "EPERM"; } };
const nap = (ms: number) => Atomics.wait(new Int32Array(new SharedArrayBuffer(4)), 0, 0, ms);

/** Takes the machine-wide lock for a full run; waits up to `waitMs` for its holder, breaks it when the holder's pid is gone, throws at the deadline. Returns the release. */
export function acquireLock(dir: string, o: LockOptions): () => void {
  const { now = Date.now, sleep = nap, say = () => {} } = o;
  const file = join(home(dir), "run.lock");
  mkdirSync(home(dir), { recursive: true });
  const mine = JSON.stringify({ pid: process.pid, branch: o.branch });
  const deadline = now() + o.waitMs;
  let told = false;
  for (;;) {
    try { writeFileSync(file, mine, { flag: "wx" }); return () => { try { if (readFileSync(file, "utf8") === mine) rmSync(file, { force: true }); } catch { /* gone already */ } }; } catch { /* held */ }
    let holder: { pid: number; branch: string };
    try { holder = JSON.parse(readFileSync(file, "utf8")); } catch { continue; }   // released, or half written: look again
    if (!alive(holder.pid)) { say(`the checks lock of ${holder.branch} (pid ${holder.pid} is gone) is taken over`); rmSync(file, { force: true }); continue; }
    if (!told) { say(`this run waits for ${holder.branch} (pid ${holder.pid}), up to ${o.waitMs} ms`); told = true; }
    if (now() >= deadline) throw new Error(`gave up after ${o.waitMs} ms: the checks lock stays with ${holder.branch} (pid ${holder.pid}); set DAORIS_CHECKS_WAIT_MS to wait longer`);
    sleep(Math.min(1000, Math.max(1, deadline - now())));
  }
}

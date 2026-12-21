// A green run of the checks, kept by tree, and the one-run-at-a-time lock. See docs/rebuild/00-loop-kit.md.
// Both live in the repository's common git directory, which every worktree shares and git never tracks.
import { spawnSync } from "node:child_process";
import { createHash } from "node:crypto";
import { existsSync, mkdirSync, readdirSync, readFileSync, renameSync, rmSync, statSync, writeFileSync } from "node:fs";
import { join, resolve } from "node:path";
import { carriedFiles } from "./worktree-setup.mjs";

type ReceiptKey = { tree: string; base: string; version: string; all?: boolean };
export type Receipt = ReceiptKey & { madeAt: string; branch: string; steps: { name: string; ms: number }[] };

const git = (dir: string, ...args: string[]) => spawnSync("git", args, { cwd: dir, encoding: "utf8", timeout: 30_000 }).stdout.trim();
const home = (dir: string) => join(resolve(dir, git(dir, "rev-parse", "--git-common-dir")), "daoris-checks");

/** The tool's version: a hash of the tool files the checks and the land run (not their tests). */
export function toolVersion(): string {
  const hash = createHash("sha1");
  for (const f of readdirSync(import.meta.dirname).filter((n) => /\.(ts|mjs)$/.test(n) && !/\.test\./.test(n)).sort())
    hash.update(f + "\0").update(readFileSync(join(import.meta.dirname, f)));
  return hash.digest("hex").slice(0, 12);
}

/** What the checks read besides the tree and the tools: the files the repository declares carried (the private-name list), by content. */
export function checksVersion(dir: string): string {
  const hash = createHash("sha1").update(toolVersion());
  for (const path of carriedFiles(dir)) if (existsSync(join(dir, path))) hash.update(path + "\0").update(readFileSync(join(dir, path)));
  return hash.digest("hex").slice(0, 12);
}

export const treeOf = (dir: string) => git(dir, "rev-parse", "HEAD^{tree}");
export const mergeBase = (dir: string) => git(dir, "merge-base", "main", "HEAD");
export const isClean = (dir: string) => git(dir, "status", "--porcelain") === "";

/** Only the tree and base used to select the run can be certified. Main may have advanced in the meantime. */
export function writeReceipt(dir: string, { tree, base, version, all = false }: ReceiptKey, steps: Receipt["steps"]): string | null {
  if (!base || !isClean(dir) || treeOf(dir) !== tree) return null;
  const file = receiptFile(dir, tree);
  mkdirSync(join(home(dir), "receipts"), { recursive: true });
  const receipt: Receipt = { tree, base, version, all, madeAt: new Date().toISOString(), branch: git(dir, "rev-parse", "--abbrev-ref", "HEAD"), steps };
  const part = `${file}.${process.pid}.tmp`;   // written whole, then put in place: a reader never sees half
  writeFileSync(part, JSON.stringify(receipt, null, 2));
  renameSync(part, file);
  return file;
}

export const receiptFile = (dir: string, tree: string) => join(home(dir), "receipts", `${tree}.json`);

/** A full run covers every selection from its base. A selection cannot certify a full run. */
export function findReceipt(dir: string, { tree, base, version, all }: ReceiptKey): Receipt | null {
  try {
    const r: Receipt = JSON.parse(readFileSync(receiptFile(dir, tree), "utf8"));
    return base && r.tree === tree && r.base === base && r.version === version && (!all || r.all) ? r : null;
  } catch { return null; }
}

export type LockOptions = { name?: string; branch: string; waitMs: number; token?: string; say?: (line: string) => void; now?: () => number; sleep?: (ms: number) => void };

const alive = (pid: number) => { try { process.kill(pid, 0); return true; } catch (e) { return (e as NodeJS.ErrnoException).code === "EPERM"; } };
const nap = (ms: number) => Atomics.wait(new Int32Array(new SharedArrayBuffer(4)), 0, 0, ms);
const GRACE_MS = 10_000;   // a holder writes its lock in one call: a file still unreadable after this was left by a crash

/** Removes the lock file only if it still holds `seen`, the stale content the caller judged dead. One contender at a time does it, under a guard file made
 * exclusively (a guard older than the grace was left by a crash and is cleared): inside it the file is read again, and only content equal to `seen` is
 * removed, so a fresh lock another run put there meanwhile is never touched. False when it did not break the lock. */
export function breakStale(file: string, seen: string): boolean {
  const guard = `${file}.take`;
  try { if (Date.now() - statSync(guard).mtimeMs > GRACE_MS) rmSync(guard, { force: true }); } catch { /* no guard */ }
  try { writeFileSync(guard, String(process.pid), { flag: "wx" }); } catch { return false; }   // another contender is taking over
  try {
    if (readFileSync(file, "utf8") !== seen) return false;
    rmSync(file);
    return true;
  } catch { return false; } finally { rmSync(guard, { force: true }); }
}

/** Takes the machine-wide lock `name` (the checks, a land); waits up to `waitMs` for its holder, breaks it when the holder's pid is gone or its file stays unreadable, throws at the deadline. Returns the release. */
export function acquireLock(dir: string, o: LockOptions): () => void {
  const { now = Date.now, sleep = nap, say = () => {} } = o;
  const { name = "run" } = o;
  const file = join(home(dir), `${name}.lock`);
  mkdirSync(home(dir), { recursive: true });
  // Delivery owns this hold until it records proof. Only its child for this branch can borrow it.
  if (o.token) {
    const holder = JSON.parse(readFileSync(file, "utf8"));
    if (holder.token !== o.token || holder.branch !== o.branch || !Number.isSafeInteger(holder.pid) || !alive(holder.pid))
      throw new Error("the destination lock has a different holder");
    return () => {};
  }
  const mine = JSON.stringify({ pid: process.pid, branch: o.branch });
  const deadline = now() + o.waitMs;
  let told = false;
  for (;;) {
    try { writeFileSync(file, mine, { flag: "wx" }); return () => { try { if (readFileSync(file, "utf8") === mine) rmSync(file, { force: true }); } catch { /* gone already */ } }; } catch { /* held */ }
    let raw = "";
    let age = 0;
    try { raw = readFileSync(file, "utf8"); age = Date.now() - statSync(file).mtimeMs; } catch (e) { if ((e as NodeJS.ErrnoException).code === "ENOENT") continue; }   // released: look again
    let holder: { pid?: unknown; branch?: string } | null = null;
    try { holder = JSON.parse(raw); } catch { /* unreadable */ }
    const pid = typeof holder?.pid === "number" ? holder.pid : null;
    if (pid !== null && !alive(pid)) { say(`the ${name} lock of ${holder?.branch} (pid ${pid} is gone) is taken over`); if (breakStale(file, raw)) continue; }
    if (pid === null && age > GRACE_MS) { say(`the ${name} lock file is unreadable and old: taken over`); if (breakStale(file, raw)) continue; }
    if (!told) { say(pid === null ? `this run waits for an unreadable lock, up to ${o.waitMs} ms` : `this run waits for ${holder?.branch} (pid ${pid}), up to ${o.waitMs} ms`); told = true; }
    if (now() >= deadline) throw new Error(`gave up after ${o.waitMs} ms: the ${name} lock stays with ${pid === null ? "an unreadable file" : `${holder?.branch} (pid ${pid}; a pid Windows reused for another program waits out the bound like a live one)`}`);
    sleep(Math.min(1000, Math.max(1, deadline - now())));
  }
}

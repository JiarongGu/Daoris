// A checkout's content, the green runs kept by it, and the one-run-at-a-time lock. See docs/rebuild/00-loop-kit.md.
// Receipts and locks live in the repository's common git directory, which every worktree shares and git never tracks.
import { spawnSync } from "node:child_process";
import { createHash } from "node:crypto";
import { mkdirSync, readFileSync, renameSync, rmSync, statSync, writeFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { runTimed } from "./timed.mjs";

const common = ["rev-parse", "--path-format=absolute", "--git-common-dir"];
async function git(dir: string, ...args: string[]): Promise<string | null> {
  const r = await runTimed("git", args, { cwd: dir, timeout: 60_000 });
  return r.status === 0 ? r.stdout : null;
}

// A checkout's repository does not move while a command runs: it is asked for once.
const commons = new Map<string, string>();
function home(dir: string): string {
  const found = commons.get(dir) ?? spawnSync("git", common, { cwd: dir, encoding: "utf8", timeout: 60_000, windowsHide: true }).stdout?.trim();
  if (!found) throw new Error(`${dir} is not in a git repository`);
  commons.set(dir, found);
  return join(found, "daoris-checks");
}

export const hash = (...parts: string[]) => parts.reduce((sum, part) => sum.update(part).update("\0"), createHash("sha1")).digest("hex");
/** A file's hash as git would store it: line endings are git's to set (.gitattributes), so an editor's or a checkout's are no change. */
export function contentHash(path: string): string {
  const content = readFileSync(path, "latin1");
  return createHash("sha1").update(content.includes("\0") ? content : content.replaceAll("\r\n", "\n"), "latin1").digest("hex");
}

/** Every file git does not ignore, by the hash of its content, and those among them no commit would hold yet: a check that asks git for its files does not see these. */
export type Listing = { files: Map<string, string>; untracked: Set<string> };
export async function listing(dir: string): Promise<Listing> {
  const files = new Map<string, string>(), untracked = new Set<string>();
  const listed = await git(dir, "ls-files", "-z", "-t", "--cached", "--others", "--exclude-standard");
  if (listed === null) throw new Error(`git could not list the files of ${dir}`);
  for (const entry of listed.split("\0").filter(Boolean)) {
    const path = entry.slice(2);
    try { files.set(path, contentHash(join(dir, path))); }
    catch (e) { if (["ENOENT", "EISDIR"].includes((e as NodeJS.ErrnoException).code!)) continue; throw e; }   // deleted, or a repository of its own
    if (entry[0] === "?") untracked.add(path);
  }
  return { files, untracked };
}

/** A checkout read once. `branch` is "HEAD" in a detached copy. `changed` names what differs from where the branch left main, both names of a rename
 *  and files git does not track yet among them, and is null when git cannot say. */
export type Tree = Listing & { head: string; branch: string; changed: string[] | null };
export async function readTree(dir: string): Promise<Tree> {
  const [held, said, differs] = await Promise.all([listing(dir), git(dir, ...common, "HEAD", "--abbrev-ref", "HEAD"),
    git(dir, "diff", "--name-only", "-z", "--no-renames", "--merge-base", "main")]);
  const [shared, head = "", branch = ""] = said?.split(/\r?\n/) ?? [];
  if (shared) commons.set(dir, shared);
  return { ...held, head, branch, changed: differs === null ? null : [...differs.split("\0").filter(Boolean), ...held.untracked] };
}

/** One green verdict of a suite: the hash of all it read, and when and where it ran. */
export type Green = { key: string; madeAt: string; branch: string };
const KEPT_MS = 7 * 24 * 60 * 60_000;   // an SDK or another program of the machine changes under a receipt unseen: none is believed for longer
const byProof = (green: Green) => green.branch === "HEAD";

export const greensFile = (dir: string, suite: string) => join(home(dir), "greens", `${suite}.json`);
function greens(dir: string, suite: string): Green[] {
  try { return JSON.parse(readFileSync(greensFile(dir, suite), "utf8")).filter((g: Green) => Date.now() - Date.parse(g.madeAt) < KEPT_MS); } catch { return []; }
}

/** The green run of a suite on this very content. A proof's copy takes only another proof's: a builder's checkout can hold ignored files no commit carries. */
export const findGreen = (dir: string, suite: string, key: string, proof: boolean) => greens(dir, suite).find((g) => g.key === key && (!proof || byProof(g)));

export function keepGreen(dir: string, suite: string, green: Green) {
  const file = greensFile(dir, suite);
  const others = greens(dir, suite).filter((g) => g.key !== green.key || byProof(g) !== byProof(green));
  mkdirSync(dirname(file), { recursive: true });
  const part = `${file}.${process.pid}.tmp`;   // written whole, then put in place: a reader never sees half
  writeFileSync(part, JSON.stringify([...others, green], null, 1));
  renameSync(part, file);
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

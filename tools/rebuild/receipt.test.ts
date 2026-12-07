import { test } from "node:test";
import assert from "node:assert/strict";
import { mkdirSync, mkdtempSync, readFileSync, utimesSync, writeFileSync } from "node:fs";
import { spawnSync } from "node:child_process";
import { join } from "node:path";
import { acquireLock, breakStale } from "../receipt.ts";

const fixtures = join(import.meta.dirname, "..", "..", "_fixtures");
// A scratch repository: its .git is the common git directory the lock lives in.
const common = () => { mkdirSync(fixtures, { recursive: true }); const d = mkdtempSync(join(fixtures, "lock-")); spawnSync("git", ["init", "-q"], { cwd: d }); return d; };
const lockFile = (dir: string) => join(dir, ".git", "daoris-checks", "run.lock");

// A clock the test drives: each sleep moves it, and may run what the holder does meanwhile.
function clock(onSleep: () => void = () => {}) {
  let t = 0;
  return { now: () => t, sleep: (ms: number) => { t += ms; onSleep(); } };
}

test("a second run waits for the lock, says whose it is, and takes it when the holder lets go", () => {
  const dir = common();
  const first = acquireLock(dir, { branch: "rw/a", waitMs: 1000, ...clock() });
  const said: string[] = [];
  const second = acquireLock(dir, { branch: "rw/b", waitMs: 1000, say: (s) => said.push(s), ...clock(() => first()) });
  assert.match(said.join("\n"), new RegExp(`waits for rw/a \\(pid ${process.pid}\\)`));
  assert.match(readFileSync(lockFile(dir), "utf8"), /rw\/b/);
  second();
});

test("the wait has a deadline: past it the run stops and says who held the lock", () => {
  const dir = common();
  acquireLock(dir, { branch: "rw/a", waitMs: 1000, ...clock() });
  assert.throws(() => acquireLock(dir, { branch: "rw/b", waitMs: 500, ...clock() }), /after 500 ms.*rw\/a/);
});

test("a lock whose pid is gone is taken over", () => {
  const dir = common();
  const gone = spawnSync(process.execPath, ["-e", ""]).pid;
  mkdirSync(join(dir, ".git", "daoris-checks"), { recursive: true });
  writeFileSync(lockFile(dir), JSON.stringify({ pid: gone, branch: "rw/dead" }));
  const said: string[] = [];
  const release = acquireLock(dir, { branch: "rw/b", waitMs: 1000, say: (s) => said.push(s), ...clock() });
  assert.match(said.join("\n"), /pid \d+ is gone/);
  release();
});

// A lock file the holder never finished writing, or left empty: the wait stays bounded, and past a short grace the file is dead.
function lockWith(dir: string, text: string, ageMs: number) {
  mkdirSync(join(dir, ".git", "daoris-checks"), { recursive: true });
  writeFileSync(lockFile(dir), text);
  const at = new Date(Date.now() - ageMs);
  utimesSync(lockFile(dir), at, at);
}

test("an empty or pid-less lock file just written is waited for within the deadline, never spun on or stolen", () => {
  for (const text of ["", "{}", "{\"pid\":"]) {
    const dir = common();
    lockWith(dir, text, 0);
    assert.throws(() => acquireLock(dir, { branch: "rw/b", waitMs: 500, ...clock() }), /gave up after 500 ms/);
    assert.equal(readFileSync(lockFile(dir), "utf8"), text);
  }
});

test("an unreadable lock file older than the grace is taken over", () => {
  const dir = common();
  lockWith(dir, "", 60_000);
  const said: string[] = [];
  acquireLock(dir, { branch: "rw/b", waitMs: 500, say: (s) => said.push(s), ...clock() })();
  assert.match(said.join("\n"), /unreadable/);
});

test("two waiters that read the same dead holder: the second never deletes the first's fresh lock", () => {
  const dir = common();
  const dead = JSON.stringify({ pid: spawnSync(process.execPath, ["-e", ""]).pid, branch: "rw/dead" });
  lockWith(dir, dead, 0);
  assert.equal(breakStale(lockFile(dir), dead), true);
  const fresh = JSON.stringify({ pid: process.pid, branch: "rw/a" });
  writeFileSync(lockFile(dir), fresh, { flag: "wx" });
  assert.equal(breakStale(lockFile(dir), dead), false);
  assert.equal(readFileSync(lockFile(dir), "utf8"), fresh);
});

// Taking over a stale lock is done under a guard file only one contender holds, so no one removes a lock it did not read.
const guardFile = (dir: string) => `${lockFile(dir)}.take`;

test("a takeover another contender is in the middle of leaves the stale lock alone and reports it did not break it", () => {
  const dir = common();
  const dead = JSON.stringify({ pid: spawnSync(process.execPath, ["-e", ""]).pid, branch: "rw/dead" });
  lockWith(dir, dead, 0);
  writeFileSync(guardFile(dir), "other");
  assert.equal(breakStale(lockFile(dir), dead), false);
  assert.equal(readFileSync(lockFile(dir), "utf8"), dead);
});

test("a dead holder's lock that cannot be broken still ends at the deadline, even with no wait at all", () => {
  const dir = common();
  const dead = JSON.stringify({ pid: spawnSync(process.execPath, ["-e", ""]).pid, branch: "rw/dead" });
  lockWith(dir, dead, 0);
  writeFileSync(guardFile(dir), "other");
  assert.throws(() => acquireLock(dir, { branch: "rw/b", waitMs: 0, ...clock() }), /gave up after 0 ms/);
});

test("a takeover guard left by a crash, older than the grace, is cleared and the takeover goes through", () => {
  const dir = common();
  const dead = JSON.stringify({ pid: spawnSync(process.execPath, ["-e", ""]).pid, branch: "rw/dead" });
  lockWith(dir, dead, 0);
  writeFileSync(guardFile(dir), "crashed");
  const old = new Date(Date.now() - 60_000);
  utimesSync(guardFile(dir), old, old);
  acquireLock(dir, { branch: "rw/b", waitMs: 500, ...clock() })();
});

import { test } from "node:test";
import assert from "node:assert/strict";
import { mkdirSync, mkdtempSync, readFileSync, writeFileSync } from "node:fs";
import { spawnSync } from "node:child_process";
import { join } from "node:path";
import { acquireLock } from "../receipt.ts";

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

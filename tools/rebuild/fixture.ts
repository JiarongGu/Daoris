import assert from "node:assert/strict";
import { spawnSync } from "node:child_process";
import { mkdirSync, mkdtempSync, rmSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { after } from "node:test";

// Register before setup can fail. The hook belongs to the current test, or the suite for a shared tree.
export function fixture(prefix: string, files: Record<string, string | number> = {}) {
  const fixtures = join(import.meta.dirname, "..", "..", "_fixtures");
  mkdirSync(fixtures, { recursive: true });
  const dir = mkdtempSync(join(fixtures, prefix + "-"));
  after(() => rmSync(dir, { recursive: true, force: true, maxRetries: 3 }));
  for (const [path, text] of Object.entries(files)) {
    mkdirSync(join(dir, path, ".."), { recursive: true });
    writeFileSync(join(dir, path), typeof text === "number" ? "x\n".repeat(text) : text);
  }
  return dir;
}

export function git(cwd: string, ...args: string[]) {
  const run = spawnSync("git", args, { cwd, encoding: "utf8", windowsHide: true, timeout: 60_000 });
  assert.equal(run.status, 0, `git ${args.join(" ")}: ${run.stderr}`);
  return run.stdout.trim();
}

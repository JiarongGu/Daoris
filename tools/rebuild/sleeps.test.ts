import { test } from "node:test";
import assert from "node:assert/strict";
import { mkdirSync, mkdtempSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { spawnSync } from "node:child_process";
import { count, run } from "../sleeps-census.ts";

const fixtures = join(import.meta.dirname, "..", "..", "_fixtures");

// A scratch git repository: every file is staged except those named in untracked.
function tree(ceiling: number | undefined, files: Record<string, string>, untracked: string[] = []) {
  mkdirSync(fixtures, { recursive: true });
  const root = mkdtempSync(join(fixtures, "sleeps-"));
  mkdirSync(join(root, "tools"));
  const unit = { id: "u", paths: ["src/A/"], tests: ["src/A.Tests/"], ceiling: { production: 10, tests: 10 } };
  writeFileSync(join(root, "tools", "units.json"), JSON.stringify({ units: [unit], cutOvers: [], ...(ceiling === undefined ? {} : { sleeps: ceiling }) }));
  for (const [path, text] of Object.entries(files)) {
    mkdirSync(join(root, path, ".."), { recursive: true });
    writeFileSync(join(root, path), text);
  }
  const git = (...args: string[]) => assert.equal(spawnSync("git", args, { cwd: root, timeout: 60000 }).status, 0);
  git("init", "-q");
  git("add", "--", ".", ...untracked.map((p) => `:!${p}`));
  return root;
}

const delay = "await Task.Delay(50);\n";

test("counts each delay, sleep and real timer in a unit's test files, and nothing in production, other files or untracked ones", () => {
  const root = tree(9, {
    "src/A.Tests/a.cs": delay + "Thread.Sleep(1);\n" + "using var t = new PeriodicTimer(x); var u = new System.Threading.Timer(f); var v = new System.Timers.Timer(1);\n",
    "src/A.Tests/b.cs": "// no waiting here\nawait source.Task;\n",
    "src/A.Tests/obj/gen.cs": delay,
    "src/A.Tests/notes.md": delay,
    "src/A/prod.cs": delay,
  }, ["src/A.Tests/obj"]);
  assert.equal(count(root), 5);
});

test("a count above the recorded ceiling fails and one at or below it passes", () => {
  const files = { "src/A.Tests/a.cs": delay + delay };
  assert.equal(run(tree(2, files)), 0);
  assert.equal(run(tree(3, files)), 0);
  assert.equal(run(tree(1, files)), 1);
});

test("a ceiling that is not recorded fails, so the census cannot be skipped by leaving it out", () => {
  assert.equal(run(tree(undefined, { "src/A.Tests/a.cs": "" })), 1);
});

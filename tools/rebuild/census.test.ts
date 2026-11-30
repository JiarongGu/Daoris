import { test } from "node:test";
import assert from "node:assert/strict";
import { mkdirSync, mkdtempSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { spawnSync } from "node:child_process";
import { census, run } from "../size-census.ts";

const fixtures = join(import.meta.dirname, "..", "..", "_fixtures");

// A scratch git repository: every file is staged except those named in untracked.
function tree(units: object, cutOvers: object[], files: Record<string, number>, untracked: string[] = []) {
  mkdirSync(fixtures, { recursive: true });
  const root = mkdtempSync(join(fixtures, "census-"));
  mkdirSync(join(root, "tools"));
  writeFileSync(join(root, "tools", "units.json"), JSON.stringify({ units: [units], cutOvers }));
  for (const [path, n] of Object.entries(files)) {
    mkdirSync(join(root, path, ".."), { recursive: true });
    writeFileSync(join(root, path), "x\n".repeat(n));
  }
  const git = (...args: string[]) => assert.equal(spawnSync("git", args, { cwd: root, timeout: 60000 }).status, 0);
  git("init", "-q");
  git("add", "--", ".", ...untracked.map((p) => `:!${p}`));
  return root;
}

const unit = (extra = {}) => ({ id: "u", paths: ["src/A/"], tests: ["src/A.Tests/"], ceiling: { production: 10, tests: 5 }, ...extra });

test("counts production and tests apart, skipping other files and folders that do not exist", () => {
  const root = tree(unit(), [], { "src/A/a.cs": 4, "src/A/a.test.ts": 1, "src/A.Tests/t.cs": 2, "src/A/notes.md": 50 });
  const { rows } = census(root);
  assert.deepEqual([rows[0].production, rows[0].tests, rows[0].over], [4, 3, false]);
});

test("an untracked file never counts, whether source or build output, and the total follows", () => {
  const files = { "src/A/a.cs": 4, "src/A/new.cs": 50, "src/A/obj/gen.cs": 99, "src/A.Tests/t.cs": 2, "tools/x.ts": 3 };
  const { rows, total } = census(tree(unit(), [], files, ["src/A/new.cs", "src/A/obj"]));
  assert.deepEqual([rows[0].production, rows[0].tests, total], [4, 2, 9]);
});

test("a unit over either ceiling fails, unless it is not yet enforced", () => {
  const files = { "src/A/a.cs": 11 };
  assert.equal(run(tree(unit(), [], files)), 1);
  assert.equal(run(tree(unit({ enforced: false }), [], files)), 0);
  assert.equal(run(tree(unit(), [], { "src/A.Tests/t.cs": 6 })), 1);
});

test("a cut-over refuses a total that did not fall, and records one that did", () => {
  const files = { "src/A/a.cs": 4 };
  const refused = tree(unit(), [{ unit: "baseline", at: "c0", total: 4 }], files);
  assert.equal(run(refused, "u", "c1"), 1);
  assert.equal(JSON.parse(readFileSync(join(refused, "tools", "units.json"), "utf8")).cutOvers.length, 1);

  const fell = tree(unit(), [{ unit: "baseline", at: "c0", total: 5000 }], files);
  assert.equal(run(fell, "u", "c1"), 0);
  const last = JSON.parse(readFileSync(join(fell, "tools", "units.json"), "utf8")).cutOvers.at(-1);
  assert.equal(last.unit, "u");
  assert.equal(last.at, "c1");
  assert.ok(last.total < 5000);
});

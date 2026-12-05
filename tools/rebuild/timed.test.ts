import assert from "node:assert/strict";
import { existsSync, mkdtempSync, rmSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { test } from "node:test";
import { spawnTimed } from "../timed.mjs";

test("a command past its deadline is killed with its grandchildren, and one inside it answers as spawnSync does", async () => {
  const dir = mkdtempSync(join(tmpdir(), "timed-"));
  const marker = join(dir, "marker"), spawned = join(dir, "spawned");
  try {
    // The grandchild is spawned at once and writes its marker well after the deadline; the deadline is far enough after the
    // parent starts that the grandchild exists when the tree is killed (a process born at the instant of the kill is outside
    // the tree the kill walks, and a loaded machine can start the parent slowly).
    const grandchild = `setTimeout(() => require("fs").writeFileSync(${JSON.stringify(marker)}, "x"), 5000)`;
    const parent = `require("child_process").spawn(process.execPath, ["-e", ${JSON.stringify(grandchild)}], { stdio: "ignore" }); require("fs").writeFileSync(${JSON.stringify(spawned)}, "1"); setTimeout(() => {}, 60000)`;
    const late = spawnTimed(process.execPath, ["-e", parent], { timeout: 3000, encoding: "utf8" });
    assert.equal(late.status, 124);
    assert.equal(existsSync(spawned), true, "the grandchild was not spawned before the deadline, so nothing was tested");
    await new Promise((done) => setTimeout(done, 6500));
    assert.equal(existsSync(marker), false, "the grandchild outlived the deadline");

    const fine = spawnTimed(process.execPath, ["-e", "console.log('hi'); process.exit(3)"], { timeout: 10_000, encoding: "utf8" });
    assert.deepEqual([fine.status, fine.stdout.trim()], [3, "hi"]);
  } finally { rmSync(dir, { recursive: true, force: true }); }
});

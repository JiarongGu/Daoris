import { test } from "node:test";
import assert from "node:assert/strict";
import { mkdtempSync, mkdirSync, rmSync } from "node:fs";
import { basename, join } from "node:path";
import { spawnTimed } from "../../tools/timed.mjs";

test("search keeps held Enter off commands, Earlier preserves the anchor and drafts survive IME Enter", t => {
  const gallery = join(import.meta.dirname, "../../_fixtures/gallery");
  mkdirSync(gallery, { recursive: true });
  const output = mkdtempSync(join(gallery, "test-"));
  t.after(() => rmSync(output, { recursive: true, force: true }));
  const result = spawnTimed(process.execPath, [join(import.meta.dirname, "capture.ts"),
    "--to", basename(output), "navigation", "history", "restart", "refused", "ask", "approval-replay", "settings-permissions"],
    { timeout: 120_000, encoding: "utf8" });
  assert.equal(result.status, 0, result.stdout + result.stderr);
});

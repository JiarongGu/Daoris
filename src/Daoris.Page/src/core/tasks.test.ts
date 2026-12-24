import assert from "node:assert/strict";
import { test } from "node:test";
import { replaced } from "./tasks.ts";

test("allowing a manual land keeps the same candidate in the checks and the history", () => {
  const before = { seq: 1, commit: "candidate", tree: "files", head: "base", merged: false, hold: "disabled" };
  const after = { ...before, seq: 2, hold: undefined };
  assert.equal(replaced(before, after), false);
  for (const change of [{ commit: "other" }, { tree: "other" }, { head: "advanced" }])
    assert.equal(replaced(before, { ...after, ...change }), true);
  assert.equal(replaced(before, undefined), true);
});

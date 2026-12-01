// The focus trap's step: Tab wraps from the last stop to the first, Shift+Tab from the first to the last, and a focus outside the box is brought in.
import { test } from "node:test";
import assert from "node:assert/strict";
import { nextStop } from "./focus-trap.ts";

test("the focus wraps at either end and enters from outside, and a box with nothing in it keeps the focus on itself", () => {
  assert.equal(nextStop(3, 2, false), 0);
  assert.equal(nextStop(3, 0, true), 2);
  assert.equal(nextStop(3, 1, false), null);   // inside: the browser's own step
  assert.equal(nextStop(3, 1, true), null);
  assert.equal(nextStop(3, -1, false), 0);
  assert.equal(nextStop(3, -1, true), 2);
  assert.equal(nextStop(0, -1, false), null);
});

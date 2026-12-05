// The panel's rules: five rows then a fold, the drag edge's two limits, and the tab kept for a kind of place.
import { test } from "node:test";
import assert from "node:assert/strict";
import { clampWidth, rowsShown, tabIn } from "./pane.ts";

test("a pane shows five rows and folds the rest behind Show more until the owner opens them", () => {
  assert.equal(rowsShown(3, false), 3);
  assert.equal(rowsShown(5, false), 5);
  assert.equal(rowsShown(9, false), 5);
  assert.equal(rowsShown(9, true), 9);
});

test("the edge drags no narrower than 220 and leaves the pane 320 beside the side panel, and a window too small for both keeps the minimum", () => {
  assert.equal(clampWidth(100, 1600, 300), 220);
  assert.equal(clampWidth(500, 1600, 300), 500);
  assert.equal(clampWidth(1400, 1600, 300), 980);   // 1600 - 300 - 320
  assert.equal(clampWidth(1400, 1600, 0), 1280);
  assert.equal(clampWidth(400, 700, 300), 220);
});

test("the tab kept for a kind of place opens when that pane is still there, else the first pane does", () => {
  assert.equal(tabIn("checks", ["changes", "checks", "agents", "decisions"]), "checks");
  assert.equal(tabIn("machine", ["changes", "checks"]), "changes");
  assert.equal(tabIn(undefined, ["sessions", "decisions"]), "sessions");
});

import { test } from "node:test";
import assert from "node:assert/strict";
import { placed } from "./placing.ts";

const view = { width: 800, height: 600 };
const control = (top: number, left = 100) => ({ top, bottom: top + 28, left, right: left + 60 });

test("a panel opens on the side asked for while it fits, and turns to the roomier side when it does not", () => {
  assert.equal(placed(control(100), { width: 200, height: 200 }, view, "bottom", "start").top, 132);
  assert.equal(placed(control(540), { width: 200, height: 200 }, view, "bottom", "start").top, 336);
  assert.equal(placed(control(20), { width: 200, height: 200 }, view, "top", "start").top, 52);
});

test("a panel taller than any side keeps to the room of its side instead of leaving the window", () => {
  const { top, room } = placed(control(300), { width: 200, height: 900 }, view, "top", "start");
  assert.equal(room, 288);
  assert.equal(top, 8);
});

test("a panel is slid in from either edge of the window", () => {
  assert.equal(placed(control(100, 700), { width: 200, height: 50 }, view, "bottom", "start").left, 592);
  assert.equal(placed(control(100, 20), { width: 200, height: 50 }, view, "bottom", "end").left, 8);
  assert.equal(placed(control(100, 400), { width: 200, height: 50 }, view, "bottom", "end").left, 260);
});

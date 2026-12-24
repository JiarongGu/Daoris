import { test } from "node:test";
import assert from "node:assert/strict";
import { composing, stride } from "./keys.ts";

test("a press still held by the input method is known by either of its two signs", () => {
  const press = { key: "Enter", keyCode: 13 };
  assert.equal(composing(press), false);
  assert.equal(composing({ ...press, isComposing: true }), true);
  assert.equal(composing({ ...press, nativeEvent: { isComposing: true } }), true);
  assert.equal(composing({ ...press, keyCode: 229, nativeEvent: { isComposing: false } }), true);
});

test("arrows go round a list, enter it from the side they come from, and leave other keys and the other axis alone", () => {
  assert.equal(stride("ArrowDown", 2, 3, "vertical"), 0);
  assert.equal(stride("ArrowUp", 0, 3, "vertical"), 2);
  assert.equal(stride("ArrowDown", -1, 3, "vertical"), 0);
  assert.equal(stride("ArrowUp", -1, 3, "vertical"), 2);
  assert.equal(stride("End", 0, 3, "horizontal"), 2);
  assert.equal(stride("ArrowDown", 0, 3, "horizontal"), undefined);
  assert.equal(stride("a", 0, 3, "vertical"), undefined);
  assert.equal(stride("Home", 0, 0, "vertical"), undefined);
});

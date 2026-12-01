// The key bindings: a combo names one binding, and a key pressed while an input method is composing is never one.
import { test } from "node:test";
import assert from "node:assert/strict";
import { binding } from "./keys.ts";

const press = (key: string, extra: Record<string, unknown> = {}) => ({ key, code: "", ctrlKey: false, metaKey: false, shiftKey: false, altKey: false, isComposing: false, ...extra });

test("Ctrl+K is the palette, Ctrl and a digit is that place, and an extra modifier is neither", () => {
  assert.equal(binding(press("k", { ctrlKey: true }))?.id, "palette");
  assert.equal(binding(press("k", { metaKey: true }))?.id, "palette");
  assert.deepEqual(binding(press("2", { ctrlKey: true })), { id: "command/place/asks", combo: "Ctrl+2", go: "asks" });
  assert.equal(binding(press("k", { ctrlKey: true, shiftKey: true })), null);
  assert.equal(binding(press("k")), null);
});

test("a key pressed while an input method composes triggers nothing", () => {
  assert.equal(binding(press("k", { ctrlKey: true, isComposing: true })), null);
  assert.equal(binding(press("Process", { ctrlKey: true, keyCode: 229 })), null);
});

// The key bindings: a combo names one binding, the places' keys follow the shell's list, a key pressed while an input method is composing is never one, and a place
// key is not one while the owner types in a field.
import { test } from "node:test";
import assert from "node:assert/strict";
import { binding, bindingsFor, comboOf, composing } from "./keys.ts";

const press = (key: string, extra: Record<string, unknown> = {}) => ({ key, code: "", ctrlKey: false, metaKey: false, shiftKey: false, altKey: false, isComposing: false, ...extra });
const table = bindingsFor(["home", "settings"]);

test("Ctrl+K is the palette, Ctrl and a digit is that place of the shell's list, and an extra modifier is neither", () => {
  assert.equal(binding(press("k", { ctrlKey: true }), table)?.id, "palette");
  assert.equal(binding(press("k", { metaKey: true }), table)?.id, "palette");
  assert.equal(binding(press("b", { ctrlKey: true }), table)?.id, "side");   // the strip's sidebar toggle
  assert.equal(binding(press("b", { ctrlKey: true, altKey: true }), table)?.id, "rail");   // the strip's rail toggle: the one key that wears Alt, from the one table
  assert.equal(binding(press("k", { ctrlKey: true, altKey: true }), table), null);
  assert.deepEqual(binding(press("2", { ctrlKey: true }), table), { id: "command/place/settings", combo: "Ctrl+2", go: "settings" });
  assert.equal(binding(press("k", { ctrlKey: true, shiftKey: true }), table), null);
  assert.equal(binding(press("k"), table), null);
  assert.equal(comboOf(bindingsFor(["settings", "home"]), "command/place/home"), "Ctrl+2");   // a place's key is its position in the list, not a name
});

test("a key pressed while an input method composes triggers nothing", () => {
  assert.equal(binding(press("k", { ctrlKey: true, isComposing: true }), table), null);
  assert.equal(binding(press("Process", { ctrlKey: true, keyCode: 229 }), table), null);
  assert.equal(composing({ keyCode: 229 }) && composing({ isComposing: true }) && !composing({}), true);
});

test("while the owner types in a field a place key is nothing, and the palette's key still is", () => {
  assert.equal(binding(press("2", { ctrlKey: true }), table, true), null);
  assert.equal(binding(press("k", { ctrlKey: true }), table, true)?.id, "palette");
  assert.equal(binding(press("Escape"), table, true)?.id, "close");
});

test("Ctrl+Alt+I is no key: the assistant is the session the owner opens, not a rail to open", () => {
  assert.equal(binding(press("i", { ctrlKey: true, altKey: true }), table), null);
  assert.equal(binding(press("i", { ctrlKey: true }), table), null);
});

// What a form's field starts from: the owner's own words once typed, else, where the form says so, the title of the pick (the agent's name for an account).
import { test } from "node:test";
import assert from "node:assert/strict";
import { startingWords } from "./forms.ts";

test("a field the owner has not typed in starts from the pick's title where the form says so, and from nothing otherwise", () => {
  assert.equal(startingWords({ initial: undefined, pickNames: true }, undefined, "claude-code"), "claude-code");
  assert.equal(startingWords({ initial: undefined, pickNames: true }, undefined, undefined), "");
  assert.equal(startingWords({ initial: undefined, pickNames: false }, undefined, "claude-code"), "");
  assert.equal(startingWords({ initial: "queued", pickNames: false }, undefined, undefined), "queued");
  assert.equal(startingWords({ initial: undefined, pickNames: true }, "mine", "claude-code"), "mine");
  assert.equal(startingWords({ initial: undefined, pickNames: true }, "", "claude-code"), "");   // cleared on purpose: the owner sees what Add will refuse
});

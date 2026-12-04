// What a form's field shows and sends: the owner's own words once typed; where the form says so, the title of the pick (the agent's name for an account) is a default
// the box shows as its placeholder and Add uses when the box is empty, never text the owner's typing is added to. A send that is accepted clears the words and keeps the pick.
import { test } from "node:test";
import assert from "node:assert/strict";
import { afterSend, defaultWords, sentWords, startingWords } from "./forms.ts";

const named = { initial: undefined, pickNames: true, pick: "agent", field: "name" };
const plain = { initial: undefined, pickNames: false, pick: "repo", field: "words" };

test("the box starts empty and is never filled with the pick's title, so typing is never added to a default", () => {
  assert.equal(startingWords(named, undefined), "");
  assert.equal(startingWords({ ...named, initial: "queued", pickNames: false }, undefined), "queued");
  assert.equal(startingWords(named, "mine"), "mine");
  assert.equal(startingWords(named, ""), "");
});

test("the pick's title is the box's default where the form says so, and nothing otherwise", () => {
  assert.equal(defaultWords(named, "claude-code"), "claude-code");
  assert.equal(defaultWords(named, undefined), "");
  assert.equal(defaultWords(plain, "lantern"), "");
});

test("a send carries what was typed, else the default: typing 'My Claude' sends 'My Claude', and an empty box sends the agent's own name", () => {
  assert.equal(sentWords(named, "My Claude", "claude-code"), "My Claude");
  assert.equal(sentWords(named, undefined, "claude-code"), "claude-code");
  assert.equal(sentWords(named, "   ", "claude-code"), "claude-code");
  assert.equal(sentWords(plain, undefined, "lantern"), "");
});

test("after an accepted send the words are cleared and the pick stays, so the next words go where the last went", () => {
  assert.deepEqual(afterSend(plain, { words: "hello", repo: "repository/lantern", path: "C:/x" }), { repo: "repository/lantern" });
  assert.deepEqual(afterSend(plain, { words: "hello" }), {});
  assert.deepEqual(afterSend({ pick: undefined, field: "words" }, { words: "hello" }), {});
});

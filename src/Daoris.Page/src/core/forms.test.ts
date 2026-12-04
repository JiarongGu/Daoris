// What a form's field shows and sends: the owner's own words once typed, else what the form was given to start from (a queued word being edited). A send that is accepted
// clears the words and keeps the pick. No form fills its field from a pick: an account is added with no name.
import { test } from "node:test";
import assert from "node:assert/strict";
import { afterSend, startingWords } from "./forms.ts";

const plain = { initial: undefined, pick: "repo", field: "words" };

test("the box starts from what the form holds, and what the owner typed (even nothing, once cleared) wins", () => {
  assert.equal(startingWords(plain, undefined), "");
  assert.equal(startingWords({ ...plain, initial: "queued" }, undefined), "queued");
  assert.equal(startingWords({ ...plain, initial: "queued" }, "mine"), "mine");
  assert.equal(startingWords({ ...plain, initial: "queued" }, ""), "");
});

test("after an accepted send the words are cleared and the pick stays, so the next words go where the last went", () => {
  assert.deepEqual(afterSend(plain, { words: "hello", repo: "repository/lantern", path: "C:/x" }), { repo: "repository/lantern" });
  assert.deepEqual(afterSend(plain, { words: "hello" }), {});
  assert.deepEqual(afterSend({ pick: undefined, field: "words" }, { words: "hello" }), {});
});

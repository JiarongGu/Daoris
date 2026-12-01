// The title strip's press, as a caption's: a still click is nothing (so a double click arrives whole), a press that travels past the drag distance with the
// button held becomes the window's drag once, and a release ends it.
import { test } from "node:test";
import assert from "node:assert/strict";
import { captionPress } from "./caption.ts";

test("a press on the strip drags only once it travels past the drag distance, and a release before that is a still click", () => {
  const still = captionPress({ x: 100, y: 10 });
  assert.equal(still({ x: 103, y: 12, buttons: 1 }), "wait");
  assert.equal(still({ x: 103, y: 12, buttons: 0 }), "end");

  const moved = captionPress({ x: 100, y: 10 });
  assert.equal(moved({ x: 101, y: 10, buttons: 1 }), "wait");
  assert.equal(moved({ x: 106, y: 10, buttons: 1 }), "drag");
  assert.equal(moved({ x: 140, y: 30, buttons: 1 }), "end");   // the drag began once; the window's move loop has the pointer now
});

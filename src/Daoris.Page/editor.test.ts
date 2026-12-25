// Words reach the editor in more ways than its keys: a program sets them through the system's accessibility, the page puts them back, an input method makes
// them out of several strokes. Each check runs in a real browser and the application hears of each change once.
import { test } from "node:test";
import assert from "node:assert/strict";
import { frames } from "./src/gallery/frames.ts";
import { buildScene, visit } from "./headless.ts";

const checks = {
  "words filled in from outside replace the hint and reach the application": "filled-empty",
  "words filled in between typing are a step of their own": "filled-between-typing",
  "words filled in over a reference can be taken back": "filled-over-a-reference",
  "what the editor draws itself is not told as a change": "drawn-by-itself",
  "a key reads long words once and joins the keys before it": "typed",
  "an input method is left alone until its words are chosen": "composed",
  "words filled in while an input method is at work are kept, and it goes on": "filled-while-composing",
  "words that cannot be changed stay as they are": "not-to-be-changed",
};

const walked = buildScene("src/gallery/editor.test.tsx").then((site) => visit(site, Object.values(checks).map((id) => ({ id, frame: frames[0]! }))));
for (const [name, id] of Object.entries(checks)) test(name, async () => {
  const { missed, unfinished, ended } = await walked;
  assert.deepEqual([missed.find(({ shot }) => shot.id === id)?.why.split("\n")[0], unfinished.some((shot) => shot.id === id), ended], [undefined, false, undefined]);
});

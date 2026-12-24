import { test } from "node:test";
import assert from "node:assert/strict";
import { buildGallery, visit } from "./headless.ts";
import { frames } from "./src/gallery/frames.ts";
import { checks } from "./src/gallery/interactions.ts";

// The same frames, sizes and checks as a capture, without writing its pictures (`npm run capture` does).
test("navigation, transcript anchors, drafts and scoped settings work in every gallery frame", async t => {
  const ids = [...Object.keys(checks), "approval-replay"];
  const halt = new AbortController();
  const limit = setTimeout(() => halt.abort(new Error("the gallery took more than 120 s")), 120_000);
  const run = await visit(await buildGallery(), ids.flatMap(id => frames.map(frame => ({ id, frame }))), { halt }).finally(() => clearTimeout(limit));
  for (const id of ids) await t.test(id, () => assert.deepEqual([
    ...run.missed.filter(({ shot }) => shot.id === id).map(({ shot, why }) => `${shot.frame.name}: ${why}`),
    ...run.unfinished.filter(shot => shot.id === id).map(shot => `${shot.frame.name}: not finished, ${run.ended}`),
  ], []));
  assert.deepEqual([run.ended, run.left], [undefined, undefined]);
});

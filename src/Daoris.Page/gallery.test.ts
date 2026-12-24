// What the preview promises without a browser: every state can be found and named, a shared link opens what it was copied from, and the sample's work can
// be played from the first words to its result with the presses the window sends.
import { test } from "node:test";
import assert from "node:assert/strict";
import { chapters, states } from "./src/gallery/frames.ts";
import { guide } from "./src/gallery/guide.ts";
import { fit, readView, viewAddress } from "./src/gallery/link.ts";
import { openMarket } from "./src/gallery/market.ts";

const settled = () => new Promise(done => setImmediate(done));

test("every state has one place in the guide, under a name of its own", () => {
  assert.deepEqual(guide.flatMap(group => group.states.map(state => state.id)).sort(), [...states].sort());
  assert.ok(!guide.some(group => group.key === "rest"), "a state without words of its own falls into Others");
});

test("a link opens what it was copied from, and one that makes no sense still opens the preview", () => {
  const view = { state: "market-review", width: 1024, lang: "en", theme: "dark" } as const;
  assert.deepEqual(readView(viewAddress(view)), view);
  assert.deepEqual(readView("?view=&width=12&lang=fr&theme=blue", true), { state: chapters[0], width: 0, lang: "zh-Hans", theme: "dark" });
});

test("a window wider than its room is drawn at its own width and shown smaller", () => {
  assert.deepEqual(fit(1278, { width: 640, height: 400 }), { width: 1280, height: 800, scale: 0.5 });
  assert.deepEqual(fit(0, { width: 640, height: 400 }), { width: 640, height: 400, scale: 1 });
});

test("the market goes from the first words to its result through the window's own presses", async () => {
  const steps: string[] = [];
  const { store, next } = await openMarket(chapters[0]!, step => steps.push(step), paint => paint());
  const task = () => store.read().rows.get("task/12")!;

  await store.tasks.open(0, false);
  await settled();
  assert.equal(store.read().place, "task/12");
  next();
  assert.deepEqual(store.read().rows.get("attention")!.children, ["session/22"]);

  store.actions.edit("session/22", { text: "放到屋檐下，备一顶雨棚。" });
  await store.actions.run("session/22", 1, "send");
  assert.ok([...store.read().rows.values()].every(row => row.section !== "needsYou"));
  await store.actions.run("session/21", 1, "move", {});
  assert.match(store.read().rows.get("session/21")!.who!, /Meadow/);

  next();
  await settled();
  assert.equal(task().task!.result!.verdict!.key, "views.review.fix");
  await store.tasks.change(task());
  assert.match(task().task!.result!.text, /早上 8:00 开始/);
  assert.equal(task().task!.result!.overtaken!.key, "views.result.changed", "the old notice stays, and says it is not the one to send");
  next();
  assert.equal(task().task!.result!.overtaken, undefined);
  assert.equal(task().task!.result!.verdict!.key, "views.review.pass");
  assert.match(task().task!.result!.text, /早上 8:30 开始/);
  assert.deepEqual(steps, chapters.slice(1));
});

test("work asked for in other words is kept as asked and never answered by the sample", async () => {
  const steps: string[] = [];
  const { store } = await openMarket(chapters[0]!, step => steps.push(step), paint => paint());
  store.actions.edit("home", { text: "给春天的种子交换会列一张清单", materials: undefined });
  await store.tasks.open(0, false);
  await settled();
  const { place, rows } = store.read();
  assert.equal(rows.get(place)!.text, "给春天的种子交换会列一张清单");
  assert.equal(rows.get(place)!.task!.result, undefined);
  assert.deepEqual(steps, []);
});

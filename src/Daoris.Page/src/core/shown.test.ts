// What an act just made is shown to the owner: its answer names the row, and the page opens it, brings it into view, marks it for a moment and gives it the focus.
// The row may arrive after the answer, so the page looks again at each change and gives up at a deadline.
import { test } from "node:test";
import assert from "node:assert/strict";
import { reveal, revealMade, type Scene, type Target } from "./shown.ts";

function stage() {
  const said: string[] = [];
  const target: Target = { open: () => said.push("open"), scroll: () => said.push("scroll"), mark: () => said.push("mark"), focus: () => said.push("focus") };
  let present = false, change: (() => void) | undefined, late: (() => void) | undefined, watching = 0, waiting = 0;
  const scene: Scene = {
    find: () => (present ? target : null),
    watch: (look) => { change = look; watching++; return () => { watching--; change = undefined; }; },
    later: (give) => { late = give; waiting++; return () => { waiting--; late = undefined; }; },
  };
  return { said, scene, arrive: () => { present = true; change?.(); }, deadline: () => late?.(), open: () => ({ watching, waiting }) };
}

test("a row already drawn is opened, scrolled to, marked and focused, in that order, and nothing is left watching", () => {
  const s = stage();
  s.arrive();
  reveal("account/1", s.scene);
  assert.deepEqual(s.said, ["open", "scroll", "mark", "focus"]);
  assert.deepEqual(s.open(), { watching: 0, waiting: 0 });
});

test("a row that arrives after the answer is shown when it comes, once, and the deadline is let go", () => {
  const s = stage();
  reveal("account/1", s.scene);
  assert.deepEqual(s.said, []);
  assert.deepEqual(s.open(), { watching: 1, waiting: 1 });
  s.arrive();
  assert.deepEqual(s.said, ["open", "scroll", "mark", "focus"]);
  assert.deepEqual(s.open(), { watching: 0, waiting: 0 });
});

test("a row that never comes is given up at the deadline and nothing is shown", () => {
  const s = stage();
  reveal("account/1", s.scene);
  s.deadline();
  assert.deepEqual(s.said, []);
  assert.deepEqual(s.open(), { watching: 0, waiting: 0 });
});

test("an answer names the row it made, and only an answer that names one shows anything", () => {
  const s = stage();
  s.arrive();
  revealMade({ refusal: undefined, made: undefined }, s.scene);
  assert.deepEqual(s.said, []);
  revealMade({ made: "account/1" }, s.scene);
  assert.deepEqual(s.said, ["open", "scroll", "mark", "focus"]);
});

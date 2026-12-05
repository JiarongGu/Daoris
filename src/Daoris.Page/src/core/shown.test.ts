// What an act just made is shown to the owner: its answer names the row, and the page opens it, brings it into view, marks it and gives it the focus,
// at once where it is drawn, else when it arrives. Brought into view, it is held there while the list settles, and never against the owner's own hand.
import { test } from "node:test";
import assert from "node:assert/strict";
import { hold, reveal, revealMade, type Scene, type Settle, type Target } from "./shown.ts";

function stage() {
  const said: string[] = [];
  const target: Target = { open: () => said.push("open"), scroll: () => said.push("scroll"), mark: () => said.push("mark"), focus: () => said.push("focus") };
  let present = false, change: (() => void) | undefined;
  const scene: Scene = {
    find: () => (present ? target : null),
    watch: (look) => { change = look; return () => { change = undefined; }; },
    later: () => () => {},
    go: (place) => { said.push(`go ${place}`); },
  };
  return { said, scene, arrive: () => { present = true; change?.(); } };
}

test("a row already drawn is shown at once", () => {
  const s = stage();
  s.arrive();
  reveal("account/1", s.scene);
  assert.deepEqual(s.said, ["open", "scroll", "mark", "focus"]);
});

test("a row that arrives after the answer is shown when it comes, once", () => {
  const s = stage();
  reveal("account/1", s.scene);
  assert.deepEqual(s.said, []);
  s.arrive();
  s.arrive();
  assert.deepEqual(s.said, ["open", "scroll", "mark", "focus"]);
});

test("an answer that made a session opens its place, and one that made any other row shows the row", () => {
  const s = stage();
  revealMade({ made: "session/s-1" }, s.scene);
  assert.deepEqual(s.said, ["go session/s-1"]);
  s.said.length = 0;
  s.arrive();
  revealMade({ made: "account/1" }, s.scene);
  assert.deepEqual(s.said, ["open", "scroll", "mark", "focus"]);
});

/// A pane that counts how often the row is brought to its middle.
function pane() {
  let change: (() => void) | undefined, owner: (() => void) | undefined, centred = 0, over: (() => void) | undefined;
  const settle: Settle = {
    centre: () => { centred++; },
    watch: (look) => { change = look; return () => { change = undefined; }; },
    owner: (act) => { owner = act; return () => { owner = undefined; }; },
    later: (stop) => { over = stop; return () => { over = undefined; }; },
  };
  return { settle, centred: () => centred, change: () => change?.(), owner: () => owner?.(), over: () => over?.(), watching: () => change !== undefined || owner !== undefined };
}

test("the shown row is brought back to the middle at each change of the list until its time", () => {
  const p = pane();
  hold(p.settle);
  p.change();
  p.change();
  assert.equal(p.centred(), 3);
  assert.equal(p.watching(), true);
  p.over();
  assert.equal(p.watching(), false);
});

test("a row shown later lets the earlier one go", () => {
  const first = pane(), second = pane();
  hold(first.settle);
  hold(second.settle);
  assert.equal(first.watching(), false);
  assert.equal(second.watching(), true);
});

test("an owner who scrolls, touches or presses a key is not pulled back by the next change", () => {
  const p = pane();
  hold(p.settle);
  p.owner();
  p.change();
  assert.equal(p.centred(), 1);
  assert.equal(p.watching(), false);
});

test("the hold ends at its time", () => {
  const p = pane();
  hold(p.settle);
  p.over();
  assert.equal(p.watching(), false);
});

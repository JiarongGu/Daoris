// What a window that opens again finds of the one before it: the line each conversation was read at, and where the person had been.
import { test } from "node:test";
import assert from "node:assert/strict";
import type { OpenRequest } from "../gen/views.ts";
import { keepLately } from "./lately.ts";
import { Store, type Left } from "./store.ts";

const middle: Left = { row: "session/7/entry/12", entry: "session/7/entry/12", offset: -340, folds: { "session/7/entry/12": true } };

// One desktop: what it keeps for the page, the place the host says was open last, and what each window asked it for.
function desktop(kept = new Map<string, string>()) {
  let last = "home";
  const asked: OpenRequest[] = [];
  const shelf = { getItem: (name: string) => kept.get(name) ?? null, setItem: (name: string, text: string) => { kept.set(name, text); } };
  return { kept, asked, window() {
    const store = new Store(async request => {
      asked.push(request);
      if (request.place !== "workspace") last = request.place;
      return { status: { stream: 1, ready: true, revision: 1, asks: [] }, snapshot: { place: last, seq: 1, rows: [] } };
    }, paint => paint(), assert.fail);
    keepLately(store, shelf);
    return store;
  } };
}

test("a window that opens again asks for the last place down to the line it was read at, and every other one is found as it was left", async () => {
  const { window, asked } = desktop(), first = window();
  await first.resume();
  await first.open({ place: "session/9" });
  first.leave("session/9", { ...middle, row: "session/9/entry/3" });
  await first.open({ place: "session/7" });
  first.leave("session/7", middle);

  const next = window();
  await next.resume();
  assert.deepEqual([asked.at(-1)!.place, asked.at(-1)!.anchor], ["workspace", middle.row]);
  assert.equal(next.read().place, "session/7");
  assert.deepEqual(next.left("session/7"), middle);
  await next.open({ place: "session/9" });
  assert.equal(asked.at(-1)!.anchor, "session/9/entry/3");
});

test("the places the person was at are there to go back to, the latest first", async () => {
  const { window } = desktop(), first = window();
  for (const place of ["session/7", "home", "task/2"]) await first.open({ place });
  assert.deepEqual(window().visited, ["task/2", "home", "session/7"]);
});

test("a conversation read down to its last line opens at its last line", async () => {
  const { window, asked } = desktop(), first = window();
  await first.open({ place: "session/7" });
  first.leave("session/7", middle);
  first.leave("session/7");
  await window().resume();
  assert.equal(asked.at(-1)!.anchor, undefined);
  assert.equal(window().left("session/7"), undefined);
});

test("only the places lately open are kept, so what is on the shelf does not grow with the years", async () => {
  const { window, kept } = desktop(), store = window();
  const visit = async (n: number) => { await store.open({ place: "session/" + n }); store.leave("session/" + n, { ...middle, row: `session/${n}/entry/1` }); };
  for (let n = 1; n <= 40; n++) await visit(n);
  const size = [...kept.values()].join().length;
  for (let n = 41; n <= 80; n++) await visit(n);
  assert.ok([...kept.values()].join().length <= size + 40, "the numbers alone grow longer");
  assert.equal(window().left("session/1"), undefined);
  assert.ok(window().left("session/80"));
});

test("what cannot be read is as if nothing had been kept, and one bad place does not take the others along", async () => {
  const { window, kept } = desktop();
  await window().open({ place: "session/7" });
  const [name] = [...kept.keys()];
  for (const text of ["{", "null", "7", '{"visited":"session/7","places":[3]}']) {
    kept.set(name!, text);
    assert.deepEqual([window().visited, window().left("session/7")], [[], undefined], text);
  }
  kept.set(name!, JSON.stringify({ visited: ["session/7", "session/9"], places: { "session/7": middle, "session/9": { row: 4 } } }));
  assert.deepEqual([window().left("session/7"), window().left("session/9")], [middle, undefined]);
});

test("a shelf that takes nothing costs the memory and not the window", async () => {
  const store = new Store(async request => ({ status: { stream: 1, ready: true, revision: 1, asks: [] }, snapshot: { place: request.place, seq: 1, rows: [] } }), paint => paint(), assert.fail);
  keepLately(store, { getItem: () => null, setItem() { throw new DOMException("full", "QuotaExceededError"); } });
  assert.equal(await store.open({ place: "session/7" }), true);
  store.leave("session/7", middle);
  assert.deepEqual(store.left("session/7"), middle);
});

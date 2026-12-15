import { after, test } from "node:test";
import assert from "node:assert/strict";
import { createElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { createServer } from "vite";
import { Store } from "./src/core/store.ts";
import type { OpenRequest, Row, WindowStatus } from "./src/gen/views.ts";

const vite = await createServer({ server: { middlewareMode: true, hmr: false, watch: null }, root: import.meta.dirname });
after(() => vite.close());
const at = "2026-12-01T04:12:00Z";
function row(id: string, kind: string, values: Partial<Row> = {}): Row {
  return { id, kind, words: { key: "views." + kind }, version: 1, children: [], acts: [], at, since: at, evidence: { seq: 1 }, ...values };
}
const id = "session/7", page = "place/" + id;
const session = row(id, "session", {
  text: "Keep {brief} 原样", latest: "Latest words", section: "active", detail: { key: "views.state.Working" }, folder: "/garden",
  evidence: { seq: 7, request: { session: "7", role: "tender", brief: "Keep {brief} 原样", folder: "/garden", place: { names: [] } },
    resolved: { provider: "orchard", model: "apple" } },
});
const list = row("sessions", "list", { children: [id] });
const status: WindowStatus = { stream: 1, revision: 1, ready: true, asks: [
  { seq: 8, version: 9, kind: "pick", subject: "7", doors: ["basket"], scopes: ["garden"], deadline: at },
] };

async function render(store: Store, language: string) {
  const { Window } = await vite.ssrLoadModule("/src/places/window.tsx");
  const { setLanguage } = await vite.ssrLoadModule("/src/core/translate.ts");
  setLanguage(language);
  return renderToStaticMarkup(createElement(Window, { store })).replace(/<[^>]+>/g, " ");
}

test("the browser frame callback receives no store as its window", async () => {
  const store = new Store(async () => ({ status, snapshot: { place: "home", seq: 1, rows: [] } }),
    function (this: unknown, frame) { assert.equal(this, undefined); frame(); });
  await store.open({ place: "home" });
  assert.equal(store.read().refusal, undefined);
});

for (const lang of ["en", "zh-Hans"]) {
  const zh = lang !== "en";
  test(lang + " Home shows live permissions, then the latest recorded choices and a grouped session", async () => {
    const store = new Store(async () => ({ status, snapshot: { place: "home", seq: 1, rows: [row("sessions", "list")] } }), f => f());
    await store.open({ place: "home" });
    const empty = await render(store, lang);
    assert.match(empty, zh ? /主页.*basket.*暂无会话/s : /Home.*basket.*No sessions/s);
    store.receive({ stream: 1, change: { seq: 2, upsert: [session, { ...list, version: 2 }], remove: [] } });
    store.status({ ...status, revision: 2, asks: [] });
    const home = await render(store, lang);
    assert.doesNotMatch(home, /basket/);
    for (const word of [session.text!, session.latest!, "orchard", "apple", "tender", "/garden",
      zh ? "进行中" : "Active", zh ? "工作中" : "Working"]) assert.ok(home.includes(word), word);
  });

  test(lang + " transcript paints a burst once, replaces it in place and reopens a longer tail across a gap", async () => {
    const calls: OpenRequest[] = [], paints: (() => void)[] = [];
    const stream = row("s", "stream", { text: "D" });
    const earlier = row("e", "earlier", { words: { key: "views.earlier", args: { number: "1" } } });
    const first = row("b", "entry", { text: "Original words", words: { key: "views.entry.brief" } });
    const end = row("p", "entry", { text: "Draft", words: { key: "views.entry.partial" } });
    const turn = row("t", "turn", { words: { key: "views.turn", args: { number: "3" } },
      evidence: { seq: 5, requested: { model: "asked" }, ran: { provider: "orchard", model: "actual" } } });
    const store = new Store(async request => {
      calls.push(request);
      const tail = calls.length === 1 ? [earlier, turn, stream] : [first, turn, end];
      const rows = [list, { ...session, wait: { key: "state.waiting-for-exit" } }, ...tail.toReversed(),
        row(page, "page", { children: tail.map(r => r.id) })];
      return { status, snapshot: { place: id, seq: calls.length === 1 ? 1 : 8, rows } };
    }, f => paints.push(f));
    await store.open({ place: id, tail: 2 });
    const flush = () => paints.splice(0).forEach(f => f());
    flush();
    for (const [i, text] of ["Dr", "Draf", "Drafting"].entries())
      store.receive({ stream: 1, change: { seq: i + 2, upsert: [{ ...stream, text, version: i + 2 }], remove: [] } });
    assert.equal(paints.length, 1);
    flush();
    const writing = await render(store, lang);
    assert.match(writing, zh ? /更早的记录.*正在输入.*Drafting/s : /Earlier.*Writing.*Drafting/s);
    assert.match(writing, zh ? /等待程序退出/ : /Waiting for program exit/);
    assert.match(writing, /asked.*actual/s);
    store.receive({ stream: 1, change: { seq: 5, upsert: [end, row(page, "page", { version: 5, children: ["e", "t", "p"] })],
      remove: [{ id: "s", version: 5 }] } });
    flush();
    const partial = await render(store, lang);
    assert.doesNotMatch(partial, /Drafting/);
    assert.match(partial, zh ? /部分内容.*Draft/s : /Partial.*Draft/s);
    await store.more();
    assert.ok(calls[1]!.tail! > calls[0]!.tail!);
    store.receive({ stream: 1, change: { seq: 10, upsert: [], remove: [] } });
    assert.deepEqual(calls[2], calls[1]);
    flush();
    assert.match(await render(store, lang), /Original words.*actual.*Draft/s);
  });
}

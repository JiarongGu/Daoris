// What one agent asked another, followed from the conversation it began in and from the one that answers (note 169).
import { test } from "node:test";
import assert from "node:assert/strict";
import { createElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { createServer } from "vite";
import type { Row } from "./src/gen/views.ts";
import type { Store as Held } from "./src/core/store.ts";
import { row, taskRow } from "./src/gallery/row.ts";
import { components } from "./vite.config.ts";

const vite = await createServer({ configFile: false, root: import.meta.dirname, esbuild: { jsx: "automatic" }, resolve: components, optimizeDeps: { noDiscovery: true, include: [] },
  server: { middlewareMode: true, hmr: false, ws: false, watch: null } });
const [{ openCompany }, { entriesOf }, { awayOf }, { givenBy, leadTo }, { related }, { Overview }, { Place }, { Speaking }, { say, setLanguage, short, ui }, { worksOf }] = await Promise.all(
  ["gallery/company.ts", "assistant/entries.ts", "assistant/relay.ts", "core/exchange.ts", "core/overview.ts", "organisms/overview.tsx", "assistant/room.tsx", "assistant/speaking.tsx", "core/translate.ts", "assistant/works.ts"]
    .map(path => vite.ssrLoadModule("/src/" + path))).finally(() => vite.close()) as Record<string, any>[] as any;

const company = async (place?: string) => {
  const { store } = await openCompany(place, (paint: () => void) => paint()) as { store: Held };
  await new Promise(resolve => setTimeout(resolve));
  const here = () => store.read().rows.get(place ?? "session/90")!, around = () => ({ rows: store.read().rows, receipts: [], settings: store.read().settings });
  return { store, here, around, told: () => entriesOf(here(), around()), away: () => awayOf(here(), store.read().rows, store.read().settings) };
};
const drawn = (store: Held, element: unknown, props: object) => renderToStaticMarkup(createElement(Speaking, { store }, createElement(element as never, { store, ...props } as never))).replaceAll("&#x27;", "'");
const plain = (html = "") => html.replace(/<[^>]+>/g, " ").replace(/\s+/g, " ");
const beside = (store: Held) => drawn(store, Overview, { visit() {} }).match(/data-rail-section="rail\/parts".*?<\/section>/s)?.[0];
const page = (store: Held, id: string) => drawn(store, Place, { id, kept: { views: new Map(), places: new Map() }, visit() {} });
const cards = ({ entries }: any) => entries.flatMap((entry: any) => entry.kind === "handoff" ? [entry.handoff] : []);

for (const lang of ["en", "zh-Hans"]) test(lang + " whoever asked can be followed without going anywhere: whom, what for, how it stands and what came back", async () => {
  setLanguage(lang);
  const { store, told, away } = await company(), lines = told(), all = cards(lines);
  assert.deepEqual(all.map(({ to, state }: any) => [to.name, state]), [["Orchard", "returned"], ["Moss", "returned"], ["Moss", "returned"], ["archivist", "failed"], ["Fern", "needs-you"], ["reviewer", "offered"]],
    "a companion goes by their name, and one nobody has taken by the role it is for");
  assert.ok(all[1].outcome.includes("**9:30**") && all[3].outcome.includes(ui("views.exchange.late")) && all[5].reason.includes(ui("views.exchange.open")));
  assert.deepEqual(all[4].items.map(({ label }: any) => label), ["活动室现在最多能同时进多少人？"], "what had to be asked for an answer is inside it");
  assert.deepEqual(all[5].acts, [], "there is nobody to go to yet");
  const replies = lines.entries.flatMap((entry: any) => entry.kind === "message" && entry.message.given ? [entry.message] : []);
  assert.deepEqual(replies.map(({ from, given }: any) => [from.name, given.answers]), [["Moss", all[1].id], ["Moss", all[2].id], ["archivist", all[3].id]]);
  assert.doesNotMatch(replies[0].text, /Answer to/);
  assert.deepEqual([replies[2].given.as, replies[2].text], [ui("views.exchange.late"), "去年的签到表放在哪里？"], "the runtime's words for it are the agent's");
  assert.deepEqual(all.map(({ asks }: any) => !!asks), [false, true, true, true, true, true], "a helper has a part of the work, and the others only a question");

  const bar = away()!;
  assert.deepEqual([bar.state, bar.asks], ["needs-you", "exchange/204"], "the one who waits, and not who asked them");
  assert.deepEqual(bar.steps.map(({ id, children }: any) => [id, children.length]), [["exchange/92", 1], ["exchange/205", 0]], "what has its answer is over");
  const column = beside(store)!, words = plain(column);
  assert.ok(words.includes(ui("asked.title")) && words.includes(ui("asked.open", { number: "2" })) && words.includes(ui("parts.lost", { number: "1" })), words);
  for (const each of ["Moss", "Fern", "Reed", ui("views.exchange.open"), short("2026-12-01T12:13:00Z")]) assert.ok(words.includes(each), each);
  assert.doesNotMatch(words, /Answer to|(?:asked|views|exchange|parts)\.\w|undefined/);
  assert.equal(drawn(store, Overview, { visit() {} }).includes('data-rail-section="rail/team"'), false, "whoever was brought in for an answer is not listed again");
  const read = plain(page(store, "session/90"));
  assert.doesNotMatch(read, /Answer to|(?:asked|views\.exchange|exchange)\.\w|undefined/);
  for (const each of lang === "en" ? ["Wren asked Moss", "Answered", "No answer", "asked 1 question, got 2 replies"] : ["Wren 问 Moss", "已答复", "没有答复", "问了 1 件，收到 2 条回复"]) assert.ok(read.includes(each), each);
});

test("a question that waits further down is answered from where it all began, and then nothing waits for the person", async () => {
  setLanguage("en");
  const { store, away, told } = await company();
  assert.match(plain(drawn(store, Overview, { visit() {} })), /活动室今年换了门禁/, "the question itself can be answered here");
  await store.actions.run("session/93", 1, "send", { text: "The new one" });
  const bar = away()!;
  assert.equal(bar.state, "running");
  assert.ok(bar.now.includes("Fern") && bar.now.includes("reviewer"), bar.now);
  assert.deepEqual(cards(told()).map(({ state }: any) => state), ["returned", "returned", "returned", "failed", "waiting", "offered"]);
});

test("either side leads to the line the other one has", async () => {
  setLanguage("en");
  const { store, told, here } = await company(), went: unknown[] = [], visit = (...to: unknown[]) => void went.push(to), lines = told(), { rows } = store.read();
  leadTo(rows, visit, lines.leads.get(cards(lines)[2].id));
  leadTo(rows, visit, "exchange/205");
  assert.deepEqual(went, [["session/91", undefined, { row: "session/91/entry/5" }]], "one that nobody has leads nowhere");
  assert.deepEqual(related(rows, here()).filter(({ how }: any) => how === "asked"), []);

  const there = await company("session/91"), { entries } = there.told();
  assert.deepEqual(cards({ entries }), [], "it was asked and gave nothing away");
  assert.deepEqual(entries.filter((entry: any) => entry.message?.given).map(({ message: { from, given, text } }: any) => [from.name, given.asks, text]),
    [["Wren", true, "开放日页面上写的集合时间还是 9:00 吗？"], ["Wren", true, "英文版页面上的时间也改了吗？"]]);
  const back = related(there.store.read().rows, there.here()).filter(({ how }: any) => how === "asked");
  assert.deepEqual(back.map(({ row, line }: any) => [row.id, line]), [["session/90", "session/90/act/1/3"]], "one line for whoever asked, to what they asked last");
  assert.equal(beside(there.store), undefined);
});

test("what was asked on, and what was asked on the way, stands under what it belongs to", async () => {
  const { store, here } = await company(), { rows } = store.read(), ids = (row: Row) => givenBy(rows, row).map(({ id }) => id);
  assert.deepEqual(ids(here()), ["exchange/94", "exchange/201", "exchange/203", "exchange/92", "exchange/205"]);
  assert.deepEqual([ids(rows.get("exchange/201")!), ids(rows.get("exchange/92")!)], [["exchange/202"], ["exchange/204"]]);
});

test("a colleague gets the specified file and brings back a distinct version with the same name", async () => {
  setLanguage("zh-Hans");
  const { store, told } = await company(), { rows } = store.read(), question = rows.get("exchange/201")!;
  const sent = { name: "通知.md", path: "attachments/old/通知.md", bytes: 31 };
  const returned = { ...sent, path: "results/91/1/通知.md", bytes: 62 };
  const newer = { ...sent, path: "attachments/new/通知.md", revision: 3 };
  const exchange = { ...question.exchange!, sent: [{ ...sent, revision: 1 }, newer], returned: [returned] };
  (rows as Map<string, Row>).set(question.id, { ...question, exchange });
  const items = cards(told())[1].items;
  assert.deepEqual(items.filter((i: any) => i.kind === "file").map((i: any) => [i.id, i.label, i.detail]),
    [[".daoris/" + sent.path, sent.name, "发给对方 · 版本 1"], [".daoris/" + newer.path, newer.name, "发给对方 · 版本 3"],
      [".daoris/" + returned.path, returned.name, "对方交回"]]);
  assert.ok(items.some((i: any) => i.id === "exchange/202"));
  const next = rows.get("exchange/203")!, revised = { ...returned, path: "results/93/8/通知.md" };
  (rows as Map<string, Row>).set(next.id, { ...next, exchange: { ...next.exchange!, returned: [revised] } });
  const lines = told(), outputs = worksOf(rows.get("session/90"), lines, { items: [], turns: [] }, [], rows);
  const receipts = outputs.items.filter((item: any) => item.title === returned.name);
  assert.deepEqual(receipts.map((item: any) => item.place), [returned, revised].map(f => ".daoris/" + f.path));
  assert.equal(new Set(receipts.map((item: any) => item.id)).size, 2);
  assert.equal(outputs.sources.get(receipts[0].id), exchange.reply);
  assert.equal(receipts[0].entry, lines.at.get(exchange.reply));
});

test("a long run of answers keeps what is still out in sight, and parts of the work are counted beside it", async () => {
  setLanguage("en");
  const { store, away } = await company(), { rows } = store.read(), lead = rows.get("session/90")!;
  for (let n = 1; n < 7; n++) (rows as Map<string, Row>).set("exchange/3" + n, { ...rows.get("exchange/202")!, id: "exchange/3" + n, text: "Older " + n, since: `2026-12-01T11:21:0${n}Z`, exchange: { by: lead.id, to: "session/91", help: false } });
  (rows as Map<string, Row>).set("exchanges", { ...rows.get("exchanges")!, children: [1, 2, 3, 4, 5, 6].map(n => "exchange/3" + n).concat(rows.get("exchanges")!.children) });
  (rows as Map<string, Row>).set("task/2", taskRow("2", "Rain page", "2026-12-01T11:40:00Z", { section: "earlier", signal: "ok" }, { answers: lead.id }));
  (rows as Map<string, Row>).set(lead.id, { ...lead, children: ["task/2"] });
  const column = beside(store)!, words = plain(column), shown = plain(column.split(/<ul[^>]*hidden=""/)[0]);
  assert.ok(words.includes(ui("asked.earlier", { number: "6" })) && !shown.includes("Older") && shown.includes("Fern"), shown);
  assert.ok(words.includes(ui("parts.back", { back: "1", total: "1" })) && words.includes(ui("asked.open", { number: "2" })), words);
  assert.ok(away()!.steps.some(({ id }: any) => id === "task/2"), "a part of the work stays until all of it is over");
});

test("a conversation with one companion that asked nobody shows none of it", async () => {
  setLanguage("en");
  const { store, here, told, away } = await company(), rows = store.read().rows as Map<string, Row>;
  for (const id of [...rows.keys()]) if (id.startsWith("exchange")) rows.delete(id);
  rows.set("session/90", { ...here(), sessions: undefined, section: "earlier", signal: "ok", detail: { key: "views.state.Replied" } });
  assert.deepEqual([cards(told()).length, away(), beside(store)], [0, undefined, undefined]);
  assert.ok(say({ key: "views.exchange" }));
  assert.equal(row("session/90", "session").exchange, undefined);
});

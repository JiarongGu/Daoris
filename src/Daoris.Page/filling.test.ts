// How full the agent's window is, told beside its model under a conversation, with or without a box to write in.
import { test } from "node:test";
import assert from "node:assert/strict";
import { createElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { createServer } from "vite";
import { Store } from "./src/core/store.ts";
import { row } from "./src/gallery/row.ts";
import { components } from "./vite.config.ts";
import type { ContextCategory, ContextEntry, ContextReply, Fill, Row } from "./src/gen/views.ts";

const vite = await createServer({ configFile: false, root: import.meta.dirname, esbuild: { jsx: "automatic" }, resolve: components, optimizeDeps: { noDiscovery: true, include: [] },
  server: { middlewareMode: true, hmr: false, ws: false, watch: null } });
const [{ Window }, { setLanguage }, { Speaking }, { compactionOf }, { detailOf, cutsOf }, { fillingOf }, { readingOf }, { ContextGauge }, { pretend }, { connect }, { compact, press }, { entriesOf }] = await Promise.all(["/src/places/window.tsx", "/src/core/translate.ts",
  "/src/assistant/speaking.tsx", "/src/assistant/foot.tsx", "/src/molecules/filling.ts", "/src/core/context.ts", "/src/core/usage.ts", "@daoris/ui/context", "/src/gallery/assistant-host.ts", "/src/core/host.ts", "/src/core/pressing.ts", "/src/assistant/entries.ts"]
  .map(path => vite.ssrLoadModule(path))).finally(() => vite.close()) as Record<string, any>[] as any;

const entry = (n: number, source: string, part: ContextEntry["part"], size: number): ContextEntry => ({ n, source, part, size, sizeSource: "estimate", text: "Entry " + n, words: { key: "views.entry." + source } });
const words = (html: string) => html.replace(/<[^>]*>|&#x27;/g, " ").replace(/\s+/g, " ").trim();
const linesIn = (html: string) => [...html.matchAll(/<li.*?(?=<li|<\/ul>)/gs)].map(([line]) => words(line));
const unused = async () => { throw Error("unused"); }, idle = new Store(unused, paint => paint(), unused);
const count = (name: string, tokens: number, more: Partial<ContextCategory> = {}): ContextCategory => ({ name, tokens, deferred: false, ...more });

test("only the matching run can explain a window and say which effort worked", () => {
  const reply = { window: 200000, windowSource: "listed", cast: { model: "fast", effort: "low" }, expects: { model: "Spring", effort: "high" },
    fill: 0, waiting: [], cuts: [], entries: [], runs: [{ run: 2 }] } as ContextReply;
  const opened = fillingOf({ run: 2 }, reply);
  assert.equal(opened.windowSource, "listed");
  assert.equal(opened.ran, undefined);
  reply.ran = { model: "Summer" };
  reply.windowSource = "measured";
  assert.deepEqual(fillingOf({ run: 2 }, reply).ran, { model: "Summer" });
  const next = fillingOf({ run: 3, live: { window: 200000, model: "Autumn" } }, reply);
  assert.equal(next.ran, undefined);
  assert.equal(next.windowSource, undefined);
});

test("a summary opens to its source ranges without counting them as more tokens", () => {
  const reply: ContextReply = { fill: 12, waiting: [], cuts: [], runs: [], entries: [
    { ...entry(9, "summary", "work", 12), standsFor: [{ first: 3, last: 4 }, { first: 7, last: 7 }] },
  ] };
  const detail = detailOf(fillingOf({}, reply), reply);
  assert.equal(detail.shares[0].tokens, 12);
  assert.match(detail.shares[0].parts[0].text ?? "", /3–4.*7\n\nEntry 9/u);
});

test("an ended conversation still tells its model's own reading, with the maker's count, the estimated parts and what nobody counts kept apart", async () => {
  // One agent took over from another. The one before had nearly filled a window of its own.
  const open = async (now?: Fill) => {
    const run = (n: number, live?: Fill) => row("run/" + n, "run", { evidence: { seq: n, run: n, opening: { run: n, cast: { provider: "Orchard" } }, fill: live && { run: n, session: "7", live } } as never });
    const rows = [row("session/7", "session", { text: "Planting calendar", section: "earlier", signal: "ok", detail: { key: "views.state.Done" }, folder: "D:/work/garden",
      evidence: { seq: 1, resolved: { provider: "Orchard", model: "Summer" }, request: { session: "7", role: "tender", brief: "Plan the beds", lessons: [], place: { names: [] } } } as never }),
      run(1, { model: "Spring", tokens: 180_000, window: 200_000 }), run(2, now), row("turn/1", "turn", { children: ["run/1"] }), row("turn/2", "turn", { children: ["run/2"] }),
      row("sessions", "list", { children: ["session/7"] }), row("place/session/7", "page", { children: ["turn/1", "turn/2"] })];
    const store = new Store(async () => ({ status: { stream: 1, revision: 1, ready: true, asks: [] }, snapshot: { place: "session/7", seq: 1, rows } }), paint => paint(), async () => { throw Error("unused"); });
    await store.open({ place: "session/7" });
    return store;
  };
  const beside = (store: Store) => {
    const html = renderToStaticMarkup(createElement(Window, { store }));
    assert.ok(!html.includes("du-prompt-composer"), "it has ended, so there is no box");
    return html.match(/<button[^>]*class="du-context-gauge".*?<\/button>/s)?.[0] ?? "";
  };
  const live = { model: "Summer", tokens: 50_000, window: 200_000 }, read = await open(live), unread = await open();
  // The store checks this snapshot again on subscribe, before any new facts have arrived.
  for (const store of [read, unread]) {
    const { rows } = store.read();
    assert.strictEqual(readingOf(rows, "session/7"), readingOf(rows, "session/7"));
  }
  const reply: ContextReply = { fill: 39_000, measured: 50_000, limit: 190_000, window: 200_000, compactAt: 152_000, waiting: [], cuts: [],
    entries: [entry(1, "instructions", "setting", 1000), entry(2, "brief", "request", 2000), entry(3, "result", "work", 30_000), entry(4, "result", "work", 6000)],
    runs: [{ run: 2, cast: { provider: "Orchard" }, whole: true, entries: 4, sent: 4, brought: [{ part: "mcp", from: "project", name: "almanac" }] }] };
  for (const [lang, rest, unknown] of [["zh-Hans", "其余", "还没有读数"], ["en", "Everything else", "No reading yet"]]) {
    setLanguage(lang);
    assert.match(beside(read), /Summer.*25%/s);
    assert.ok(beside(unread).includes(unknown!) && !beside(unread).includes("90%"), "the agent before it filled another model's window");
    const panel = renderToStaticMarkup(createElement(Speaking, { store: read }, createElement(ContextGauge, { open: true, name: "Summer", detail: detailOf(fillingOf(readingOf(read.read().rows, "session/7"), reply), reply) })));
    const lines = linesIn(panel), line = (word: string) => lines.find(text => text.includes(word)) ?? "";
    assert.match(line(rest!), /11k 5\.5%/, "the unclassified share uses the full window, to a tenth of a percent");
    assert.match(lines.join("\n"), /\b2 36k 18%/, "both results are one line, the larger one first inside it");
    assert.ok(lines.some(text => /10k 5%/.test(text)) && lines.some(text => /140k 70%/.test(text)), "room for the answer is not room that is left");
    assert.match(lines[lines.indexOf(line("almanac")) - 1]!, /—/, "what nobody counted has no number");
    assert.doesNotMatch(line("almanac"), /\d/);
  }
  const estimate = { ...reply, fill: 40_000, measured: undefined };
  const local = fillingOf(undefined, estimate);
  assert.equal(local.estimated, true);
  const gauge = renderToStaticMarkup(createElement(Speaking, { store: unread },
    createElement(ContextGauge, { open: true, name: "Summer", detail: detailOf(local, estimate) })));
  assert.ok(gauge.includes("Everything else") && gauge.includes("Estimated from the conversation record"));
  assert.ok(!gauge.includes("provider reports"), "a gap between estimates is not a reading from the provider");
  assert.equal(fillingOf(undefined, { ...reply, window: undefined }).limit, undefined, "the input budget is not a model window");
  const changed = fillingOf({ run: 2, live: { model: "New", window: 500_000 } }, reply);
  assert.equal(changed.limit, 500_000);
  assert.equal(changed.reserved, undefined, "the old window cannot supply the new reserve or threshold");
  assert.equal(changed.compactAt, undefined);
  assert.equal(changed.estimated, true);
  assert.equal(changed.total, reply.fill);
});

test("the maker's own parts keep its names and figures, what it loads on demand fills nothing, and Daoris's estimate of the contents is never added to them", () => {
  const long = "Tools of the season almanac and the greenhouse log, every one of them (deferred)";
  const live: Fill = { model: "Summer", tokens: 50_000, window: 200_000,
    categories: [count("System prompt", 4000, { id: "system_prompt" }), count("Tools", 3000), count("Messages", 40_000), count("Tools", 1000), count("Skills", 0), count(long, 120_000, { deferred: true })] };
  const reply: ContextReply = { fill: 39_000, measured: 50_000, limit: 190_000, window: 200_000, waiting: [], cuts: [], runs: [{ run: 2, cast: { provider: "Orchard" }, whole: true, entries: 2, sent: 2 }] as never,
    categories: live.categories, entries: [entry(1, "brief", "request", 3000), { ...entry(2, "result", "work", 30_000), sizeSource: "provider" }, { ...entry(3, "result", "work", 6_000), sizeSource: "provider and estimate" }] };
  const usage = detailOf(fillingOf({ run: 2, live }, reply), reply);
  assert.equal(new Set(usage.shares.map(({ id }: { id: string }) => id)).size, 4, "two parts of one name are two lines, and an empty one is none");
  for (const [lang, rest, later, inside] of [["zh-Hans", "没有归类的部分", "用到才加载", "会话内容"], ["en", "Not sorted by the provider", "Loaded when needed", "What the conversation holds"]] as const) {
    setLanguage(lang);
    const draw = (open: object) => renderToStaticMarkup(createElement(Speaking, { store: idle }, createElement(ContextGauge, { open: true, name: "Summer", ...open })));
    const panel = draw({ usage: detailOf(fillingOf({ run: 2, live }, reply), reply) }), section = (name: string) => panel.match(new RegExp(`<section[^>]*aria-label="${name}.*?</section>`, "s"))?.[0] ?? "";
    const parts = linesIn(panel.slice(0, panel.indexOf("<section"))), told = words(panel);
    assert.match(told, /25%/, "the whole window is what the maker counted, not the parts loaded on demand or the estimate");
    assert.match(parts[0]!, lang === "en" ? /Messages 40k 20%/ : /消息 40k 20%/);
    assert.match(parts[1]!, lang === "en" ? /System prompt 4k 2%/ : /系统提示 4k 2%/);
    assert.match(told, lang === "en" ? /Provider estimates/ : /分项由服务方估算/);
    assert.ok(panel.includes("System prompt") && panel.includes(long), "original category names remain available");
    assert.match(parts.find(line => line.includes(rest)) ?? "", /2k 1%/, "what it counted and put nowhere is told as that");
    assert.ok(!parts.some(line => line.includes(long)) && !panel.match(/class="du-context-usage-bar".*?<\/div>/s)![0].includes(long), "it is not in the window yet");
    assert.match(words(section(later)), /120k/);
    assert.match(words(section(inside)), /39k/);
    for (const name of [later, inside]) assert.doesNotMatch(words(section(name)), /%/, name + " is no share of the window");
    assert.match(words(section(inside)), lang === "en" ? /Entry 1 Local estimate 3k/ : /Entry 1 本地估算 3k/);
    assert.match(words(section(inside)), lang === "en" ? /Entry 2 Provider 30k/ : /Entry 2 服务方 30k/);
    assert.match(words(section(inside)), lang === "en" ? /Entry 3 Mixed 6k/ : /Entry 3 混合 6k/);
  }
});

test("a reading is taken whole from the agent at work: nothing is filled in from the agent before, from before the room was made, or where only a size is known", () => {
  const categories = [count("Messages", 40_000), count("Tools", 8000), count("More tools", 90_000, { deferred: true })];
  const runs = (run: number) => [{ run, cast: { provider: "Orchard" }, whole: true, entries: 1, sent: 1 }] as never;
  const before: ContextReply = { fill: 39_000, measured: 50_000, categories, limit: 190_000, window: 200_000, compactAt: 150_000, waiting: [], cuts: [], runs: runs(2), entries: [entry(1, "result", "work", 39_000)] };
  const told = (filling: any) => [filling?.total, filling?.estimated, filling?.limit, filling?.parts.length, filling?.groups.length];
  assert.deepEqual(told(fillingOf({ run: 2 }, before)), [50_000, false, 200_000, 2, 1], "the line that carried it may be further up than the page reads");
  // The panel keeps the last reply while the next one is on its way.
  assert.deepEqual(told(fillingOf({ run: 3 }, before)), [39_000, true, undefined, 0, 1], "another agent has opened: what the conversation holds is the same, the count and the window are not");
  assert.deepEqual(told(fillingOf({ run: 3, live: { model: "Autumn", window: 200_000 } }, before)), [39_000, true, 200_000, 0, 1], "a window of the same size is no sign of the same reading");
  assert.deepEqual(told(fillingOf({ run: 3 }, before, { stage: "done", state: { key: "views.compact.done" }, before: 39_000, after: 4000, window: 200_000 })), [4000, true, 200_000, 0, 0], "what was compacted is not in there any more");
  assert.deepEqual(told(fillingOf({ run: 3, live: { model: "Autumn", tokens: 9000, window: 200_000 } }, before)), [9000, false, 200_000, 0, 1], "a count without parts does not take the parts of another");
  assert.equal(fillingOf({ run: 2, live: { model: "Summer", window: 200_000, categories } }).total, 48_000, "parts without a total come to at least their sum");
  assert.equal(fillingOf({ run: 2, live: { model: "Summer", tokens: 0, window: 200_000 } }).total, 0, "nothing in it is a reading");
  const sized = fillingOf({ run: 1, live: { model: "Summer", window: 500_000 } });
  for (const lang of ["zh-Hans", "en"]) {
    setLanguage(lang);
    const html = renderToStaticMarkup(createElement(Speaking, { store: idle }, createElement(ContextGauge, { open: true, name: "Summer", usage: detailOf(sized) })));
    assert.match(words(html), /500k/);
    assert.doesNotMatch(words(html), /\d%/, lang + " tells the size and claims no share of it");
  }
});

test("what takes the room can be followed down to every entry, and an estimate says what it leaves out", () => {
  const entries = Array.from({ length: 30 }, (_, at) => ({ ...entry(at + 1, "result", "work", 100 + at), text: `Reading ${at + 1}\nthe rest of reading ${at + 1}` }));
  const cut = { turn: 4, step: { key: "context.cut.summary" }, entries: 9 };
  const reply: ContextReply = { fill: 3435, limit: 190_000, window: 200_000, waiting: [], runs: [], entries, cuts: [{ ...cut, turn: 3, entries: 0, failed: "Nobody answered" }, cut] };
  for (const [lang, more, left, step] of [["zh-Hans", /还有 (\d+) 项/, "没算上", "概括较早的部分"], ["en", /(\d+) more/, "are not in it", "Earlier part summarised"]] as const) {
    setLanguage(lang);
    const draw = (given: ContextReply) => renderToStaticMarkup(createElement(Speaking, { store: idle }, createElement(ContextGauge, { open: true, name: "Summer", detail: detailOf(fillingOf(undefined, given), given) })));
    const html = draw(reply), buttons = [...html.matchAll(/<button.*?<\/button>/gs)].map(([each]) => each);
    const rest = buttons.find(each => more.test(words(each))), shown = buttons.filter(each => /Reading \d+/.test(words(each)));
    assert.ok(rest, "the entries that do not fit at first are one press away");
    assert.equal(shown.length + Number(more.exec(words(rest))![1]), entries.length);
    assert.match(words(shown[0]!), /Reading 30/, "the largest comes first");
    assert.ok(shown.every(each => each.includes('aria-expanded="false"')) && !html.includes("the rest of reading"), "an entry is read once it is opened");
    assert.ok(words(html).includes(left) && !words(draw({ ...reply, measured: 50_000 })).includes(left), "what the program brought along is missing from an estimate alone");
    const [last, failed] = cutsOf(reply);
    assert.ok(last.label.includes(step) && !failed.label.includes(step), "one that failed is not told as done");
    assert.equal(failed.note, "Nobody answered");
  }
});

test("a conversation compacted by hand tells what became of it, can be tried again, keeps its lines and goes on from a smaller context", async t => {
  Object.assign(globalThis, { requestAnimationFrame: (paint: (at: number) => void) => { paint(0); return 0; }, document: { documentElement: { dataset: {} } } });
  const bare = () => { for (const name of ["requestAnimationFrame", "document"]) Reflect.deleteProperty(globalThis, name); };
  const host = pretend(.02), store: Store = await connect(), id = "session/30", seen: Row[] = [];
  t.after(() => { host.dispose(); bare(); });
  setLanguage("en");
  const talk = () => store.read().rows.get(id)!, lines = () => entriesOf(talk(), { rows: store.read().rows }).entries as any[];
  const reading = (row = talk()) => fillingOf(readingOf(store.read().rows, id), undefined, row.compaction);
  const until = (what: string, ready: () => unknown) => new Promise<void>((go, fail) => {
    const late = setTimeout(() => { stop(); fail(new Error("Never happened: " + what)); }, 8000);
    const look = () => { if (ready()) { clearTimeout(late); stop(); go(); } }, stop = store.subscribe(look);
    look();
  });
  store.subscribe(() => { const row = store.read().rows.get(id); if (row?.compaction && row.compaction.stage !== seen.at(-1)?.compaction!.stage) seen.push(row); });
  await until("a place", () => store.read().place);
  await store.open({ place: id });
  const before = lines(), full = reading().total;

  await compact(store, talk());
  await until("a failure", () => talk().compaction?.stage === "failed");
  assert.deepEqual([reading().total, reading().estimated], [full, false], "a summary that failed changes nothing");
  await compact(store, talk());
  await until("room", () => talk().compaction?.stage === "done");
  assert.deepEqual(seen.map(row => row.compaction!.stage), ["running", "failed", "running", "done"]);
  assert.ok(reading().estimated && reading().total < full, "nobody has counted it again, so the old count is gone");
  const asked = await store.context("30");
  assert.deepEqual([asked.fill, asked.measured, asked.entries[0]!.source], [reading().total, undefined, "summary"], "the pane at the side says the same number");
  assert.deepEqual(lines().slice(0, before.length).map(({ id }) => id), before.map(({ id }) => id), "every line is still there to read");
  assert.deepEqual(lines().slice(before.length).map(({ kind, state }) => [kind, state]), [["step", "failed"], ["step", "done"]]);
  assert.equal(lines().at(-1).facts[0].value, asked.entries[0]!.text, "the summary opens under its line");
  await assert.rejects(compact(store, talk()), /Nothing here can be compacted/);
  assert.equal(store.actions.operation(id, "compact"), undefined, "the control has said so, and the box does not say it again");

  await press(store.actions, { row: id, version: talk().version, verb: "send", payload: { text: "温室呢？" } });
  await until("a turn", () => talk().acts.includes("interrupt"));
  await compact(store, talk());
  assert.equal(talk().compaction!.stage, "turn", "a turn at work ends first");
  await until("room after the turn", () => talk().compaction?.stage === "done");
  assert.deepEqual(lines().slice(-2).map(({ kind }) => kind), ["turn", "step"]);
  host.dispose();
  bare();
  for (const [lang, name, said] of [["zh-Hans", "压缩会话", { running: "正在压缩会话", failed: "没能压缩会话", done: "已压缩会话会话内容从约" }],
    ["en", "Compact conversation", { running: "Compacting the conversation", failed: "The conversation could not be compacted", done: "Conversation compactedIts contents went from about" }]] as const) {
    setLanguage(lang);
    for (const row of seen.slice(1, 4)) {
      const stage = row.compaction!.stage as keyof typeof said, open = row.acts.includes("compact");
      const html = renderToStaticMarkup(createElement(Speaking, { store }, createElement(ContextGauge, { open: true, name: "Spring", usage: detailOf(reading(row)), compaction: compactionOf(row), onCompact: open ? () => {} : undefined })));
      const foot = html.slice(html.indexOf("<footer")), button = foot.match(new RegExp("<button[^>]*>(?:(?!</button>).)*" + name, "s"))?.[0] ?? "";
      assert.ok(foot.replace(/<[^>]*>/g, "").includes(said[stage]), lang + " " + stage);
      assert.equal(button.includes("aria-disabled"), stage === "running", "it can be pressed again once it is over");
    }
  }
});

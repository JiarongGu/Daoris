// The page's record as the independent components are given it: through the page's own bridge, store and presses, against a host that works.
import assert from "node:assert/strict";
import { test, type TestContext } from "node:test";
import { createElement } from "react";
import { renderToString } from "react-dom/server";
import { createServer } from "vite";
import { connect } from "./src/core/host.ts";
import { cells, lookOf, whole } from "./src/core/files.ts";
import { address, bring, choose, everyone, folders, hand, siteAt, sites } from "./src/core/opening.ts";
import { readIndex } from "./src/core/outputs.ts";
import type { Store } from "./src/core/store.ts";
import { setLanguage, ui } from "./src/core/translate.ts";
import { readingOf } from "./src/core/usage.ts";
import { activityOf, entriesOf } from "./src/assistant/entries.ts";
import { steady } from "./src/core/kept.ts";
import { permissionOf } from "./src/molecules/card.ts";
import { listOf } from "./src/assistant/list.ts";
import { answer, ask, edit, offersOf, press, talkOf } from "./src/core/pressing.ts";
import { choosingAt } from "./src/core/choosing.ts";
import { storyOf } from "./src/assistant/story.ts";
import { load, resultsOf, textOf, worksOf } from "./src/assistant/works.ts";
import { pretend } from "./src/gallery/assistant-host.ts";
import { openMarket } from "./src/gallery/market.ts";
import { components } from "./vite.config.ts";

const main = "session/31", nothing = { items: [], turns: [] };

async function desk(t: TestContext) {
  setLanguage("en");
  globalThis.requestAnimationFrame = paint => { paint(0); return 0; };
  // A reading of the settings dresses the window.
  Object.assign(globalThis, { document: { documentElement: { dataset: {} } } });
  const host = pretend(.02), store = await connect();
  t.after(async () => {
    await until("a quiet host", () => !store.actions.busy("settings", "read"));
    host.dispose();
    for (const name of ["requestAnimationFrame", "document"]) Reflect.deleteProperty(globalThis, name);
  });
  const row = (id = main) => store.read().rows.get(id)!;
  const until = (what: string, ready: () => unknown) => new Promise<void>((go, fail) => {
    const late = setTimeout(() => { stop(); fail(new Error("Never happened: " + what)); }, 8000);
    const look = () => { if (ready()) { clearTimeout(late); stop(); go(); } }, stop = store.subscribe(look);
    look();
  });
  await until("a place", () => store.read().place);
  const lines = (id = main) => entriesOf(row(id), { rows: store.read().rows, receipts: store.receipts() });
  return { host, store, row, until, lines };
}
const kinds = ({ entries }: ReturnType<typeof entriesOf>) => entries.map(({ kind }) => kind);
const say = (store: Store, text: string, id = main) => press(store.actions, { row: id, version: store.read().rows.get(id)!.version, verb: "send", payload: { text } });

test("the preview opens the context of the selected conversation, including its own tools and window reading", async t => {
  const { store, row } = await desk(t);
  const garden = await store.context(row().evidence.request!.session);
  const greenhouse = await store.context("32");
  assert.ok(garden.entries.some(e => e.text.includes("霜冻记录")));
  assert.ok(garden.entries.some(e => e.text.includes("3 月 24 日")));
  assert.ok(greenhouse.entries.some(e => e.text.includes("浇水安排")));
  assert.ok(!greenhouse.entries.some(e => e.text.includes("霜冻记录")));
  const live = readingOf(store.read().rows, main)?.live;
  assert.ok(live && live.tokens != null && live.tokens > 0);
  assert.equal(live.tokens, garden.measured);
  assert.equal(live.window, garden.window);
  assert.ok(garden.limit! < live.window);
});

test("the conversation and its overview share one index read for the same screen", async t => {
  const { store, row } = await desk(t);
  const query = t.mock.method(store.actions, "query", async () => ({ retryable: false, refusal: { words: { key: "inspect.unavailable" } } }));
  const [talk, side] = await Promise.all([readIndex(store, row(), 1), readIndex(store, row(), 1)]);
  assert.equal(query.mock.callCount(), 1);
  assert.equal(talk.refusal?.words.key, "inspect.unavailable");
  assert.deepEqual(side, talk);
  store.choosePane({ tab: "artifacts" });
  await readIndex(store, row(), 1);
  assert.equal(query.mock.callCount(), 2);
});

test("a preview role suggestion comes back to Settings for the person to edit", async t => {
  const { store, row, until } = await desk(t);
  await store.open({ place: "settings" });
  await store.actions.run("settings", row("settings").version, "start", { role: "builder", text: "Write short release notes" },
    undefined, "independent", { navigate: false });
  const session = store.actions.operation("settings", "start")?.reply?.session;
  assert.ok(session);
  const agent = () => row("session/" + session);
  await until("a draft", () => agent()?.question);
  assert.match(JSON.parse(agent().question!).instructions, /Write short release notes/);
});

test("the preview can refresh an installed plugin without leaving Settings", async t => {
  const { store, row, until } = await desk(t);
  await store.open({ place: "settings" });
  const files = () => row("plugins")?.plugins?.find(item => item.id === "tidy")?.files;
  assert.equal(files(), "changed");
  await store.extensions.refresh("tidy");
  await until("the refreshed plugin", () => files() === "ready");
});

test("the list and a conversation are drawn from the host's rows, and what did not change stays the same object", async t => {
  const { store, row, lines } = await desk(t), { items } = listOf(store);
  assert.deepEqual(items.map(({ id }) => id).toSorted(), ["session/30", "session/31", "session/32", "session/33"]);
  assert.equal(items.find(({ id }) => id === "session/32")!.state, "needs-you");
  const before = lines();
  assert.deepEqual(kinds(before), ["message", "work", "message", "turn"]);
  await edit(store, row(), "rename", "Spring dates");
  assert.equal(listOf(store).items.find(({ id }) => id === main)!.title, "Spring dates");
  assert.equal(steady(before.entries, lines().entries), before.entries);
  await store.open({ place: "session/32" });
  assert.equal(entriesOf(row("session/32"), { rows: store.read().rows }).entries.filter(({ kind }) => kind === "question").length, 1);
});

test("a helper is told by the card of what it was given, from its start to what came back", async t => {
  const { store, row, until, lines } = await desk(t), card = () => lines().entries.flatMap(entry => entry.kind === "handoff" ? [entry.handoff] : []).at(-1);
  await say(store, "bring in a helper");
  await until("a helper at work", () => card()?.state === "working");
  assert.ok(lines().leads.get(card()!.id)?.startsWith("exchange/"));
  await until("the helper back", () => card()?.state === "returned" && row().section === "earlier");
  assert.equal(card()!.outcome, "温室记录和日历一致。");
});

test("a message streams into the line it ends as, asks before it publishes, and what came of it can be read", async t => {
  const { store, row, until, lines } = await desk(t), streamed = new Set<string>();
  t.after(store.subscribe(() => { for (const entry of lines().entries) if (entry.kind === "message" && entry.message.state === "streaming") streamed.add(entry.id); }));
  assert.equal(talkOf(store, row())?.hint, ui("message"));
  store.actions.edit(main, { text: "publish it" });
  talkOf(store, row())!.send();
  await until("the turn", () => row().signal === "live");
  assert.equal(talkOf(store, row())?.hint, ui("composer.running"));
  // The change can be here before the reply that lets go of the draft.
  await until("the reply", () => store.actions.unsent(main) === undefined);
  assert.equal(activityOf(row(), store.read().rows)!.state, "running");
  await until("a card", () => store.read().status!.asks.length);
  const [card] = store.read().status!.asks;
  assert.deepEqual(permissionOf(card!).choices!.map(({ effect }) => effect), ["allow", "refuse", "allow"]);
  assert.equal(talkOf(store, row()), undefined);
  await answer(store, card!, 0);
  await until("the end", () => row().signal === "ok");
  assert.equal(talkOf(store, row())?.hint, ui("message"));
  const { entries, at } = lines(), after = lines();
  assert.equal(entries.filter(entry => entry.kind === "permission" && entry.permission.state === "allowed").length, 1);
  const denied = { ...store.receipts().find(receipt => receipt.card.seq === card!.seq)!, state: "refused" as const, outcome: { key: "views.denied" } };
  const line = entriesOf(row(), { rows: store.read().rows, receipts: [denied] }).entries.find(entry => entry.kind === "permission");
  assert.ok(line?.kind === "permission");
  assert.equal(line.permission.state, "refused", "the person's yes cannot override a later refusal");
  assert.equal(line.permission.answer?.label, entries.find(entry => entry.kind === "permission")!.permission.answer?.label);
  assert.equal(line.permission.outcome, "Request refused.");
  const explained = { ...denied, outcome: { key: "views.declarationChanged" } };
  const same = entriesOf(row(), { rows: store.read().rows, receipts: [explained] }).entries.find(entry => entry.kind === "permission");
  assert.equal(same?.permission.state, "refused", "the host decides, independently of the wording");
  assert.ok(streamed.size && [...streamed].every(id => entries.some(entry => entry.id === id && entry.kind === "message" && entry.message.state === "done")));
  const works = worksOf(row(), after, nothing, (await readIndex(store, row(), 1)).artifacts), report = works.items.find(({ kind }) => kind === "report")!;
  assert.ok(works.items.some(({ place }) => place === "garden/calendar.md"));
  assert.equal(at.get(works.sources.get(report.id)!), report.entry);
  assert.match(textOf((await load(store, row(), works, report, { part: "whole" }, () => ({ type: "changes", files: [] })))!)!, /已发布/);
});

test("a message sent meanwhile waits outside the lines, and another agent goes on under its own name", async t => {
  const { store, row, until, lines } = await desk(t);
  await say(store, "温室");
  await until("the turn", () => row().signal === "live");
  await say(store, "温室 again");
  assert.equal(row().queue!.length, 1);
  assert.ok(!lines().entries.some(entry => entry.kind === "message" && entry.message.text === "温室 again"));
  await until("both turns", () => row().signal === "ok" && !row().queue);
  assert.ok(lines().entries.some(entry => entry.kind === "message" && entry.message.text === "温室 again"));
  const previous = readingOf(store.read().rows, main)!.live!.window;
  // The offer opens the list a model is picked from. Without a pick the next in order is asked.
  offersOf(store, row()).find(({ verb }) => verb === "move")!.run();
  assert.equal(choosingAt(store), main);
  await ask(store, row(), "move");
  await until("the handover", () => row().who?.startsWith("Meadow") && row().signal === "ok");
  const current = readingOf(store.read().rows, main)!.live!.window;
  assert.equal(current, (await store.context(row().evidence.request!.session)).window);
  assert.notEqual(current, previous);
  const [handoff, next] = lines().entries.slice(-2);
  assert.ok(handoff?.kind === "handoff" && handoff.handoff.state === "accepted" && handoff.handoff.to.name === "Meadow");
  assert.ok(next?.kind === "message" && next.message.from.name === "Meadow");
});

test("a refusal is told in the host's words and the draft stays", async t => {
  const { store, row } = await desk(t);
  store.actions.edit(main, { text: "keep me" });
  await assert.rejects(press(store.actions, { row: main, version: row().version, verb: "resume" }), Error);
  assert.equal(store.actions.unsent(main), "keep me");
});

test("the page stays readable while the host starts again, and goes on from its new stream", async t => {
  const { host, store, until, lines } = await desk(t), count = lines().entries.length;
  host.restart();
  assert.equal(lines().entries.length, count);
  await until("the new stream", () => store.read().status!.stream === 2 && store.read().status!.ready && !store.read().refusal);
  await say(store, "温室");
  await until("a line on it", () => lines().entries.length > count);
});

const home = (store: Store) => store.read().rows.get("place/home")!.version;
const tasks = (store: Store) => listOf(store).items.filter(({ id }) => id.startsWith("task/"));

test("work for the team begins with words and a file alone, and the person goes along to its result", async t => {
  const { store, row, until } = await desk(t), { actions } = store;
  await store.open({ place: "home" });
  actions.edit("home", { text: "为周六的读书会写一份邀请", materials: [{ name: "名单.txt", text: "林\n陈" }] });
  await hand(store, home(store), false);
  await until("the request", () => store.read().place.startsWith("task/"));
  const { place } = store.read();
  assert.equal(actions.unsent("home"), undefined);
  assert.deepEqual(tasks(store).map(({ id }) => id), [place]);
  await until("the result", () => row(place).signal === "ok");
  const story = storyOf(row(place), store.read().rows), works = resultsOf(row(place), story, store.read().rows, nothing);
  assert.deepEqual(kinds(story), ["message", "step", "message", "review"]);
  const words = works.items.find(item => item.kind === "report")!;
  assert.match(textOf(words)!, /读书会[^]*名单\.txt/);
  const file = works.items.find(item => item.place === "materials.csv");
  assert.ok(file);
  assert.equal(file.entry, words.entry);
  const table = await whole(actions, row(place), { mode: "file", path: file.place! });
  assert.equal(lookOf(file.place!), "table");
  const [head, first] = cells(table.text!, file.place!);
  assert.deepEqual(head, ["name", "bytes"]);
  assert.equal(first?.[0], "名单.txt");
  const saved = await whole(actions, row(place), { mode: "save", path: file.place! });
  assert.equal(saved.bytes?.size, file.size);
  assert.match((await saved.bytes?.text())!, /名单\.txt/);
});

test("one agent talks with no folder at all, and what it is given then belongs to no project", async t => {
  const { store, row, until } = await desk(t), { actions } = store;
  await store.open({ place: "home" });
  await until("the roles", () => store.read().settings);
  address(store, "reviewer");
  assert.equal(siteAt(store).kind, "project", "it begins where the person was last at work");
  choose(store, { kind: "none" });
  address(store, "writer");
  address(store, "reviewer");
  assert.equal(siteAt(store).kind, "none", "the person said there is none, so nothing is filled in again");
  actions.edit("home", { text: "这句话怎么说更客气？" });
  await hand(store, home(store), true);
  await until("the conversation", () => store.read().place.startsWith("session/"));
  const talk = row(store.read().place);
  assert.deepEqual([talk.groups!.repository, talk.evidence.request!.place.repository], [undefined, undefined]);
  assert.ok(!folders(store.read().rows).includes(talk.evidence.request!.folder), "its own folder is not offered to other work");
});

test("the team and one agent get the same folder, and one that is not there changes nothing", async t => {
  const { store, row, until } = await desk(t), { actions } = store;
  await store.open({ place: "home" });
  await bring(store, "/work/club");
  await bring(store, "/work/missing");
  assert.deepEqual([siteAt(store), actions.operation("home", "folder")!.reply!.refusal!.words.key], [{ kind: "folder", folder: "/work/club" }, "views.badFolder"]);
  address(store, "reviewer");
  everyone(store);
  assert.deepEqual(siteAt(store), { kind: "folder", folder: "/work/club" }, "the person chose it, so it stays through a change of hands");
  actions.edit("home", { text: "整理报名表" });
  await hand(store, home(store), false);
  await until("the request", () => store.read().place.startsWith("task/"));
  const { task } = row(store.read().place);
  assert.deepEqual([task!.repository, task!.folder], ["", "/work/club"]);
});

test("one agent that is named starts in a project, under the heading it was begun from", async t => {
  const { store, row, until } = await desk(t), { actions } = store;
  await store.open({ place: "home" });
  await until("the roles", () => store.read().settings);
  actions.edit("home", { direct: true, role: "reviewer", text: "比较这几份报价", group: "周末" });
  choose(store, sites(store).find(({ kind }) => kind === "project")!);
  assert.equal(actions.draft("home").repository, "garden");
  await hand(store, home(store), true);
  await until("the conversation", () => store.read().place.startsWith("session/"));
  const { place } = store.read(), { request, resolved } = row(place).evidence;
  assert.deepEqual([request!.role, request!.folder, resolved!.provider], ["reviewer", "/work/garden", "Meadow"]);
  await until("the heading", () => row(place).navigation!.group === "周末");
  assert.deepEqual([actions.unsent("home"), actions.draft("home").group, actions.draft("home").folder], [undefined, undefined, "/work/garden"]);
});

test("words at the start outlive a look elsewhere and a host that goes away, and are sent once", async t => {
  const { host, store, until } = await desk(t), { actions } = store;
  await store.open({ place: "home" });
  actions.edit("home", { text: "整理会议记录" });
  await store.open({ place: main });
  assert.equal(actions.unsent("home"), "整理会议记录");
  await store.open({ place: "home" });
  const sent = hand(store, home(store), false);
  host.restart();
  await sent;
  const { request, reply } = actions.operation("home", "open")!;
  assert.ok(reply!.refusal && reply!.retryable);
  await hand(store, home(store), false);
  actions.edit("home", { text: "整理会议记录 下一件事" });
  await until("the new stream", () => store.read().status!.stream === 2 && store.read().status!.ready && !store.read().refusal);
  await actions.retry(request.operationId);
  await until("the request", () => store.read().place.startsWith("task/"));
  assert.deepEqual([tasks(store).length, actions.unsent("home")], [1, "下一件事"]);
  // Someone who has gone elsewhere is not taken away from there.
  await store.open({ place: "home" });
  const next = hand(store, home(store), false);
  await store.open({ place: main });
  await next;
  await until("the second request", () => tasks(store).length === 2);
  assert.equal(store.read().place, main);
});

test("a request is told from its words to its result, with who took each part", async () => {
  setLanguage("en");
  const { store } = await openMarket("market-result", undefined, paint => paint()), { rows, place } = store.read(), story = storyOf(rows.get(place)!, rows);
  assert.equal(story.entries[0]!.kind, "message");
  assert.ok(story.entries.some(({ kind }) => kind === "handoff"));
  for (const target of story.leads.values()) assert.ok(rows.has(target), target);
  const works = resultsOf(rows.get(place)!, story, rows, nothing);
  const drafts = works.items.filter(item => item.series === place);
  assert.deepEqual(drafts.map(item => item.version), [1, 2]);
  assert.match(textOf(drafts[0]!)!, /早上 8:00 开始/);
  assert.equal(textOf(drafts[1]!), rows.get(place)!.task!.result!.text);
  for (const draft of drafts) {
    const source = works.sources.get(draft.id);
    assert.ok(source && draft.entry && story.at.get(source) === draft.entry);
    assert.equal(rows.get(source)?.text, textOf(draft));
  }
});

test("every sample is drawn by the components, from their source and with the page's own React", async t => {
  const page = import.meta.dirname.replaceAll("\\", "/"), ui = page + "/../../packages/ui/src/";
  const server = await createServer({ configFile: false, root: page + "/src", logLevel: "error", esbuild: { jsx: "automatic" }, optimizeDeps: { noDiscovery: true, include: [] },
    resolve: components, server: { middlewareMode: true, hmr: false, ws: false, watch: null } });
  t.after(() => server.close());
  const load = (path: string) => server.ssrLoadModule(path);
  // Opening a source document must not add a delivery to the last reply, or carry it into a different conversation.
  const { OutputsProvider, useOutputs } = await load("/@fs/" + ui + "outputs/provider.tsx");
  const { OutputDesk } = await load("/@fs/" + ui + "outputs/desk/desk.tsx");
  const reference = { id: "input", session: "one", turn: "ask", title: "sheet.xlsx", kind: "file", state: "done" };
  const readIn = (session: string) => renderToString(createElement(OutputsProvider, {
    session, items: [], reference, startView: { reading: "input" },
  }, createElement(() => {
    const { current, items, latest } = useOutputs();
    assert.equal(items.length, 0);
    assert.equal(latest, undefined);
    return current ? createElement(OutputDesk) : "empty";
  })));
  assert.match(readIn("one"), /sheet\.xlsx/);
  assert.equal(readIn("two"), "empty");
  const { ConversationFlow } = await load("/@fs/" + ui + "conversation/flow.tsx");
  const { inlineFilesOf } = await load("/assistant/works.ts");
  const inlineFiles = inlineFilesOf(["east/list.md", "west/list.md", "east/路线.md"], () => {});
  const text = "| Item |\n| --- |\n| `路线.md` |\n| `west/list.md` |\n| `list.md` |\n| [`路线.md`](https://example.org) |";
  const article = renderToString(createElement(ConversationFlow, {
    inlineFiles, entries: [{ id: "a", kind: "message", message: { id: "a", text, from: { id: "one", name: "Oak" } } }],
  }));
  assert.deepEqual([...article.matchAll(/<button[^>]*title="([^"]+\.md)"/g)].map(match => match[1]), ["east/路线.md", "west/list.md"]);
  assert.match(article, /<a href="https:\/\/example.org"/);
  const [{ Window }, { openFixture }, market, clock, { held }, { setLanguage: speak }] = await Promise.all(
    ["/places/window.tsx", "/gallery/rows.ts", "/gallery/market.ts", "/core/clock.ts", "/gallery/row.ts", "/core/translate.ts"].map(load)) as Record<string, any>[];
  const now = (paint: () => void) => paint();
  speak!("en");
  for (const [id, says] of Object.entries({ home: "What would you like done?", empty: "Turn these meeting notes into a one-page summary", "market-start": "What would you like done?", conversation: "Work on the task.", reading: "What to plant", stream: "I found the first frost date in", queued: "Include the late frost.",
    ask: "Publish the autumn planting dates.", denied: "Check the dates first.", "hand-over": "Meadow", history: "Observation 40", "market-question": "is waiting for your answer", "market-result": "早上 8:30 开始" })) {
    clock!.holdClock(held);
    const { store } = id.startsWith("market") ? await market!.openMarket(id, undefined, now) : { store: await openFixture!(id, now) };
    const html = renderToString(createElement(Window, { store }));
    if (id === "conversation" || id === "market-result") assert.ok(html.includes("Find in this conversation"), id);
    if (id === "market-result") {
      const replies = [...html.matchAll(/<section[^>]*aria-label="What this reply handed over"[^>]*>([\s\S]*?)<\/section>/g)];
      assert.equal(replies.length, 2);
      for (const reply of replies) assert.match(reply[1]!, />Result</, "both turns lead to their own notice");
    }
    assert.ok(html.replace(/<!-- -->|<\/?(?:strong|span|mark)[^>]*>/g, "").includes(says) && html.length > 2000, id);
  }
  const { store } = { store: await openFixture!("home", now) };
  store.actions.edit("home", { direct: true, role: "reviewer", folder: "/work/garden", text: "Compare the quotes" });
  const named = renderToString(createElement(Window, { store }));
  for (const says of ["reviewer", "Works in /work/garden"]) assert.ok(named.includes(says), says);
  const fresh = await openFixture!("empty", now);
  fresh.actions.edit("home", { direct: true, role: "reviewer" });
  for (const page of [named, renderToString(createElement(Window, { store: fresh }))]) {
    assert.match(page, /<button(?=[^>]*data-command="check")(?=[^>]*aria-pressed="false")/, "a direct conversation can opt into a separate check");
    assert.match(page, /(?:talk about with reviewer|you and reviewer like to do in)/, "the person chosen stays in the heading while the directory loads");
    assert.ok(!page.includes("Another suggestion"), "the chosen conversation gets the space to itself");
  }
  const { store: stopped } = { store: await openFixture!("stopped", now) }, box = () => renderToString(createElement(Window, { store: stopped }));
  assert.ok(!box().includes("Your words stay here."));
  stopped.actions.edit("session/7", { text: "Half a thought" });
  assert.ok(box().includes("Your words stay here."), "a conversation that takes no more words keeps the box while it holds some");
});

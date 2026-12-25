// The list of conversations: what it is called and kept as on this side, and what the shared component leaves in sight.
import assert from "node:assert/strict";
import { after, test } from "node:test";
import { createElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { createServer } from "vite";
import { listOf, namesOf } from "./src/assistant/list.ts";
import { keepLook } from "./src/core/look.ts";
import { Store } from "./src/core/store.ts";
import { unsentIn } from "./src/core/unsent.ts";
import { row } from "./src/gallery/row.ts";
import { components } from "./vite.config.ts";

test("projects that end in the same word are told apart by the folder above, and one folder spelled twice is one project", () => {
  const named = (...projects: string[]) => projects.map(project => namesOf(projects).get(project));
  assert.deepEqual(named("D:\\work\\garden", "orchard"), ["garden", "orchard"]);
  assert.deepEqual(named("D:\\work\\web", "D:\\old\\web", "E:/tools"), ["work/web", "old/web", "tools"]);
  assert.deepEqual(named("/a/shop/web", "/b/shop/web"), ["a/shop/web", "b/shop/web"]);
  assert.deepEqual(named("D:\\work\\web", "d:/work/web/"), ["web", "web"]);
});

test("a restart keeps how the list was folded, sorted and divided, and shows every state again", () => {
  const shelf = new Map<string, string>(), storage = { getItem: (name: string) => shelf.get(name) ?? null, setItem: (name: string, text: string) => { shelf.set(name, text); } };
  const open = () => { const store = new Store(assert.fail, paint => paint(), assert.fail); keepLook(store, storage); return store; };
  const usual = open().look();
  open().arrange({ folded: { "project/garden": true }, sort: "title", projects: ["garden"], empty: ["Winter"], show: "unread", rooms: [{ workspace: "web", room: "rain" }] });
  assert.deepEqual(open().look(), { folded: { "project/garden": true }, sort: "title", projects: ["garden"], empty: ["Winter"], show: "all", rooms: [{ workspace: "web", room: "rain" }] });
  for (const text of ["{", "null", "7", '{"folded":3,"sort":"x","projects":"garden","empty":[1],"rooms":[{"room":3},"rain"]}']) {
    shelf.set("daoris.list", text);
    assert.deepEqual(open().look(), usual, text);
  }
});

const page = import.meta.dirname.replaceAll("\\", "/"), server = await createServer({ configFile: false, root: page + "/src", logLevel: "error", esbuild: { jsx: "automatic" },
  optimizeDeps: { noDiscovery: true, include: [] }, resolve: components, server: { middlewareMode: true, hmr: false, ws: false, watch: null } });
after(() => server.close());
const { ConversationList, ConversationProvider, plainListView } = await server.ssrLoadModule("/@fs/" + page + "/../../packages/ui/src/conversation/index.ts");

test("a long project is cut short without hiding what waits, runs or is open, and each row says when in the fewest words", () => {
  const now = new Date(2026, 5, 10, 18, 0).getTime(), minute = 60_000;
  const items = Array.from({ length: 12 }, (_, n) => ({ id: String(n + 1), title: "对话" + (n + 1), project: "garden", state: { 9: "needs-you", 10: "running" }[n + 1] ?? "done", at: now - (n + 1) * 5 * minute }));
  const draw = (props: object) => renderToStaticMarkup(createElement(ConversationProvider, { now, locale: "zh-CN" },
    createElement(ConversationList, { items, onOpen() {}, onArchive() {}, view: { ...plainListView, groupBy: "project" }, ...props })));
  const rows = (html: string) => [...html.matchAll(/data-row="([^"]+)"/g)].map(match => match[1]);
  const html = draw({ current: "12" }), line = (id: string) => html.slice(html.indexOf(`data-row="${id}"`), html.indexOf("</li>", html.indexOf(`data-row="${id}"`)));
  assert.deepEqual(rows(html), ["1", "2", "3", "4", "5", "6", "9", "10", "12"]);
  assert.match(html, /data-heading="project\/garden"[^>]*aria-expanded="true"|aria-expanded="true"[^>]*data-heading="project\/garden"/);
  assert.deepEqual(rows(draw({ view: { ...plainListView, groupBy: "none" } })).length, 12, "only a project is cut this short");
  assert.match(line("1"), />5 分</);
  assert.ok(line("1").includes("归档") && !line("9").includes("归档") && !line("10").includes("归档"), "one press never puts away what is under way or waits");
  const yesterday = draw({ items: [{ id: "a", title: "昨天的", state: "done", at: new Date(2026, 5, 9, 16, 20).getTime() }], view: plainListView });
  assert.match(yesterday, /昨天.*>16:20</s);
});

test("a conversation with words not sent yet stays in sight in a long project and in one nobody has touched for weeks", () => {
  const now = new Date(2026, 5, 30, 18, 0).getTime(), items = Array.from({ length: 12 }, (_, n) => ({ id: String(n + 1), title: "对话" + (n + 1), project: "garden", state: "done", at: now - 20 * 86_400_000 - n, draft: n === 10, draftText: "还没说完" }));
  const html = renderToStaticMarkup(createElement(ConversationProvider, { now, locale: "zh-CN" }, createElement(ConversationList, { items, onOpen() {}, view: { ...plainListView, groupBy: "project" }, projects: [{ id: "garden", title: "garden" }, { id: "club", title: "club" }] })));
  assert.match(html, /data-row="11"/);
});

test("words left in any page of a piece of work mark its line in the list, and are found from there", async () => {
  const listed = row("sessions", "list", { children: ["task/1", "session/7"], groupBy: "attention" });
  const rows = [listed, row("task/1", "task", { text: "Lake day", children: ["task/2"], sessions: ["session/3"], task: {} as never }), row("task/2", "task", { text: "Tide table", sessions: ["session/3"], task: {} as never }),
    row("session/3", "session", { text: "Tide table", within: "task/2" }), row("session/7", "session", { text: "Boats" })];
  const store = new Store(async ({ place }) => ({ status: { stream: "window", ready: true, revision: 1, asks: [] }, snapshot: { place, seq: 1, rows } }), paint => paint(), async () => ({ retryable: false }));
  await store.open({ place: "home" });
  const marks = () => Object.fromEntries(listOf(store).items.map(({ id, draftText }) => [id, draftText])), { actions } = store;
  assert.deepEqual(marks(), { "task/1": undefined, "session/7": undefined });
  actions.edit("session/3", { text: "北岸还是南岸" });
  assert.deepEqual(marks(), { "task/1": "北岸还是南岸", "session/7": undefined });
  assert.deepEqual(unsentIn(store, "task/1"), [{ key: "session/3", place: "session/3", text: "北岸还是南岸" }]);
  await store.open({ place: "session/3" });
  assert.equal(marks()["task/1"], undefined, "the words on screen need no mark");
  // Read from another place a task comes without its parts, and a part still says what it answers to.
  rows[1] = { ...rows[1]!, children: [] };
  rows[2] = { ...rows[2]!, answers: "task/1" };
  await store.open({ place: "home" });
  actions.edit("session/3");
  actions.edit("task/2", { text: "先问北岸" });
  assert.equal(marks()["task/1"], "先问北岸");
  actions.edit("task/2");
  // The box of a new direction opens on the words as they were. Only what the person changed there is theirs.
  actions.edit("branch/session/7", { from: { entry: 3 }, text: "数一数船", initial: "数一数船" });
  assert.equal(marks()["session/7"], undefined);
  actions.edit("branch/session/7", { text: "数一数帆船" });
  assert.equal(marks()["session/7"], "数一数帆船");
  actions.edit("branch/session/7");
  actions.edit("act/session/7", { kind: "split", parts: [{ title: "", brief: "", role: "guide" }, { title: "", brief: "问问码头", role: "guide" }] });
  assert.deepEqual([marks()["session/7"], unsentIn(store, "session/7").map(({ form }) => form)], ["问问码头", ["split"]]);
});

// The list as the page draws it, by project, on one afternoon.
const now = new Date(2026, 5, 10, 18, 0).getTime(), day = 86_400_000, projects = ["garden", "orchard", "club"].map(id => ({ id, title: id }));
const draw = (items: object[], { view, ...props }: { view?: object } & Record<string, unknown> = {}) => renderToStaticMarkup(createElement(ConversationProvider, { now, locale: "zh-CN" },
  createElement(ConversationList, { items, projects, onOpen() {}, onViewChange() {}, ...props, view: { ...plainListView, groupBy: "project", ...view } })));
const glances = (html: string) => [...html.matchAll(/<button[^>]*data-glance="([^"]*)"([^>]*)>(.*?)<\/button>/g)].map(([, show, more, inside]) => [show, inside!.replace(/<[^>]+>/g, ""), /aria-pressed="true"/.test(more!)]);

test("what waits, goes on or was not read anywhere in a long list is counted above it, one press from being all it shows", () => {
  const items = [{ id: "1", title: "一", project: "garden", state: "running", at: now }, { id: "2", title: "二", project: "orchard", state: "waiting", at: now - day }, { id: "3", title: "三", project: "club", state: "needs-you", at: now },
    { id: "4", title: "四", project: "club", state: "done", unread: 1, at: now }, { id: "5", title: "五", project: "club", state: "running", archived: true, at: now }];
  assert.deepEqual(glances(draw(items)), [], "in a list one look takes in, the marks beside the titles say it");
  const rest = Array.from({ length: 8 }, (_, n) => ({ id: "r" + n, title: "旧的", project: "garden", state: "done", at: now - 3 * day }));
  items.push(...rest as never[]);
  assert.deepEqual(glances(draw(items)), [["needs-you", "1等你", false], ["active", "2在做", false], ["unread", "1未读", false]]);
  const narrowed = draw(items, { view: { show: "active" } });
  assert.deepEqual(glances(narrowed).filter(([, , on]) => on), [["active", "2在做", true]]);
  assert.doesNotMatch(narrowed, /du-conversation-list-strip/, "the condition is said once");
  assert.match(draw(items, { view: { show: "archived" } }), /du-conversation-list-strip/, "one that has no count keeps its tag");
  assert.deepEqual(glances(draw(items, { view: { groupBy: "time" } })).map(([show]) => show), ["unread"], "by time, what waits and what goes on already stand first");
  assert.deepEqual(glances(draw([items[0]!, ...rest], { current: "1" })), [], "the open one is nothing to go back to");
  assert.deepEqual(glances(draw([items[3]!, ...rest], { view: { show: "active" } })).map(([show]) => show), ["active", "unread"], "the one in force can be let go when nothing fits it any more");
});

test("a project nobody touched for two weeks starts folded, unless something in it still has something to say", () => {
  const open = (html: string) => [...html.matchAll(/<button[^>]*data-heading="project\/([^"]*)"[^>]*>/g)].filter(([tag]) => tag.includes('aria-expanded="true"')).map(match => match[1]);
  const old = { id: "1", title: "旧的", project: "garden", state: "done", at: now - 20 * day }, fresh = { id: "2", title: "新的", project: "orchard", state: "done", at: now - 3 * day };
  assert.deepEqual(open(draw([old, fresh])), ["orchard"]);
  for (const more of [{ unread: 1 }, { state: "running" }, { state: "needs-you" }, { at: undefined }]) assert.deepEqual(open(draw([{ ...old, ...more }, fresh])).sort(), ["garden", "orchard"], JSON.stringify(more));
  assert.deepEqual(open(draw([old, fresh], { current: "1" })).sort(), ["garden", "orchard"]);
  assert.deepEqual(open(draw([old, fresh], { view: { show: "finished" } })).sort(), ["garden", "orchard"], "what was asked for is in sight");
  assert.deepEqual(open(draw([old, fresh], { folded: { "project/garden": false } })).sort(), ["garden", "orchard"], "opened by hand it stays open");
  const rooms = [...projects, { id: "g/r", title: "雨天场", within: "garden" }];
  assert.deepEqual(open(draw([old, { ...fresh, project: "g/r" }], { projects: rooms })), ["garden", "g/r"], "work in a room keeps its project open");
  assert.deepEqual(open(draw([{ ...old, project: "g/r" }], { projects: rooms, current: "1" })), ["garden", "g/r"]);
});

test("a row that works says so with its mark alone, and one that asks says what it asks", async () => {
  const talk = (id: string, more: object) => row("session/" + id, "session", { text: id, navigation: { position: 1, seen: 1, pinned: false, archived: false, muted: false, unread: false }, ...more });
  const rows = [talk("1", { signal: "live", detail: { key: "views.state.Acting" } }), talk("2", { signal: "you", question: "要不要把**旧截图**一起删掉？", detail: { key: "views.state.WaitingOnPerson" } }),
    talk("3", { signal: "you", detail: { key: "views.state.WaitingOnPerson" } }), talk("4", { signal: "rest", detail: { key: "views.state.WaitingOnTeam" } })];
  const store = new Store(async request => ({ status: { stream: 1, revision: 1, ready: true, asks: [], receipts: [], places: [] }, snapshot: { place: request.place, seq: 1,
    rows: [row("place/home", "page"), row("sessions", "list", { children: rows.map(({ id }) => id), groupBy: "repository" }), row("attention", "list", { children: ["session/2", "session/3"] }), ...rows] } }) as never, paint => paint(), assert.fail);
  await store.open({ place: "home" });
  const { items } = listOf(store), said = Object.fromEntries(items.map(({ id, now }) => [id.slice(8), now]));
  assert.equal(said[1], undefined);
  assert.equal(said[2], "要不要把**旧截图**一起删掉？");
  assert.ok(said[3] && said[4] && said[3] !== said[4], "what a mark cannot tell is still told");
  assert.match(draw(items, { preview: "active" }), /title="1\n进行中"/, "the state is still told under the pointer");
  assert.match(draw(items, { preview: "active" }), /<small data-state="needs-you"><span>要不要把旧截图一起删掉？<\/span>/, "in plain words");
});

// What the list says, line by line: a place by its name, a conversation by its title and the line under it.
const text = (html: string) => html.replace(/<svg[^>]*aria-label="([^"]*)"[^>]*>/g, "[$1]").replace(/<[^>]+>/g, "");
const placesIn = (html: string) => [...html.matchAll(/<button[^>]*data-heading="([^"]*)"[^>]*>(.*?)<\/button>/gs)].map(([, id, inside]) => [id, text(inside!)]);
const under = (html: string, id: string) => { const from = html.indexOf(`data-row="${id}"`), line = html.slice(from, html.indexOf("</li>", from)); return text(/<small[^>]*>(.*?)<\/small>/s.exec(line)?.[1] ?? ""); };
const towns = [{ id: "", title: "助手" }, { id: "s", title: "星光", rooms: true }, { id: "l", title: "湖畔", rooms: true }, { id: "t", title: "tidal-notes", detail: "D:/Work/tidal-notes" }, { id: "s/p", title: "筹备", within: "s", icon: "hash" }, { id: "l/p", title: "筹备", within: "l", icon: "hash" },
  { id: "l/o", title: "筹备旧档", within: "l", icon: "hash", archived: true }];

test("a project or a room is found by its name, with work in it or without, and its line leads there", () => {
  const items = [{ id: "1", title: "集合安排", project: "s/p", state: "running", at: now }, { id: "2", title: "集合安排", project: "l/p", state: "done", at: now - day }, { id: "3", title: "筹备要点", at: now - 2 * day }, { id: "4", title: "场地", project: "s", state: "done", at: now - day }];
  const look = (query: string, more: object = {}) => draw(items, { projects: towns, query, onCreate() {}, ...more });
  const none = look("tidal");
  assert.deepEqual(placesIn(none), [["project/t", "tidal-notes"]]);
  assert.doesNotMatch(none, /没有找到/);
  assert.match(none, /aria-label="在「tidal-notes」里新建对话"/, "work can begin there at once");
  assert.deepEqual(placesIn(look("筹备")), [["project/s/p", "星光 / 筹备1"], ["project/l/p", "湖畔 / 筹备1"]], "each room with its project, the one that moved last first, and none whose line is put away");
  assert.deepEqual(placesIn(look("星光")), [["project/s", "星光2"]], "a project does not bring its rooms along");
  assert.deepEqual(placesIn(look("星光 筹备")).map(([id]) => id), ["project/s/p"]);
  assert.deepEqual(placesIn(look("集合")), []);
  assert.deepEqual(placesIn(draw(items, { projects: undefined, query: "星光" })), [], "a list that was told no projects has none to lead to");
  // Enter opens the line that is marked: a place that is called just that, or that is all there is.
  const first = (html: string) => /<section[^>]*data-(places|found)[^>]*data-enter/.exec(html)?.[1];
  assert.deepEqual([look("tidal"), look("筹备"), look("湖畔 筹备"), look("集合"), look("筹")].map(first), ["places", "places", "places", "found", "found"]);
});

test("a conversation that stands away from its project says where it belongs, and one under it does not", () => {
  const items = [{ id: "1", title: "路线图", project: "s/p", state: "done", at: now }, { id: "2", title: "路线图", project: "l", pinned: true, state: "done", at: now }, { id: "3", title: "周报", project: "t", archived: true, at: now - 40 * day }, { id: "4", title: "周报", archived: true, at: now - 41 * day },
    { id: "5", title: "报税", section: "again", project: "s", state: "needs-you", now: "用哪一年的？", at: now }];
  const more = { projects: towns, sections: [{ id: "again", title: "常回来看" }], preview: "active", folded: { archived: false } }, html = draw(items, more);
  assert.deepEqual(["1", "2", "3", "4", "5"].map(id => under(html, id)), ["", "湖畔", "tidal-notes", "助手", "星光用哪一年的？"]);
  assert.equal(under(draw(items, { ...more, view: { groupBy: "time" } }), "1"), "星光 / 筹备");
  assert.equal(under(draw([{ ...items[0]!, project: undefined }], { projects: undefined, view: { groupBy: "time" } }), "1"), "", "a list without projects says nothing of them");
});

test("what was sent here from elsewhere says first how it stands, and goes on saying where it came from once it is done", () => {
  const sent = (id: string, state: string, now?: string) => ({ id, title: "集合安排", project: "s", state, now, origin: "来自「周末活动」", fixed: true, at: 1 });
  const html = draw([sent("1", "waiting", "联络人在等你回答"), sent("2", "done"), sent("3", "done"), { id: "4", title: "自己的", project: "s", state: "done", at: 1 }], { projects: towns, preview: "active", current: "2" });
  const mark = (id: string) => /du-conversation-row-mark">(.*?)<\/span>/s.exec(html.slice(html.indexOf(`data-row="${id}"`)))![1]!;
  assert.equal(under(html, "1"), "联络人在等你回答来自「周末活动」");
  assert.deepEqual([under(html, "3"), text(mark("3")), text(mark("4"))], ["", "[来自「周末活动」]", ""]);
  assert.match(html, /data-row="3"[^>]*title="集合安排\n星光\n来自「周末活动」"/);
});

// The one line over the list: the word for what comes first, and what can be done with the list as a whole.
const tools = (html: string) => { const line = /<div class="du-conversation-list-top">(.*?)<div class="du-conversation-list-(?:glance|strip|body)/s.exec(html)?.[1] ?? ""; return [text(/<h3>(.*?)<\/h3>/s.exec(line)?.[1] ?? ""), ...[...line.matchAll(/<button[^>]*aria-label="([^"]*)"/g)].map(match => match[1])]; };
const shops = (n: number, from = 1) => Array.from({ length: n }, (_, k) => ({ id: "p" + (k + from), title: "project-" + (k + from) }));

test("a list with nothing in it offers the first project in one line, and no way to find or arrange nothing", () => {
  const more = { onOpenProject() {}, onCreate() {}, showCreateButton: false, onArrange() {}, hits: [] }, none = draw([], { ...more, projects: [{ id: "", title: "助手" }] });
  assert.deepEqual(tools(none), ["项目"]);
  assert.equal(none.match(/新建或打开项目/g)?.length, 1, "said once, by the line that does it");
  assert.doesNotMatch(none, /searchbox|<p[ >]/, "and nothing explains an empty list");
  const talk = [{ id: "1", title: "周末的安排", state: "done", at: now }], first = draw(talk, { ...more, projects: [{ id: "", title: "助手" }] });
  assert.deepEqual(tools(first), ["项目", "整理列表"]);
  assert.ok(first.indexOf("新建或打开项目") < first.indexOf(`data-heading="project/"`), "the first project has its place before there is one");
  assert.deepEqual(tools(draw([], { ...more, projects: shops(1) })), ["项目", "新建或打开项目"], "with a project the line is gone and its button stands beside the word");
  const byTime = draw([], { ...more, view: { groupBy: "time" } });
  assert.deepEqual([tools(byTime), byTime.match(/还没有对话/g)?.length], [[""], 1]);
});

test("the search is a button once there is more than a glance takes in, and the field takes the place of the line", () => {
  const talks = (n: number) => Array.from({ length: n }, (_, k) => ({ id: String(k), title: "对话" + k, project: "p1", state: "done", at: now })), more = { projects: shops(2), onOpenProject() {} };
  assert.deepEqual(tools(draw(talks(3), more)), ["项目", "新建或打开项目", "整理列表"]);
  const full = draw(talks(9), more);
  assert.deepEqual(tools(full), ["项目", "新建或打开项目", "搜索对话和项目", "整理列表"]);
  assert.doesNotMatch(full, /searchbox/);
  assert.ok(tools(draw([], { projects: shops(9) })).includes("搜索对话和项目"), "projects are looked for too");
  const asked = draw(talks(3), { ...more, query: "对话2" });
  assert.match(asked, /role="searchbox"/, "words given from outside are in sight");
  assert.deepEqual(tools(asked), ["", "清空搜索", "整理列表"]);
  assert.doesNotMatch(draw(talks(9), { ...more, search: false }), /搜索/);
  const pinned = draw([{ ...talks(1)[0]!, pinned: true }, ...talks(9).slice(1)], more), projects = pinned.slice(pinned.indexOf("du-conversation-list-label"));
  assert.deepEqual(tools(pinned), ["对话", "搜索对话和项目", "整理列表"]);
  assert.match(projects, /^[^>]*><span>项目<\/span><button[^>]*aria-label="新建或打开项目"/, "what stands over the projects goes with the projects");
});

test("projects at rest wait behind one line once there are many, and never one that has something to say or is about to be worked in", () => {
  const old = (n: number, more: object = {}) => ({ id: "t" + n, title: "旧的" + n, project: "p" + n, state: "done", at: now - (20 + n) * day, ...more });
  const shown = (html: string) => placesIn(html).map(([id]) => Number(id!.slice("project/p".length))), items = shops(12).map((_, k) => old(k + 1));
  const html = draw(items, { projects: shops(14) });
  assert.deepEqual(shown(html), [1, 2, 3, 4, 5, 6, 7, 8]);
  assert.match(html, />还有 6 个项目<\/span><\/button>/);
  assert.deepEqual(shown(draw(items.with(10, old(11, { state: "needs-you" })), { projects: shops(14) })).toSorted((a, b) => a - b), [1, 2, 3, 4, 5, 6, 7, 8, 11]);
  assert.deepEqual(shown(draw(items, { projects: shops(14), current: "t12" })).at(-1), 12);
  assert.deepEqual(shown(draw(items, { projects: shops(14), folded: { "project/p10": false } })).at(-1), 10);
  assert.deepEqual(shown(draw(items, { projects: shops(14).with(13, { ...shops(1, 14)[0]!, kept: true } as never) })).at(-1), 14);
  assert.equal(shown(draw(items.slice(0, 9), { projects: shops(9) })).length, 9, "one more line would take the room of the one it hides");
});

test("with several projects under way each shows what moved lately, and one or two keep their room", () => {
  const talks = (project: string, days: number[]) => days.map((ago, n) => ({ id: project + "/" + n, title: "对话", project, state: "done", at: now - ago * day - n * 60_000 })), week = [2, 3, 4, 5, 6, 7, 8, 9];
  const count = (html: string, project: string) => [...html.matchAll(/data-row="([^"]*)\//g)].filter(([, id]) => id === project).length;
  const several = [...talks("p1", [0, 0, 0, 0, 1, 1, 1, 1]), ...talks("p2", [0, 0, 0, 0, 5, 6, 7]), ...talks("p3", week), ...talks("p4", week)], html = draw(several, { projects: shops(4) });
  assert.deepEqual(["p1", "p2", "p3", "p4"].map(id => count(html, id)), [6, 4, 3, 3]);
  assert.equal(count(draw(several, { projects: shops(4), view: { sort: "title" } }), "p3"), 6, "by name the first ones are not the latest");
  assert.equal(count(draw(talks("p3", week), { projects: shops(4) }), "p3"), 6);
  assert.equal(count(draw(several, { projects: shops(4), folded: { "project/p3": false } }), "p3"), 6, "one opened by hand is being looked at");
  assert.equal(count(draw([...several, ...talks("", [2, 3, 4, 5])], { projects: shops(4) }), ""), 4, "the line that shows one more would take its room");
  assert.equal(count(draw(talks("", [...week, ...week]), { projects: [{ id: "", title: "助手" }], onOpenProject() {} }), ""), 16, "where there is no project nothing waits under them");
});

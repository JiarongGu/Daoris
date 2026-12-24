// The projects at the left and the assistant's own way in: which line work stands under, what stands there before any work, and where beginning from each leads.
import assert from "node:assert/strict";
import { test, after } from "node:test";
import { createElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { createServer } from "vite";
import type { PressReply, PressRequest, Row } from "./src/gen/views.ts";
import { groupingOf, listOf, offered } from "./src/assistant/list.ts";
import { find, seek } from "./src/core/navigation.ts";
import { address, enter, hand, siteAt, sites } from "./src/core/opening.ts";
import { Store } from "./src/core/store.ts";
import { row } from "./src/gallery/row.ts";
import { components } from "./vite.config.ts";

const page = import.meta.dirname.replaceAll("\\", "/");
const server = await createServer({ configFile: false, root: page, logLevel: "error", esbuild: { jsx: "automatic" }, resolve: components,
  optimizeDeps: { noDiscovery: true, include: [] }, server: { middlewareMode: true, hmr: false, ws: false, watch: null } });
after(() => server.close());
const { Window } = await server.ssrLoadModule("/src/places/window.tsx");
const { setLanguage } = await server.ssrLoadModule("/src/core/translate.ts");
const { ConversationList, ConversationProvider, plainListView } = await server.ssrLoadModule("@daoris/ui/conversation");

const garden = { name: "garden", folder: "D:/Work/garden", line: "trunk", workspace: "web" };
const orchard = { name: "orchard", folder: "D:/Work/orchard", line: "main" };
// Where a row belongs, as the host tells it at every place: a workspace is never written as a repository.
const work = (id: string, groups: object, more: Partial<Row> = {}) => row(id, id.split("/")[0]!, { text: id, section: "earlier", groups: { role: "writer", ...groups } as Row["groups"],
  navigation: { position: 1, seen: 1, pinned: false, archived: false, muted: false, unread: false }, ...more });

// A store at a place with two registered projects, and every way to begin it sent.
async function open(place: string, listed: Row[], others: Row[] = []) {
  const sent: PressRequest[] = [], rows = [row("sessions", "list", { children: listed.map(({ id }) => id), groupBy: "repository" }), ...listed, ...others,
    ...[garden, orchard].map(repository => row("map/" + repository.name, "repository", { text: repository.name, repository }))];
  const store = new Store(async request => ({ status: { stream: 1, revision: 1, ready: true, asks: [], receipts: [], places: [] }, snapshot: { place: request.place, seq: 1, rows: [row("place/" + request.place, "page", { version: 3 }), ...rows] } }) as never, paint => paint(),
    async () => { throw Error("unused"); }, async (request): Promise<PressReply> => {
      if (["open", "start"].includes(request.verb)) sent.push(JSON.parse(JSON.stringify(request)));
      return { retryable: false };
    });
  await store.open({ place });
  return { store, sent };
}

test("a project, a folder and a workspace of one name stay three lines, and a project nobody has worked in has its own", async () => {
  const { store } = await open("session/1", [work("session/1", { repository: "garden", workspace: "web" }), work("task/2", { workspace: "garden" }), work("session/3", { repository: "D:\\Other\\garden" }),
    work("session/4", { repository: "d:/work/garden/" }), work("task/5", { repository: "meadow" }), work("session/6", {})]);
  const { items, projects } = listOf(store), under = new Map(projects.map(({ id, title }) => [id, title]));
  assert.deepEqual(items.map(({ project }) => project && under.get(project)), ["garden", "garden · Workspace", "Other/garden", "garden", "meadow", undefined]);
  assert.equal(items[0]!.project, items[3]!.project, "the folder of a registered project is that project, however it is spelled");
  assert.equal(new Set(items.map(({ project }) => project)).size, 5);
  assert.ok(projects.some(({ title, detail }) => title === "orchard" && detail === "D:/Work/orchard"));
});

test("work stays with the receiving project after it answers, says who asked, and follows its request into the archive", async () => {
  const lead = work("task/1", { repository: "garden" }, { text: "Ask for a refund", section: "active" }), part = (id: string, groups: object, more: Partial<Row> = {}) =>
    ({ ...work(id, groups, { section: "active", signal: "live", navigation: undefined, ...more }), answers: "task/1" }) as Row;
  const parts = [part("task/2", { repository: "orchard" }), part("task/3", { repository: "garden" }), part("task/4", { workspace: "books" }, { section: "earlier", signal: "ok" })];
  const { store } = await open("home", [lead], parts), { items, projects } = listOf(store);
  assert.deepEqual(items.map(({ id, fixed }) => [id, !!fixed]), [["task/1", false], ["task/2", true], ["task/4", true]], "a part at home is reached through its request");
  assert.ok(sites(store).some(site => site.kind === "none" && site.workspace === "books"));
  const archived = await open("home", [{ ...lead, navigation: { ...lead.navigation!, archived: true } }], parts);
  assert.ok(listOf(archived.store).items.filter(item => item.fixed).every(item => item.archived));
  assert.equal(projects.find(({ id }) => id === items[1]!.project)?.title, "orchard");
  assert.deepEqual(items.slice(1).map(({ origin }) => /garden/.test(origin!)), [true, true], "and goes on saying so when it is done");
  assert.deepEqual((await open("task/4", [lead], parts)).store.read().place, "task/4");
  assert.ok(listOf((await open("task/4", [lead], parts)).store).items.some(({ id }) => id === "task/4"), "the one on screen stays");
});

test("beginning under a line works there, and the words, files and hands stay as they were", async () => {
  const { store, sent } = await open("home", [work("task/2", { workspace: "club" }), work("session/3", { repository: "D:/Letters" })]), { actions } = store, { sites: under, projects } = listOf(store);
  const at = (title: string) => enter(store, under.get(projects.find(project => project.title === title)!.id)!);
  for (const title of ["orchard", "club", "Letters"]) {
    actions.edit("home", { text: "Plan " + title });
    at(title);
    assert.equal(actions.draft("home").text, "Plan " + title);
    await hand(store, 3, false);
  }
  assert.deepEqual(sent.map(({ payload }) => { const { repository, workspace, folder } = payload as Record<string, string>; return [repository, workspace, folder]; }),
    [["orchard", undefined, undefined], [undefined, "club", undefined], [undefined, undefined, "D:/Letters"]]);
  at("club");
  assert.deepEqual(siteAt(store), { kind: "none", workspace: "club" });
  assert.ok(sites(store).some(site => site.kind === "none" && site.workspace === "club"), "a workspace that needs no folder can be chosen again");
});

test("the search over everything finds a project before any work, a workspace without a repository, and what goes on now before what was put away", async () => {
  const nav = work("session/0", {}).navigation!, hour = (n: number) => `2026-12-01T0${n}:00:00Z`;
  const { store } = await open("home", [work("session/1", { workspace: "club", room: "plan" }, { text: "Meeting point", at: hour(1), navigation: { ...nav, archived: true } }), work("session/2", { repository: "garden", workspace: "web" }, { text: "Meeting notes", at: hour(3) })],
    [{ ...work("task/3", { workspace: "club", room: "plan" }, { text: "Meeting point", at: hour(5), section: "active", navigation: undefined }), answers: "session/2" } as Row]);
  const shelf = (words: string, key: string, project?: string) => seek(store.read(), words, project).find(shelf => shelf.key === key)?.results ?? [];
  assert.deepEqual(shelf("meeting", "works").map(({ key }) => key), ["task/3", "session/2", "session/1"]);
  assert.deepEqual(shelf("orch", "projects").map(({ project, number }) => [project, number]), [["orchard", 0]]);
  assert.deepEqual(shelf("club", "projects").map(({ project, number }) => [project, number]), [["club", 1]]);
  assert.deepEqual(shelf("", "recent", "club").map(({ key }) => key), ["session/1"], "inside a workspace there is its own work");
});

test("the assistant's way in drops a guessed place and a chosen one, and nothing else", async () => {
  const { store, sent } = await open("home", [work("session/3", { repository: "D:/Letters" }, { evidence: { seq: 1, request: { session: "3", folder: "D:/Letters", place: { names: [] } } } as never })]), { actions } = store;
  const materials = [{ name: "list.txt", text: "one" }];
  actions.edit("home", { text: "Say it kindly", materials, group: "Winter" });
  address(store, "writer");
  assert.equal(siteAt(store).kind, "folder", "one agent begins where the person was last at work");
  enter(store, { kind: "none" });
  const { text, role, direct, folder, guessed, group } = actions.draft("home");
  assert.deepEqual([siteAt(store), text, actions.draft("home").materials, role, direct, folder, guessed, group], [{ kind: "none" }, "Say it kindly", materials, "writer", true, "", undefined, undefined]);
  address(store, "reader");
  assert.equal(siteAt(store).kind, "none", "a word from the person is not guessed over");
  await hand(store, 3, true);
  assert.equal((sent[0]!.payload as { folder: string }).folder, "");
  assert.deepEqual(find(store.read(), "assistant").links.map(({ place, target }) => [place, target]), [["home", "assistant"]]);
});

test("the list opens by project until the person chooses otherwise, including just their own sections", () => {
  assert.deepEqual([undefined, "attention", "repository", "role", "named"].map(by => groupingOf(by)), ["project", "time", "project", "role", "none"]);
  assert.deepEqual(offered, ["project", "time", "role", "none"]);
});

test("the window leads to the assistant and shows every project, whichever place is open", async () => {
  setLanguage("en");
  const { store } = await open("session/1", [work("session/1", { repository: "garden" })]);
  const draw = () => renderToStaticMarkup(createElement(Window, { store })), here = (html: string, name: string) => new RegExp(`<button[^>]*data-command="${name}"[^>]*>`).exec(html)![0].includes("aria-current");
  const html = draw();
  assert.match(html, /data-command="assistant"[^>]*>.*?Assistant/s);
  for (const name of ["garden", "orchard"]) assert.ok(html.includes(`data-heading="project/project/${name}"`), name);
  await store.open({ place: "home" });
  enter(store, { kind: "gone", name: "orchard" });
  const inside = draw();
  assert.match(inside, /What would you like done in orchard\?/);
  assert.deepEqual([here(inside, "assistant"), here(inside, "new")], [false, true]);
  enter(store, { kind: "folder", folder: "D:/Other/garden" });
  assert.match(draw(), /What would you like done in Other\/garden\?/, "a folder is not called what a project of the same name is");
  enter(store, { kind: "none", workspace: "garden" });
  assert.match(draw(), /What would you like done in garden · Workspace\?/);
  enter(store, { kind: "none" });
  const front = draw();
  assert.match(front, /What would you like done\?/);
  assert.deepEqual([here(front, "assistant"), here(front, "new")], [true, false]);
});

test("the component keeps a line for a project with nothing in it, and only where the list is told by project", () => {
  const projects = [{ id: "", title: "Assistant" }, { id: "p/1", title: "web", detail: "/a/web" }, { id: "p/2", title: "old/web" }, { id: "p/3", title: "tools" }];
  const items = [{ id: "1", title: "One", project: "p/1", at: 3 }, { id: "2", title: "Two", at: 2 }, { id: "3", title: "Three", project: "p/2", state: "running", fixed: true, at: 1 }];
  const draw = (props: object = {}) => renderToStaticMarkup(createElement(ConversationProvider, { now: 9, locale: "en" }, createElement(ConversationList, { items, projects, onOpen() {}, onArchive() {}, onRename() {},
    onCreate() {}, onOpenProject() {}, view: { ...plainListView, groupBy: "project" }, ...props })));
  const headings = (html: string) => [...html.matchAll(/data-heading="([^"]*)"/g)].map(match => match[1]), html = draw();
  assert.deepEqual(headings(html), ["project/p/1", "project/p/2", "project/p/3", "project/"]);
  assert.ok(html.indexOf(">Projects<") > 0 && html.indexOf(">Projects<") < html.indexOf(`data-heading="project/p/1"`), "the word stands over them");
  assert.match(html, /data-heading="project\/p\/3"[^>]*aria-expanded="false"/);
  assert.match(html, /title="web\n\/a\/web"/);
  assert.match(html, /aria-label="New conversation in “Assistant”"/, "what belongs to no project can be begun there too");
  assert.ok(!/aria-label="Actions for “Three”"/.test(html) && /aria-label="Actions for “One”"/.test(html), "what is not theirs to arrange only opens");
  assert.ok(!draw({ view: { ...plainListView, groupBy: "time" } }).includes(">tools<"), "by time a project without work has nothing to say");
  assert.deepEqual(headings(draw({ view: { ...plainListView, groupBy: "project", projects: ["p/2"] } })), ["project/p/2"]);
  assert.match(draw({ query: "old" }), /data-row="3"/, "a project is searched by its name on screen");
  assert.match(draw({ items: [], projects: [] }), />Projects<.*New or existing project/s, "the place for them is there before the first one");
});

test("the project new work is about to begin in is one the list keeps in sight, and only while it is", async () => {
  const { store } = await open("home", [work("session/1", { repository: "garden" })]), kept = (begins?: string) => listOf(store, begins).projects.filter(({ kept }) => kept).map(({ title }) => title);
  assert.deepEqual([kept(), kept("project/orchard"), kept("")], [[], ["orchard"], []]);
});

// Rooms at the left: which project each stands in, opening one there and coming back to it, and the tasks one agent handed out from its own conversation.
import assert from "node:assert/strict";
import { test, after } from "node:test";
import { createElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { createServer } from "vite";
import type { PressReply, PressRequest, Row } from "./src/gen/views.ts";
import { currentOf, listOf, placeAt } from "./src/assistant/list.ts";
import { keepLook } from "./src/core/look.ts";
import { choose, closeRoom, enter, hand, openRoom, roomsIn, siteAt, sites } from "./src/core/opening.ts";
import { Store } from "./src/core/store.ts";
import { keyOf, type Site } from "./src/core/where.ts";
import { row, taskRow } from "./src/gallery/row.ts";
import { components } from "./vite.config.ts";

const server = await createServer({ configFile: false, root: import.meta.dirname.replaceAll("\\", "/"), logLevel: "error", esbuild: { jsx: "automatic" }, resolve: components,
  optimizeDeps: { noDiscovery: true, include: [] }, server: { middlewareMode: true, hmr: false, ws: false, watch: null } });
after(() => server.close());
const { Window } = await server.ssrLoadModule("/src/places/window.tsx");
const { setLanguage } = await server.ssrLoadModule("/src/core/translate.ts");
const { ConversationList, ConversationProvider, plainListView } = await server.ssrLoadModule("@daoris/ui/conversation");

const garden = { name: "garden", folder: "D:/Work/garden", line: "trunk", workspace: "web" };
const orchard = { name: "orchard", folder: "D:/Work/orchard", line: "main" };
const nav = { position: 1, seen: 1, pinned: false, archived: false, muted: false, unread: false };
const talk = (id: string, groups: object, more: Partial<Row> = {}) => row("session/" + id, "session", { text: "Talk " + id, section: "earlier", groups: { role: "writer", ...groups }, navigation: nav, ...more });
const work = (id: string, groups: { workspace?: string; room?: string; repository?: string }, more: Partial<Row> = {}) =>
  taskRow(id, "Work " + id, "2026-12-01T11:52:00Z", { section: "active", signal: "live", groups: { role: "writer", ...groups }, ...more }, { role: "writer", workspace: groups.workspace, answers: more.answers });

async function open(place: string, listed: Row[], others: Row[] = [], repos: object[] = [garden, orchard], shelf = new Map<string, string>()) {
  const sent: PressRequest[] = [], rows = [row("sessions", "list", { children: listed.map(({ id }) => id), groupBy: "repository" }), ...listed, ...others,
    ...repos.map(repository => row("map/" + (repository as typeof garden).name, "repository", { repository: repository as typeof garden }))];
  const store = new Store(async request => ({ status: { stream: 1, revision: 1, ready: true, asks: [], receipts: [], places: [] }, snapshot: { place: request.place, seq: 1, rows: [row("place/" + request.place, "page", { version: 3 }), ...rows] } }) as never,
    paint => paint(), async () => { throw Error("unused"); }, async (request): Promise<PressReply> => {
      if (["open", "start"].includes(request.verb)) sent.push(JSON.parse(JSON.stringify(request)));
      return { retryable: false };
    });
  keepLook(store, { getItem: name => shelf.get(name) ?? null, setItem: (name, text) => { shelf.set(name, text); } });
  await store.open({ place });
  return { store, sent };
}
// Every line of the list with the one it stands in, by what they are called.
const lines = (store: Store) => {
  const { projects } = listOf(store), called = new Map(projects.map(({ id, title }) => [id, title]));
  return projects.filter(({ id, archived }) => id && !archived).map(({ title, within }) => within === undefined ? title : called.get(within) + " > " + title).sort();
};

test("a room stands in the project whose workspace it is in, and two of one name are two rooms", async () => {
  const { store } = await open("home", [talk("1", { workspace: "web", room: "launch" }), work("2", { workspace: "web", room: "launch" }), talk("3", { workspace: "club", room: "launch" }),
    talk("4", { workspace: "orchard", room: "plan" }), talk("5", { room: "loose" }), talk("6", { workspace: "web", room: "launch", repository: "D:/Letters" })]);
  assert.deepEqual(lines(store), ["Assistant > loose", "club", "club > launch", "garden", "garden > launch", "orchard", "orchard > plan"]);
  const { items } = listOf(store), under = (id: string) => items.find(item => item.id === id)!.project;
  assert.ok(under("session/1") === under("task/2") && under("session/1") === under("session/6"), "conversations and tasks share a room, whatever folder they are in");
  assert.notEqual(under("session/1"), under("session/3"));
  const shared = await open("home", [talk("1", { workspace: "web", room: "launch" })], [], [garden, { ...orchard, workspace: "web" }]);
  assert.deepEqual(lines(shared.store), ["garden", "orchard", "web", "web > launch"], "with two projects in one workspace it is the workspace's");
});

test("a room is opened under a project by its name, takes one agent or the team without a repository, and is there again after a restart", async () => {
  const shelf = new Map<string, string>(), { store, sent } = await open("home", [talk("1", { workspace: "web", room: "launch" })], [], undefined, shelf), { actions } = store;
  const project: Site = { kind: "project", repo: garden }, there = { workspace: "web", room: "rain" };
  openRoom(store, project, " rain ");
  openRoom(store, project, "rain");
  assert.deepEqual([siteAt(store), placeAt(store)], [{ kind: "none", ...there }, "garden / rain"]);
  for (const direct of [false, true]) {
    actions.edit("home", { text: "Plan it", direct, role: "writer" });
    await hand(store, 3, direct);
  }
  assert.deepEqual(sent.map(({ verb, payload }) => { const { workspace, room, repository, folder } = payload as Record<string, string>; return [verb, { workspace, room }, repository, folder || undefined]; }),
    [["open", there, undefined, undefined], ["start", there, undefined, undefined]]);
  assert.deepEqual(lines(store), ["garden", "garden > launch", "garden > rain", "orchard"], "it has its line before the first words, once");
  assert.deepEqual(roomsIn(store, project), ["launch", "rain"]);
  assert.ok(!sites(store).some(site => site.kind === "none" && site.room), "the projects to choose from stay as they were");
  const again = await open("home", [], [], undefined, shelf);
  assert.deepEqual(lines(again.store), ["garden", "garden > rain", "orchard"]);
  choose(again.store, listOf(again.store).sites.get("room/web/rain")!);
  closeRoom(again.store, siteAt(again.store));
  assert.deepEqual([lines(again.store), siteAt(again.store).kind], [["garden", "orchard"], "project"], "one nobody worked in can be taken off again");
  enter(store, { kind: "none" });
  assert.deepEqual(siteAt(store), { kind: "none" }, "the assistant takes no room along");
});

test("a room whose work is all put away leaves the list and can still be chosen", async () => {
  const { store } = await open("home", [talk("1", { workspace: "web", room: "launch" }, { navigation: { ...nav, archived: true } })]);
  assert.deepEqual(lines(store), ["garden", "orchard"]);
  assert.deepEqual(roomsIn(store, { kind: "project", repo: garden }), ["launch"]);
});

test("what one agent handed out stands once where it is done, and the conversation and its tasks point at each other without going round", async () => {
  const part = (id: string, groups: object, more: Partial<Row> = {}) => work(id, groups, { answers: "session/1", sessions: ["session/1"], ...more });
  const parts = [part("2", { workspace: "web", room: "launch" }), part("3", { workspace: "web" }), part("4", { workspace: "club" }, { children: ["task/2"] })];
  // A host that also tells whom the conversation answers to closes the ring.
  const lead = talk("1", { workspace: "web" }, { text: "Open day", children: parts.map(({ id }) => id), sessions: ["session/1"], answers: "task/4" });
  const { store } = await open("task/3", [lead], parts), { items } = listOf(store);
  assert.deepEqual(items.map(({ id, project, fixed }) => [id, project, !!fixed]),
    [["session/1", "workspace/web", false], ["task/2", "room/web/launch", true], ["task/3", "workspace/web", true], ["task/4", "workspace/club", true]]);
  assert.match(items[2]!.origin!, /Open day/);
  assert.equal(currentOf(store, items), "task/3", "the one on screen is marked, not the conversation that holds it");
  const own = await open("session/1", [lead, parts[1]!], [parts[0]!, parts[2]!]);
  assert.equal(currentOf(own.store, listOf(own.store).items), "session/1");
  assert.equal(listOf(own.store).items.filter(({ id }) => id === "task/3").length, 1, "one the host lists by itself is not listed twice");
  const away = await open("home", [{ ...lead, navigation: { ...nav, archived: true } }], parts);
  assert.ok(listOf(away.store).items.every(({ archived }) => archived));
});

test("the list draws a room inside its project, tells what a folded one holds, and finds it by both names", () => {
  const projects = [{ id: "p", title: "garden", rooms: true }, { id: "p/r", title: "launch", within: "p" }, { id: "p/e", title: "empty", within: "p", removable: true }, { id: "p/a", title: "past", within: "p", archived: true },
    { id: "q", title: "club", rooms: true }, { id: "q/r", title: "launch", within: "q" }];
  const items = [{ id: "1", title: "One", project: "p", at: 1 }, { id: "2", title: "Two", project: "p/r", state: "needs-you", at: 5 }, { id: "3", title: "Three", project: "q/r", at: 4 }];
  const draw = (props: object = {}) => renderToStaticMarkup(createElement(ConversationProvider, { now: 9, locale: "en" }, createElement(ConversationList, { items, projects, onOpen() {}, onCreate() {}, onOpenProject() {}, onCreateRoom() {}, onRemoveRoom() {},
    view: { ...plainListView, groupBy: "project" }, ...props })));
  const order = (html: string) => [...html.matchAll(/data-(?:heading|row)="([^"]*)"/g)].map(match => match[1]), html = draw();
  assert.deepEqual(order(html), ["project/p", "1", "project/p/r", "2", "project/p/e", "project/q", "project/q/r", "3"], "a project moves with its rooms, and its own conversations come first");
  assert.match(html, /data-group="project\/p"(?:(?!data-group="project\/q").)*data-group="project\/p\/r"/s);
  assert.match(html, /aria-label="New conversation in “garden \/ launch”"/);
  const shut = draw({ folded: { "project/p": true } }), heading = shut.slice(shut.indexOf(`data-heading="project/p"`), shut.indexOf(`data-group="project/q"`));
  assert.match(heading, /<small>2<\/small>.*data-signal="needs-you"/s, "what waits in a room is seen on the folded project");
  assert.deepEqual(order(draw({ view: { ...plainListView, groupBy: "project", projects: ["p"] } })), ["project/p", "1", "project/p/r", "2"]);
  const found = draw({ query: "club launch" });
  assert.deepEqual(order(found), ["project/q/r", "3"], "the room itself, then what is in it");
});

for (const lang of ["en", "zh-Hans"]) test(lang + " a conversation in a room says where it is and leads back to its project", async () => {
  setLanguage(lang);
  const { store } = await open("session/1", [talk("1", { workspace: "web", room: "launch" })]), draw = () => renderToStaticMarkup(createElement(Window, { store }));
  const html = draw();
  assert.ok(html.includes(`data-heading="project/${keyOf({ kind: "none", workspace: "web", room: "launch" })}"`));
  assert.match(html, /data-command="project"[^>]*>(?:<[^>]*>)*garden.*data-command="room"[^>]*>(?:<[^>]*>)*launch/s);
  await store.open({ place: "home" });
  choose(store, { kind: "none", workspace: "web", room: "launch" });
  const start = draw().replace(/<[^>]+>/g, "|");
  assert.match(start, /garden \/ launch/);
  assert.doesNotMatch(start, /where\.|undefined/);
});

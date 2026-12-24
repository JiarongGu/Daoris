// The team as the page draws it: every member with its makers and what it has in hand, the agents on one task and whose hands it went through, and the box a
// person steps in with.
import { test } from "node:test";
import assert from "node:assert/strict";
import { createElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { createServer } from "vite";
import { Store } from "./src/core/store.ts";
import { team } from "./src/core/team.ts";
import { row } from "./src/gallery/row.ts";
import { components } from "./vite.config.ts";
import type { Row, SettingsView, WindowStatus } from "./src/gen/views.ts";

const vite = await createServer({ configFile: false, root: import.meta.dirname, esbuild: { jsx: "automatic" }, resolve: components, optimizeDeps: { noDiscovery: true, include: [] },
  server: { middlewareMode: true, hmr: false, ws: false, watch: null } });
const [{ Everyone, People, Relay }, { Speaking }, { setLanguage, ui }] = await Promise.all(["organisms/team.tsx", "assistant/speaking.tsx", "core/translate.ts"]
  .map(path => vite.ssrLoadModule("/src/" + path))).finally(() => vite.close()) as Record<string, any>[] as any;

const at = "2026-12-01T04:12:00Z", ended = { section: "earlier", signal: "ok", detail: { key: "views.state.Done" } } as const;
const agent = (id: string, maker: string, role: string, fields: Partial<Row> = {}, request: object = {}) => row("session/" + id, "session", { who: maker + " · Spring", within: "task/a", since: at, at,
  section: "active", signal: "live", detail: { key: "views.state.Working" }, groups: { role }, evidence: { seq: 1, request, resolved: { provider: maker, model: "Spring" } } as never, ...fields });
const task = (id: string, text: string, fields: Partial<Row>, work: object = {}) => row("task/" + id, "task", { text, at, section: "active", signal: "live", groups: { role: "writer" }, ...fields,
  task: { blockers: [], role: "writer", ...work } as never });
const rows = [row("sessions", "sessions", { children: ["task/a", "task/b"] }),
  row("accounts", "accounts", { providers: [["Meadow", false], ["Orchard", true]].map(([provider, ready]) => ({ provider, sites: [], accounts: [{ enabled: true, ready }] })) as never }),
  task("a", "Planting calendar", { sessions: ["session/1", "session/2", "session/3"] }, { holder: "session/3", result: { reader: { session: "2" }, verdict: { key: "views.review.fix" } } }),
  task("b", "Open day notice", { signal: "rest" }),
  agent("1", "Orchard", "writer", ended), agent("2", "Meadow", "reader", ended, { readOnly: true }), agent("3", "Orchard", "writer", { acts: ["send", "interrupt", "stop"] }, { previous: "1" })];
const settings = { casts: [{ role: "writer", cast: { provider: "Meadow", model: "Summer" }, next: [{ provider: "Orchard", model: "Spring" }] }, { role: "reader", cast: { provider: "Meadow" }, next: [] }],
  settings: [], general: {} } as unknown as SettingsView;

async function open() {
  setLanguage("en");
  const status: WindowStatus = { stream: 1, revision: 1, ready: true, asks: [] };
  const store = new Store(async request => ({ status, snapshot: { place: request.place, seq: 1, rows } }), paint => paint(), async () => { throw Error("unused"); });
  await store.open({ place: "home" });
  Object.assign(store.read(), { settings });
  return store;
}
const draw = (store: Store, part: unknown, props = {}) => renderToStaticMarkup(createElement(Speaking, { store }, createElement(part as never, { store, visit() {}, ...props } as never)));
const plain = (html: string) => html.replace(/<[^>]+>/g, " ").replace(/\s+/g, " ").replaceAll("&#x27;", "'");
const has = (text: string, ...words: string[]) => { for (const each of words) assert.ok(text.includes(each), each + " in: " + text); };

test("the team lists each role with its makers and work, and opens one to all it is on", async () => {
  const store = await open(), closed = plain(draw(store, Everyone));
  has(closed, "writer", "Orchard Spring", ui("team.standsIn", { who: "Orchard · Spring", whom: "Meadow · Summer" }), "1 at work", "1 to take up", "1 finished", "reader", "Cannot work");
  assert.ok(!closed.includes("Planting calendar"), "its work waits until it is opened");
  store.actions.edit("monitor", { role: "writer" });
  has(plain(draw(store, Everyone)), "Planting calendar", ui("team.duty.holder"), ui("team.took", { who: "writer · Orchard · Spring" }), ui("team.waiting"), "Open day notice", ui("team.setUp"), ui("accounts.manage"));
  store.actions.edit("monitor", { key: "work" });
  const work = plain(draw(store, Everyone));
  has(work, "Planting calendar", "writer");
  assert.ok(!work.includes("Open day notice"), "work nobody is on has no one to list");
});

test("a task tells who is on it for what, and whose hands it went through", async () => {
  const store = await open(), { rows } = store.read(), html = draw(store, People, { members: team(rows, "task/a") }) + draw(store, Relay, { row: rows.get("task/a") }), text = plain(html);
  has(text, ui("team.duty.holder"), ui("team.back", { number: "2" }), ui("team.duty.reader"), ui("team.relay"), "Fix required");
  assert.deepEqual([...html.matchAll(/<li data-state="(\w+)"/g)].map(([, state]) => state), ["done", "returned", "now"]);
  assert.equal(html.match(new RegExp(ui("team.stepInto", { who: "Orchard · Spring" }), "g"))?.length, 1, "only the one at work takes words");
});

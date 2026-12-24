// Where a conversation starts: who gets the words stands beside Send, where they work stands under the box, and neither says twice what the other can.
import assert from "node:assert/strict";
import { after, test } from "node:test";
import { createElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { createServer } from "vite";
import { row } from "./src/gallery/row.ts";
import { hand } from "./src/core/opening.ts";
import { Store } from "./src/core/store.ts";
import type { Draft } from "./src/core/press.ts";
import type { Row, SettingsView } from "./src/gen/views.ts";
import { components } from "./vite.config.ts";

const server = await createServer({ configFile: false, root: import.meta.dirname.replaceAll("\\", "/"), logLevel: "error", esbuild: { jsx: "automatic" }, resolve: components,
  optimizeDeps: { noDiscovery: true, include: [] }, server: { middlewareMode: true, hmr: false, ws: false, watch: null } });
after(() => server.close());
const { Directory } = await server.ssrLoadModule("/src/organisms/directory.tsx");
const { OpeningFields } = await server.ssrLoadModule("/src/organisms/opening.tsx");
const { Home } = await server.ssrLoadModule("/src/places/home.tsx");
const { setLanguage, ui } = await server.ssrLoadModule("/src/core/translate.ts");
const { Speaking } = await server.ssrLoadModule("/src/assistant/speaking.tsx");

const garden = { name: "garden", folder: "D:/Work/garden", line: "trunk", workspace: "web" };
const settings = { casts: [{ role: "writer", cast: { provider: "Orchard", model: "Summer" }, next: [] }, { role: "scout", cast: { provider: "Meadow", model: "Spring" }, next: [] }], settings: [], scopes: [], general: {} } as unknown as SettingsView;
const accounts = row("accounts", "accounts", { providers: [["Orchard", true], ["Meadow", false]].map(([provider, ready]) => ({ provider, accounts: [{ enabled: true, ready }] })) as never });
const past = row("session/1", "session", { text: "Planting calendar", who: "Orchard", section: "earlier", signal: "ok", latest: "Sow in March", groups: { role: "writer", workspace: "web", room: "launch" } });

async function draw(draft: Partial<Draft> = {}, more: Row[] = [], companions: SettingsView["companions"] = []) {
  setLanguage("en");
  const rows = [row("place/home", "page", { version: 3 }), row("settings", "settings"), row("sessions", "sessions", { children: more.map(({ id }) => id) }), accounts, row("map/garden", "repository", { repository: garden }), ...more];
  const store = new Store(async ({ place }) => ({ status: { stream: 1, revision: 1, ready: true, asks: [], receipts: [], places: [] }, snapshot: { place, seq: 1, rows } }) as never, paint => paint(),
    async () => { throw Error("unused"); }, async () => ({ retryable: false, settings }));
  await store.open({ place: "home" });
  Object.assign(store.read(), { settings: { ...settings, companions } });
  store.actions.edit("home", draft);
  await store.roles.ask({});
  const html: string = renderToStaticMarkup(createElement(Speaking, { store }, createElement(Home, { store, visit() {} })));
  const from = (mark: string, to: string) => html.includes(mark) ? html.slice(html.indexOf(mark), html.indexOf(to, html.indexOf(mark))) : "";
  return { directory: () => renderToStaticMarkup(createElement(Directory, { store, visit() {} })), box: from("du-prompt-box", "du-prompt-foot"), foot: from("du-prompt-foot", "data-region=\"home-options\""), options: renderToStaticMarkup(createElement(OpeningFields, { store })), lists: from("data-region=\"home-lists\"", "\u0000") || html.slice(html.indexOf("data-region=\"home-lists\"")) };
}
const named = (html: string, label: string) => html.match(new RegExp(`aria-label="${label}: ?([^"]*)"|aria-label="${label}：([^"]*)"`))?.slice(1).find(Boolean);
const plain = (html: string) => html.replace(/<[^>]+>/g, " ").replace(/\s+/g, " ").replaceAll("&#x27;", "'");

test("who gets the words stands beside Send with the model they run on, and one that cannot work says so there", async () => {
  const team = await draw();
  assert.ok(team.box.indexOf("du-prompt-to-one") > team.box.indexOf("textbox"), "it comes after the words, not on a line above them");
  assert.equal(named(team.box, "To"), ui("directory.title"));
  assert.match(team.box, /<button(?=[^>]*du-prompt-to-one)(?=[^>]*aria-haspopup="dialog")/);
  assert.doesNotMatch(team.foot, /type="search"|du-prompt-seat|preview/);
  const writer = await draw({ direct: true, role: "writer" });
  assert.match(named(writer.box, "To")!, /writer.*Orchard.*Summer/);
  assert.ok(plain(writer.box).includes("Summer"), "the model is read without opening the list");
  const scout = await draw({ direct: true, role: "scout" });
  assert.equal(named(scout.box, "To"), `scout · Meadow · Spring · ${ui("directory.unready")}`, "with the model said once");
  assert.match(scout.box, /du-prompt-to-one[^>]*data-tone="warning"|data-tone="warning"[^>]*du-prompt-to-one/);
});

test("who takes the work up is chosen beside Send, and the role they come in next to it, and both go with a task and with a talk alike", async () => {
  const wren = { id: "wren", name: "Wren", instructions: "Listens first." }, as = (html: string) => html.match(/<button[^>]*du-prompt-to-part[^>]*>/)?.[0];
  assert.equal(as((await draw({}, [], [wren])).box), undefined, "the team has no role to choose here");
  const chosen = await draw({ direct: true, role: "writer", companion: "wren" }, [], [wren]);
  assert.equal(named(chosen.box, "To"), "Wren");
  assert.match(as(chosen.box)!, /writer.*Orchard · Summer/, "with the model that role runs on");
  const work = { companion: "wren", text: "Sow", repository: "garden", folder: garden.folder, workspace: "web", branch: "trunk" };
  const [here, gone] = [await draw(work, [], [wren]), await draw(work)], held = (html: string) => / disabled=""/.test(html.match(/<button[^>]*data-command="later"[^>]*>/)![0]);
  assert.ok(named(gone.box, "To")!.includes(ui("companion.gone")));
  assert.deepEqual([held(here.foot), held(gone.foot)], [false, true], "nothing goes out in the name of one who was removed");

  const sent: { verb: string; payload: Partial<Draft> }[] = [];
  const store = new Store(async ({ place }) => ({ status: { stream: 1, revision: 1, ready: true, asks: [], receipts: [], places: [] }, snapshot: { place, seq: 1, rows: [row("place/home", "page", { version: 3 })] } }) as never,
    paint => paint(), async () => { throw Error("unused"); }, async ({ verb, payload }) => { sent.push({ verb, payload: payload as Partial<Draft> }); return { retryable: false }; });
  await store.open({ place: "home" });
  for (const direct of [true, undefined]) {
    store.actions.edit("home", { text: "Sow", role: "writer", direct, companion: "wren" });
    await hand(store, 3, !!direct);
  }
  assert.deepEqual(sent.filter(({ verb }) => verb === "start" || verb === "open").map(({ verb, payload }) => [verb, payload.role, payload.companion]), [["start", "writer", "wren"], ["open", "writer", "wren"]]);
});

test("where the work goes stands under the box: an invitation while nothing is chosen, then the project, its room and what will happen there", async () => {
  const nowhere = await draw();
  assert.ok(!nowhere.box.includes("du-prompt-places"));
  assert.ok(plain(nowhere.foot).includes(ui("where.choose")), "a first look finds that a project or a folder can be chosen");
  assert.ok(named(nowhere.foot, ui("where.title"))!.startsWith(ui("where.none")), "and it is told what stands now");
  assert.ok(!plain(nowhere.foot).includes(ui("where.none.team")));
  assert.ok(!nowhere.foot.includes("data-chosen"));
  const project = await draw({ repository: "garden", folder: garden.folder, workspace: "web", branch: "trunk" });
  assert.equal(named(project.foot, ui("where.title")), "garden");
  assert.ok(plain(project.foot).includes(ui("where.copy", { folder: garden.folder, branch: "trunk" })));
  assert.equal(project.foot.match(/data-chosen/g)?.length, 1, "the room is still to be chosen");
  const room = await draw({ workspace: "web", room: "launch" }, [past]);
  assert.deepEqual([named(room.foot, ui("where.title")), named(room.foot, ui("room")), room.foot.match(/data-chosen/g)?.length], ["garden", "launch", 2]);
});

test("what is written under the box is only what the controls on it cannot say", async () => {
  const fields = async (draft: Partial<Draft>) => [...(await draw(draft)).options.matchAll(/<label [^>]*class="du-forms-label"[^>]*>([^<]+)/g)].map(([, label]) => label);
  const [title, workspace, room] = ["tasks.title", "workspace", "room"].map(key => ui(key));
  assert.deepEqual(await fields({}), [title]);
  assert.deepEqual(await fields({ workspace: "club" }), [title]);
  assert.deepEqual(await fields({ repository: "garden", workspace: "web" }), [title, workspace]);
  assert.deepEqual(await fields({ direct: true, role: "writer" }), [room], "a room of the assistant's own has no other way in");
  assert.deepEqual(await fields({ direct: true, role: "writer", room: "h" }), [room], "it stays while its name is typed");
  assert.deepEqual(await fields({ direct: true, role: "writer", folder: "D:/Club" }), [workspace, room]);
  assert.deepEqual(await fields({ direct: true, role: "writer", repository: "garden" }), [workspace]);
  const team = await draw({ repository: "garden", workspace: "web", title: "Beds" });
  assert.ok(plain(team.foot).includes("Beds") && !plain(team.foot).includes("web"), "only an explicit workspace is repeated");
  assert.doesNotMatch(team.options, /data-command="preview"/, "no empty preview request");
  assert.doesNotMatch((await draw({ role: "  " })).directory(), /data-command="preview"/);
  assert.match((await draw({ role: "writer" })).directory(), /data-command="preview"/);
});

test("options are offered only where there is something to say, and a title in them is read on the button", async () => {
  const offered = async (draft: Partial<Draft>) => plain((await draw(draft)).foot.match(/<button[^>]*data-command="opening".*?<\/button>/s)?.[0] ?? "").trim();
  assert.equal(await offered({}), ui("tasks.options"));
  assert.equal(await offered({ title: "Beds" }), "Beds");
  assert.equal(await offered({ direct: true, role: "writer" }), ui("start.options"), "a room of the assistant's own is named there");
  assert.equal(await offered({ direct: true, role: "writer", workspace: "club" }), "", "a workspace that was chosen has its room beside it, so nothing is left to open");
});

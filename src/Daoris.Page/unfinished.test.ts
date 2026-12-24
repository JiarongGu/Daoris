// What was left unfinished where somebody new comes in (note 226): told beside the talk with them and on their card, and gone on with at a press, never by itself.
import assert from "node:assert/strict";
import { after, test } from "node:test";
import { createElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { createServer } from "vite";
import { askedAt, cardWords, takingOn } from "./src/core/calling.ts";
import { formOf, steering, taskControls } from "./src/core/tasks.ts";
import { at, beside, leftAt, successorFor, takeOn, waysOf } from "./src/core/unfinished.ts";
import { Store } from "./src/core/store.ts";
import { row, taskRow } from "./src/gallery/row.ts";
import type { BoardTask, Permission, PressRequest, Row, SettingsView } from "./src/gen/views.ts";
import { components } from "./vite.config.ts";

const server = await createServer({ configFile: false, root: import.meta.dirname.replaceAll("\\", "/"), logLevel: "error", esbuild: { jsx: "automatic" }, resolve: components,
  optimizeDeps: { noDiscovery: true, include: [] }, server: { middlewareMode: true, hmr: false, ws: false, watch: null } });
after(() => server.close());
const page = (path: string) => server.ssrLoadModule(path);
const [{ Speaking }, { setLanguage }, { Unfinished }, { Companions }, { TaskForm }] = await Promise.all(["/src/assistant/speaking.tsx", "/src/core/translate.ts", "/src/organisms/unfinished.tsx",
  "/src/organisms/companions.tsx", "/src/molecules/task.tsx"].map(page));
const drawn = (store: Store, what: unknown, props: object) => renderToStaticMarkup(createElement(Speaking, { store }, createElement(what as never, { store, visit() {}, ...props })));
const plain = (html: string) => html.replace(/<[^>]+>/g, " ").replace(/\s+/g, " ");

const companions = ["Wren", "Rook"].map(name => ({ id: name.toLowerCase(), name, instructions: "Listens first." }));
const settings = { companions, regulars: [{ workspace: "club", people: [{ companion: "rook", role: "guide" }] }], casts: [["writer", "Meadow", "Summer"], ["guide", "Grove", "Autumn"], ["host", "Grove", "Autumn"]].map(([role, provider, model]) => ({ role, cast: { provider, model }, next: [] })),
  settings: [], scopes: [], general: {}, selected: { id: "machine", kind: "person", name: "" } } as unknown as SettingsView;
const asked = (session: string, companion: string) => ({ seq: 1, request: { session, role: "host", companion, place: { workspace: "club", names: [] }, folder: "", brief: "", lessons: [] }, resolved: { provider: "Grove", model: "Autumn" } }) as unknown as Row["evidence"];
const work = (id: string, text: string, fields: Partial<Row>, more: Partial<BoardTask> = {}, workspace = "club") => taskRow(id, text, "2026-05-01T09:00:00Z", { section: "needsYou", signal: "you", groups: { workspace, role: "writer" }, acts: ["note", "claim", "reassign"],
  detail: { key: "views.now.failed", args: { why: "the account ran out" } }, ...fields }, { role: "writer", companion: "wren", workspace, revision: 7, brief: text, ...more });

const talk = row("session/9", "session", { text: "Getting to know the club", section: "earlier", signal: "rest", groups: { workspace: "club", role: "host" }, acts: ["send", "split"], evidence: asked("9", "rook") });
const rows = () => [talk, row("place/home", "page"), row("settings", "settings", { acts: ["read"] }), row("sessions", "list", { children: ["session/9", "task/1", "task/2", "task/3"] }),
  work("1", "Open day notice", {}),
  work("2", "Seat plan", { section: "active", signal: "live", acts: ["note", "reassign"], detail: { key: "views.now.working", args: { who: "Orchard" } } }, { holder: "session/4" }),
  work("3", "Bus times", { section: "active", signal: "rest", acts: ["note", "reassign"], detail: { key: "views.now.parts", args: { number: "1" } } }, { blockers: [{ words: { key: "tasks.wait.task" }, target: "task/2" }] }),
  work("4", "Thank-you cards", { section: "earlier", signal: "ok", acts: ["note"] }),
  work("5", "Pond survey", {}, {}, "reed"),
  work("6", "Rook's own list", {}, { companion: "rook" }),
  work("7", "Raffle rules", { groups: { workspace: "club", room: "stage", role: "writer" }, at: "2026-05-01T08:00:00Z" }),
];

async function open(place = "session/9") {
  const sent: PressRequest[] = [];
  const store = new Store(async () => ({ status: { stream: 1, revision: 1, ready: true, asks: [], receipts: [], places: [] }, snapshot: { place, seq: 1, rows: rows() } }) as never, paint => paint(),
    async () => { throw Error("unused"); }, async request => {
      sent.push(request);
      return { retryable: false, ...request.verb === "read" ? { settings } : { outcome: { key: "tasks.done.reassign" } } };
    });
  await store.open({ place });
  await Promise.all([store.roles.ask({}), store.roles.ask({ workspace: "club" })]);
  Object.assign(store.read(), { settings });
  return { store, sent: () => sent.filter(({ verb }) => verb === "reassign") };
}

test("what nobody goes on with where a newcomer is stands beside the talk, and is given to them as what they are there or in the role the task has", async () => {
  const { store, sent } = await open(), here = store.read().rows.get("session/9")!;
  // Work somebody is at, that waits for its own parts, that is over, that is elsewhere or that is theirs already is not offered.
  assert.deepEqual(leftAt(store, beside(here), "rook").map(({ id }) => id), ["task/1", "task/7"]);
  assert.deepEqual(leftAt(store, at([{ workspace: "club", room: "stage" }]), "rook").map(({ id }) => id), ["task/7"]);
  assert.equal(sent().length, 0, "looking gives nobody anything");
  for (const [language, title, give] of [["en", /Left unfinished here/, /aria-label="Let Rook go on with Open day notice"/], ["zh-Hans", /这里没做完的/, /aria-label="让 Rook 接着做「Open day notice」"/]] as const) {
    setLanguage(language);
    const html = drawn(store, Unfinished, { row: here });
    assert.match(plain(html), title);
    assert.match(plain(html), /Open day notice.*the account ran out/);
    assert.match(html, give);
    assert.doesNotMatch(plain(html), /Seat plan|Pond survey|Bus times/);
  }
  setLanguage("en");
  // Each way names the role and what it runs on there, before anything is pressed. Their own comes first.
  const task = store.read().rows.get("task/1")!, ways = waysOf(store, task, { companion: "rook", role: "host" });
  assert.deepEqual(ways.map(({ role, cast, kept }) => [role, cast?.provider, cast?.model, kept]), [["host", "Grove", "Autumn", false], ["writer", "Meadow", "Summer", true]]);
  await takeOn(store, task, { companion: "rook", role: ways[0]!.role });
  assert.deepEqual(sent().map(({ row, version, payload }) => [row, version, payload]), [["task/1", 7, { companion: "rook", role: "host" }]]);
  // Once handed over, the live list can send just the heading while the details belong to the task page.
  store.read().rows.set("task/1", { ...task, task: undefined, acts: [] });
  assert.doesNotMatch(plain(drawn(store, Unfinished, { row: here })), /Open day notice/);
  // It stays in sight with what became of the press, though it is theirs now.
  store.read().rows.set("task/1", work("1", "Open day notice", { section: "active", signal: "live", detail: { key: "views.now.starting" } }, { companion: "rook" }));
  assert.match(plain(drawn(store, Unfinished, { row: here })), /Open day notice/);
});

// The same rule as the host's (WorkService.Here): two folders are not one place for having no workspace either.
test("beside a talk in a folder stands the work of that folder alone, and beside one without any place all that has no project, with where it is", async () => {
  const { store } = await open(), place = (id: string, groups: Row["groups"]) => row(id, "session", { groups: { role: "host", ...groups } as Row["groups"], evidence: { ...asked(id.slice(8), "rook"), request: { ...asked(id.slice(8), "rook").request!, place: { names: [] } } } });
  const put = (id: string, text: string, groups: object) => store.read().rows.set("task/" + id, work(id, text, { groups: { role: "writer", ...groups } as Row["groups"] }, { workspace: undefined }));
  store.read().rows.clear();
  put("50", "Prune the roses", { repository: "D:\\Garden" });
  put("51", "Paint the door", { repository: "D:/Club" });
  put("52", "Write to Ann", {});
  put("53", "Count the chairs", { repository: "D:/Club", workspace: "lake" });
  put("54", "Mend the test", { repository: "lib" });
  const seen = (groups: object) => leftAt(store, beside(place("session/60", groups as Row["groups"])), "rook").map(({ id }) => id).sort();
  assert.deepEqual(seen({ repository: "d:/club/" }), ["task/51"]);
  assert.deepEqual(seen({ repository: "D:/Garden" }), ["task/50"]);
  assert.deepEqual(seen({ repository: "D:/Elsewhere", workspace: "lake" }), ["task/53"], "a workspace is said by name");
  assert.deepEqual(seen({ repository: "lib" }), ["task/54"]);
  assert.deepEqual(seen({}), ["task/50", "task/51", "task/52"]);
  setLanguage("en");
  const all = plain(drawn(store, Unfinished, { row: place("session/61", {} as Row["groups"]) }));
  assert.match(all, /Prune the roses.*D:\\Garden/);
  assert.doesNotMatch(plain(drawn(store, Unfinished, { row: place("session/62", { repository: "D:/Club" } as Row["groups"]) })), /Garden|D:\/Club/, "in its own folder nobody has to be told which");
});

test("the card of a companion names what is unfinished at each place they were given", async () => {
  const { store } = await open("settings");
  store.actions.edit("settingsSearch", { key: "rook" });
  const card = drawn(store, Companions, { view: store.read().settings!, query: "" });
  assert.match(plain(card), /club.*Left unfinished here.*Open day notice/);
  assert.match(card, /aria-label="Let Rook go on with Open day notice"/);
  // On their card they are what the project has them for. Somebody the project says nothing of has only the role the task has.
  const task = store.read().rows.get("task/1")!, roles = (companion: string) => waysOf(store, task, { companion }).map(({ role }) => role);
  assert.deepEqual([roles("rook"), roles("moss")], [["guide", "writer"], ["writer"]]);
  store.actions.edit("settingsSearch", { key: "wren" });
  assert.doesNotMatch(plain(drawn(store, Companions, { view: store.read().settings!, query: "" })), /Left unfinished/, "they have no project yet");
});

test("on its own page a task is given to somebody else in a form that says who stops and what stays", async () => {
  const { store, sent } = await open("task/2"), task = store.read().rows.get("task/2")!;
  assert.ok(taskControls(task).brakes.includes("reassign"));
  assert.ok(store.tasks.begin(task, "reassign"));
  setLanguage("en");
  const form = () => drawn(store, TaskForm, { row: task, slots: ["next", "brakes", "more"] });
  assert.match(plain(form()), /Give to someone else.*Seat plan.*goes on from where it is/);
  assert.match(form(), /<button[^>]*(?:disabled|aria-disabled="true")[^>]*>(?:<[^>]+>)*Confirm/, "nobody is chosen yet");
  const draft = () => store.actions.draft(formOf(task.id)), choose = (companion?: string) => store.actions.edit(formOf(task.id), successorFor(store, task, draft(), companion));
  choose("rook");
  assert.match(plain(form()), /Goes on as guide, on Grove · Autumn\. It was writer, on Meadow · Summer\..*Keep writer/);
  store.actions.edit(formOf(task.id), { role: "host" });
  choose("wren");
  assert.equal(draft().role, "host", "a role the person picked stays with the next one");
  store.actions.edit(formOf(task.id), { role: "writer" });
  choose("rook");
  assert.equal(draft().role, "guide", "the role of the task is a suggestion until it is asked for again");
  store.actions.edit(formOf(task.id), { role: "writer", text: "Keep the front row free." });
  assert.match(plain(form()), /Goes on as writer, on Meadow · Summer\./);
  assert.doesNotMatch(plain(form()), /Keep writer/);
  await store.tasks.submit(task, "reassign");
  assert.deepEqual(sent().map(({ version, payload }) => [version, payload]), [[7, { companion: "rook", role: "writer", text: "Keep the front row free." }]]);
});

test("a companion who asks to take work on is told by its name, and not by its number", async () => {
  const { store } = await open(), { rows, settings: known } = store.read();
  const ask = (input: object) => ({ seq: 30, version: 31, kind: "act.reassign@1", subject: "9", session: "9", action: { key: "door.reassign" }, input: JSON.stringify({ task: "1", ...input }), doors: ["reassign"], choices: [] }) as unknown as Permission;
  const card = ask({ text: "Move it to the hall." }), { roles } = store.roles.at({ workspace: "club" });
  setLanguage("en");
  assert.match(cardWords(card, rows, known).title, /Hand off or take on unfinished work/);
  assert.equal(cardWords(card, rows, known).preview, "Open day notice · Go on as host · Move it to the hall.");
  // Before the person says yes the card tells the model too, and says so where it is not the one they are talking with.
  assert.equal(takingOn(card, rows, known, roles), "Open day notice · Go on as host · Grove · Autumn · Move it to the hall.");
  assert.equal(takingOn(ask({ role: "writer" }), rows, known, roles), "Open day notice · Go on as writer · on Meadow · Summer, not Grove · Autumn as now");
  assert.equal(takingOn(ask({ companion: "wren" }), rows, known, roles), "Open day notice · Wren · Go on as writer · on Meadow · Summer, not Grove · Autumn as now");
  rows.set("session/9", { ...talk, within: "task/2" });
  const own = ask({ task: undefined, companion: "wren", role: "writer" });
  assert.equal(askedAt(own, rows)?.workspace, "club");
  assert.match(takingOn(own, rows, known, roles)!, /^Seat plan · Wren · Go on as writer · on Meadow/);
  assert.equal(takingOn({ ...own, kind: "act.note@1" }, rows), undefined);
});

test("a long list opens to its last line on the card and beside the talk", async () => {
  const { store } = await open("settings"), names = Array.from({ length: 25 }, (_, i) => `Piece ${i + 1}`);
  names.forEach((name, i) => store.read().rows.set("task/" + (100 + i), work(String(100 + i), name, {})));
  store.actions.edit("settingsSearch", { key: "rook" });
  setLanguage("en");
  const card = drawn(store, Companions, { view: store.read().settings!, query: "" });
  assert.match(card, /<button[^>]*aria-expanded="false"[^>]*>(?:<[^>]+>)*24 more/, "the rest is a press away and not only counted");
  const beside = drawn(store, Unfinished, { row: store.read().rows.get("session/9")! });
  for (const name of names) assert.ok(beside.includes(name), name);
});

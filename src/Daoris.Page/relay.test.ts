// Work handed on from a request or from a conversation with one agent, as the page tells and does it: where a part goes, what is sent for it, who has it now, and the way there and back.
import { test } from "node:test";
import assert from "node:assert/strict";
import { createElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { createServer } from "vite";
import { row, stepRow, taskRow } from "./src/gallery/row.ts";
import type { PressReply, PressRequest, Row } from "./src/gen/views.ts";
import type { Store as Held } from "./src/core/store.ts";
import { components } from "./vite.config.ts";

const vite = await createServer({ configFile: false, root: import.meta.dirname, esbuild: { jsx: "automatic" }, resolve: components, optimizeDeps: { noDiscovery: true, include: [] },
  server: { middlewareMode: true, hmr: false, ws: false, watch: null } });
const [{ Store }, { formOf, handable }, { canName, elsewhere, movedTo, openings, spotKey, spotOf, spots }, { storyOf }, { awayOf }, { Place }, { TaskForm }, { Speaking }, { setLanguage, short, ui }, { activityOf, entriesOf }, { worksOf }, { team }, { waitsIn }, { Overview }, { handOut, offersOf }, { Overview: OutputShelf }, { openWeekend }] = await Promise.all(
  ["core/store.ts", "core/tasks.ts", "core/handing.ts", "assistant/story.ts", "assistant/relay.ts", "assistant/room.tsx", "molecules/task.tsx", "assistant/speaking.tsx", "core/translate.ts", "assistant/entries.ts", "assistant/works.ts", "core/team.ts", "core/navigation.ts", "organisms/overview.tsx", "core/pressing.ts", "organisms/outputs.tsx", "gallery/weekend.ts"]
    .map(path => vite.ssrLoadModule("/src/" + path))).finally(() => vite.close()) as Record<string, any>[] as any;

const at = "2026-12-01T04:12:00Z", voice = (name: string) => ({ key: "views.who", args: { name } });
const site = { name: "site", folder: "/work/site", line: "main", workspace: "web" }, garden = { name: "garden", folder: "/work/garden", line: "main" };
const agent = (id: string, within: string, who: string, fields: Partial<Row> = {}) => row("session/" + id, "session", { who, within, section: "active", signal: "live", at, ...fields });

// A request with no repository, in the workspace `club`. One part is at work in a project of another workspace, one came back from a workspace that has no repository.
const steps = [
  stepRow("task/1", 1, "asked", { key: "views.entry.message" }, "person", at, { text: "Write the notice" }),
  stepRow("task/1", 2, "gave", voice("Orchard · Summer"), "move", at, { text: "Rain page" }, { target: "task/2" }),
  stepRow("task/1", 3, "gave", voice("Orchard · Summer"), "move", at, { text: "Last bus" }, { target: "task/3" }),
  stepRow("task/1", 4, "returned", voice("Meadow · Autumn"), "ok", at, { text: "Last bus" }, { target: "task/3" }),
];
const steer = [{ action: "redirect", single: true, count: 2 }];
const lead = (fields: Partial<Row> = {}, given = {}) => taskRow("1", "Open day", at, { section: "active", signal: "live", acts: ["note", "split", "redirect"], children: ["task/2", "task/3"], sessions: ["session/7"],
  groups: { role: "writer", workspace: "club" }, version: 6, ...fields }, { workspace: "club", role: "writer", revision: 4, talk: { row: "task/1", verb: "redirect" }, steering: steer,
  materials: [{ name: "dates.csv", text: "Day\n21\n", revision: 1 }, { name: "map.txt", text: "Hall", revision: 1 }], ...given });
const rain = (fields: Partial<Row> = {}) => taskRow("2", "Rain page", at, { section: "active", signal: "live", detail: { key: "views.now.working", args: { who: "Meadow · Spring" } }, sessions: ["session/8"],
  groups: { repository: "site", workspace: "web", role: "builder" }, acts: ["note"], ...fields }, { repository: "site", workspace: "web", role: "builder", answers: "task/1" });
const bus = taskRow("3", "Last bus", at, { section: "earlier", signal: "ok", detail: { key: "views.now.done" }, sessions: ["session/9"], groups: { role: "transport", workspace: "orchard" } },
  { workspace: "orchard", role: "transport", answers: "task/1", result: { text: "20:05 at the west gate", writer: "9", changes: 0, number: 1, reading: false } });
const people = [agent("7", "task/1", "Orchard · Summer"), agent("8", "task/2", "Meadow · Spring"), agent("9", "task/3", "Meadow · Autumn", { section: "earlier", signal: "ok" })];
const settings = { general: {}, casts: [{ role: "writer" }, { role: "builder" }, { role: "transport" }], settings: [],
  scopes: [{ kind: "workspace", choices: [{ name: "club" }, { name: "site" }] }, { kind: "repository", choices: [{ name: "garden" }, { name: "site" }] }] };

async function open({ place = "task/1", rows = [lead(), rain(), bus, ...people], registered = [site, garden], refuse = false, lines = place === "task/1" ? steps : [] }: { place?: string; rows?: Row[]; registered?: object[]; refuse?: boolean; lines?: Row[] } = {}) {
  const sent: PressRequest[] = [];
  const all = [...rows, ...lines, row("place/" + place, "page", { children: lines.map(({ id }) => id) }), row("sessions", "list", { children: rows.filter(({ id, task }, i) => !i || id.startsWith("task/") && !task?.answers).map(({ id }) => id) }), row("settings", "settings"),
    ...registered.map(repository => row("map/" + (repository as typeof site).name, "repository", { repository: repository as typeof site }))];
  const store: Held = new Store(async (request: { place: string }) => ({ status: { stream: 1, revision: 1, ready: true, asks: [] }, snapshot: { place: request.place, seq: 1, rows: all } }), (paint: () => void) => paint(),
    async () => { throw Error("unused"); }, async (request: PressRequest): Promise<PressReply> => {
      if (request.verb === "read") return { retryable: false, settings } as unknown as PressReply;
      if (request.verb === "split") sent.push(JSON.parse(JSON.stringify(request)));
      return refuse && request.verb === "split" ? { retryable: false, refusal: { words: { key: "tasks.changed" } } } : { retryable: false };
    });
  await store.open({ place });
  await new Promise(resolve => setTimeout(resolve));
  const here = () => store.read().rows.get(place)!, form = formOf(place) as string;
  return { store, sent, here, form, parts: () => store.actions.draft(form).parts! };
}
const drawn = (store: Held, element: unknown, props: object) => renderToStaticMarkup(createElement(Speaking, { store }, createElement(element as never, { store, ...props } as never))).replaceAll("&#x27;", "'");
const plain = (html: string) => html.replace(/<[^>]+>/g, " ").replace(/\s+/g, " ");

test("a part goes to a project, a workspace or one opened for it, and Work gets exactly the fields that say so", async () => {
  const { store, sent, here, form, parts } = await open();
  assert.ok(store.tasks.begin(here(), "split"));
  assert.equal(parts().length, 1, "one thing to hand on is one part");
  const send = async (spot: object, more: object = {}) => {
    store.actions.edit(form, { parts: [{ ...movedTo(store, here(), parts()[0], spot), brief: "Ask the hall\nIs it free on Saturday?", title: "", ...more }] });
    await store.tasks.submit(here(), "split", () => store.actions.edit(form));
    const [child] = (sent.at(-1)!.payload as { children: object[] }).children;
    store.tasks.begin(here(), "split");
    return child;
  };
  const words = { title: "Ask the hall", brief: "Ask the hall\nIs it free on Saturday?" };
  assert.deepEqual(await send({ kind: "here" }), { ...words, role: "writer" });
  assert.deepEqual(await send({ kind: "project", name: "garden" }), { ...words, role: "builder", repository: "garden" }, "its registration says which workspace it is in");
  assert.deepEqual(await send({ kind: "workspace", name: "orchard" }, { role: "transport", materials: ["dates.csv"] }), { ...words, role: "transport", workspace: "orchard", materials: ["dates.csv"] });
  assert.deepEqual(await send({ kind: "new", name: "fair", as: "workspace" }), { ...words, role: "writer", workspace: "fair" }, "a new place needs no repository");
  assert.deepEqual(await send({ kind: "room", name: "stage", workspace: "club" }), { ...words, role: "writer", workspace: "club", room: "stage" }, "a room is always named with the workspace it is in");
  assert.deepEqual(await send({ kind: "new", name: "kiosk", as: "room" }), { ...words, role: "writer", workspace: "club", room: "kiosk" }, "a new room needs nothing but its name");
  assert.deepEqual(await send({ kind: "new", name: "fair", as: "repository" }, { title: "The fair" }), { ...words, title: "The fair", role: "builder", repository: "fair", workspace: "club", create: true }, "a repository is made in the workspace of the request");
  assert.deepEqual([sent[0]!.row, sent[0]!.version], ["task/1", 6], "for the row as it stood");
  const alone = lead({ groups: { role: "writer" } }, { workspace: undefined });
  assert.equal(movedTo(store, alone, { title: "", brief: "", role: "" }, { kind: "new", name: "fair", as: "repository" }).workspace, "fair", "without a workspace the project is one of its own");
});

test("the places offered are the ones on record, each told apart, and a name nobody has yet opens a new one", async () => {
  const { store, here } = await open(), key = ({ kind, name }: { kind: string; name?: string }) => [kind, name].filter(Boolean).join("/");
  assert.deepEqual(spots(store, here()).map(key), ["here", "project/site", "project/garden", "workspace/orchard", "workspace/site", "workspace/web"], "a project and a workspace of one name are two places, and the request's own workspace is `here`");
  const spot = (part: object) => spotOf(store, here(), { title: "", brief: "", role: "", ...part });
  assert.deepEqual([{}, { repository: "site" }, { workspace: "orchard" }, { workspace: "fair" }, { workspace: "club", repository: "fair", create: true }].map(part => key(spot(part))),
    ["here", "project/site", "workspace/orchard", "new/fair", "new/fair"]);
  const within = lead({ groups: { role: "builder", repository: "site", workspace: "web" } }, { repository: "site", workspace: "web" });
  assert.deepEqual(spots(store, within).map(key), ["here", "project/garden", "workspace/club", "workspace/orchard", "workspace/site", "workspace/web"], "beside a project's own line stands a room of its workspace");
  assert.deepEqual(["fair", "春季 市集", "", " ", "a/b", "a\\b", "..", "a:b"].map(canName), [true, true, false, false, false, false, false, false]);
  const unlisted = await open({ registered: [] });
  assert.deepEqual(spots(unlisted.store, unlisted.here()).filter(({ kind }: { kind: string }) => kind === "project").map(key), ["project/garden", "project/site"], "a page that is sent no registrations goes by the settings");
});

test("a role follows the place until the person names one, and nothing goes out without words and a role", async () => {
  const { store, here } = await open(), part = { title: "", brief: "", role: "writer" };
  const there = movedTo(store, here(), part, { kind: "project", name: "garden" });
  assert.equal(there.role, "builder");
  assert.equal(movedTo(store, here(), there, { kind: "here" }).role, "writer");
  assert.equal(movedTo(store, here(), part, { kind: "workspace", name: "orchard" }).role, "transport", "who did the last work there");
  assert.equal(movedTo(store, here(), { ...part, role: "editor" }, { kind: "project", name: "garden" }).role, "editor");
  assert.deepEqual([[part], [{ ...part, brief: "Go" }], [{ ...part, brief: "Go", role: " " }], []].map(handable), [false, true, false, false]);
});

test("what was typed under the conversation goes along, and leaves the box only when it has gone out", async () => {
  const refused = await open({ refuse: true }), words = "Is the hall free on Saturday?";
  refused.store.actions.edit("task/1", { text: words });
  refused.store.tasks.begin(refused.here(), "split");
  assert.equal(refused.parts()[0]!.brief, words);
  assert.equal(refused.store.actions.draft("task/1").text, words, "putting the form away loses nothing");
  await refused.store.tasks.submit(refused.here(), "split");
  assert.deepEqual([refused.store.actions.draft("task/1").text, refused.parts()[0]!.brief], [words, words], "a refusal keeps both");
  const taken = await open();
  taken.store.actions.edit("task/1", { text: words });
  taken.store.tasks.begin(taken.here(), "split");
  taken.store.actions.edit(taken.form, { parts: [{ ...taken.parts()[0]!, brief: words + " And on Sunday?" }] });
  await taken.store.tasks.submit(taken.here(), "split");
  assert.equal(taken.store.actions.draft("task/1").text, "", "sent, though they were changed on the way");
  taken.store.tasks.begin(taken.here(), "split");
  taken.store.actions.edit("task/1", { text: "Another thing" });
  await taken.store.tasks.submit(taken.here(), "split");
  assert.equal(taken.store.actions.draft("task/1").text, "Another thing", "what was typed since stays");
});

for (const lang of ["en", "zh-Hans"]) test(lang + " the conversation tells who has each part, in which project, and that its result comes back here", async () => {
  setLanguage(lang);
  const { store, here } = await open(), { rows } = store.read(), { entries, leads } = storyOf(here(), rows);
  const cards = entries.flatMap((entry: any) => entry.kind === "handoff" ? [entry.handoff] : []);
  assert.deepEqual(cards.map((card: any) => [card.to.name, card.state, card.acts]), [["Meadow", "working", ["open"]], ["Meadow", "returned", ["open"]]]);
  const sameMaker = new Map(rows);
  sameMaker.set("session/8", agent("8", "task/2", "Orchard · Spring"));
  const first = storyOf(here(), sameMaker).entries.find((entry: any) => entry.kind === "handoff") as any;
  assert.deepEqual([first.handoff.from.name, first.handoff.to.name, first.handoff.to.model], ["writer", "builder", "Spring"]);
  assert.ok(cards[0].title.includes("Rain page") && cards[0].title.includes(ui("handout.project", { name: "site" })));
  assert.ok(cards[0].reason.includes(ui("handout.returns")));
  assert.ok(cards[1].title.includes(ui("handout.workspace", { name: "orchard" })) && cards[1].outcome.includes("west gate"));
  assert.deepEqual(cards.map((card: any) => leads.get(card.id)), ["task/2", "task/3"]);
  const beside = taskRow("4", "Seats", at, { groups: { role: "writer", workspace: "club" } }, { workspace: "club", answers: "task/1" });
  assert.equal(elsewhere(beside, here()), undefined, "a part at the same place names none");

  const away = awayOf(here(), rows);
  assert.deepEqual(away.steps.map(({ id, state }: any) => [id, state]), [["task/2", "running"], ["task/3", "done"]]);
  assert.equal(away.now, ui("parts.back", { back: "1", total: "2" }));
  const asking = new Map([...store.read().rows.values()].map(one => [one.id, one.id === "task/2" ? rain({ signal: "you", section: "needsYou", detail: { key: "views.now.asks", args: { who: "Meadow · Spring" } } }) : one]));
  assert.deepEqual([awayOf(here(), asking).state, awayOf(here(), asking).asks], ["needs-you", "task/2"]);
  const done = new Map([...asking].map(([id, one]) => [id, id === "task/2" ? rain({ signal: "ok", section: "earlier" }) : one]));
  assert.equal(awayOf(here(), done), undefined, "nothing is out any more");

  const kept = { views: new Map(), places: new Map() }, page = drawn(store, Place, { id: "task/1", kept, visit() {} }), words = plain(page);
  assert.match(page, /data-command="handout"/);
  for (const told of ["Rain page", ui("handout.project", { name: "site" }), ui("handout.returns"), ui("parts.back", { back: "1", total: "2" }), ui("handout.workspace", { name: "club" })]) assert.ok(words.includes(told), told);
  assert.doesNotMatch(words, /handout\.|views\.|undefined/);

  const kid = await open({ place: "task/2" }), there = plain(drawn(kid.store, Place, { id: "task/2", kept, visit() {} }));
  for (const told of [ui("handout.from", { task: "Open day" }), "site", "builder"]) assert.ok(there.includes(told), told);
  const settled = await open({ place: "task/3" });
  assert.ok(plain(drawn(settled.store, Place, { id: "task/3", kept, visit() {} })).includes(ui("handout.returned", { task: "Open day" })));
});

test("the way to hand work on is there only where the host offers it", async () => {
  setLanguage("en");
  const { store } = await open({ rows: [lead({ acts: ["note", "redirect"] }), rain(), bus, ...people] });
  assert.doesNotMatch(drawn(store, Place, { id: "task/1", kept: { views: new Map(), places: new Map() }, visit() {} }), /data-command="handout"/);
});

for (const lang of ["en", "zh-Hans"]) test(lang + " the form says where a part goes and what will happen there, and asks for nothing more than it needs", async () => {
  setLanguage(lang);
  const { store, here, form, parts } = await open(), draw = () => drawn(store, TaskForm, { row: here(), slots: ["more"] });
  store.tasks.begin(here(), "split");
  Object.assign(store.read(), { settings: { ...store.read().settings, companions: [{ id: "rain", name: "Wren", instructions: "" }] } });
  store.actions.edit(form, { parts: [{ ...parts()[0]!, companion: "rain" }] });
  const one = draw(), confirm = (html: string) => html.match(/<div[^>]*data-confirm[^>]*>(.*?)<\/div>/s)![1]!;
  assert.match(plain(one), /Wren/);
  assert.equal(one.match(/<textarea/g)!.length, 1);
  assert.ok(one.includes(ui("handout.to")) && one.includes(ui("handout.note.room")) && one.includes("dates.csv"));
  assert.ok(!one.includes(ui("tasks.order")) && !one.includes(ui("roles.remove")), "one part has no order");
  assert.match(confirm(one), /disabled/);
  store.actions.edit(form, { parts: [{ ...movedTo(store, here(), parts()[0], { kind: "new", name: "fair", as: "repository" }), brief: "Plan it" }, { ...parts()[0]!, repository: "site", brief: "Build it" }] });
  const two = draw();
  assert.ok(two.includes("fair") && two.includes(ui("handout.as.repository")) && two.includes(ui("handout.note.repository")) && two.includes(ui("handout.note.project", { name: "site" })));
  assert.ok(two.includes(ui("tasks.order")) && two.includes(ui("roles.remove")));
  assert.doesNotMatch(confirm(two).split("</button>")[0]!, /disabled/);
  assert.doesNotMatch(plain(two), /handout\.|undefined/);
});

test("a room is known by its workspace and its name, so two projects can each have one of the same name", async () => {
  const room = (id: string, workspace: string, name: string) => taskRow(id, "Work in " + name, at, { section: "earlier", signal: "ok", groups: { role: "transport", workspace, room: name } }, { workspace, role: "transport" });
  const rows = [lead(), rain(), bus, ...people, room("5", "club", "stage"), room("6", "web", "stage"), room("7", "club", "site")];
  const { store, here, parts } = await open({ rows });
  store.tasks.begin(here(), "split");
  const offered = spots(store, here()).filter(({ kind }: { kind: string }) => kind === "room");
  assert.deepEqual(offered.map(({ name, workspace }: any) => [workspace, name]), [["club", "site"], ["club", "stage"], ["web", "stage"]], "those of this project first");
  assert.equal(new Set(spots(store, here()).map(spotKey)).size, spots(store, here()).length, "no two places are one");
  const fields = (part: object) => spotKey(spotOf(store, here(), { title: "", brief: "", role: "", ...part }));
  assert.notEqual(fields({ workspace: "club", room: "stage" }), fields({ workspace: "web", room: "stage" }));
  assert.notEqual(fields({ workspace: "club", room: "site" }), fields({ repository: "site" }));
  assert.equal(movedTo(store, here(), parts()[0], offered[1]).role, "transport", "who did the last work in that room");
  const inside = lead({ groups: { role: "writer", workspace: "club", room: "stage" } });
  const near = spots(store, inside).map(spotKey);
  assert.ok(!near.includes(spotKey(offered[1])) && near.includes(spotKey(offered[2])), "its own room is `here`, and one of the same name elsewhere is not");
  assert.ok(near.includes(spotKey({ kind: "workspace", name: "club" })), "from a room the work can go back to the project itself");
  assert.equal(elsewhere(rows[4 + people.length - 1]!, inside), undefined);
  const ways = openings(store, here(), "kiosk");
  assert.deepEqual(ways.map(({ as, workspace }: any) => [as, workspace]).slice(0, 4), [["room", undefined], ["workspace", undefined], ["repository", undefined], ["room", "garden"]], "a room of its own project comes first, and one of another is within reach");
  assert.deepEqual(openings(store, here(), "stage").map(spotKey).filter((key: string) => key.startsWith("new/room")).includes(spotKey(ways[0]).replace("kiosk", "stage")), false, "one that is there is chosen, not opened again");
  const over = movedTo(store, here(), parts()[0], ways[3]);
  assert.deepEqual([over.workspace, over.room, spotKey(spotOf(store, here(), over))], ["garden", "kiosk", spotKey(ways[3])]);
  const bare = lead({ groups: { role: "builder", repository: "garden" } }), beds = movedTo(store, bare, parts()[0], openings(store, bare, "beds")[0]);
  assert.deepEqual([beds.workspace, beds.room, beds.repository], ["garden", "beds", undefined], "a project without a workspace has its rooms under its own name");
  store.arrange({ rooms: [{ workspace: "club", room: "attic" }] });
  assert.ok(spots(store, here()).map(spotKey).includes(spotKey({ kind: "room", name: "attic", workspace: "club" })), "one opened at the left that nobody has worked in yet is there too");
  assert.equal(openings(store, lead({ groups: { role: "writer" } }), "kiosk")[0].as, "workspace", "what is in no project opens one, since a room needs one to be in");
  for (const lang of ["en", "zh-Hans"]) {
    setLanguage(lang);
    const told = elsewhere(rows.at(-2)!, inside);
    assert.ok(told.includes("web") && told.includes("stage"), "elsewhere a room is told with its project");
    store.actions.edit(formOf("task/1"), { parts: [{ ...movedTo(store, here(), parts()[0], { kind: "new", name: "kiosk", as: "room" }), brief: "Plan it" }] });
    const page = plain(drawn(store, TaskForm, { row: here(), slots: ["more"] }));
    for (const said of [ui("handout.as.room", { workspace: "club" }), ui("handout.as.workspace"), ui("handout.note.opened", { name: "kiosk", workspace: "club" })]) assert.ok(page.includes(said), said);
  }
});

// A conversation with one agent in the workspace `club`. Of what it handed on, one part is at work in a project, one came back with a file and one was stopped.
const said = (n: number, minute: string, voice: Row["voice"], text: string, words = { key: "views.entry.message" } as Row["words"], fields: Partial<Row> = {}) =>
  row("session/1/entry/" + n, "message", { voice, words, text, since: `2026-12-01T04:${minute}:00Z`, at: `2026-12-01T04:${minute}:00Z`, who: voice === "agent" ? "Orchard · Summer" : undefined,
    evidence: { seq: n, entry: { n, kind: "message" } as never }, ...fields });
// The host pairs the reply with the part that supplied it.
const talked = [said(1, "10", "person", "Prepare the open day"), said(2, "13", "agent", "Three parts went out."), said(3, "20", "other", "20:05 at the west gate", { key: "views.entry.service", args: { name: "work" } },
  { groups: { role: "guide", workspace: "orchard", room: "west" } }),
  said(4, "21", "agent", "The last bus leaves at 20:05.")];
const chat = (fields: Partial<Row> = {}) => row("session/1", "session", { text: "Open day", who: "Orchard · Summer", section: "active", signal: "rest", detail: { key: "views.state.WaitingOnTeam" }, version: 12, at,
  acts: ["send", "split", "stop"], children: ["task/2", "task/3", "task/4"], groups: { workspace: "club" }, ...fields });
const handed = (one: Row, minute: string, fields: Partial<Row> = {}, given = {}): Row =>
  ({ ...one, since: `2026-12-01T04:${minute}:00Z`, answers: "session/1", ...fields, task: { ...one.task!, answers: "session/1", ...given } });
const outside = [handed(rain(), "11", { voice: "person" }), handed(bus, "12", {}, { result: { ...bus.task!.result!, files: [{ name: "timetable.md", bytes: 320 }] } }),
  handed(taskRow("4", "Seats", at, { section: "earlier", signal: "rest", detail: { key: "views.now.stopped" }, groups: { role: "writer", workspace: "club" } }, { workspace: "club", role: "writer" }), "12")];
const direct = (more: Parameters<typeof open>[0] = {}) => open({ place: "session/1", rows: [chat(), ...outside, ...people.slice(1)], lines: talked, ...more });
const file = { name: "photo.png", path: "kept/1", bytes: 9 };

test("one agent asked directly hands work on by the same press, with the words and the files of its box", async () => {
  const { store, sent, here, form, parts } = await direct(), words = "Is the hall free on Saturday?";
  store.actions.edit("session/1", { text: words, quotes: [{ text: "From ten" }], materials: [{ name: "photo.png", text: "", file }, { name: "notes.txt", text: "Ask twice" }] });
  handOut(store, here()).run();
  assert.equal(store.pane()?.tab, "work", "the form stands beside the conversation");
  assert.deepEqual(parts(), [{ title: "", brief: "> From ten\n\n" + words, role: "writer", materials: ["photo.png", "notes.txt"] }], "without a role of its own the work gets the usual one");
  assert.equal(store.actions.draft("session/1").text, words, "putting the form away loses nothing");
  store.actions.edit(form, { parts: [{ ...movedTo(store, here(), parts()[0], { kind: "room", name: "stage", workspace: "club" }), title: "The hall", materials: ["photo.png"] }] });
  await store.tasks.submit(here(), "split");
  const [{ row: from, version, payload }] = sent as [any];
  assert.deepEqual([from, version], ["session/1", 12]);
  assert.deepEqual(payload.children, [{ title: "The hall", brief: "> From ten\n\n" + words, role: "writer", workspace: "club", room: "stage", materials: ["photo.png"] }]);
  assert.deepEqual(payload.materials, [{ name: "photo.png", text: "", file }], "only what a part takes along is sent");
  const left = store.actions.draft("session/1");
  assert.deepEqual([left.text, left.quotes, left.materials?.map(({ name }) => name)], ["", undefined, ["notes.txt"]], "what stayed behind is still in the box");
});

test("a refusal keeps the words of the conversation, an answer to its question is not taken for work, and only one that may hands on", async () => {
  const refused = await direct({ refuse: true });
  refused.store.actions.edit("session/1", { text: "Ask the hall" });
  refused.store.tasks.begin(refused.here(), "split");
  await refused.store.tasks.submit(refused.here(), "split");
  assert.deepEqual([refused.store.actions.draft("session/1").text, refused.parts()[0]!.brief], ["Ask the hall", "Ask the hall"]);
  assert.deepEqual(refused.store.tasks.feedback("session/1"), ["split"], "what else was pressed there is told where it was pressed");
  const asking = await direct({ rows: [chat({ question: "Which day?" }), ...outside] });
  asking.store.actions.edit("session/1", { text: "Saturday" });
  asking.store.tasks.begin(asking.here(), "split");
  assert.equal(asking.parts()[0]!.brief, "");
  const over = await direct({ rows: [chat({ acts: ["send"] }), ...outside] });
  assert.equal(handOut(over.store, over.here()), undefined);
  assert.ok(!over.store.tasks.begin(over.here(), "split"));
  assert.doesNotMatch(drawn(over.store, Place, { id: "session/1", kept: { views: new Map(), places: new Map() }, visit() {} }), /data-command="handout"/);
  assert.ok(offersOf(refused.store, refused.here()).find(({ verb }: any) => verb === "split").opens, "it asks for more before anything is sent");
});

test("the conversation and its task open one participant list even when the overview hides the group", async () => {
  setLanguage("en");
  const { store, here } = await direct({ rows: [chat({ latest: "Meet at **the bridge**" }), ...outside, ...people.slice(1)] }), { rows } = store.read();
  const members = team(rows, here().id);
  const look = { rails: { session: { order: [], hidden: ["rail/team"] } }, folded: { "rail/team": true } };
  store.arrange(look);
  const header = drawn(store, Place, { id: here().id, kept: { views: new Map(), places: new Map() }, visit() {} }).split("</header>")[0]!;
  assert.ok(header.includes('data-command="participants"') && header.includes(">" + members.length + "<"), "one count for every participating session");
  store.choosePane({ tab: "team" });
  const shown = drawn(store, Overview, { visit() {} });
  assert.ok(shown.includes('data-rail-section="rail/team"') && !shown.includes("rail/parts"));
  assert.ok(shown.includes('data-rail-stop="" aria-expanded="true"') && !shown.includes("du-context-rail-more"));
  assert.ok(shown.includes("Meet at the bridge") && !shown.includes("**the bridge**"), "read the latest words without the markup");
  assert.ok(!shown.includes('data-command="overview"'), "the tab already takes us back");
  assert.deepEqual(store.look().rails, look.rails);
  assert.deepEqual(store.look().folded, look.folded);
});

test("a short direct reply shares one line with handoff and keeps the project and full folder within reach", async () => {
  setLanguage("zh-Hans");
  const folder = "D:/material/weekend/188";
  const { store } = await direct({ rows: [chat({ folder, groups: { workspace: "club", room: "stage" }, children: [] })] });
  const page = drawn(store, Place, { id: "session/1", kept: { views: new Map(), places: new Map() }, visit() {} });
  assert.ok(page.includes('data-command="handout"') && page.includes('data-line="true"'), "handing on leaves room to write on the same line");
  const foot = page.slice(page.indexOf('class="du-prompt-foot"'));
  assert.ok(foot.includes('data-command="work-folder"') && foot.includes(folder));
  assert.ok(plain(foot).includes("club / stage") && !plain(foot).includes(folder));
});

test("an assistant conversation names its own folder and leaves the model to the dock", async () => {
  setLanguage("en");
  const folder = "D:/desk/conversations/188", resolved = { provider: "Orchard", model: "Summer" };
  const request = { folder, own: true, session: "1", brief: "Open day", role: "guide", readOnly: false, sources: [], place: { names: [] }, lessons: [], readerDoors: [], readerMay: [], avoid: [] };
  const { store } = await direct({ rows: [chat({ folder, groups: { role: "guide" }, children: [], evidence: { request, resolved } })] });
  const page = drawn(store, Place, { id: "session/1", kept: { views: new Map(), places: new Map() }, visit() {} });
  const header = page.slice(page.indexOf("du-conversation-header"), page.indexOf("</header>"));
  assert.ok(!plain(header).includes("Summer"));
  const foot = page.slice(page.indexOf('class="du-prompt-foot"'));
  for (const word of ["Conversation files", "Summer"]) assert.ok(plain(foot).includes(word), word);
  assert.ok(!plain(foot).includes("188") && foot.includes(folder));
});

test("a conversation in a project hands on inside that project unless it is told otherwise", async () => {
  setLanguage("en");
  const { store, here, parts } = await direct({ rows: [chat({ groups: { repository: "site", workspace: "web" }, children: [] })] });
  store.tasks.begin(here(), "split");
  assert.deepEqual(parts(), [{ title: "", brief: "", role: "builder" }]);
  assert.ok(!spots(store, here()).map(spotKey).includes("project/site"), "its own project is `here`");
  assert.ok(plain(drawn(store, Overview, { visit() {} })).includes(ui("handout.note.copy")));
  const folder = await direct({ rows: [chat({ groups: { repository: "D:/plans" }, children: [] })] });
  folder.store.tasks.begin(folder.here(), "split");
  assert.equal(folder.parts()[0]!.role, "writer", "a folder of the person's own is no project");
});

for (const lang of ["en", "zh-Hans"]) test(lang + " a conversation tells what it handed on where it happened, what came back and the way there and back", async () => {
  setLanguage(lang);
  const { store, here } = await direct(), { rows } = store.read(), lines = entriesOf(here(), { rows, receipts: [] });
  assert.deepEqual(lines.entries.map(({ kind }: any) => kind), ["message", "handoff", "handoff", "handoff", "message", "message", "message"], "each stands at the moment it was given");
  const cards = lines.entries.flatMap((entry: any) => entry.kind === "handoff" ? [entry.handoff] : []);
  assert.deepEqual(cards.map(({ from, to, state }: any) => [from.kind, to.name, state]), [["person", "Meadow", "working"], ["agent", "Meadow", "returned"], ["agent", "writer", "failed"]]);
  const alike = new Map([...rows, ...[...rows.values()].filter(({ who }) => who?.startsWith("Meadow")).map(one => [one.id, { ...one, who: here().who }] as [string, Row])]), own = entriesOf(here(), { rows: alike, receipts: [] }).entries.find(({ kind }: any) => kind === "handoff") as any;
  assert.deepEqual([own.handoff.from.kind, own.handoff.to.name, own.handoff.to.model], ["person", "builder", "Summer"], "one that runs on the same model as the agent spoken to is known by its duty");
  const sent = entriesOf({ ...here(), who: "Meadow · Spring" }, { rows, receipts: [] }).entries.flatMap((entry: any) => entry.kind === "handoff" ? [entry.handoff.from] : []);
  assert.deepEqual(sent.map(({ kind, name }: any) => kind === "person" ? kind : name), ["person", "Orchard", "Orchard"], "whoever takes the conversation over later has not handed out what is there already");
  assert.ok(cards[0].title.includes("site") && cards[1].outcome.includes("20:05") && cards[2].outcome.includes(ui("views.now.stopped")));
  assert.ok(cards[1].title.includes("Last bus"));
  assert.deepEqual(cards[1].acts, ["open"], "a returned part can be visited without opening its details first");
  assert.deepEqual(cards[1].items.map(({ kind, label }: any) => [kind, label]), [["branch", ui("attention.task")], ["file", "timetable.md"]]);
  assert.deepEqual(cards.map(({ id }: any) => lines.leads.get(id)), ["task/2", "task/3", "task/4"]);
  const { given, text } = lines.entries.at(-2).message;
  assert.equal(lines.entries.at(-2).message.from.name, "guide · orchard / west");
  assert.deepEqual([given, text], [{ as: ui("talk.returned"), asks: false }, "20:05 at the west gate"], "a reply from the team is not another question from the person");

  assert.equal(awayOf(here(), rows).now, ui("parts.back", { back: "1", total: "3" }) + " · " + ui("parts.lost", { number: "1" }), "one that was stopped brought nothing back");
  assert.equal(activityOf(here(), rows), undefined, "nothing goes on here itself, and the bar of the parts tells the rest");
  const busy = new Map([...rows, ["session/1/turn/2", row("session/1/turn/2", "turn", { since: at })], ["place/session/1", { ...rows.get("place/session/1"), children: [...talked.map(({ id }) => id), "session/1/turn/2"] }]] as [string, Row][]);
  assert.deepEqual(activityOf(chat({ signal: "live", detail: { key: "status.running" }, sessions: ["session/8", "session/9"] }), busy).steps, undefined, "whoever has a part is told of over the box, and not twice");
  const works = worksOf(here(), lines, { items: [], turns: [] }, [], rows);
  assert.deepEqual(works.items.map(({ title, kind }: any) => [title, kind]), [["timetable.md", "document"], ["Last bus", "report"]]);
  assert.equal(works.owners.get(works.items[0].id), "task/3", "a file is read where it was made");
  assert.equal(cards[1].items[1].id, works.items[0].id, "the handoff opens the same file as Outputs");

  const kept = { views: new Map(), places: new Map() }, page = drawn(store, Place, { id: "session/1", kept, visit() {} }), words = plain(page);
  assert.match(page, /data-command="handout"/);
  for (const told of ["Rain page", ui("handout.project", { name: "site" }), ui("parts.lost", { number: "1" })]) assert.ok(words.includes(told), told);
  assert.doesNotMatch(words, /handout\.|views\.|undefined/);
  store.tasks.begin(here(), "split");
  const beside = drawn(store, Overview, { visit() {} });
  assert.equal(beside.match(/<textarea/g)!.length, 1);
  for (const told of [ui("handout.effect"), ui("request.parts"), "Last bus"]) assert.ok(plain(beside).includes(told), told);
  const parts = beside.match(/data-rail-section="rail\/parts".*?<\/section>/s)?.[0] ?? "";
  assert.ok(plain(parts).includes(ui("handout.project", { name: "site" })), "the line names the other project without having to open the task");
  assert.deepEqual([...parts.matchAll(/<button(?=[^>]*data-rail-stop)[^>]*data-command="(task\/[^"]+)"/g)].map(match => match[1]),
    ["task/2", "task/3", "task/4"], "arrow navigation through the rail reaches every part in order");
  assert.doesNotMatch(plain(beside), /handout\.|undefined/);
  store.openPane();
  assert.equal(store.pane()?.tab, "artifacts", "reports from other projects are outputs even when this conversation wrote no files");
  const shelf = plain(drawn(store, OutputShelf, { pane: store.pane(), subject: here(), visit() {}, artifacts: [] }));
  assert.ok(shelf.includes("Last bus") && shelf.includes("20:05") && shelf.includes("timetable.md"), shelf);
  assert.ok(!shelf.includes("Rain page"), "a part still at work has no result to show");

  const kid = await direct({ place: "task/2", lines: [] }), done = await direct({ place: "task/3", lines: [] });
  assert.ok(plain(drawn(kid.store, Place, { id: "task/2", kept, visit() {} })).includes(ui("handout.from", { task: "Open day" })));
  assert.ok(plain(drawn(done.store, Place, { id: "task/3", kept, visit() {} })).includes(ui("handout.returned", { task: "Open day" })));
});

test("whoever works on a part is with the conversation it came from, and a wait there is one of its own", async () => {
  const stuck = handed(rain({ sessions: undefined, signal: "you", section: "needsYou", detail: { key: "views.now.cannotStart", args: { why: "no room" } } }), "11");
  const { store, here } = await direct({ rows: [chat(), stuck, outside[1]!, outside[2]!, ...people.slice(1)] }), { rows } = store.read();
  assert.deepEqual(team(rows, "session/1").map(({ row }: any) => row.id).sort(), ["session/1", "session/9"]);
  assert.ok(!waitsIn({ rows })(here()));
  const waiting = new Map([...rows.values()].map(one => [one.id, one]));
  waiting.set("attention", row("attention", "attention", { children: ["task/2"] }));
  assert.ok(waitsIn({ rows: waiting })(here()), "though nobody has begun on it");
  assert.deepEqual([awayOf(here(), rows).state, awayOf(here(), rows).asks], ["needs-you", "task/2"]);
  const lines = entriesOf(here(), { rows, receipts: [] });
  const card = lines.entries.find(({ id }: any) => lines.leads.get(id) === "task/2");
  assert.equal(card.handoff.state, "needs-you", "the mark on the task agrees with the question under the reply");
});

// Two questions, each with a part of its own, and what came back for the first of them only after the second was asked.
const over = (n: number, minute: string) => row("session/1/turn/" + n, "turn", { since: `2026-12-01T04:${minute}:00Z`, ended: `2026-12-01T04:${minute}:30Z`, state: { key: "status.yielded" } });
const later = (reply: Partial<Row> = {}, more: Row[] = []) => [said(1, "10", "person", "Prepare the open day"), said(2, "13", "agent", "Three parts went out."), over(1, "13"), said(3, "14", "person", "Do we need coats?"), said(4, "15", "agent", "Yes."), over(2, "15"),
  said(5, "20", "other", "20:05 at the west gate", { key: "views.entry.service", args: { name: "work" } }, { groups: { role: "transport", workspace: "orchard" }, returned: { task: "task/3", writer: "9" }, ...reply }), said(6, "21", "agent", "The last bus leaves at 20:05."), ...more];
const givenIn = async (lines: Row[], more: Parameters<typeof open>[0] = {}) => {
  const { store, here } = await direct({ lines, ...more }), drawn = entriesOf(here(), { rows: store.read().rows, receipts: [] });
  return drawn.entries.flatMap((entry: any) => entry.kind === "message" && entry.message.given ? [entry.message.given] : []);
};

test("a late reply is tied to the part whose result it is, and to nothing where the host has not said and more than one could be meant", async () => {
  setLanguage("en");
  assert.deepEqual(await givenIn(later()), [{ as: ui("talk.returned"), asks: false, answers: "session/1/gave/task/3", about: "Last bus" }]);
  // One that ended without a result comes with its own name and place, which can only be one of the parts.
  const lost = { text: "Seats", returned: undefined, groups: { role: "writer", workspace: "club" } };
  assert.deepEqual((await givenIn(later(lost))).map(({ answers, about }: any) => [answers, about]), [["session/1/gave/task/4", undefined]], "its words are its name, so they are not said twice");
  const twin = handed(taskRow("5", "Seats", at, { section: "earlier", signal: "rest", groups: { role: "writer", workspace: "club" } }, { workspace: "club", role: "writer" }), "16");
  assert.deepEqual((await givenIn(later(lost), { rows: [chat({ children: ["task/2", "task/3", "task/4", "task/5"] }), ...outside, twin, ...people.slice(1)] })).map(({ answers, about }: any) => [answers, about]), [[null, undefined]], "two of one name and place are not told apart");
  assert.deepEqual((await givenIn(later({ returned: undefined }))).map(({ answers, about }: any) => [answers, about]), [[null, undefined]], "words that name no part are only a reply");
  const plain = await givenIn(later({ returned: undefined }).filter((_, i) => i < 3 || i > 5));
  assert.deepEqual(plain, [{ as: ui("talk.returned"), asks: false }], "after a single question it can answer nothing else");
  // The part was handed out before the first line that is here.
  const cut = await givenIn([row("session/1/earlier", "earlier"), ...later().slice(3)]);
  assert.deepEqual(cut.map(({ answers, about }: any) => [answers, about]), [[null, "Last bus"]]);
});

test("a colleague's answer goes back to the card of what it was asked", async () => {
  const act = row("session/1/act/a", "act", { did: { does: "other", tool: "ask" }, ended: at }), work = row("work/a", "work", { children: [act.id], since: "2026-12-01T04:11:00Z" });
  const answer = said(5, "20", "other", "Answer to 7\nThe beds face south.", { key: "views.entry.answer" }, { evidence: { seq: 5, entry: { n: 5, kind: "answer" } as never } as never });
  const asked = (line?: string) => row("exchange/7", "exchange", { text: "Which way do the beds face?", signal: "ok", section: "earlier", detail: { key: "views.exchange.answered" }, exchange: { by: "session/1", to: "session/9", help: false, line, reply: answer.id } });
  const told = async (line?: string) => {
    const all = later(), rows = line === undefined ? [] : [asked(line), row("exchanges", "exchanges", { children: ["exchange/7"] })];
    return (await givenIn([all[0]!, work, ...all.slice(1, 6), answer], { rows: [chat({ children: [] }), act, ...rows] })).map(({ answers }: any) => answers);
  };
  assert.deepEqual(await told(act.id), [act.id]);
  assert.deepEqual(await told("session/1/act/z"), [null], "where it was asked is not here");
  assert.deepEqual(await told(), [undefined]);
});

test("a passage the person answered stands over their words again, and leads back only where one line alone can be meant", async () => {
  setLanguage("en");
  const ask = (text: string) => said(7, "30", "person", text), message = async (lines: Row[]) => {
    const { store, here } = await direct({ lines, rows: [chat({ children: [] })] });
    const { message } = entriesOf(here(), { rows: store.read().rows, receipts: [] }).entries.at(-1) as any;
    return [message.text, message.quote && [message.quote].flat().map(({ text, from, message }: any) => [text, from, message])];
  };
  assert.deepEqual(await message(later({}, [ask("> The last bus leaves at 20:05.\n\nIs that sure?")])), ["Is that sure?", [["The last bus leaves at 20:05.", "Orchard", "session/1/entry/6"]]]);
  assert.deepEqual(await message(later({}, [ask("> Three parts\n> went out.\n\n> Bring a lamp.\n\nBoth?")])), ["Both?", [["Three parts\nwent out.", "Orchard", "session/1/entry/2"], ["Bring a lamp.", undefined, undefined]]], "how the words were set on the lines does not matter");
  assert.deepEqual((await message([...later(), said(8, "25", "agent", "The last bus leaves at 20:05, I asked twice."), ask("> The last bus leaves at 20:05\n\nIs that sure?")]))[1], [["The last bus leaves at 20:05", undefined, undefined]], "said twice, nobody knows which was meant");
  assert.deepEqual((await message([row("session/1/earlier", "earlier"), ...later({}, [ask("> Three parts\n\nWhich?")])]))[1], [["Three parts", undefined, undefined]], "a few words can stand in what is not here yet as well");
  assert.deepEqual((await message([row("session/1/earlier", "earlier"), ...later({}, [ask("> The last bus leaves at 20:05.\n\nIs that sure?")])]))[1], [["The last bus leaves at 20:05.", "Orchard", "session/1/entry/6"]]);
  assert.deepEqual(await message(later({}, [ask("a > b\n\nand > c")])), ["a > b\n\nand > c", undefined], "words that quote nothing are left as they are");
});

test("a reply leads to the task it came from", async () => {
  setLanguage("en");
  const { store } = await direct({ lines: later() }), page = drawn(store, Place, { id: "session/1", kept: { views: new Map(), places: new Map() }, visit() {} });
  assert.match(page, /data-late=""/);
  assert.ok(plain(page).includes("Last bus"), "it names the part");
});

// The sample of the gallery: one part came back, one asks the person, one stands at a limit with a part of its own that waits for it, and one was given up.
test("a conversation offers only files Work can hand on and lets a vanished choice be removed", async () => {
  setLanguage("en");
  const { store, here } = await weekend(), form = formOf(here().id);
  handOut(store, here()).run();
  const draw = () => plain(drawn(store, TaskForm, { row: here(), slots: ["more"] }));
  assert.match(draw(), /路线图\.md/);
  const parts = store.actions.draft(form).parts!;
  store.actions.edit(form, { parts: [{ ...parts[0]!, materials: ["周六/路线图.md"] }] });
  const rows = store.read().rows as Map<string, Row>, part = rows.get("task/41")!;
  rows.set(part.id, { ...part, task: { ...part.task!, result: { ...part.task!.result!, answered: undefined, overtaken: { key: "views.result.changed" } } } });
  const changed = draw();
  assert.ok(changed.includes("路线图.md · " + ui("handout.unavailable")));
  assert.doesNotMatch(changed, /集合表\.csv/);
});

const weekend = async (place?: string) => {
  const { store, sent } = await openWeekend(place, (paint: () => void) => paint());
  return { store: store as Held, sent: sent as PressRequest[], here: () => store.read().rows.get(place ?? "session/40") as Row };
};
const group = (html: string, id: string) => html.match(new RegExp(`data-rail-section="rail/${id}".*?</section>`, "s"))?.[0];
const lines = (html = "") => [...html.matchAll(/<li[^>]*class="du-context-rail-row"[^>]*>.*?(?=<li[^>]*class="du-context-rail-row"|$)/gs)].map(([line]) => line);

for (const lang of ["en", "zh-Hans"]) test(lang + " each part stands the same in the conversation, over its box and beside it, and all three count alike", async () => {
  setLanguage(lang);
  const { store, here } = await weekend(), { rows } = store.read(), { entries } = entriesOf(here(), { rows, receipts: [] });
  const cards = entries.flatMap((entry: any) => entry.kind === "handoff" ? [entry.handoff] : []), until = ui("team.until") + " " + short("2026-12-01T13:30:00Z");
  assert.deepEqual(cards.map(({ state }: any) => state), ["returned", "needs-you", "waiting", "failed"], "one at a limit is not at work");
  assert.ok(cards[2].reason.includes(until), cards[2].reason);
  assert.ok(cards[3].outcome.includes("两家都要登录后才报价"), "what its agent said last tells why nothing came");
  const { steps, now } = awayOf(here(), rows);
  assert.deepEqual(steps.map(({ state }: any) => state), ["done", "needs-you", "waiting", "failed"]);
  assert.ok(steps[2].detail.includes(until));
  assert.ok(now.includes("周日的观鸟点"));
  const parts = group(drawn(store, Overview, { visit() {} }), "parts")!, told = lines(parts);
  assert.deepEqual(told.map(line => line.match(/du-conversation-mark" data-state="([\w-]+)"/)?.[1]), ["done", "needs-you", "waiting", "waiting", "failed"], "a part with parts of its own keeps its mark");
  const who = ["Meadow · Summer", "Grove · Autumn", "Meadow · Summer", "builder", "Orchard · Spring"];
  told.forEach((line, i) => assert.equal(plain(line.split("du-context-rail-description")[1]!).split(who[i]!).length, 2, `${who[i]} is named once in: ${plain(line)}`));
  assert.ok(plain(told[2]!).includes(until) && plain(told[4]!).includes("两家都要登录后才报价"));
  const tally = ui("parts.back", { back: "1", total: "4" }) + " · " + ui("parts.lost", { number: "1" });
  assert.ok(plain(parts).includes(tally));
  await store.actions.run("session/52", 1, "send", { text: "2" });
  const after = awayOf(here(), store.read().rows);
  assert.deepEqual([after.now, after.state], [tally, "running"]);
  assert.doesNotMatch(plain(parts), /parts\.|views\.|undefined/);
});

test("the column tells a part once, and lists apart only those who work on what is open", async () => {
  setLanguage("en");
  const { store } = await weekend(), beside = drawn(store, Overview, { visit() {} });
  assert.equal(group(beside, "team"), undefined, "everyone here works on a part, and its line has them");
  assert.match(group(beside, "parts")!, new RegExp(ui("team.stepInto", { who: "Meadow · Summer" })), "the person can step in from the line of the part");
  store.choosePane({ tab: "team" });
  assert.equal(lines(group(drawn(store, Overview, { visit() {} }), "team")).length, 5, "the whole company is one press away");
  const own = await weekend("session/53"), task = drawn(own.store, Overview, { visit() {} });
  assert.deepEqual(lines(group(task, "parts")).map(line => line.match(/data-command="([^"]+)"/)?.[1]), ["task/45"], "a conversation on a task has the lines the task has");
  assert.match(group(task, "parts")!, /du-conversation-mark/);
});

test("the bar says what holds everything up, and finds a question further down", async () => {
  setLanguage("en");
  const { store, here } = await weekend(), rows = new Map(store.read().rows), change = (id: string, fields: Partial<Row>) => rows.set(id, { ...rows.get(id)!, ...fields });
  change("task/42", { section: "earlier", signal: "ok" });
  const { now, state } = awayOf(here(), rows);
  assert.equal(state, "waiting");
  assert.ok(now.startsWith(ui("parts.back", { back: "2", total: "4" })) && now.includes("活动页") && now.includes(ui("team.until")), now);
  change("task/43", { until: undefined, detail: { key: "views.now.waits", args: { task: "Soil readings" } }, task: { ...rows.get("task/43")!.task!, blockers: [{ words: { key: "tasks.wait.task" }, target: "task/9" }] } });
  rows.set("task/9", taskRow("9", "Soil readings", at));
  assert.ok(awayOf(here(), rows).now.includes("活动页 · " + ui("views.now.waits", { task: "Soil readings" })), "a wait for something that was not handed out here is told too");
  change("task/45", { signal: "live" });
  assert.equal(awayOf(here(), rows).state, "running", "a part of a part at work is work under way");
  change("task/45", { signal: "you", section: "needsYou", detail: { key: "views.now.asks", args: { who: "Grove · Autumn" } } });
  assert.deepEqual([awayOf(here(), rows).state, awayOf(here(), rows).asks], ["needs-you", "task/45"]);
});

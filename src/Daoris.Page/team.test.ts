import { test } from "node:test";
import assert from "node:assert/strict";
import { named } from "./src/core/input.ts";
import { Store } from "./src/core/store.ts";
import { chapterOf, storyOf } from "./src/assistant/story.ts";
import { address } from "./src/core/opening.ts";
import { agents } from "./src/core/branches.ts";
import { after, asking, canRun, canStart, crews, dutyOf, handedBy, holds, progress, reach, relay, roster, successor, team, whole } from "./src/core/team.ts";
import { row } from "./src/gallery/row.ts";
import type { OpenReply, OpenRequest, Row, SettingsView } from "./src/gen/views.ts";

type Work = { blockers?: object[]; holder?: string; talk?: object };
const task = (id: string, { blockers = [], holder, talk, ...fields }: Partial<Row> & Work = {}) =>
  row("task/" + id, "task", { text: "Part " + id, section: "active", signal: "live", ...fields,
    task: { blockers, holder, talk } as unknown as Row["task"] });
const agent = (id: string, within: string, fields: Partial<Row> = {}) =>
  row("session/" + id, "session", { who: "Agent " + id, within: "task/" + within, section: "active", signal: "live", ...fields });
const picture = (...list: Row[]) => new Map(list.map(row => [row.id, row]));
const ids = (list: { row: Row }[]) => list.map(member => member.row.id);

// One wish in two parts. The first has a writer and a reader beside it, the second waits for the first and for a person elsewhere.
const garden = picture(
  task("1", { children: ["task/2", "task/3"], sessions: ["session/1", "session/2", "session/3", "session/4", "session/5"], holder: "session/5",
    blockers: [{ words: { key: "tasks.wait.task" }, target: "task/2" }] }),
  task("2", { holder: "session/3" }),
  task("3", { signal: undefined, blockers: [
    { words: { key: "tasks.wait.task" }, target: "task/2" },
    { words: { key: "tasks.wait.task" }, target: "task/9" },
    { words: { key: "tasks.wait.retry" }, next: "2026-12-01T13:00:00Z" },
  ] }),
  task("9", { text: "Soil readings" }),
  agent("1", "2", { section: "earlier", signal: undefined }),
  agent("2", "2", { section: "earlier", signal: undefined }),
  agent("3", "2"),
  agent("4", "2", { signal: undefined }),
  agent("5", "1", { section: "needsYou", signal: "you" }),
  row("sessions", "sessions", { children: ["task/1", "task/9"] }),
);

test("only successful parts count as completed, even when stopped parts move to the same section", () => {
  const parts = picture(task("1", { signal: "ok", section: "earlier" }), task("2", { signal: "rest", section: "earlier" }), task("3"));
  assert.deepEqual(progress(parts, task("0", { children: [...parts.keys()] })), { total: 3, back: 1, lost: 1, asked: 0, answered: 0, waits: 0 });
});

test("a team is read in one order: who waits for the person, who works, who is held, who is through", () => {
  const members = team(garden, "task/1");
  assert.deepEqual(ids(members), ["session/5", "session/3", "session/4", "session/2", "session/1"]);
  assert.deepEqual(members.map(member => member.turn), ["you", "busy", "held", "back", "back"]);
  assert.deepEqual(members.map(member => member.task?.id), [undefined, "task/2", "task/2", "task/2", "task/2"], "only a part is named beside its agent");
  assert.deepEqual(crews(garden).map(crew => [crew.entry.id, ...ids(crew.members)]), [["task/1", "session/5", "session/3", "session/4"]]);
  assert.deepEqual(team(garden, "task/none"), []);
});

test("a conversation the work moved on from says who has it now, and who finished it, past everyone in between", () => {
  const asked = (request: object): Partial<Row> => ({ section: "earlier", evidence: { seq: 9, request: request as Row["evidence"]["request"] } });
  const rows = (fields: object, result?: string) => {
    const lead = task("1", { sessions: ["session/1", "session/2", "session/3", "session/4", "session/5"], ...fields });
    if (result) lead.task!.result = { writer: result } as NonNullable<Row["task"]>["result"];
    return picture(lead, agent("1", "1", { section: "earlier", signal: "fail" }), agent("2", "1", asked({})), agent("3", "1"),
      agent("4", "1", asked({ readOnly: true })), agent("5", "1", asked({ parent: { session: "3" } })), row("session/9", "session", { section: "earlier" }));
  };
  const next = (all: ReturnType<typeof rows>, id: string) => { const found = successor(all, all.get("session/" + id)!); return found && [found.row.id, found.done]; };
  const held = rows({ holder: "session/3" });
  assert.deepEqual(["1", "2", "3"].map(id => next(held, id)), [["session/3", false], ["session/3", false], undefined]);
  assert.deepEqual(["4", "5", "9"].map(id => next(held, id)), [undefined, undefined, undefined], "whoever read or helped never had the work, and a conversation of its own went nowhere");
  assert.deepEqual(next(rows({ section: "earlier" }, "3"), "1"), ["session/3", true]);
  assert.equal(next(rows({}), "1"), undefined, "nobody has taken it up yet");
  const wrote = (overtaken?: object) => { const all = rows({}, "3"); Object.assign(all.get("task/1")!.task!.result!, { overtaken }); return next(all, "1"); };
  assert.deepEqual([wrote(), wrote({ key: "views.result.changed" })], [["session/3", true], undefined], "whoever wrote a version the request has moved past did not finish it");
});

test("what holds a task up leaves out its own parts, what holds one of them and what the person is asked", () => {
  assert.deepEqual(holds(garden, "task/1"), [], "each part says on its own line what holds it");
  assert.deepEqual(holds(garden, "task/3").map(hold => [hold.words.key, hold.who, hold.next]), [
    ["tasks.wait.task", "Part 2", undefined],
    ["tasks.wait.task", "Soil readings", undefined],
    ["tasks.wait.retry", undefined, "2026-12-01T13:00:00Z"],
  ]);
  const asked = task("4", { signal: "you", blockers: [{ words: { key: "views.quiet" }, target: "session/3" }] });
  assert.deepEqual(holds(picture(...garden.values(), asked), "task/4"), []);
  const refused = task("6", { signal: "you", detail: { key: "views.now.cannotStart", args: { why: "No room" } },
    blockers: [{ words: { key: "tasks.wait.retry" }, text: "No room", next: "2026-12-01T13:00:00Z" }] });
  assert.deepEqual(holds(picture(refused), "task/6"), [{ words: { key: "tasks.wait.retry" }, text: "No room", next: "2026-12-01T13:00:00Z" }],
    "the person can clear the way, and it is tried again without them");
  assert.deepEqual(after(garden, garden.get("task/3")!).map(row => row.id), ["task/2", "task/9"]);
  assert.deepEqual(after(garden, garden.get("task/1")!), [], "a request does not come after its own parts");
});

test("a change goes to who has the work, a pause to everyone at it", () => {
  const whom = (id: string, action: string, tree = false) => reach(garden, garden.get(id)!, action, tree).map(row => row.id);
  assert.deepEqual(whom("task/1", "redirect"), ["session/5"]);
  assert.deepEqual(whom("task/1", "redirect", true), ["session/5", "session/3"]);
  assert.deepEqual(whom("task/1", "pause", true), ["session/5", "session/3", "session/4"]);
  assert.deepEqual(whom("task/3", "redirect"), []);
});

test("parts tell how far they are and which of them can start", () => {
  assert.deepEqual(progress(garden, garden.get("task/1")!), { total: 2, back: 0, lost: 0, asked: 0, answered: 0, waits: 0 });
  assert.equal(whole(garden, "task/3")?.id, "task/1");
  assert.equal(whole(garden, "task/1"), undefined);
  assert.equal(canStart(task("5", { acts: ["claim"], signal: undefined })), true);
  assert.equal(canStart(task("5", { acts: ["claim"], signal: "you" })), false, "a decision is settled before work starts");
  assert.equal(canStart(task("5", { acts: ["pause"] })), false);
  assert.equal(asking(task("5", { talk: { verb: "send", row: "session/3" } })), "session/3");
  assert.equal(asking(task("5", { talk: { verb: "redirect", row: "task/5" } })), undefined);
});

// Two roles are set up. The writer's own maker is signed out, so the maker that comes after it takes the work. Nobody set the visitor up.
const settings = {
  casts: [{ next: [], cast: { provider: "Orchard" } }, { role: "writer", cast: { provider: "Meadow", model: "Summer" }, next: [{ provider: "Orchard", model: "Spring" }] },
    { role: "reader", cast: { provider: "Brook" }, next: [] }],
  settings: [{ key: "roles.writer.description", path: ["roles", "writer", "description"], effective: { file: "", path: "", value: "Writes for the open day." } },
    { key: "roles.writer.delegates", path: ["roles", "writer", "delegates"], effective: { file: "", path: "", value: '[{"role":"reader","workspace":"gallery","room":"Planning"}]' } }],
} as unknown as SettingsView;
const makers = row("accounts", "accounts", { providers: [["Meadow", false], ["Orchard", true], ["Brook", false]].map(([provider, ready]) =>
  ({ provider, accounts: [{ enabled: true, ready }] })) as unknown as Row["providers"] });
const as = (role: string, fields: Partial<Row> = {}): Partial<Row> => ({ groups: { role }, ...fields });

test("a role can be chosen at startup without inspecting accounts first", () => {
  for (const [phase, enabled, available] of [["unchecked", true, true], ["unchecked", false, false], ["signedOut", true, false]] as const) {
    const providers = [{ provider: "Meadow", accounts: [{ phase, enabled, ready: false }] }] as Row["providers"];
    const known = agents(picture(row("accounts", "accounts", { providers })));
    assert.equal(canRun(known, [{ provider: "Meadow" }]), available);
  }
});

test("a member is a role with its makers, everything it has in hand, and what waits for it", () => {
  const rows = picture(makers, row("sessions", "sessions", { children: ["task/1", "task/4", "task/5", "session/9"] }),
    task("1", { groups: { role: "writer" }, holder: "session/1", sessions: ["session/1", "session/2"], children: ["task/2"] }), task("2", { groups: { role: "reader" }, signal: "rest" }),
    task("4", { groups: { role: "writer" }, signal: "rest" }), task("5", { groups: { role: "writer" }, signal: "you" }),
    agent("1", "1", as("writer")), agent("2", "1", as("writer", { section: "earlier", signal: "ok" })),
    row("session/9", "session", { who: "Agent 9", ...as("visitor"), section: "needsYou", signal: "you" }));
  const [writer, reader, visitor] = roster(rows, settings);
  assert.deepEqual([writer!.role, writer!.turn, ids(writer!.members), ids(writer!.back), writer!.waiting.map(({ id }) => id)],
    ["writer", "busy", ["session/1"], ["session/2"], ["task/4"]], "a task that waits for a decision does not wait for the role");
  assert.deepEqual([writer!.duty, writer!.reaches, writer!.runs?.provider], ["Writes for the open day.", ["reader · gallery / Planning"], "Orchard"]);
  assert.deepEqual([reader!.turn, reader!.waiting.map(({ id }) => id)], ["off", ["task/2"]], "no maker of it is ready");
  assert.deepEqual([visitor!.role, visitor!.known, visitor!.turn], ["visitor", false, "you"]);
  assert.deepEqual(roster(rows).map(({ role }) => role), ["writer", "visitor", "reader"], "without settings the record alone says who there is");
  assert.equal(canRun([], [{ provider: "Unlisted" }]), true, "a maker nothing is known of is not called unready");
});

test("a task is followed from hand to hand, with what was sent back and who comes next", () => {
  const asked = (fields: object): Partial<Row> => ({ evidence: { seq: 1, request: { ...fields } as Row["evidence"]["request"] } });
  const ended = { section: "earlier", signal: "ok" } as const;
  const rows = picture(
    { ...task("1", { signal: "rest", sessions: ["session/1", "session/2", "session/3", "session/4"], groups: { role: "writer" } }) },
    agent("1", "1", ended), agent("2", "1", { ...ended, ...asked({ parent: { session: "1" } }) }), agent("3", "1", ended),
    agent("4", "1", { ...ended, ...asked({ readOnly: true }) }));
  const job = rows.get("task/1")!;
  Object.assign(job.task!, { result: { reader: { session: "4" }, verdict: { key: "views.review.fix" } } });
  assert.deepEqual(relay(rows, "task/1").map(({ row, state }) => [row?.id, state]),
    [["session/1", "done"], ["session/3", "done"], ["session/4", "returned"], [undefined, "next"]], "a helper works inside another's turn");
  assert.deepEqual(["1", "2", "3", "4"].map(id => dutyOf(rows, rows.get("session/" + id)!)), [undefined, "helper", undefined, "reader"]);
  assert.deepEqual([handedBy(rows, rows.get("session/2")!), handedBy(rows, rows.get("session/3")!), handedBy(rows, rows.get("session/1")!)],
    [{ id: "session/1", how: "called" }, { id: "session/1", how: "took" }, undefined]);
  job.task!.holder = "session/3";
  rows.set("session/3", agent("3", "1", { signal: "live" }));
  assert.deepEqual(relay(rows, "task/1").map(({ state }) => state), ["done", "now", "returned"]);
  assert.equal(dutyOf(rows, rows.get("session/3")!), "holder");
});

test("a writer who passed the task on is distinguished from a stopped attempt", () => {
  const stopped = { section: "earlier", signal: "fail", detail: { key: "views.now.stopped" } } as const;
  const rows = picture(task("1", { sessions: ["session/1", "session/2", "session/3"], holder: "session/3" }),
    agent("1", "1", stopped), agent("2", "1", stopped), agent("3", "1"),
    row("place/task/1", "place", { children: ["handover"] }),
    row("handover", "step", { step: { target: "session/2", who: { key: "views.who" } }, words: { key: "views.story.reassign", args: { role: "editor" } } }));
  const [prior, passed] = relay(rows, "task/1");
  assert.equal(prior?.state, "failed");
  assert.equal(passed?.state, "done");
  assert.deepEqual(passed?.words, { key: "team.passed", args: { role: "editor" } });
});

test("a change of maker in one conversation and the colleague who helped stay on the same leg", () => {
  const moved = { key: "views.move.ran", args: { from: "Pine · Day", to: "Lark · Night" } };
  const rows = picture(
    task("1", { holder: "session/1", sessions: ["session/1", "session/2"] }),
    agent("1", "1", { who: "Lark · Night" }),
    agent("2", "1", { groups: { role: "station" }, evidence: { seq: 1, request: { parent: { session: "1" } } as Row["evidence"]["request"] } }),
    row("place/task/1", "place", { children: ["move", "help"] }),
    row("move", "step", { step: { target: "session/1", who: { key: "views.who" } }, words: { key: "views.story.agent" }, detail: moved }),
    row("help", "step", { step: { target: "session/2", who: { key: "views.who" } }, words: { key: "views.story.helper" } }));
  assert.deepEqual(relay(rows, "task/1").map(leg => [leg.row?.id, leg.moved, leg.helpers]), [["session/1", moved, ["station"]]]);
});

test("giving a member work names it in the opening and keeps what was typed there", async () => {
  const store = new Store(async () => { throw Error("unused"); }, paint => paint(), async () => { throw Error("unused"); });
  store.actions.edit("home", { text: "Plan the beds", folder: "/work/beds" });
  address(store, "writer");
  const { text, direct, role, folder } = store.actions.draft("home");
  assert.deepEqual([text, direct, role, folder], ["Plan the beds", true, "writer", "/work/beds"]);
});

test("a request is told in the record's order, and a line the page does not know is told in the words it came with", () => {
  const line = (id: string, key: string, who: string, fields: Partial<Row> = {}, step = {}) =>
    row(id, "step", { words: { key: "views.story." + key }, step: { who: { key: "views.who", args: { name: who } }, ...step }, ...fields });
  const lines = [row("earlier", "earlier"), line("a", "asked", "Person", { text: "Plan the beds" }), line("b", "gave", "Orchard", { text: "Part 2" }, { target: "task/2" }),
    line("c", "somethingNew", "Meadow"), row("new", "new"), line("d", "result", "Meadow", { text: "Sow in March" })];
  const rows = picture(...garden.values(), ...lines, row("place/task/1", "place", { children: lines.map(({ id }) => id) }));
  const told = storyOf(garden.get("task/1")!, rows);
  assert.deepEqual(told.entries.map(({ id, kind }) => [id, kind]), [["a", "message"], ["b", "handoff"], ["c", "step"], ["d", "message"]]);
  assert.deepEqual([told.earlier, told.unread, told.leads.get("b")], [true, "d", "task/2"]);
  assert.match(JSON.stringify(told.entries[2]), /Meadow/);
  assert.deepEqual(told.entries.map(entry => chapterOf(told.rows.get(entry.id))), ["person", "hands", undefined, "results"]);
  assert.equal(told.leads.get(told.entries.find(entry => chapterOf(told.rows.get(entry.id)) === "hands")!.id), "task/2");
});

test("an act's input is shown by name only when it is one set of named values", () => {
  assert.deepEqual(named('{"command":"npm test","timeout":5,"env":{"CI":true}}'),
    [["command", "npm test"], ["timeout", "5"], ["env", '{\n  "CI": true\n}']]);
  for (const text of ["npm test", "[1,2]", "{}", "{ not json", ""]) assert.equal(named(text), undefined);
});

test("the machine is asked for once while somebody looks, and only on Home", async () => {
  const asked: OpenRequest[] = [], status = { stream: 1, revision: 1, ready: true } as OpenReply["status"];
  const store = new Store(async request => {
    asked.push(request);
    return { status, snapshot: { place: request.place, seq: asked.length, rows: [] } };
  }, paint => paint(), async () => { throw Error("unused"); });
  await store.open({ place: "home" });
  store.monitor("machine");
  await Promise.resolve();
  assert.deepEqual(asked.map(request => !!request.machine), [false, true]);
  store.monitor("");
  await Promise.resolve();
  assert.deepEqual(asked.map(request => !!request.machine), [false, true, false]);
  await store.open({ place: "task/1" });
  store.monitor("machine");
  assert.equal(asked.length, 4, "another place never asks for it");
});

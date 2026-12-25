// How a reply is read: each thing about it is told once, in the place where a reader looks for it, and nothing moves under words that are being written.
import assert from "node:assert/strict";
import { after, before, test } from "node:test";
import { createElement, type ComponentType } from "react";
import { renderToString } from "react-dom/server";
import { createServer, type ViteDevServer } from "vite";
import type { ConversationEntry, Participant, ToolCallData } from "@daoris/ui/conversation";
import type { OutputItem } from "@daoris/ui/outputs";
import { callOf, entriesOf } from "./src/assistant/entries.ts";
import { madeAt, settled } from "./src/assistant/lines.ts";
import type { Row } from "./src/gen/views.ts";
import { components } from "./vite.config.ts";

let server: ViteDevServer, library: typeof import("@daoris/ui/conversation"), delivered: typeof import("@daoris/ui/outputs"), story: typeof import("../../packages/ui/src/conversation/core/story"), follow: typeof import("../../packages/ui/src/conversation/core/follow");
before(async () => {
  const page = import.meta.dirname.replaceAll("\\", "/");
  server = await createServer({ configFile: false, root: page + "/src", logLevel: "error", esbuild: { jsx: "automatic" }, optimizeDeps: { noDiscovery: true, include: [] },
    resolve: components, server: { middlewareMode: true, hmr: false, ws: false, watch: null } });
  library = await server.ssrLoadModule("/@fs/" + page + "/../../packages/ui/src/conversation/index.ts") as typeof library;
  delivered = await server.ssrLoadModule("/@fs/" + page + "/../../packages/ui/src/outputs/index.ts") as typeof delivered;
  story = await server.ssrLoadModule("/@fs/" + page + "/../../packages/ui/src/conversation/core/story.ts") as typeof story;
  follow = await server.ssrLoadModule("/@fs/" + page + "/../../packages/ui/src/conversation/core/follow.ts") as typeof follow;
});
after(() => server.close());

const draw = (part: ComponentType<any>, props: object) =>
  renderToString(createElement(library.ConversationProvider, { locale: "en", now: 0, children: createElement(part, props) })).replaceAll("<!-- -->", "");
const count = (html: string, words: string | RegExp) => html.split(words).length - 1;

const me: Participant = { id: "me", name: "Me", kind: "person" }, orchard: Participant = { id: "o", name: "Orchard" }, meadow: Participant = { id: "m", name: "Meadow" };
const said = (id: string, from: Participant, text = id): ConversationEntry => ({ id, kind: "message", message: { id, from, text } });
const end = (id: string, state: "done" | "failed" = "done"): ConversationEntry => ({ id, kind: "turn", turn: { id, state, ran: "Spring high", startedAt: 0, endedAt: 36_000, facts: [{ label: "Run", value: "1" }] } });
const files = (id: string): ConversationEntry => ({ id, kind: "custom", render: () => "calendar.md" });
const act = (id: string, kind: ToolCallData["kind"], target: string, more: Partial<ToolCallData> = {}): ToolCallData => ({ id, kind, target, state: "done", ...more });
const failed = { state: "failed", problem: "No frost date" } as const;

const flow = (...entries: ConversationEntry[]) => draw(library.ConversationFlow, { entries, onQuote() {}, onBranch() {} });
const rowOf = (html: string, id: string) => { const from = html.indexOf(`data-entry="${id}"`), to = html.indexOf("data-entry=", from + 1); return html.slice(from, to < 0 ? undefined : to); };

test("an agent is named when it begins to speak, and again only after someone else has", () => {
  const html = flow(said("q1", me), said("a1", orchard), said("q2", me), said("a2", orchard), said("a3", meadow), said("q3", me), said("a4", orchard));
  const named = (id: string) => rowOf(html, id).includes("du-conversation-speaker");
  assert.deepEqual(["a1", "a2", "a3", "a4"].map(named), [true, false, true, true]);
});

test("what can be done with an answer stands once, on the line that ends its turn, under the files it handed over", () => {
  const html = flow(said("q", me), said("a", orchard), files("made"), end("t")), own = 'aria-label="Branch from here"';
  assert.equal(count(rowOf(html, "a"), own), 0);
  assert.equal(count(rowOf(html, "t"), own), 1);
  assert.match(rowOf(html, "t"), /36 s.*Spring high/s, "what really ran is told where the turn ends");
  // One that broke off says so on a line of its own, and an answer whose turn still runs keeps its own acts.
  const broken = flow(said("q", me), said("a", orchard), end("t", "failed"));
  assert.equal(count(rowOf(broken, "a"), own), 1);
  assert.match(rowOf(broken, "t"), /Turn did not finish/);
  assert.equal(count(rowOf(flow(said("q", me), said("a", orchard)), "a"), own), 1);
});

test("a stretch of work is one line: what failed and still stands is in sight, what was put right is only counted", () => {
  const work = (...calls: ToolCallData[]) => draw(library.ToolGroup, { work: { id: "w", calls } });
  const edited = act("e", "edit", "calendar.md", { delta: { added: 7, removed: 3 } });
  const written = act("w", "create", "calendar.md");
  assert.match(work(written, act("w2", "create", "index.md")), /wrote 2 files/i, "a write can replace an existing file");
  const right = work(act("1", "command", "node check.ts", failed), edited, act("2", "command", "node check.ts"));
  assert.match(right, /edited 1 file, ran 2 commands, retried 1/);
  assert.doesNotMatch(right, /No frost date/);
  assert.doesNotMatch(right, /du-conversation-delta/, "the lines that changed are counted with the file");
  const wrong = work(act("1", "command", "node check.ts", failed), edited, act("2", "command", "node other.ts"));
  assert.match(wrong, /1 failed.*No frost date/s);
});

test("files changed on the way stand under the work until the reply hands them over, and lead back to the act that made them", () => {
  const change = (id: string, target: string, added: number, removed: number, more: Partial<ToolCallData> = {}) => act(id, "edit", target, { delta: { added, removed }, output: { type: "text", text: "@@" }, ...more });
  const calls = [act("1", "read", "frost.csv"), change("2", "notes/calendar.md", 2, 1), change("3", "notes/calendar.md", 5, 0), change("4", "beds.md", 1, 1, { files: 3 }),
    act("5", "command", "node check.ts", { state: "running" })];
  const work: ConversationEntry = { id: "w", kind: "work", work: { id: "w", from: orchard, calls } };
  const files = (html: string) => count(rowOf(html, "w"), "data-file=");
  const going = flow(said("q", me), work), line = rowOf(going, "w");
  assert.equal(files(going), 2, "a file changed twice is one line");
  assert.match(line, /Running.*node check\.ts.*edited 4 files, read 1 file/s, "the act under way comes first, then what is done");
  assert.match(line, /calendar\.md.*notes.*\+7.*1.*beds\.md.*and 2 other files/s);
  const over: ConversationEntry = { id: "w", kind: "work", work: { id: "w", from: orchard, calls: calls.slice(0, 4) } };
  assert.equal(files(flow(said("q", me), over, said("a", orchard), { id: "made", kind: "custom", render: () => "calendar.md" }, end("t"))), 0, "the reply's own list tells them now");
  assert.equal(files(flow(said("q", me), over, said("a", orchard), end("t", "failed"))), 2, "a reply that broke off before it handed them over still shows them");
  assert.deepEqual(madeAt([work], "w", ["2", "3"]), { entry: "w", part: "call/3" });
  assert.deepEqual(madeAt([said("a", orchard)], "a", ["2"]), { entry: "a" });
});

test("a collapsed run names its tool and never claims an edit that failed or was stopped", () => {
  const calls = [act("1", "tool", "Station", { name: "tide/time" }), act("2", "edit", "notice.md", failed),
    act("3", "delete", "notice.md", { state: "stopped" })];
  const html = draw(library.ToolGroup, { work: { id: "w", calls } });
  assert.match(html, /Used tide\/time/);
  assert.match(html, /1 failed/);
  assert.doesNotMatch(html, /edited 1 file|deleted 1 file/);
  assert.doesNotMatch(draw(library.ToolGroup, { work: { id: "w", calls: calls.slice(1) } }), /Working|edited 1 file|deleted 1 file/);
});

test("a search says where it looked, so one that failed in a folder is not put right by the same words found in another", () => {
  const looked = (id: string, did: Row["did"], state?: string) => callOf({ id, kind: "act", version: 1, words: { key: "act.search" }, since: "2026-12-24T00:00:00Z",
    ended: "2026-12-24T00:00:01Z", at: "2026-12-24T00:00:01Z", children: [], acts: [], evidence: { seq: 1 }, did, state: state ? { key: state } : undefined } as unknown as Row);
  const src = looked("a", { does: "search", code: "frost", within: "garden" }, "status.failed"), notes = looked("b", { does: "search", code: "frost", within: "notes" });
  assert.match(src.target!, /^frost .*garden/);
  assert.notEqual(src.target, notes.target);
  assert.match(looked("c", { does: "list", within: "garden" }).target!, /garden/);
  const read = looked("d", { does: "read", path: "garden/frost.csv", line: 14 });
  assert.equal(read.target, "garden/frost.csv");
  assert.match(draw(library.ToolCard, { call: read, look: "line" }), /frost\.csv:14/);
  assert.deepEqual([looked("e", { does: "search", code: "frost" }).target, looked("f", { does: "list" }).target], ["frost", undefined]);
});

test("a stretch of work opened from its turn's one line does not say again what that line says", () => {
  const thought: ConversationEntry = { id: "r", kind: "reasoning", reasoning: { id: "r", from: orchard, state: "done", text: "Look first." } };
  const work: ConversationEntry = { id: "w", kind: "work", work: { id: "w", from: orchard, calls: [act("1", "read", "frost.csv"), act("2", "command", "node check.ts")] } };
  assert.equal(count(flow(said("q", me), thought, work, said("a", orchard), end("t")), /<span>ran 1 command, read 1 file/), 1);
});

const row = (id: string, kind: string, more: object = {}) => ({ id, kind, version: 1, children: [], words: { key: "views." + kind }, evidence: {}, ...more }) as unknown as Row;

test("asking another conversation finds a busy colleague by project, name or title without sending the title", async () => {
  const { conversationsToAsk } = await import("./src/core/exchange.ts");
  const sessions = Array.from({ length: 120 }, (_, n) => row("session/" + n, "session", {
    text: "校样 " + n, groups: { workspace: "潮汐", role: "策划" }, named: "箬", acts: ["send"], section: "active",
  }));
  const done = row("session/500", "session", { text: "校样", section: "earlier", acts: [] });
  const all = [...sessions, done, row("task/1", "task")], root = row("sessions", "list", { children: all.map(r => r.id) });
  const rows = new Map([root, ...all].map(r => [r.id, r]));
  const ask = (q: string) => conversationsToAsk(rows, sessions[0], q);
  assert.equal(ask("").length, 119);
  const match = ask("潮汐 箬 校样 119");
  assert.equal(match.length, 1);
  assert.equal(match[0].label, "校样 119");
  assert.match(match[0].insert, /119/);
  assert.doesNotMatch(match[0].insert, /校样/);
  assert.equal(ask("策划").length, 119);
});

test("two files of one name on a question keep the numbers the reader received", () => {
  const files = ["cd", "ef"].map(path => ({ path: "attachments/" + path + "/表.csv", name: "表.csv", bytes: 3 }));
  const session = row("session/1", "session", { who: "Orchard" });
  const question = row("q", "entry", { voice: "other", text: "两期", words: { key: "views.entry.question" }, evidence: { entry: { kind: "question", files } } });
  const rows = new Map([session, row("place/session/1", "page", { children: ["q"] }), question].map(one => [one.id, one]));
  const handed = files.map((file, i) => ({ file, revision: 3 - i, name: file.name, at: "", text: "", source: "q" }));
  const entry = entriesOf(session, { rows, handed }).entries[0];
  assert.ok(entry.kind === "message");
  assert.deepEqual(entry.message.attachments?.map(f => [f.name, f.revision]), [["表.csv", 3], ["表.csv", 2]]);
});

test("a thought its maker keeps to itself does not cut the work in two", () => {
  const deed = (id: string) => row(id, "act", { did: { does: "read", path: id }, ended: "2026-01-01T00:00:00Z" }), hidden = row("h", "entry", { evidence: { entry: { n: 2 } } });
  const session = row("session/1", "session", { who: "Orchard" });
  const drawn = (...inside: Row[]) => entriesOf(session, { rows: new Map([session, row("place/session/1", "page", { children: ["w"] }), row("w", "work", { children: inside.map(({ id }) => id) }), ...inside].map(one => [one.id, one])) });
  const work = drawn(deed("a"), hidden, deed("b"));
  assert.deepEqual(work.entries.map(({ kind }) => kind), ["work"]);
  assert.equal(work.at.get("h"), "w", "a search that meets it still leads to the work");
  assert.deepEqual(drawn(hidden).entries.map(({ kind }) => kind), ["reasoning"], "with nothing else to show, it is said");
});

test("what a reply has made waits beside it until the reply is over", () => {
  const ids = (entries: ConversationEntry[], working: boolean) => settled(entries, working).map(({ id }) => id);
  const first = [said("q1", me), said("a1", orchard), files("f1"), end("t1")];
  assert.deepEqual(ids([...first, said("q2", me)], true), ["q1", "a1", "f1", "t1", "q2"]);
  assert.deepEqual(ids([...first, said("q2", me), said("a2", orchard), files("f2")], true), ["q1", "a1", "f1", "t1", "q2", "a2"]);
  assert.deepEqual(ids([said("q", me), said("a", orchard), files("f")], false), ["q", "a", "f"]);
});

const given = (id: string, as: string, asks: boolean, from: Participant = { id: "other/" + as, name: as }, text = id): ConversationEntry => ({ id, kind: "message", message: { id, from, text, given: { as, asks } } });
const thought = (id: string, state: "done" | "withheld" = "done"): ConversationEntry => ({ id, kind: "reasoning", reasoning: { id, from: orchard, state, text: state === "done" ? "Look first." : undefined } });
const ran = (id: string): ConversationEntry => ({ id, kind: "work", work: { id, from: orchard, calls: [act(id + "1", "read", "garden/notes/frost.csv")] } });

test("words given to the agents from elsewhere are told apart from the person's and from an answer, and a turn begins at them", () => {
  const entries = [given("b", "Brief", true), thought("r"), ran("w"), said("a", orchard, "The dates hold."), end("t"), given("n", "Message from another conversation", true, meadow, "Look at the squash as well."), said("a2", orchard)];
  const html = flow(...entries), brief = rowOf(html, "b"), note = rowOf(html, "n");
  assert.match(brief, /data-kind="given".*>Brief</s);
  assert.equal(count(brief, "Brief<"), 1, "what nobody in particular said is named once, by what it is");
  assert.doesNotMatch(brief, /du-conversation-speaker|Branch from here/);
  assert.match(note, /Meadow.*Message from another conversation/s);
  assert.match(rowOf(html, "a2"), /du-conversation-speaker/, "after another's words the one who answers is named again");
  assert.match(html, /data-trail="shut"/, "the way to its answer is one line, as after a question of the person");
  const rows = story.layOut(entries);
  assert.deepEqual(rows.map(({ ask }) => ask), ["b", "b", "b", "b", "b", "n", "n"]);
  assert.deepEqual(rows.filter(({ asking }) => asking).map(({ entry }) => entry.id), ["b", "n"]);
  assert.equal(rows[6]!.gap, "far", "an answer keeps its distance from what it answers");
  assert.match(draw(library.ConversationOutline, { flow: { current: null }, entries, from: 1 }), /Look at the squash/);
});

test("words an agent takes over with go on with the same turn", () => {
  const rows = story.layOut([said("q", me), said("a", orchard), given("c", "Continue", false), said("a2", meadow), end("t")]);
  assert.deepEqual(rows.map(({ ask }) => ask), ["q", "q", "q", "q", "q"]);
  assert.equal(rows.filter(({ asking }) => asking).length, 1);
  assert.equal(rows[2]!.head, undefined);
  assert.equal(rows[3]!.head?.name, "Meadow");
  assert.equal(rows[4]!.ends?.id, "a2");
  assert.equal(story.layOut([said("q", me), given("c", "Continue", false), end("t")])[2]!.ends, undefined, "nothing that was given is what a turn ended with");
});

const words = (n: number) => "The south bed. ".repeat(Math.ceil(n / 15)).slice(0, n), folded = (entries: ConversationEntry[]) => story.layOut(entries).flatMap(({ entry, trail }) => trail ? [entry.id] : []);

test("whatever an agent says between its steps is on the way to its answer, however long it is or how it is set out", () => {
  const listed = "Two things do not agree:\n\n- the hall seats forty\n- it closes at noon\n\nI will split lunch.";
  const entries = [said("q", me), ran("w"), said("m1", orchard, words(190)), ran("w2"), said("m2", orchard, listed), ran("w3"), said("a", orchard, words(300)), end("t")];
  assert.deepEqual(folded(entries), ["w", "m1", "w2", "m2", "w3"]);
  assert.equal(count(flow(...entries), "du-conversation-process\""), 1, "one line stands for all of it");
  // A report with a short word after it is still what the person came for, and so is one that was followed only by tidying up.
  assert.deepEqual(folded([said("q", me), ran("w"), ran("w1"), said("a", orchard, words(600)), ran("w2"), said("b", orchard, "Noted."), end("t")]), ["w", "w1"]);
  assert.deepEqual(folded([said("q", me), ran("w"), ran("w1"), said("a", orchard, "All set."), ran("w2"), end("t")]), ["w", "w1"]);
  assert.deepEqual(folded(entries.slice(0, -1)), [], "nothing is put away while it is still being done");
});

const cameBack = (id: string, text = "20:05 at the west gate") => given(id, "Came back", false, { id: "guide", name: "guide" }, text);

test("once the last part has come back, the answers that only told how far it was are on the way to the one that tells it all", () => {
  const first = [said("q", me), said("a1", orchard, "Both have been asked."), end("t1")], second = [cameBack("b1"), said("a2", orchard, "One is back, the other is still out."), end("t2")];
  assert.deepEqual(folded(first), []);
  assert.deepEqual(folded([...first, ...second]), ["a1", "t1", "b1"], "the newest word on it stays");
  const third = [cameBack("b2"), ran("w"), said("a3", orchard, "Saturday at the gate, Sunday at the bridge."), end("t3")];
  assert.deepEqual(folded([...first, ...second, ...third.slice(0, 3)]), ["a1", "t1", "b1"], "it changes nothing above while the next one is written");
  const all = [...first, ...second, ...third], html = flow(...all);
  assert.deepEqual(folded(all), ["a1", "t1", "b1", "a2", "t2", "b2", "w"]);
  assert.equal(count(html, "du-conversation-process\""), 1);
  assert.match(html, /read 1 file, got 2 replies, over/);
  assert.equal(count(html, "du-conversation-speaker"), 1, "who answers goes on answering, so is named once");
  // What waits for the person, what went wrong and what was handed over are never among it.
  const asks = [said("q", me), said("a1", orchard, "Shall I ask the lake too?"), end("t1"), ...third];
  assert.deepEqual(folded(asks), ["b2", "w"]);
  assert.ok(!folded([said("q", me), said("a1", orchard), end("t1", "failed"), ...third]).includes("t1"));
  assert.deepEqual(folded([said("q", me), said("a1", orchard), files("f"), end("t1"), ...third]), ["b2", "w"]);
});

const lent = (id: string, state: "working" | "returned" | "accepted" | "failed", from = orchard): ConversationEntry => ({ id, kind: "handoff", handoff: { id, from, to: meadow, title: "Ask the west gate", state, outcome: state === "returned" ? "20:05" : undefined } });

test("an agent that hands out a part and goes on itself keeps the word, and a part that is back is on the way to the answer", () => {
  const asked = [said("q", me), ran("w")], out = (state: "working" | "returned" | "failed") => [...asked, lent("h1", state), lent("h2", "returned"), said("a1", orchard, "Both have been asked."), end("t1")];
  const back = [cameBack("b1"), said("a2", orchard, "One is back, the other is still out."), end("t2"), cameBack("b2"), said("a3", orchard, "Saturday at the gate, Sunday at the bridge."), end("t3")];
  const html = flow(...out("returned"), ...back);
  assert.equal(count(html, "du-conversation-speaker"), 1, "nobody else has spoken");
  assert.deepEqual(folded([...out("returned"), ...back]), ["w", "h1", "h2", "a1", "t1", "b1", "a2", "t2", "b2"]);
  assert.match(html, /read 1 file, handed out 2 parts, got 2 replies/);
  assert.match(flow(...asked, lent("h1", "returned"), said("a", orchard, "At the gate."), end("t")), /read 1 file, handed out 1 part</, "a helper brings its reply without a line of its own");
  // One that is still out or came to nothing is for the reader, and one that takes over is named.
  assert.ok(!folded([...out("working"), ...back]).includes("h1"));
  assert.ok(!folded([...out("failed"), ...back]).includes("h1"));
  const over = story.layOut([...asked, lent("h", "accepted"), said("a", meadow), end("t")]);
  assert.equal(over[3]!.head?.name, "Meadow");
  assert.equal(story.layOut([...asked, lent("h", "returned", me), said("a", orchard), end("t")])[2]!.trail, undefined, "what the person handed out is their own doing");
});

test("parts the person hands out take the word from nobody: every reply to them is on one line, and who goes on is not named again", () => {
  const entries = [said("q", me), said("a1", orchard, "I will put both together once they are back."), end("t1"), lent("h1", "returned", me), lent("h2", "returned", me),
    cameBack("b1"), said("a2", orchard, "One is back."), end("t2"), cameBack("b2"), said("a3", orchard, "Saturday at the gate, Sunday at the bridge."), end("t3")];
  const html = flow(...entries);
  assert.equal(count(html, "du-conversation-speaker"), 1);
  assert.deepEqual(folded(entries), ["b1", "a2", "t2", "b2"], "what was said before the person handed them out was said to the person");
  assert.match(html, /got 2 replies/);
  assert.equal(count(flow(said("q", me), said("a1", orchard), end("t1"), lent("h", "working", me), said("a", meadow)), "du-conversation-speaker"), 2, "another one is still named");
});

test("an answer to something asked while a part was out stays, whatever comes back for the question before it", () => {
  const first = [said("q1", me), lent("h", "returned"), said("a1", orchard, "I have asked the bridge."), end("t1")], second = [said("q2", me, "Do we need coats?"), said("a2", orchard, "Yes, it rains on Friday."), end("t2")];
  const back = [cameBack("b"), ran("w"), said("a3", orchard, "The bridge answered: Sunday at 06:40, and the car park on the west side is closed."), end("t3")];
  assert.deepEqual(folded([...first, ...second, ...back]), ["b", "w"]);
  const asked = [said("q1", me), ran("w1"), ...first.slice(1)];
  assert.equal(count(flow(...asked, ...second, ...back), /<span>[^<]*got 1 reply/), 1, "a reply is counted where it was read, not where the part went out");
  assert.deepEqual(folded([...first, said("q2", me), lent("h2", "returned"), said("a2", orchard, "Asked."), end("t2"), ...back]), ["h2", "a2", "t2", "b", "w"], "with a part of its own that answer only told how far it was");
});

test("room made in the middle of an answer is a line of its own that leaves the same one speaking", () => {
  const step = (from?: Participant): ConversationEntry => ({ id: "s", kind: "step", title: "Compacted", state: "done", from });
  const around = (one: ConversationEntry) => [said("q", me), ran("w1"), said("m1", orchard, "First the groups."), ran("w2"), one, ran("w3"), ran("w4"), said("a", orchard, words(300)), end("t")];
  assert.equal(count(flow(...around(step(orchard))), "du-conversation-speaker"), 1);
  assert.deepEqual(folded(around(step(orchard))), ["w1", "m1", "w2", "w3", "w4"]);
  assert.equal(story.layOut(around(step(orchard)))[5]!.gap, "far");
  assert.equal(count(flow(...around(step())), "du-conversation-speaker"), 2, "after a line that does not say whose it is the speaker is named");
  assert.equal(count(flow(...around(step(meadow))), "du-conversation-speaker"), 2);
  const session = row("session/1", "session", { who: "Orchard" }), room = row("c", "entry", { who: "Orchard", words: { key: "views.compaction" }, evidence: {} });
  const drawn = entriesOf(session, { rows: new Map([session, room, row("place/session/1", "page", { children: ["c"] })].map(one => [one.id, one])) }).entries[0]!;
  assert.equal(drawn.kind === "step" && drawn.from?.name, "Orchard");
});

test("what came back is one line that opens to its words, and a brief keeps its frame", () => {
  const html = flow(said("q", me), cameBack("b", "**20:05** at the west gate\n\nFrom the timetable."), said("a", orchard));
  assert.match(rowOf(html, "b"), /aria-expanded="false".*guide.*Came back.*20:05 at the west gate/s);
  assert.doesNotMatch(rowOf(html, "b"), /du-conversation-given"/);
  assert.match(rowOf(flow(given("b", "Brief", true)), "b"), /du-conversation-given"/);
  const open = (text: string) => count(draw(library.ConversationFlow, { entries: [said("q", me), cameBack("b", text), said("a", orchard)], folds: { "b/text": true } }), "data-tail");
  assert.deepEqual([open("20:05"), open("The gate closes early.\n\n".repeat(12))], [0, 1], "a long one can be closed where it ends");
});

test("a part handed out is the same one line at work, back and gone wrong, so nothing under it moves when it comes back", () => {
  const card = (state: string, more: object = {}, props: object = {}) => draw(library.HandoffCard, { handoff: { id: "h", from: orchard, to: meadow, title: "Ask the west gate", state, at: -90_000, ...more }, onAct() {}, ...props });
  const frame = (html: string) => [count(html, "du-conversation-handoff-head"), count(html, 'aria-expanded="false"'), count(html, "du-conversation-card"), count(html, "du-conversation-handoff-trouble")];
  const working = card("working", { reason: "Meadow is waiting for your answer" }, { acts: ["open"] }), back = card("returned", { outcome: "20:05", endedAt: 0 }, { acts: [] });
  for (const html of [working, back, card("offered"), card("accepted")]) assert.deepEqual(frame(html), [1, 1, 0, 0]);
  // What it is waiting for is told on the line itself, with the time and the way to the other side.
  assert.match(working, /Ask the west gate.*Meadow is waiting for your answer.*role="timer".*Open their conversation/s);
  assert.match(back, /Ask the west gate.*Handed back/s);
  assert.doesNotMatch(back, /20:05/, "what came back waits in the fold");
  // Why it came to nothing is in sight without opening anything, and so is what can be done about it.
  const lost = card("failed", { outcome: "The process ended" });
  assert.deepEqual(frame(lost), [1, 1, 0, 1]);
  assert.match(lost, /Not handed over.*Hand over again.*The process ended/s);
  // Opened, the line that was cut short is told whole, by whom and with which model, and the reason once.
  const open = card("failed", { outcome: "The process ended", to: { ...meadow, model: "Spring" }, items: [{ id: "f", kind: "file", label: "gate.md" }] }, { defaultOpen: true, onOpenParticipant() {}, onOpenItem() {} });
  assert.match(open, /Meadow<\/button>.*Spring.*gate\.md.*data-part="outcome"/s);
  assert.equal(count(open, 'data-part="title"'), 1, "the title is told once, open or not");
  assert.equal(count(open, "The process ended"), 1);
});

const line = (n: number, key: string, voice: "person" | "agent" | "other", text: string | undefined, more: object = {}) =>
  row("e" + n, "entry", { voice, text, words: { key: "views.entry." + key, ...more }, evidence: { entry: { n, kind: key } } });
const drawnFrom = (inside: Row[], also: Row[] = []) => {
  const session = row("session/1", "session", { who: "Orchard" });
  return entriesOf(session, { rows: new Map([session, row("place/session/1", "page", { children: inside.map(({ id }) => id) }), ...inside, ...also].map(one => [one.id, one])) });
};

test("a line knows what was given to an agent, and the runtime's own wording around it is not read as part of it", () => {
  const { entries } = drawnFrom([
    line(1, "brief", "other", "Check the frost dates"), line(2, "session", "other", "And the squash", { args: { name: "2" } }),
    line(3, "continue", "other", "continue\n\nThe agent before you (codex/gpt) handed this work over to you:\nTwo beds are left."), line(4, "continue", "other", "continue"),
    line(5, "answer", "other", "Answer to 7\nThe beds face south."), line(6, "message", "person", "Thanks"),
  ], [row("session/2", "session", { who: "Meadow" })]);
  const told = entries.map(entry => entry.kind === "message" ? [entry.message.from.name, entry.message.text, entry.message.given?.asks] : [entry.kind, entry.kind === "step" && entry.title]);
  assert.deepEqual(told.map(([, text, asks]) => [text, asks]), [["Check the frost dates", true], ["And the squash", true], ["Two beds are left.", false], ["Continue", undefined], ["The beds face south.", false], ["Thanks", undefined]]);
  assert.equal(told[1]![0], "Meadow", "another conversation is known by its agent");
  assert.equal(told[2]![0], "Handed over with this", "nobody is called Continue");
  const as = entries.flatMap(entry => entry.kind === "message" && entry.message.given ? [entry.message.given.as] : []);
  assert.deepEqual(as, ["Brief", "From another conversation", "Handed over with this", "Answer"]);
});

test("that a thought is kept back is said only of a turn that shows nothing else", () => {
  const hidden = (id: string) => row(id, "entry", { evidence: { entry: { n: 0 } } }), work = (id: string, ...children: string[]) => row(id, "work", { children });
  const over = (id: string) => row(id, "turn", { ended: "2026-01-01T00:00:00Z", state: { key: "status.yielded" }, evidence: {} });
  const answered = drawnFrom([line(1, "message", "person", "Hello"), work("w1", "h1"), line(2, "text", "agent", "Good morning"), over("t1")], [hidden("h1")]);
  assert.deepEqual(answered.entries.map(({ kind }) => kind), ["message", "message", "turn"]);
  assert.equal(answered.at.get("h1"), "e2", "a search that meets it leads to the answer it came before");
  assert.equal(answered.at.get("w1"), "e2");
  const silent = drawnFrom([line(1, "message", "person", "Hello"), work("w1", "h1"), over("t1")], [hidden("h1")]);
  assert.deepEqual(silent.entries.map(({ kind }) => kind), ["message", "reasoning", "turn"]);
});

test("a file is known by its name, and its folder gives way first", () => {
  const card = (call: ToolCallData) => draw(library.ToolCard, { call, look: "line" });
  // It stands in one piece, so it can be found and copied whole. The name comes first by its style.
  assert.match(card(act("1", "read", "garden/notes/frost.csv")), /tool-folder"[^>]*>garden\/notes\/<\/span><span class="du-conversation-tool-name"[^>]*>frost\.csv</);
  assert.match(card(act("2", "command", "node garden/check.ts")), />node garden\/check\.ts</);
  assert.doesNotMatch(card(act("3", "read", "frost.csv")), /tool-folder/);
});

test("what ran is told where it changes, not under every answer", () => {
  const turn = (id: string, ran: string): ConversationEntry => ({ id, kind: "turn", turn: { id, state: "done", ran, startedAt: 0, endedAt: 36_000 } });
  const html = flow(said("q1", me), said("a1", orchard), turn("t1", "Spring high"), said("q2", me), said("a2", orchard), turn("t2", "Spring high"), said("q3", me), said("a3", orchard), turn("t3", "Autumn low"));
  const shows = (id: string, name: string) => rowOf(html, id).includes(`>${name}<`);
  assert.ok(shows("t1", "Spring high") && shows("t3", "Autumn low"));
  assert.ok(!shows("t2", "Spring high"));
  assert.match(rowOf(html, "t2"), /title="Ran on: Spring high".*36 s/s, "it is there to be asked for");
});

const made = (entry?: string): OutputItem => ({ id: "file", session: "garden", turn: "q", entry, kind: "document", state: "done", title: "calendar.md" });

test("what a reply handed over stays at the end of the turn that made it, whatever happened in the conversation after", () => {
  const before = [said("q", me), said("a", orchard), end("t")], room: ConversationEntry = { id: "room", kind: "step", title: "Compacted" }, own = delivered.replyOutputsId("q");
  const ids = (entries: ConversationEntry[], ...items: OutputItem[]) => delivered.withReplyOutputs(entries, { items }).map(({ id }) => id);
  assert.deepEqual(ids([...before, room], made("a")), ["q", "a", own, "t", "room"]);
  // An agent that goes on by itself and makes something more hands all of it over at the later end.
  const on = [...before, room, said("a2", orchard)];
  assert.deepEqual(ids([...on, end("t2")], made("a"), { ...made("a2"), id: "other" }), ["q", "a", "t", "room", "a2", own, "t2"]);
  assert.deepEqual(ids(on, made("a2")), ["q", "a", "t", "room", "a2", own]);
  assert.deepEqual(ids([...before, room], made()), ["q", "a", "t", "room", own], "of one whose line is not known only the reply is");
});

test("a reply to what was given from elsewhere hands over what it made as any other does", () => {
  const change = act("c", "edit", "garden/calendar.md", { delta: { added: 1, removed: 0 } });
  const entries: ConversationEntry[] = [given("b", "Brief", true, undefined, "Move the beans"), { id: "w", kind: "work", work: { id: "w", from: orchard, calls: [change] } }, said("a", orchard)];
  const { items, turns } = delivered.outputsFromConversation("garden", entries), all = delivered.withReplyOutputs(entries, { items });
  assert.deepEqual([turns.map(({ id, ask }) => [id, ask]), items.map(({ turn }) => turn)], [[["b", "Move the beans"]], ["b"]]);
  assert.deepEqual(all.map(({ id }) => id), ["b", "w", "a", delivered.replyOutputsId("b")]);
  assert.deepEqual(settled(all, true).map(({ id }) => id), ["b", "w", "a"], "while it is still written they wait");
  assert.equal(settled([...all, given("n", "Message", true)], true).length, 5);
});

test("a long answer is gone through by the headings its writer gave it, even after a single question", () => {
  const long = said("a", orchard, "Done.\n\n### Frost\n\nMarch 24.\n\n```md\n### not a heading\n```\n\n### Beds\n\nTwo.\n\n#### South\n\nSunny.\n\n### Open\n\nThe hose."), entries = [said("q", me, "Check the dates"), long, end("t")];
  const outline = (entries: ConversationEntry[]) => draw(library.ConversationOutline, { flow: { current: null }, entries });
  const html = outline(entries), parts = [...html.matchAll(/data-section[^>]*><button[^>]*><span>([^<]*)</g)].map(([, text]) => text);
  assert.deepEqual(parts, ["Frost", "Beds", "Open"], "the parts of the answer, not every heading in it and nothing out of its code");
  assert.match(html, /Check the dates/);
  assert.equal(outline([said("q", me), said("a", orchard, "### Only one\n\nShort.")]), "", "a short talk needs no way through it");
  const three = outline([said("q1", me), long, said("q2", me), said("a2", orchard), said("q3", me), said("a3", orchard)]);
  assert.equal(count(three, "<li"), 3);
  assert.equal(count(three, "data-section"), 0, "only the answer that is being read is told by its parts");
});

test("where someone reads is right below the question kept at the top, and comes down with the last screen so a short end has its turn", () => {
  const view = (scrollTop: number, scrollHeight = 3000) => ({ scrollTop, scrollHeight, clientHeight: 800, getBoundingClientRect: () => ({ top: 100 }) }) as unknown as Element;
  assert.equal(follow.readingLine(view(0), 60), 168);
  assert.equal(follow.readingLine(view(1400), 60), 168);
  assert.equal(follow.readingLine(view(1800), 60), 168 + 366);
  assert.equal(follow.readingLine(view(2200), 60), 900, "at the foot it is the foot");
  assert.equal(follow.readingLine(view(0, 800), 60), 900, "what fits in one screen is read to its end");
});

// A reply knows the part it answers. `null`: that it is a reply is known, and to what is not.
const answering = (id: string, to: string | null | undefined, text = "20:05 at the west gate"): ConversationEntry =>
  ({ id, kind: "message", message: { id, from: { id: "guide", name: "guide" }, text, given: { as: "Came back", asks: false, answers: to, about: to === "h1" ? "Ask the west gate" : undefined } } });
const sentOut = (id: string, title: string, from = orchard): ConversationEntry => ({ id, kind: "handoff", handoff: { id, from, to: meadow, title, state: "returned" } });
const firstAsk = [said("q1", me, "When does the last bus leave?"), sentOut("h1", "Ask the west gate"), said("a1", orchard, "I have asked the gate."), end("t1")];
const secondAsk = [said("q2", me, "Do we need coats?"), sentOut("h2", "Ask the weather house"), said("a2", orchard, "The weather house will tell."), end("t2")];
const asksOf = (entries: ConversationEntry[]) => story.layOut(entries).map(({ entry, ask }) => [entry.id, ask]);

test("a reply that comes after another question goes back to the question its part was handed out for, and nothing changes place", () => {
  const back = [answering("b1", "h1"), ran("w"), said("a3", orchard, "The last bus leaves at 20:05."), end("t3")], more = [answering("b2", "h2"), said("a4", orchard, "It rains on Friday, so yes."), end("t4")];
  const all = [...firstAsk, ...secondAsk, ...back, ...more], rows = story.layOut(all);
  assert.deepEqual(rows.map(({ entry }) => entry.id), all.map(({ id }) => id), "the record keeps its order");
  assert.deepEqual(rows.map(({ ask }) => ask), ["q1", "q1", "q1", "q1", "q2", "q2", "q2", "q2", "q1", "q1", "q1", "q1", "q2", "q2", "q2"]);
  assert.deepEqual(rows.flatMap(({ entry, late }) => late?.id === entry.id ? [[entry.id, late.of]] : []), [["b1", ["q1"]], ["b2", ["q2"]]]);
  assert.deepEqual(rows.flatMap(({ entry, later }) => later ? [[entry.id, later]] : []), [["t1", "b1"], ["t2", "b2"]], "where a question's answer goes on is told where it stopped");
  assert.deepEqual(folded(all), ["b1", "w"], "an answer to one question is not on the way to the answer to another");
  // One question after another with no reply left over is what it always was.
  assert.ok(story.layOut([...firstAsk, answering("b1", "h1"), said("a3", orchard), end("t3"), ...secondAsk]).every(({ late, later }) => !late && !later));
});

test("where it goes back to an earlier question the flow says so, and each end leads to the other", () => {
  const html = flow(...firstAsk, ...secondAsk, answering("b1", "h1"), ran("w"), said("a3", orchard, "The last bus leaves at 20:05."), end("t3")), late = rowOf(html, "b1");
  assert.match(late, /data-late="".*Back to an earlier question.*When does the last bus leave\?.*data-trail="shut"|data-trail="shut".*data-late="".*Back to an earlier question.*When does the last bus leave\?/s);
  assert.ok(late.indexOf('data-late=""') < late.indexOf("du-conversation-process"), "it stands over the line of what was done");
  assert.equal(count(html, 'data-late=""'), 1);
  assert.match(rowOf(html, "t1"), /Later answer/);
  assert.doesNotMatch(rowOf(html, "t2"), /Later answer/);
});

test("replies that open a turn together go back to everything they answer, and one that comes in the middle of a turn changes nothing", () => {
  const asks = (entries: ConversationEntry[]) => story.layOut(entries).slice(8).map(({ ask, late }) => [ask, late?.of]);
  assert.deepEqual(asks([...firstAsk, ...secondAsk, answering("b1", "h1"), answering("b2", "h2"), said("a3", orchard)]), [[undefined, ["q1", "q2"]], [undefined, ["q1", "q2"]], [undefined, ["q1", "q2"]]]);
  assert.deepEqual(asks([...firstAsk, ...secondAsk, answering("b2", "h2"), answering("b1", "h1"), said("a3", orchard)])[0], [undefined, ["q1", "q2"]], "in the order they were asked");
  assert.deepEqual(asks([...firstAsk, ...secondAsk, said("q3", me), ran("w"), answering("b1", "h1"), said("a3", orchard)]).map(([ask]) => ask), ["q3", "q3", "q3", "q3"]);
  assert.deepEqual(asks([...firstAsk, ...secondAsk, answering("b1", "h1"), said("q3", me), said("a3", orchard)]).map(([ask]) => ask), ["q1", "q3", "q3"]);
  // What it hands out while it answers the earlier question belongs to that one as well.
  assert.deepEqual(asks([...firstAsk, ...secondAsk, answering("b1", "h1"), sentOut("h3", "Ask the bridge"), end("t3"), said("q3", me), end("t4"), answering("b3", "h3"), said("a4", orchard)]).slice(-2).map(([ask]) => ask), ["q1", "q1"]);
});

test("a reply nobody can place claims no question, and neither does what is said after it", () => {
  for (const to of [null, "gone"]) {
    const entries = [...firstAsk, ...secondAsk, answering("b", to), said("a3", orchard, "The last bus leaves at 20:05."), end("t3")], html = flow(...entries);
    assert.deepEqual(asksOf(entries).slice(8).map(([, ask]) => ask), [undefined, undefined, undefined]);
    assert.equal(count(html, 'data-late=""'), 0);
    assert.equal(count(html, "Later answer"), 0);
  }
  assert.deepEqual(asksOf([...firstAsk, ...secondAsk, answering("b", null), said("a3", orchard), end("t3"), said("q3", me), said("a4", orchard)]).slice(-2).map(([, ask]) => ask), ["q3", "q3"], "the next question is a new beginning");
  assert.deepEqual(asksOf([...firstAsk, ...secondAsk, cameBack("b"), said("a3", orchard)]).slice(8).map(([, ask]) => ask), ["q2", "q2"], "without a word on it, it goes on with what stands above");
});

test("what the person handed out themselves is what a late reply goes back to, not the question it happened to stand under", () => {
  const own = sentOut("h", "Ask the lake", me), rows = story.layOut([said("q1", me), said("a1", orchard), end("t1"), own, said("q2", me), said("a2", orchard), end("t2"), answering("b", "h"), said("a3", orchard), end("t3")]);
  assert.deepEqual(rows.slice(7).map(({ late }) => late?.of), [["h"], ["h"], ["h"]]);
  assert.match(flow(...rows.map(({ entry }) => entry)), /data-late="".*Ask the lake/s);
  const near = [said("q1", me), said("a1", orchard, "I will put both together."), end("t1"), sentOut("h", "Ask the lake", me), sentOut("i", "Ask the bridge", me), answering("b", "h"), said("a2", orchard, "One is back."), end("t2"), answering("c", "i"), said("a3", orchard, "Saturday at the lake, Sunday at the bridge."), end("t3")];
  assert.ok(story.layOut(near).every(({ late }) => !late), "with no question in between nothing has to be told");
  assert.deepEqual(folded(near), ["b", "a2", "t2", "c"]);
});

test("a view of the words alone goes by the whole record", () => {
  const all = [...firstAsk, ...secondAsk, answering("b1", "h1"), said("a3", orchard, "The last bus leaves at 20:05."), end("t3")];
  assert.deepEqual(story.layOut(all.filter(story.spoken), undefined, all).slice(-2).map(({ ask }) => ask), ["q1", "q1"], "though the end of the turn before it is not shown");
});

test("the stops up and down are the questions and the places where an earlier one is answered, so going up undoes going down", () => {
  const all = [...firstAsk, ...secondAsk, answering("b1", "h1"), said("a3", orchard), end("t3"), said("q3", me), said("a4", orchard)], stops = story.stopsOf(story.layOut(all));
  assert.deepEqual(stops.map(({ id, of }) => [id, of]), [["q1", ["q1"]], ["q2", ["q2"]], ["b1", ["q1"]], ["q3", ["q3"]]]);
  const to = (at: string | undefined, by: 1 | -1, inside = false) => story.nextStop(stops, at, by, inside)?.id;
  assert.deepEqual([to("q1", 1), to("q2", 1), to("b1", 1), to("q3", 1)], ["q2", "b1", "q3", undefined]);
  assert.deepEqual([to("q3", -1), to("b1", -1), to("q2", -1), to("q1", -1)], ["b1", "q2", "q1", undefined]);
  assert.equal(to("b1", -1, true), "b1", "from the middle of an answer the way up leads first to where it begins");
  assert.equal(to(undefined, 1), "q1");
});

test("the list of questions keeps a late answer under its question, and its headings with it", () => {
  const long = said("a3", orchard, "### Friday\n\n20:05.\n\n### Saturday\n\n21:10.\n\n### Sunday\n\n19:30."), all = [...firstAsk, ...secondAsk, answering("b1", "h1"), long, end("t3")];
  const html = draw(library.ConversationOutline, { flow: { current: null }, entries: all, from: 2 }), items = [...html.matchAll(/<li([^>]*)><button[^>]*><span>([^<]*)</g)].map(([, kind, text]) => [/data-(\w+)/.exec(kind!)?.[1], text]);
  assert.deepEqual(items, [[undefined, "When does the last bus leave?"], ["late", "Later answer · Friday 20:05. Saturday 21:10. Sunday 19:30."], ["section", "Friday"], ["section", "Saturday"], ["section", "Sunday"], [undefined, "Do we need coats?"]]);
});

test("a reply names the part it answers, leads to it, and the part leads to where it was read", () => {
  const entries = [...firstAsk, ...secondAsk, answering("b1", "h1"), said("a3", orchard), end("t3")], shut = flow(...entries), open = draw(library.ConversationFlow, { entries, folds: { "trail/b1": true, "b1/text": true, "h1/note": true } });
  assert.match(rowOf(shut, "b1"), /guide.*Came back.*Ask the west gate/s);
  assert.match(rowOf(open, "b1"), /To what it answers/);
  assert.match(rowOf(open, "h1"), /Where the reply was read/);
  assert.doesNotMatch(rowOf(open, "h2"), /Where the reply was read/, "nothing has come back to that one here");
  assert.doesNotMatch(rowOf(flow(said("q", me), answering("b", null), said("a", orchard)), "b"), /To what it answers/);
});

test("a passage that was quoted leads to its words, and one whose place is not known is only read", () => {
  const quoting = (quote: object | object[]): ConversationEntry => ({ id: "q2", kind: "message", message: { id: "q2", from: me, text: "Is that sure?", quote } } as ConversationEntry);
  const known = rowOf(flow(...firstAsk, quoting({ text: "I have asked the gate.", from: "Orchard", message: "a1" })), "q2"), plain = rowOf(flow(...firstAsk, quoting({ text: "Bring a lamp." })), "q2");
  assert.match(known, /<button[^>]*du-conversation-quoted[^>]*>.*Orchard/s);
  assert.match(plain, /<blockquote[^>]*du-conversation-quoted/);
  assert.equal(count(rowOf(flow(...firstAsk, quoting([{ text: "I have asked the gate.", message: "a1" }, { text: "Bring a lamp." }])), "q2"), "du-conversation-quoted"), 2, "several passages are several");
  assert.match(rowOf(flow(...firstAsk, quoting({ text: "gone", message: "nowhere" })), "q2"), /<blockquote/, "one that is not here has no press that does nothing");
});

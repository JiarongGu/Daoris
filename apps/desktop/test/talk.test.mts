// A room and the conversations its work is in, put together as the one conversation a person reads.
import assert from "node:assert/strict";
import { after, test } from "node:test";
import { createServer } from "vite";
import type { ConversationEntry } from "@daoris/ui/conversation";
import type { Item, ItemBody } from "@daoris/refs/orca";

const vite = await createServer({ root: `${import.meta.dirname}/..`, configFile: false, logLevel: "error", server: { middlewareMode: true, watch: null, hmr: false }, appType: "custom", optimizeDeps: { noDiscovery: true }, esbuild: { tsconfigRaw: "{}" } });
after(() => vite.close());
// The page's store listens to the host as soon as it is loaded.
Object.assign(globalThis, { window: { daoris: { host: { onNotice() {}, onState() {}, state: () => new Promise(() => {}) } } } });
const load = (name: string) => vite.ssrLoadModule(`/src/renderer/src/core/${name}.ts`);
const { entriesOf } = await load("talk"), { madeIn } = await load("results");

const PERSON = 1, WRITER = 2, CHECKER = 3;
const seats = [{ id: WRITER, name: "Writer", role: 8, session: "w" }, { id: CHECKER, name: "Checker", role: 9, session: "c" }];
const people = { me: { id: "me", name: "You", kind: "person" }, seat: ({ id, name }: { id: number; name: string }) => (known[id] ??= { id: `${id}`, name }) }, known: Record<number, object> = {};
const say = { talk: { leftToYou: "Left to you.", unheard: (n: number) => `${n} unheard` }, leave: { line: { command: (what: string) => `Run ${what}`, edit: (what: string) => `Change ${what}`, read: (what: string) => `Read ${what}` }, answers: { Allow: "Yes" } } };

let sequence = 0;
/** A row in a turn of the agent's. The turn's own row comes with its first. */
const row = (turn: string, observedAt: number, body: ItemBody): Item => ({ itemId: `${turn}-${++sequence}`, revision: 1, sequence, observedAt, turnScope: { turnItemId: turn }, body }) as unknown as Item;
const turn = (id: string, startedAt: number, state = "completed") => ({ itemId: id, revision: 1, sequence: ++sequence, observedAt: startedAt, body: { kind: "turn", state, startedAt } }) as unknown as Item;
const words = (text: string) => ({ kind: "message", role: "assistant", blocks: [{ type: "text", text }] }) as unknown as ItemBody;
const write = (state: string) => ({ kind: "tool-call", name: "Write", input: { file_path: "D:\\work\\notice.md", content: "Water off on Saturday." }, state }) as unknown as ItemBody;
const question = (state: string, choice?: string) => ({ kind: "question", question: "When?", options: [{ id: "sat", label: "Saturday" }], resolution: { state, ...choice && { answers: [{ questionId: "q1", optionIds: [choice] }] } } }) as unknown as ItemBody;
const leave = { kind: "approval", title: "Allow Write?", options: [{ id: "yes", label: "Allow", intent: "allow_once" }], resolution: { state: "resolved", selectedOptionId: "yes" } } as unknown as ItemBody;
const line = (seq: number, at: number, from: number, text: string, more = {}) => ({ seq, at, from, text, ...more });

/** What a person reads, each thing in a word or two. */
const told = (entries: ConversationEntry[]) => entries.map(entry =>
  entry.kind === "message" ? `${entry.message.from.name}: ${entry.message.text}${entry.message.state === "streaming" ? "…" : ""}`
    : entry.kind === "work" ? `${entry.work.from!.name} ${entry.work.calls.map(({ kind, target }) => `${kind} ${target}`).join(", ")}`
    : entry.kind === "handoff" ? `${entry.handoff.from.name} asks ${entry.handoff.to.name}: ${entry.handoff.title} -> ${entry.handoff.outcome}`
    : entry.kind === "question" ? `answered ${entry.question.answer?.options}` : entry.kind === "turn" ? `${entry.turn.from!.name} ${entry.turn.state}${entry.turn.error ? `: ${entry.turn.error}` : ""}` : entry.kind);
const read = (talk: object, sessions: object, writing = {}): ConversationEntry[] => entriesOf({ talk: { seats, said: [], asked: [], ...talk }, folder: "D:/work", sessions, writing, person: PERSON, people, say });

test("work that was cut off and taken up again reads as one, with the question answered once and the check where it was asked for", () => {
  const said = [line(10, 100, PERSON, "Write a notice.", { to: [WRITER] }), line(20, 900, WRITER, "It is done.")];
  const asked = [{ seq: 15, at: 400, from: WRITER, to: CHECKER, text: "Allow Write?", leave: { tool: "Write", file: "D:\\work\\notice.md" }, answer: "Allow\nIt can be undone.", until: 500 }];
  const entries = read({ said, asked }, {
    w: [turn("a", 110, "interrupted"), row("a", 120, words("Let me see.")), row("a", 130, question("cancelled")), turn("b", 300), row("b", 310, question("resolved", "sat")), row("b", 390, write("completed")), row("b", 400, leave), row("b", 800, words("It is done."))],
    c: [turn("k", 410), row("k", 420, { kind: "tool-call", name: "Read", input: { file_path: "D:\\work\\rules.md" }, state: "completed" } as unknown as ItemBody), row("k", 430, words("Allow\nIt can be undone."))],
  });
  assert.deepEqual(told(entries), [
    "You: Write a notice.", "Writer: Let me see.", "answered sat", "Writer edit notice.md", "Writer asks Checker: Change notice.md -> Yes\nIt can be undone.", "Checker read rules.md", "Writer: It is done.", "Writer done",
  ]);
  const { items } = madeIn("4", entries);
  assert.deepEqual(items.filter(({ place }: { place?: string }) => place).map(({ kind, title, turn }: { kind: string; title: string; turn: string }) => [kind, title, turn]), [["document", "notice.md", "said-10"]]);
});

test("the person's words stand where they were said, and two at work are not mixed up", () => {
  const said = [line(10, 100, PERSON, "Go on."), line(11, 300, PERSON, "And the rain?")];
  const entries = read({ seats: seats.map(seat => ({ ...seat, since: 105 })), said }, {
    w: [turn("a", 110, "running"), row("a", 120, words("One.")), row("a", 310, words("Two."))], c: [turn("k", 105, "running"), row("k", 130, words("Mine."))],
  }, { [WRITER]: "One.\n\nTwo.", [CHECKER]: "Mine." });
  assert.deepEqual(told(entries), ["You: Go on.", "Checker: Mine.…", "Writer: One.", "You: And the rain?", "Writer: Two.…"]);
});

test("a turn that failed says why once, and before anything is known of its conversation the room's words are there", () => {
  const said = [line(10, 100, PERSON, "Go on."), line(20, 200, WRITER, "Out of reach.", { failed: true })];
  assert.deepEqual(told(read({ said }, { w: [turn("a", 110), row("a", 120, words("Out of reach."))] })), ["You: Go on.", "Writer failed: Out of reach."]);
  assert.deepEqual(told(read({ said: [said[0], line(20, 200, WRITER, "Here.")] }, {})), ["You: Go on.", "Writer: Here.", "Writer done"]);
});

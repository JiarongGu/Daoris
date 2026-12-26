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
const { entriesOf } = await load("talk"), { madeIn } = await load("results"), { stepsIn } = await load("steps"), { givenTo } = await load("calls");

const PERSON = 1, WRITER = 2, CHECKER = 3;
const seats = [{ id: WRITER, name: "Writer", role: 8, session: "w" }, { id: CHECKER, name: "Checker", role: 9, session: "c" }];
const people = { me: { id: "me", name: "You", kind: "person" }, seat: ({ id, name }: { id: number; name: string }) => (known[id] ??= { id: `${id}`, name }) }, known: Record<number, object> = {};
const say = { talk: { leftToYou: "Left to you.", unheard: (n: number) => `${n} unheard`, ended: (what: string[]) => `ended: ${what}` }, leave: { line: { command: (what: string) => `Run ${what}`, edit: (what: string) => `Change ${what}`, read: (what: string) => `Read ${what}` }, answers: { Allow: "Yes" } } };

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
    : entry.kind === "question" ? `answered ${entry.question.answer?.options}` : entry.kind === "turn" ? `${entry.turn.from!.name} ${entry.turn.state}${entry.turn.error ? `: ${entry.turn.error}` : ""}` : entry.kind === "step" ? entry.title : entry.kind);
const read = (talk: object, sessions: object, writing = {}): ConversationEntry[] => entriesOf({ talk: { seats, said: [], asked: [], ...talk }, folder: "D:/work", sessions, writing, person: PERSON, people, say });

test("work that was cut off and taken up again reads as one, with the question answered once and the check where it was asked for", () => {
  const said = [line(10, 100, PERSON, "Write a notice.", { to: [WRITER] }), line(20, 900, WRITER, "It is done.")];
  const asks = row("b", 400, leave), asked = [{ seq: 15, at: 400, from: WRITER, to: CHECKER, text: "Allow Write?", leave: { tool: "Write", file: "D:\\work\\notice.md" }, mark: asks.itemId, answer: "Allow\nIt can be undone.", until: 500 }];
  const entries = read({ said, asked }, {
    w: [turn("a", 110, "interrupted"), row("a", 120, words("Let me see.")), row("a", 130, question("cancelled")), turn("b", 300), row("b", 310, question("resolved", "sat")), row("b", 390, write("completed")), asks, row("b", 800, words("It is done."))],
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

test("while more is written, what stands above it stays the very same, also where the conversation no longer has it", () => {
  // Made again, all of a long conversation is drawn again for every few letters.
  const talk = { said: [line(10, 100, PERSON, "One?"), line(11, 200, WRITER, "One."), line(12, 300, PERSON, "Two?")] }, now = (text: string) => read(talk, { w: [turn("a", 310, "running"), row("a", 320, words(text))] });
  const before = now("Tw"), after = now("Two");
  assert.deepEqual(told(before).slice(0, 4), ["You: One?", "Writer: One.", "Writer done", "You: Two?"]);
  before.slice(0, 4).forEach((entry, at) => assert.equal(entry, after[at]));
});

test("of two steps a colleague was asked about soon after one another, each stands with its own", () => {
  const first = row("a", 120, leave), second = row("a", 160, leave), exchange = (seq: number, at: number, file: string, mark: string) => ({ seq, at, from: WRITER, to: CHECKER, text: `Allow Write? ${file}`, leave: { tool: "Write", file: `D:\\work\\${file}` }, mark, answer: "Allow", until: at + 10 });
  // The first was asked about in a turn before a restart, and is not to be taken for this one's.
  const entries = read({ said: [line(10, 100, PERSON, "Write both.")], asked: [exchange(9, 90, "old.md", "gone"), exchange(11, 120, "one.md", first.itemId), exchange(12, 160, "two.md", second.itemId)] }, { w: [turn("a", 110, "running"), first, second] });
  assert.deepEqual(told(entries), ["You: Write both.", "Writer asks Checker: Change one.md -> Yes", "Writer asks Checker: Change two.md -> Yes"]);
});

test("a turn is told from where something came of it, and a command by what it does", () => {
  const run = (command: string, more = {}) => ({ kind: "tool-call", name: "Bash", input: { command }, state: "completed", ...more }) as unknown as ItemBody, long = "cd \"/d/Work\" && npm test";
  const entries = read({ said: [line(10, 200, PERSON, "Go on."), line(20, 900, WRITER, "Done.")] }, { w: [turn("note", 150), turn("a", 300), row("a", 310, run(long)), row("a", 320, run("cd /d/elsewhere && ls")), row("a", 330, run("make", { state: "failed", output: { head: "Tool permission request failed: AbortError: Stream closed" } })), row("a", 800, words("Done."))] });
  assert.deepEqual(entries.flatMap(entry => entry.kind === "work" ? entry.work.calls.map(({ target, input, state }) => [target, input, state]) : []), [["npm test", long, "done"], ["cd /d/elsewhere && ls", "cd /d/elsewhere && ls", "done"], ["make", "make", "stopped"]]);
  assert.deepEqual(entries.flatMap(entry => entry.kind === "turn" ? entry.turn.startedAt : []), [300]);
});

test("a step that leave is still asked for is not told as running, and what is already running beside it is", () => {
  const run = (command: string) => ({ kind: "tool-call", name: "Bash", input: { command }, state: "running" }) as unknown as ItemBody, asks = { ...leave, title: "Allow Bash?", detail: JSON.stringify({ command: "publish" }, null, 2), resolution: { state: "pending" } } as unknown as ItemBody;
  const entries = read({ said: [line(10, 100, PERSON, "Go on.")] }, { w: [turn("a", 110, "running"), row("a", 115, write("completed")), row("a", 120, run("build")), row("a", 130, asks), row("a", 140, run("publish"))] });
  assert.deepEqual(entries.flatMap(entry => entry.kind === "work" ? entry.work.calls.map(({ target, state }) => [target, state]) : []), [["notice.md", "done"], ["build", "running"], ["publish", "queued"]]);
});

test("whoever has to allow a step is shown all it was given, whatever it is called and however long", () => {
  const told = (tool: string, input: object) => { const { kind, target, changes, rest, cut } = givenTo(tool, input, "D:/work"); return [kind, target, changes.length, rest.map(({ name, value }: { name: string; value: string }) => `${name}: ${value}`), cut]; };
  assert.deepEqual(told("mcp__deploy__run", { command: "status", target: "production", force: true }), ["tool", "deploy run", 0, ["command: status", "target: production", "force: true"], undefined]);
  assert.deepEqual(told("Bash", { command: "ls", dangerouslyDisableSandbox: true }), ["command", "ls", 0, ["dangerouslyDisableSandbox: true"], undefined]);
  assert.deepEqual(told("Edit", { file_path: "D:\\work\\price.ts", old_string: "1", new_string: "2", replace_all: true }), ["edit", "price.ts", 1, ["replace_all: true"], undefined]);
  assert.deepEqual(told("deploy/run", { truncated: true, byteLength: 90_000, head: "{\"target\"" }).slice(3), [[": {\"target\""], 90_000]);
  const long = Array.from({ length: 3000 }, (_, n) => `Line ${n}`).join("\n");
  assert.equal(givenTo("Write", { file_path: "D:\\work\\long.md", content: long }, "D:/work").changes[0].after, long);
});

test("a file written and then changed counts by what is different in the end", () => {
  const made = { kind: "tool-call", name: "Write", input: { file_path: "D:\\work\\notice.md", content: "One\nTwo\nThree" }, output: { head: "File created successfully at: D:\\work\\notice.md" }, state: "completed" } as unknown as ItemBody;
  const changed = { kind: "tool-call", name: "Write", input: { file_path: "D:\\work\\notice.md", content: "One\n2\nThree\nFour" }, output: { head: "Updated." }, state: "completed", editPatch: { hunks: [{ oldStart: 1, oldLines: 3, newStart: 1, newLines: 4, lines: [" One", "-Two", "+2", " Three", "+Four"] }] } } as unknown as ItemBody;
  const entries = read({ said: [line(10, 100, PERSON, "Write it."), line(20, 200, WRITER, "Done.")] }, { w: [turn("a", 110), row("a", 120, made), row("a", 130, words("Now better.")), row("a", 140, changed), row("a", 150, words("Done."))] });
  const { items } = madeIn("4", entries) as { items: { changes?: { path: string; added: number; removed: number }[] }[] };
  assert.deepEqual(items.flatMap(({ changes = [] }) => changes), [{ path: "notice.md", added: 4, removed: 0 }]);
});

test("steps are read whole, or one by one as Claude's newer programs tell them, and go when something else is asked", () => {
  const step = (name: string, input: object, head = "") => row("a", 120, { kind: "tool-call", name, input, output: { head }, state: "completed" } as unknown as ItemBody), asked = row("b", 200, { kind: "message", role: "user", blocks: [] } as unknown as ItemBody);
  const steps = (...rows: Item[]) => stepsIn(rows).map(({ title, state }: { title: string; state: string }) => [title, state]);
  assert.deepEqual(steps(step("TodoWrite", { todos: [{ content: "Bake", status: "in_progress" }, { content: "Eat", status: "pending" }] })), [["Bake", "running"], ["Eat", "queued"]]);
  const told = [step("TaskCreate", { subject: "Bake" }, "Task #1 created successfully: Bake"), step("TaskCreate", { subject: "Eat" }, "Task #2 created successfully: Eat"), step("TaskUpdate", { taskId: "1", status: "completed" })];
  assert.deepEqual(steps(...told), [["Bake", "done"], ["Eat", "queued"]]);
  assert.deepEqual(steps(...told, asked), [["Bake", "done"], ["Eat", "queued"]]);
  assert.deepEqual(steps(...told, step("TaskUpdate", { taskId: "2", status: "completed" }), asked), []);
});

test("a turn that failed says why once, and before anything is known of its conversation the room's words are there", () => {
  const said = [line(10, 100, PERSON, "Go on."), line(20, 200, WRITER, "Out of reach.", { failed: true })];
  assert.deepEqual(told(read({ said }, { w: [turn("a", 110), row("a", 120, words("Out of reach."))] })), ["You: Go on.", "Writer failed: Out of reach."]);
  assert.deepEqual(told(read({ said: [said[0], line(20, 200, WRITER, "Here.")] }, {})), ["You: Go on.", "Writer: Here.", "Writer done"]);
});

test("what one did by itself after a turn that failed stands with what the room was told of it, each time", () => {
  const outside = (at: number, body: ItemBody) => ({ ...row("", at, body), turnScope: { kind: "thread" } }) as unknown as Item, failed = { ...turn("a", 110), body: { kind: "turn", state: "completed", outcome: "failure", startedAt: 110, completedAt: 200 } } as unknown as Item;
  const said = [line(10, 100, PERSON, "Go on."), line(20, 200, WRITER, "Out of reach.", { failed: true }), line(30, 330, WRITER, "Written."), line(40, 430, WRITER, "Again.")];
  assert.deepEqual(told(read({ said }, { w: [failed, outside(310, write("completed")), outside(320, words("Written.")), outside(420, words("Again."))] })),
    ["You: Go on.", "Writer failed: Out of reach.", "Writer edit notice.md", "Writer: Written.", "Writer done", "Writer: Again.", "Writer done"]);
  // It stopped for a while in the middle of its words, so the room was told them in two.
  assert.deepEqual(told(read({ said: [...said.slice(0, 2), line(30, 330, WRITER, "Half of it"), line(40, 430, WRITER, "is swept.")] }, { w: [failed, outside(310, words("Half of it is swept."))] })),
    ["You: Go on.", "Writer failed: Out of reach.", "Writer: Half of it is swept.", "Writer done"]);
});

test("what ended with the one before is told where the next was first spoken to, by the commands themselves", () => {
  const said = [line(10, 100, PERSON, "Go on."), line(20, 200, WRITER, "It is on."), line(30, 300, PERSON, "Check it."), line(31, 310, WRITER, "", { ended: ["cd \"/d/work\" && npm run watch"] }), line(40, 400, WRITER, "Checked.")];
  assert.deepEqual(told(read({ said }, { w: [turn("b", 320), row("b", 330, words("Checked."))] })), ["You: Go on.", "Writer: It is on.", "Writer done", "You: Check it.", "ended: npm run watch", "Writer: Checked.", "Writer done"]);
});

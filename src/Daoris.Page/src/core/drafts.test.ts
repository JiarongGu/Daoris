import { test } from "node:test";
import assert from "node:assert/strict";
import type { Permission, PermissionReceipt, PressReply, PressRequest, Row } from "../gen/views.ts";
import { draftKeeper } from "./drafts.ts";
import { inline, lengthy, paste } from "./materials.ts";
import { Actions } from "./press.ts";
import { formOf } from "./queue.ts";
import { taskActions } from "./tasks.ts";

const id = "session/7";

// The desktop's storage, with room for so many characters in one entry and in all of them.
function storage(room = Infinity, total = Infinity) {
  const held = new Map<string, string>();
  return {
    get length() { return held.size; },
    key: (at: number) => [...held.keys()][at] ?? null,
    getItem: (key: string) => held.get(key) ?? null,
    setItem(key: string, value: string) {
      if (value.length > room || [...held].reduce((sum, [name, kept]) => name === key ? sum : sum + kept.length, value.length) > total) throw new DOMException("full", "QuotaExceededError");
      held.set(key, value);
    },
    removeItem(key: string) { held.delete(key); },
  };
}

const open = (kept: ReturnType<typeof storage>, invoke: (press: PressRequest) => Promise<PressReply> = async () => ({ retryable: false })) =>
  new Actions(invoke, assert.fail, undefined, draftKeeper(kept));

test("unsent words, what they answer and their files are there after a restart, each in its own place", () => {
  const kept = storage(), first = open(kept);
  const files = [{ name: "tide.csv", text: "1,中\r\n" }], quotes = [{ text: "High at noon", from: { key: "views.entry.message" } }];
  first.edit(id, { text: "half a sen", materials: files, quotes });
  first.edit("task/a", { text: "另一句" });
  first.edit("act/task/a", { text: "a form ends with its window" });
  const next = open(kept);
  const { text, materials, quotes: passages } = next.draft(id);
  assert.deepEqual([text, materials, passages], ["half a sen", files, quotes]);
  assert.equal(next.draft("task/a").text, "另一句");
  assert.equal(next.draft("act/task/a").text, "");
  next.edit(id);
  assert.equal(open(kept).draft(id).text, "");
  assert.equal(open(kept).draft(id).materials, undefined);
});

test("work half written out to others is there after a restart, and takes what it was begun with out of the box once it has gone", async () => {
  const kept = storage(), first = open(kept), form = "act/" + id, sheet = { name: "tide.csv", text: "1,中\r\n" };
  const talk = { id, kind: "session", version: 4, acts: ["send", "split"], children: [], evidence: { seq: 1 } } as unknown as Row;
  const tasks = (actions: Actions) => taskActions(actions, new Map(), () => ({ title: "", brief: "", role: "writer" }));
  first.edit(id, { text: "数一数来往的船", materials: [sheet], quotes: [{ text: "High at noon" }] });
  tasks(first).begin(talk, "split");
  const { parts = [] } = first.draft(form);
  first.edit(form, { parts: [...parts, { title: "", brief: "问问码头", role: "guide" }], ordered: true });
  // A form about one reading of a task still ends with the window it was opened in.
  first.edit("act/task/a", { kind: "learn", text: "a form ends with its window" });

  const sent: PressRequest[] = [], next = open(kept, async press => { sent.push(press); return { retryable: false }; });
  assert.deepEqual([next.draft(form).kind, next.draft(form).parts, next.draft(form).ordered], ["split", first.draft(form).parts, true]);
  assert.equal(next.draft("act/task/a").kind, undefined);
  next.edit(id, { text: next.draft(id).text + "，别的以后再说" });
  await tasks(next).submit(talk, "split");
  const { children, materials } = sent[0]!.payload as { children: object[]; materials: object[] };
  assert.deepEqual([children.length, materials], [2, [sheet]]);
  const { text, materials: files, quotes } = next.draft(id);
  assert.deepEqual([text, files, quotes], ["，别的以后再说", undefined, undefined], "only what was typed since is left");
  next.edit(form);
  assert.equal(open(kept).draft(form).kind, undefined, "a form that was sent or put away does not come back");
});

const steer = (action: string) => ({ action, single: true, count: 2 });
const job = { id: "task/1", kind: "task", version: 6, acts: ["split", "note", "learn", "stop", "retrospective"], children: [], text: "Open day",
  task: { revision: 4, steering: [steer("note"), steer("stop")], materials: [], targets: [] } } as unknown as Row;
const desk = (reply: () => PressReply | Promise<PressReply> = () => ({ retryable: false }), kept = storage()) => {
  const sent: PressRequest[] = [], actions = open(kept, async press => { sent.push(press); return reply(); }), tasks = taskActions(actions, new Map(), () => ({ title: "", brief: "", role: "writer" }));
  return { kept, sent, actions, tasks, form: () => actions.draft("act/task/1") };
};

test("a form that is put away opens again as it was left, and only letting go of it empties it", () => {
  const { actions, tasks, form } = desk(), brief = "问问礼堂周六是否空着", parts = [{ title: "", brief, role: "writer" }, { title: "", brief: "第二份", role: "guide" }];
  tasks.begin(job, "split");
  actions.edit("act/task/1", { parts, ordered: true });
  tasks.putAway(job.id);
  assert.equal(form().kind, undefined, "nothing stands open");
  assert.equal(actions.unsent("act/task/1"), brief, "and the list still says that something waits");
  tasks.begin(job, "split");
  assert.deepEqual([form().kind, form().parts, form().ordered, form().aside], ["split", parts, true, undefined]);
  tasks.drop(job.id);
  tasks.begin(job, "split");
  assert.deepEqual(form().parts, [{ title: "", brief: "", role: "writer" }]);
});

test("each act keeps its own words while another one's form is used, and a yes that was not given leaves nothing", async () => {
  const { actions, tasks, form, sent } = desk();
  tasks.begin(job, "note");
  actions.edit("act/task/1", { text: "先别动预算" });
  tasks.begin(job, "stop");
  actions.edit("act/task/1", { subtree: true });
  tasks.putAway(job.id);
  tasks.begin(job, "stop");
  assert.equal(form().subtree, false, "how far a stop reaches is asked again");
  await tasks.submit(job, "stop");
  assert.deepEqual([sent.at(-1)!.verb, form().kind, actions.unsent("act/task/1")], ["stop", undefined, "先别动预算"]);
  tasks.show(job.id, { kind: "learn", text: "旧经验", initial: "旧经验", replaces: "84" });
  assert.equal(actions.unsent("act/task/1"), "先别动预算", "words nobody changed are nobody's draft");
  actions.edit("act/task/1", { why: "雨天走不了" });
  tasks.show(job.id, { kind: "learn", text: "另一条", initial: "另一条", replaces: "85" });
  assert.equal(form().text, "另一条", "another lesson has a form of its own");
  tasks.reopen(job);
  assert.deepEqual([form().replaces, form().why], ["84", "雨天走不了"]);
  tasks.drop(job.id);
  tasks.reopen(job);
  assert.deepEqual([form().kind, form().text, form().tree], ["note", "先别动预算", 4]);
});

test("a form put away while it is on its way is gone once it has arrived, and stays when it is refused", async () => {
  let finish!: (reply: PressReply) => void;
  const { actions, tasks, form } = desk(() => new Promise(resolve => { finish = resolve; }));
  const send = async (reply: PressReply) => {
    tasks.begin(job, "note");
    actions.edit("act/task/1", { text: "先别动预算" });
    const gone = tasks.submit(job, "note");
    tasks.putAway(job.id);
    finish(reply);
    await gone;
  };
  await send({ retryable: false, refusal: { words: { key: "tasks.changed" } } });
  assert.equal(actions.unsent("act/task/1"), "先别动预算");
  await send({ retryable: false });
  assert.deepEqual([actions.unsent("act/task/1"), form().aside], [undefined, undefined]);
});

test("work written out to others is there after a restart though its form was put away, and so is a message half changed", () => {
  const { actions, tasks, kept } = desk(), parts = [{ title: "", brief: "看看潮汐表", role: "writer", materials: ["tide.csv"] }], materials = [{ name: "tide.csv", text: "1,中\r\n" }], waiting = formOf(id, 8);
  tasks.begin(job, "split");
  actions.edit("act/task/1", { parts, materials });
  tasks.begin(job, "note");
  actions.edit(waiting, { text: "Water tomorrow", initial: "Water today" });
  actions.putAway(waiting);
  const next = desk(undefined, kept);
  assert.equal(next.form().kind, undefined);
  next.tasks.begin(job, "split");
  assert.deepEqual([next.form().parts, next.form().materials], [parts, materials]);
  assert.deepEqual(next.actions.draft(waiting).aside, [{ text: "Water tomorrow", initial: "Water today" }]);
  assert.deepEqual(next.actions.opened(formOf(id, "")), [waiting], "the agent may take it up meanwhile, and then its words go to the box");
});

test("a file too large to keep is asked for again by its name, and the words beside it stay", () => {
  const kept = storage(200);
  open(kept).edit(id, { text: "Read this", materials: [{ name: "log.txt", text: "x".repeat(500) }] });
  const { text, materials, lost } = open(kept).draft(id);
  assert.deepEqual([text, materials, lost], ["Read this", undefined, ["log.txt"]]);
});

test("words whose answer was lost with the window leave the draft once the record shows them", t => {
  t.mock.timers.enable({ apis: ["setTimeout"] });
  const kept = storage();
  let key = "";
  const first = open(kept, press => { key = press.operationId; return new Promise<PressReply>(() => {}); });
  first.edit(id, { text: "sent as the window closed" });
  void first.run(id, 1, "send");
  const entry = (operationId: string) => new Map([["entry/1", { id: "entry/1", acts: [], evidence: { entry: { operationId } } } as unknown as Row]]);
  const next = open(kept);
  next.reconcile(entry("another"));
  assert.equal(next.draft(id).text, "sent as the window closed");
  next.reconcile(entry(key));
  assert.equal(next.draft(id).text, "");
  assert.equal(open(kept).draft(id).text, "");
});

test("a long paste joins as a file under a free name and can move into the words", () => {
  const actions = new Actions(async () => ({ retryable: false }), assert.fail);
  assert.deepEqual([lengthy("a line"), lengthy("line\n".repeat(60)), lengthy("字".repeat(4000))], [false, true, true]);
  actions.edit(id, { text: "Look at this" });
  for (const text of ["one", "two"]) paste(actions, id, text, number => `pasted-${number}.txt`);
  assert.deepEqual(actions.draft(id).materials?.map(file => file.name), ["pasted-1.txt", "pasted-2.txt"]);
  inline(actions, id, "pasted-1.txt");
  assert.deepEqual([actions.draft(id).text, actions.draft(id).materials], ["Look at this\n\none", [{ name: "pasted-2.txt", text: "two" }]]);
});

// A window that sent these words and closed before it heard, and the one opened after it.
function reopened(answer: (press: PressRequest) => PressReply, row = id, verb = "send") {
  const kept = storage(), sent: PressRequest[] = [];
  const first = open(kept, press => { sent.push(press); return new Promise<PressReply>(() => {}); });
  first.edit(row, { text: "sent as the window closed" });
  void first.run(row, 1, verb, undefined, undefined, "independent", { own: true });
  const asked: PressRequest[] = [];
  const next = open(kept, async press => { asked.push(press); return answer(press); });
  return { kept, next, key: sent[0]!.operationId, asked };
}
const settle = () => new Promise(resolve => setImmediate(resolve));

test("a press the last window left unanswered is asked about, never sent again, and its place waits for the answer", async () => {
  const { next, key, asked } = reopened(() => ({ retryable: false, outcome: { key: "views.done.send" } }));
  assert.equal(next.busy(id, "send"), true);
  await next.run(id, 2, "send");
  assert.equal(asked.length, 0);
  next.rejoin();
  await settle();
  assert.deepEqual(asked.map(press => [press.operationId, press.rejoin, press.payload]), [[key, true, undefined]]);
  assert.equal(next.draft(id).text, "");
  assert.equal(next.busy(id, "send"), false);
});

test("the first request of a task that arrived leaves the editor and says where it went", async () => {
  const { kept, next } = reopened(() => ({ retryable: false, taskId: "a", outcome: { key: "views.done.send" } }), "home", "open");
  next.rejoin();
  await settle();
  assert.equal(next.draft("home").text, "");
  assert.equal(next.departed("home")?.reply?.taskId, "a");
  assert.equal(open(kept).departed("home"), undefined);
});

test("words that never left stay in the editor, and sending them then is a first time", async () => {
  const { kept, next, key, asked } = reopened(({ rejoin }) => rejoin ? { retryable: false, unsent: true } : { retryable: false });
  next.rejoin();
  await settle();
  assert.equal(next.draft(id).text, "sent as the window closed");
  assert.equal(next.departed(id)?.reply?.unsent, true);
  await next.run(id, 2, "send");
  assert.notEqual(asked[1]!.operationId, key);
  assert.equal(asked[1]!.rejoin, undefined);
  assert.equal(next.draft(id).text, "");
  assert.equal(open(kept).departed(id), undefined);
});

test("words added while a message was on its way are what is left once it has arrived", async () => {
  let answer = (_: PressReply) => {};
  const actions = new Actions(() => new Promise<PressReply>(resolve => { answer = resolve; }), assert.fail);
  actions.edit(id, { text: "Water the beds" });
  const sending = actions.run(id, 1, "send");
  actions.edit(id, { text: "Water the beds\nand the pots" });
  answer({ retryable: false });
  await sending;
  assert.equal(actions.draft(id).text, "and the pots");
});

test("a file Daoris keeps stays with its words where there is no room for a text, and the message that took it is told by it", async t => {
  t.mock.timers.enable({ apis: ["setTimeout"] });
  const table = { name: "table.xlsx", text: "", file: { name: "table.xlsx", path: "attachments/1/table.xlsx", bytes: 4 << 20 } };
  const newer = { ...table, file: { ...table.file, path: "attachments/2/table.xlsx" } };
  const kept = storage(300), first = open(kept, () => new Promise<PressReply>(() => {}));
  first.edit(id, { text: "Look", materials: [table, { name: "log.txt", text: "x".repeat(400) }] });
  assert.deepEqual([open(kept).draft(id).materials, open(kept).draft(id).lost], [[table], ["log.txt"]]);
  first.edit(id, { materials: [table] });
  void first.run(id, 1, "send");
  first.edit(id, { materials: [newer] });
  const next = open(kept, async () => ({ retryable: false }));
  next.rejoin();
  await settle();
  assert.deepEqual(next.draft(id).materials, [newer], "another version under the same name was not in that message");
});

for (const arrived of [true, false]) test("a message left on its way is told from the next one after a restart, arrived: " + arrived, async t => {
  t.mock.timers.enable({ apis: ["setTimeout"] });
  const kept = storage(), first = open(kept, () => new Promise<PressReply>(() => {}));
  first.edit(id, { text: "Water the beds" });
  void first.run(id, 1, "send");
  first.edit(id, { text: "Is it dry?" });
  const next = open(kept, async () => arrived ? { retryable: false } : { retryable: false, refusal: { words: { key: "views.messageRefused" } } });
  next.rejoin();
  await settle();
  assert.equal(next.draft(id).text, "Is it dry?");
  const waiting = () => next.returned(id).map(({ draft }) => draft.text);
  assert.deepEqual(waiting(), arrived ? [] : ["Water the beds"]);
  await next.run(id, 2, "send");
  assert.deepEqual(waiting(), arrived ? [] : ["Water the beds"], "words shown nowhere else outlast what is sent after them");
  if (arrived) return;
  next.takeBack(next.returned(id)[0]!.request.operationId);
  assert.equal(open(kept).draft(id).text, "Water the beds\n\nIs it dry?");
  assert.equal(open(kept).departed(id), undefined);
});

test("words some of a chat did not get before the window closed wait in the next one for those alone", async () => {
  const kept = storage(), first = open(kept, () => new Promise<PressReply>(() => {}));
  first.edit(id, { text: "When do we plant?", to: [id, "session/8"] });
  void first.address({ id, version: 1 } as Row, { to: [id, "session/8"], bring: [] });
  const next = open(kept, async () => ({ retryable: false, missed: ["session/8"], refusal: { words: { key: "views.partlySent" } } }));
  // One copy is on the page before the host has said what became of the others.
  next.reconcile(new Map([["entry/1", { id: "entry/1", acts: [], evidence: { entry: { operationId: next.departed(id)!.request.operationId, round: 4 } } } as unknown as Row]]));
  assert.deepEqual(next.draft(id).to, [id, "session/8"]);
  next.rejoin();
  await settle();
  const later = open(kept);
  for (const { text, to } of [next.draft(id), later.draft(id)]) assert.deepEqual([text, to], ["When do we plant?", ["session/8"]]);
  assert.equal(later.departed(id), undefined, "it is not asked about again");
});

for (const begun of [false, true]) test("a new chat that opened while the window was closed holds what somebody missed, with words begun there: " + begun, async () => {
  const kept = storage(), first = open(kept, () => new Promise<PressReply>(() => {})), sheet = { name: "beds.txt", text: "north" }, others = [{ companion: "rook", role: "scout" }];
  const partly = async () => ({ retryable: false, session: "7", missed: ["companion/rook"], refusal: { words: { key: "views.partlySent" }, text: "Rook: it is stopped" } });
  first.edit("home", { text: "When do we plant?", materials: [sheet], companion: "wren", role: "writer", others, direct: true });
  void first.run("home", 1, "start");
  if (begun) first.edit(id, { text: "Thank you", to: [id] });
  const again = async () => { const next = open(kept, partly); next.rejoin(); await settle(); return next; };
  await again();
  // Whoever closes the window once more before they turn to it still finds all of it.
  const later = await again(), waiting = later.returned(id);
  assert.deepEqual([later.draft("home").text, later.draft("home").materials], ["", undefined]);
  assert.equal(waiting.length, begun ? 1 : 0);
  if (begun) {
    assert.equal(later.draft(id).text, "Thank you");
    later.edit(id, { text: "" });
    later.takeBack(waiting[0]!.request.operationId);
  }
  const { text, materials, to, others: asked } = later.draft(id);
  assert.deepEqual([text, materials, to, asked], ["When do we plant?", [sheet], ["companion/rook"], others]);
  assert.equal(open(kept).departed(id), undefined);
});

for (const end of ["arrived", "refused"]) test("an invitation sent again as the window closed gives the box back to everyone, " + end, async () => {
  const kept = storage(), others = [{ companion: "rook", role: "scout" }], first = open(kept, async () => ({ retryable: false, session: "7", missed: ["companion/rook"], refusal: { words: { key: "views.partlySent" } } }));
  first.edit("home", { text: "When do we plant?", companion: "wren", role: "writer", others, direct: true });
  await first.run("home", 1, "start", undefined, undefined, "independent", { navigate: false });
  const row = { id, version: 1 } as Row, whom = { to: [], bring: others }, second = open(kept, () => new Promise<PressReply>(() => {}));
  assert.deepEqual(second.draft(id).to, ["companion/rook"]);
  void second.address(row, whom);
  second.edit(id, { text: "When do we plant? And water?" });
  const next = open(kept, async () => ({ retryable: false, ...end === "refused" && { refusal: { words: { key: "views.messageRefused" } } } }));
  next.rejoin();
  await settle();
  const later = open(kept);
  for (const { text, to } of [next.draft(id), later.draft(id)]) assert.deepEqual([text, to], ["And water?", []]);
  if (end === "arrived") return assert.equal(next.returned(id).length, 0);
  next.edit(id, { text: "" });
  next.takeBack(next.returned(id)[0]!.request.operationId);
  assert.deepEqual([next.draft(id).text, next.draft(id).to], ["When do we plant?", ["companion/rook"]]);
  await next.address(row, whom);
  await settle();
  assert.deepEqual(next.returned(id).length, 0);
});

test("the words of a new direction leave their box once it is on record, and the message beside them stays", async t => {
  t.mock.timers.enable({ apis: ["setTimeout"] });
  const kept = storage(), box = "branch/" + id, first = open(kept, () => new Promise<PressReply>(() => {}));
  first.edit(id, { text: "half written" });
  first.edit(box, { from: { entry: 3 }, text: "make it green" });
  void first.run(id, 1, "branch", { at: 3, text: "make it green" }, undefined, "independent", { own: true, box });
  const next = open(kept, async () => ({ retryable: false, session: "8" }));
  assert.equal(next.busy(id, "branch"), true);
  next.rejoin();
  await settle();
  assert.deepEqual([next.draft(box), next.draft(id).text], [{ text: "" }, "half written"]);
  assert.equal(next.departed(id)?.reply?.session, "8");
});

test("a waiting message being changed and a reason being given are there after a restart", () => {
  const kept = storage(), first = open(kept), form = formOf(id, 8);
  first.edit(form, { text: "Water tomorrow", initial: "Water today" });
  first.edit("ask/8", { text: "Not before noon" });
  const next = open(kept);
  assert.deepEqual(next.opened(formOf(id, "")), [form]);
  assert.deepEqual([next.draft(form).text, next.draft("ask/8").text], ["Water tomorrow", "Not before noon"]);
  next.edit(form);
  assert.deepEqual(open(kept).opened(formOf(id, "")), []);
});

test("a reason outlives a host that starts again, and goes on in the conversation when its card ends without it", () => {
  const card = { seq: 8, version: 1, session: "7" } as Permission, actions = new Actions(async () => ({ retryable: false }), assert.fail);
  const receipt = (state: PermissionReceipt["state"], text?: string) => actions.reconcile(new Map([["receipt/8",
    { id: "receipt/8", acts: [], evidence: {}, receipt: { card, state, text } } as unknown as Row]]));
  const now = () => [actions.draft("ask/8").text, actions.draft(id).text];
  actions.edit(id, { text: "half a sen" });
  actions.edit("ask/8", { text: "The dates are wrong" });
  actions.reconcile(undefined, []);
  actions.reconcile(undefined, [{ ...card, version: 2 }]);
  receipt("pending");
  assert.deepEqual(now(), ["The dates are wrong", "half a sen"]);
  receipt("expired");
  assert.deepEqual(now(), ["", "The dates are wrong\n\nhalf a sen"]);
  actions.edit("ask/8", { text: "Too early" });
  receipt("refused", "Too early");
  assert.deepEqual(now(), ["", "The dates are wrong\n\nhalf a sen"], "what the agent heard is not said again");
});

test("where not everything fits, the words are kept and the largest file is asked for again", () => {
  const kept = storage(Infinity, 700), first = open(kept);
  first.edit("task/a", { text: "See this", materials: [{ name: "big.txt", text: "x".repeat(500) }] });
  first.edit(id, { text: "y".repeat(400) });
  const next = open(kept), { text, materials, lost } = next.draft("task/a");
  assert.equal(next.draft(id).text.length, 400);
  assert.deepEqual([text, materials, lost], ["See this", undefined, ["big.txt"]]);
});

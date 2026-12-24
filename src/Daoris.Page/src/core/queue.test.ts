import { test } from "node:test";
import assert from "node:assert/strict";
import type { PendingInput, PressReply, PressRequest, Row } from "../gen/views.ts";
import { Actions } from "./press.ts";
import { formOf, queueActions } from "./queue.ts";

const session = { id: "session/7", version: 4, acts: ["send", "interrupt"], evidence: {} } as unknown as Row;
const item = (number: number, ...acts: string[]) => ({ number, acts, text: "Message " + number } as PendingInput);
const taken: PressReply = { retryable: false, refusal: { words: { key: "views.queueTaken" } } };

function desk(answer: (press: PressRequest) => PressReply | Promise<PressReply> = () => ({ retryable: false })) {
  const sent: PressRequest[] = [];
  const actions = new Actions(async press => { sent.push(press); return answer(press); }, assert.fail);
  return { actions, sent, queue: queueActions(actions) };
}
const calls = (sent: PressRequest[]) => sent.map(({ verb, payload }) => [verb, (payload as { entry?: number } | undefined)?.entry]);

test("a change to one waiting message does not hold up another", async () => {
  let finish = (_: PressReply) => {};
  const { sent, queue } = desk(press => press.verb === "unsay" ? { retryable: false } : new Promise(resolve => { finish = resolve; }));
  const first = queue.advance(session, item(8));
  assert.deepEqual([queue.busy(session.id, 8), queue.busy(session.id, 9)], [true, false]);
  assert.equal(await queue.unsay(session, item(9)), true);
  finish({ retryable: false });
  assert.equal(await first, true);
  assert.deepEqual(calls(sent), [["advance", 8], ["unsay", 9]]);
});

test("changed words stay in their form when the agent already has the message, and go once they are taken", async () => {
  let reply = taken;
  const { actions, sent, queue } = desk(() => reply), form = formOf(session.id, 8);
  actions.edit(form, { text: "Message 8, but tomorrow" });
  assert.equal(await queue.revise(session, item(8)), false);
  assert.equal(actions.draft(form).text, "Message 8, but tomorrow");
  assert.equal(queue.last(session.id, 8)?.reply?.refusal?.words.key, "views.queueTaken");
  reply = { retryable: false };
  assert.equal(await queue.revise(session, item(8)), true);
  assert.equal(actions.draft(form).text, "");
  assert.deepEqual(sent.at(-1)?.payload, { entry: 8, text: "Message 8, but tomorrow" });
});

test("having a message read now puts it first and then interrupts, and interrupts nothing if it could not be moved", async () => {
  const open = desk();
  await open.queue.now(session, item(9, "advance", "revise"));
  await open.queue.now(session, item(8, "revise"));
  assert.deepEqual(calls(open.sent), [["advance", 9], ["interrupt", undefined], ["interrupt", undefined]]);
  const late = desk(() => taken);
  await late.queue.now(session, item(9, "advance"));
  assert.deepEqual(calls(late.sent), [["advance", 9]]);
});

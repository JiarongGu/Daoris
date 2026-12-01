// A host that stops answering is said plainly: a request unanswered past the limit with nothing heard from the host in that time is silence, it says when the host
// last spoke, and the first word after it ends it. A page that stops is said by its own words, the fault's message on one line.
import { test } from "node:test";
import assert from "node:assert/strict";
import { Silence, stoppedMessage } from "./silence.ts";

test("a request unanswered past the limit is silence that says when the host last spoke, and any word from the host ends it", () => {
  const host = new Silence(15_000);
  host.heard(1_000);
  host.asked(1, 2_000);
  assert.deepEqual(host.state(10_000), { silent: false });   // within the limit

  assert.deepEqual(host.state(20_000), { silent: true, lastHeard: 1_000 });
  host.heard(21_000);   // an event: the host is there
  assert.deepEqual(host.state(22_000), { silent: false });

  host.asked(2, 22_000);
  assert.equal(host.state(40_000).silent, true);
  host.answered(2, 41_000);
  assert.deepEqual(host.state(42_000), { silent: false });
});

test("events heard keep a host that is slow to answer from being called silent, and a host never heard from says no time", () => {
  const host = new Silence(15_000);
  host.asked(1, 0);
  assert.deepEqual(host.state(16_000), { silent: true, lastHeard: undefined });
  host.heard(10_000);
  assert.equal(host.state(16_000).silent, false);   // spoke 6 s ago, though the request still waits
});

test("a request the bridge gave up on no longer waits, so the host is not called silent for it again", () => {
  const host = new Silence(15_000);
  host.asked(1, 0);
  assert.equal(host.state(16_000).silent, true);
  host.gaveUp(1);
  assert.equal(host.state(17_000).silent, false);
});

test("a page's fault is said by its message on one line, whatever was thrown", () => {
  assert.equal(stoppedMessage(new Error("Maximum update depth exceeded.\n    at Foo")), "Maximum update depth exceeded.");
  assert.equal(stoppedMessage("plain words"), "plain words");
  assert.equal(stoppedMessage({ nothing: 1 }), "");
});

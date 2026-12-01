// Words are said in one pass: a part is said in its place, and a value that looks like a place is never filled.
import { test } from "node:test";
import assert from "node:assert/strict";
import { say } from "./translate.ts";

test("a part of words is said in its place and an argument that looks like a place stays as it is", () => {
  const words = { key: "actor.holder" as const, args: { role: "{agent}", agent: "x" } };
  assert.equal(say(words), "the {agent} holder (x)");
  assert.equal(say({ key: "actor.agent" as const, args: { role: "build" }, parts: { agent: { key: "actor.owner" as const } } }), "the build agent (the owner)");
});

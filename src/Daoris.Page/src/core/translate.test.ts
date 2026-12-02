// Words are said in one pass: a part is said in its place, and a value that looks like a place is never filled.
import { test } from "node:test";
import assert from "node:assert/strict";
import { say } from "./translate.ts";

test("a part of words is said in its place and an argument that looks like a place stays as it is", () => {
  const words = { key: "actor.holder" as const, args: { role: "{agent}", agent: "x" } };
  assert.equal(say(words), "the {agent} holder (x)");
  assert.equal(say({ key: "actor.agent" as const, args: { role: "builder" }, parts: { agent: { key: "actor.owner" as const } } }), "the builder agent (the owner)");
  // An actor carries its role one level down, said in the reader's language too.
  assert.equal(say({ key: "lines.story.said" as const, parts: { by: { key: "actor.agent" as const, args: { agent: "x" }, parts: { role: { key: "role.builder" as const } } } } }), "Said by the builder agent (x)");
});

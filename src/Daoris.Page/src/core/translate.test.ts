// Words are said in one pass: a part is said in its place, and a value that looks like a place is never filled.
import { test } from "node:test";
import assert from "node:assert/strict";
import { say, setLanguage } from "./translate.ts";

test("a part of words is said in its place and an argument that looks like a place stays as it is", () => {
  const words = { key: "actor.holder" as const, args: { role: "{agent}", agent: "x" } };
  assert.equal(say(words), "the {agent} holder (x)");
  assert.equal(say({ key: "actor.agent" as const, args: { role: "builder" }, parts: { agent: { key: "actor.owner" as const } } }), "the builder agent (the owner)");
  // An actor carries its role one level down, said in the reader's language too.
  assert.equal(say({ key: "lines.story.said" as const, parts: { by: { key: "actor.agent" as const, args: { agent: "x" }, parts: { role: { key: "role.builder" as const } } } } }), "Said by the builder agent (x)");
});

test("in Chinese a value of Latin letters or digits beside a Han character is spaced from it, as Chinese typography writes it, and English is never touched", () => {
  (globalThis as { document?: unknown }).document ??= { documentElement: {} };
  const rule = { key: "work.rule.with" as const, args: { pattern: "npm *" }, parts: { role: { key: "role.builder" as const }, answer: { key: "work.rule.allow" as const },
    scope: { key: "work.rule.scope.place" as const, parts: { place: { key: "place.named" as const, args: { name: "inkwell" } } } } } };
  const detail = { key: "work.rule.detail" as const, args: { uses: "7" }, parts: { by: { key: "work.rule.seed" as const } } };
  setLanguage("zh-Hans");
  try {
    assert.equal(say(rule), "“npm *”：构建者在 inkwell 始终允许");
    assert.equal(say(detail), "由 Daoris 默认设定 · 已使用 7 次，最近一次");
  } finally { setLanguage("en"); }
  assert.equal(say(detail), "By Daoris’s default · used 7 times, last");
});

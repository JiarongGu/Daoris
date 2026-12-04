// Words are said in one pass: a part is said in its place, and a value that looks like a place is never filled.
import { test } from "node:test";
import assert from "node:assert/strict";
import { say, setLanguage } from "./translate.ts";

test("a part of words is said in its place and an argument that looks like a place stays as it is", () => {
  const words = { key: "actor.holder" as const, args: { role: "{agent}", agent: "x" } };
  assert.equal(say(words), "the {agent} (x)");
  assert.equal(say({ key: "actor.agent" as const, args: { role: "builder" }, parts: { agent: { key: "actor.root" as const } } }), "the builder agent (you)");
  // An actor carries its role one level down, said in the reader's language too.
  assert.equal(say({ key: "lines.story.said" as const, parts: { by: { key: "actor.agent" as const, args: { agent: "x" }, parts: { role: { key: "role.builder" as const } } } } }), "Said by the builder agent (x)");
});

test("in Chinese a value of Latin letters or digits beside a Han character is spaced from it, as Chinese typography writes it, and English is never touched", () => {
  (globalThis as { document?: unknown }).document ??= { documentElement: {} };
  const rule = { key: "work.rule.with" as const, args: { pattern: "npm *" }, parts: { role: { key: "role.builder" as const }, answer: { key: "work.rule.allow" as const },
    scope: { key: "work.rule.scope.place" as const, parts: { place: { key: "place.named" as const, args: { name: "inkwell" } } } } } };
  const detail = { key: "work.rule.detail" as const, args: { uses: "7" }, parts: { by: { key: "work.rule.seed" as const } }, times: { last: "2026-12-02T03:40:37+00:00" } };
  setLanguage("zh-Hans");
  try {
    assert.equal(say(rule), "“npm *”：构建者在 inkwell：允许");
    assert.ok(say(detail).startsWith("由 Daoris 开始时的规则设定 · 已使用 7 次，最近一次 "));
  } finally { setLanguage("en"); }
  assert.ok(say(detail).startsWith("By Daoris’s rule from the start · uses: 7, last "));
});

test("in Chinese a sentence's own space beside a value stays only where the value meets it with a Latin letter or a digit, so a Chinese value joins its sentence", () => {
  (globalThis as { document?: unknown }).document ??= { documentElement: {} };
  const at = (name: string) => ({ key: "work.rule.scope.place" as const, parts: { place: { key: "place.named" as const, args: { name } } } });
  setLanguage("zh-Hans");
  try {
    assert.equal(say(at("inkwell")), "在 inkwell");
    assert.equal(say(at("主仓库")), "在主仓库");
    assert.equal(say(at("“主仓库”")), "在“主仓库”");
  } finally { setLanguage("en"); }
});

test("a time argument of words is the reader's local time in the reader's language, never the instant's raw text", () => {
  (globalThis as { document?: unknown }).document ??= { documentElement: {} };
  const iso = "2026-12-02T03:40:37+00:00";
  const detail = { key: "work.exit.detail" as const, times: { since: iso } };
  const local = (lang: string) => new Intl.DateTimeFormat(lang, { dateStyle: "medium", timeStyle: "short" }).format(new Date(iso));
  assert.ok(say(detail).includes(local("en")));
  assert.ok(!say(detail).includes("03:40:37"));
  setLanguage("zh-Hans");
  try { assert.ok(say(detail).includes(local("zh-Hans"))); } finally { setLanguage("en"); }
});

test("an agent's id in a sentence is its display name from the one provider entry, in both languages, and an agent with no entry stands as it is", () => {
  (globalThis as { document?: unknown }).document ??= { documentElement: {} };
  const said = { key: "actor.agent" as const, args: { agent: "claude-code" }, parts: { role: { key: "role.builder" as const } } };
  assert.ok(say(said).includes("Claude Code"));
  assert.equal(say({ key: "actor.agent" as const, args: { agent: "codex-acp" }, parts: { role: { key: "role.builder" as const } } }).includes("codex-acp"), false);
  setLanguage("zh-Hans");
  try { assert.equal(say(said).includes("claude-code"), false); } finally { setLanguage("en"); }
  assert.ok(say({ key: "actor.agent" as const, args: { agent: "stub" }, parts: { role: { key: "role.builder" as const } } }).includes("stub"));
});

import { test } from "node:test";
import assert from "node:assert/strict";
import { arrange, offers, recall } from "./src/core/desk.ts";
import { shortcut } from "./src/core/shortcuts.ts";
import { nearby } from "./src/core/navigation.ts";
import { row } from "./src/gallery/row.ts";

import { Store } from "./src/core/store.ts";
import { here } from "./src/core/navigation.ts";

test("members and inbox have their own back stops over the same home record", async () => {
  const opened: string[] = [];
  const store = new Store(async request => {
    opened.push(request.place);
    return { status: { stream: "window", ready: true, revision: 1, asks: [] }, snapshot: { place: request.place, seq: 1, rows: [] } };
  }, notify => notify(), async () => ({ retryable: false }));
  await store.open({ place: "home" });
  await store.open({ place: "home" }, undefined, { section: "team" });
  const members = here(store.read()).title;
  await store.open({ place: "home" }, undefined, { section: "attention" });
  assert.notEqual(here(store.read()).title, members);
  await store.retry();
  assert.equal(store.read().section, "attention");
  await store.travel(-1);
  assert.equal(store.read().section, "team");
  await store.travel(-1);
  assert.equal(store.read().section, undefined);
  assert.ok(opened.every(place => place === "home"));
});

const usual = recall();
const key = (key: string, held: Partial<KeyboardEvent> = {}) =>
  shortcut({ key, altKey: false, ctrlKey: false, metaKey: false, shiftKey: false, isComposing: false, keyCode: 0, ...held });

test("the list gives way first, then the column narrows, and only then does it cover the page", () => {
  const at = (width: number, beside: boolean) => { const { tucked, covered, right } = arrange(width, usual, beside); return { tucked, covered, right }; };
  assert.equal(arrange(1280, usual, false, "settings").tucked, true, "settings has its own navigation");
  assert.equal(arrange(1280, usual, false, "session/21").tucked, false, "leaving settings restores the session list");
  assert.deepEqual(at(1280, true), { tucked: false, covered: false, right: 320 });
  assert.deepEqual(at(1024, true), { tucked: true, covered: false, right: 320 });
  assert.deepEqual(at(1024, false), { tucked: false, covered: false, right: 320 });
  assert.deepEqual(at(670, true), { tucked: true, covered: false, right: 310 });
  assert.deepEqual(at(512, true), { tucked: true, covered: true, right: 320 });
  assert.equal(arrange(360, usual, true).right, 312, "a covering column leaves the page's edge to press");
  assert.equal(arrange(1280, { ...usual, right: 460 }, true).right, 460, "a wider column the person chose stays wide");
  assert.equal(arrange(1280, { ...usual, right: 460 }, "work").right, 300, "and the overview keeps its own width");
});

test("a kept layout comes back within its bounds, and a broken one reads as the usual", () => {
  assert.deepEqual(recall(JSON.stringify({ list: false, left: 9000, right: 1 })), { list: false, left: 420, right: 300, rail: 300 });
  for (const text of ["{", "null", "5", '{"left":"wide"}', null]) assert.deepEqual(recall(text), usual, String(text));
});

test("each page offers what can stand beside it", () => {
  const task = row("task/a", "task", { task: {} as never }), agent = row("session/7", "session", { within: "task/a" }), alone = row("session/8", "session");
  const panel = row("panel/journal", "panel", { panel: { title: "Journal", text: "March" } });
  const rows = (...list: ReturnType<typeof row>[]) => new Map([task, agent, alone, ...list].map(item => [item.id, item]));
  assert.deepEqual(offers({ rows: rows(), place: "session/7" }), ["work", "inspect"]);
  assert.deepEqual(offers({ rows: rows(), place: "session/8" }), ["work", "inspect"], "a conversation on no task has an overview too");
  assert.deepEqual(offers({ rows: rows(), place: "task/a" }), ["work", "inspect"]);
  assert.deepEqual(offers({ rows: rows(), place: "home" }), []);
  assert.deepEqual(offers({ rows: rows(row("panels", "panels", { children: [panel.id] }), panel), place: "home" }), ["displays"]);
  assert.deepEqual(offers({ rows: rows(row("panels", "panels", { children: [panel.id] })), place: "home" }), [], "a withdrawn panel leaves nothing to open");
});

test("the switcher starts from the last places, never the one on screen, and leaves the archive out", () => {
  const entry = (id: string, section: "active" | "earlier", archived = false) => row(id, "session", { section,
    navigation: { archived, muted: false, pinned: false, unread: false, position: 1, seen: 1 } });
  const all = [entry("session/1", "earlier"), entry("session/2", "active"), entry("session/3", "earlier", true), entry("session/4", "earlier")];
  const rows = new Map([row("sessions", "list", { children: all.map(item => item.id) }), ...all].map(item => [item.id, item]));
  const ids = (visited: string[]) => nearby({ rows, place: "session/4" }, visited).map(item => item.id);
  assert.deepEqual(ids(["session/4", "settings", "session/1", "session/9"]), ["session/1", "session/2"]);
  assert.deepEqual(ids(["session/3"]), ["session/2", "session/1"]);
  assert.deepEqual(ids([]), ["session/2", "session/1"]);
});

test("the window takes its own keys and leaves an input method's and the editor's alone", () => {
  assert.equal(key("b", { ctrlKey: true }), "list");
  assert.equal(key("b", { ctrlKey: true, altKey: true }), "beside");
  assert.equal(key("E", { ctrlKey: true, shiftKey: true }), "inspect");
  assert.equal(key("ArrowLeft", { altKey: true }), "back");
  assert.equal(key("F1"), "help");
  assert.equal(key("o", { ctrlKey: true }), "folder");
  assert.equal(key("o", { ctrlKey: true, shiftKey: true }), undefined);
  assert.equal(key("F1", { keyCode: 229 }), undefined);
  assert.equal(key("Escape"), "escape");
  for (const held of [{ isComposing: true }, { keyCode: 229 }, { metaKey: true }]) assert.equal(key("b", { ctrlKey: true, ...held }), undefined);
  for (const name of ["b", "a", "Enter", "ArrowLeft"]) assert.equal(key(name), undefined);
});

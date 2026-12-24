import { test } from "node:test";
import assert from "node:assert/strict";
import { extensionsOf, isListed, panelsOf, spotOf, takesPart, undriven, waitsForStart } from "./src/core/extensions.ts";
import { row } from "./src/gallery/row.ts";
import { Store } from "./src/core/store.ts";
import type { ExtensionState, ExtensionView, PressReply, PressRequest } from "./src/gen/views.ts";

const entry = (name: string, state: ExtensionState, version = "1"): ExtensionView => ({ name, version, state, layers: [] });

test("an extension listed twice is one thing with a now and a next", () => {
  const items = extensionsOf([entry("a", "leaving"), entry("b", "running"), entry("c", "leaving"), entry("d", "leaving"), entry("a", "next", "2"), entry("c", "off"), entry("e", "off")]);
  assert.deepEqual(items.map(i => [i.name, takesPart(i), isListed(i), waitsForStart(i)]), [
    ["a", true, true, true], ["b", true, true, false], ["c", false, true, true], ["d", false, false, true], ["e", false, true, false],
  ]);
});

test("a link leads to a card or to what an extension does now, and a panel's to the extension that brought it", () => {
  const all = extensionsOf([{ ...entry("Journal", "running"), layers: [{ contract: "displays", name: "notes" }] }]);
  assert.deepEqual(spotOf("plugin/tidy", all), { running: false, card: "plugin/tidy" });
  assert.deepEqual(spotOf("extension/a/b", all), { running: true, plugin: "a/b" });
  assert.deepEqual(spotOf("display/notes", all), { running: true, display: "notes", plugin: "Journal" });
  assert.equal(spotOf("display/gone", all).plugin, undefined);
  const panels = ["panel/notes", "panel/notes/7", "panel/notes-2"].map(id => row(id, "panel"));
  assert.deepEqual(panelsOf(panels, "notes").map(p => p.id), ["panel/notes", "panel/notes/7"]);
});

test("conversations whose driver is gone stand together by whose driver it was", () => {
  const stopped = (id: string, provider: string) => row(id, "session", { detail: { key: "views.stopped.driver", args: { provider } } });
  const sessions = [stopped("session/1", "orchard"), row("session/2", "session"), stopped("session/3", "brook"), stopped("session/4", "orchard")];
  assert.deepEqual(undriven(sessions).map(([provider, rows]) => [provider, rows.map(r => r.id)]), [["orchard", ["session/1", "session/4"]], ["brook", ["session/3"]]]);
});

function adding(answer: (press: PressRequest) => PressReply | Promise<PressReply>) {
  const presses: PressRequest[] = [];
  const store = new Store(async () => { throw Error("unused"); }, paint => paint(), async () => ({ entries: [], waiting: [], fill: 0 }), async press => {
    presses.push(press);
    return answer(press);
  });
  return { store, presses, verbs: () => presses.map(p => p.row + "/" + p.verb) };
}
const chosen: PressReply = { retryable: false, folder: "/work/tidy" };

test("a folder is read first, and one with no plugin installs nothing until the person says it is native", async () => {
  const { store, presses, verbs } = adding(({ verb, row }) => verb === "folder" ? chosen
    : row === "plugins" ? { retryable: false, refusal: { words: { key: "views.denied" }, text: "There is no plugin in /work/tidy." } }
    : { retryable: false, outcome: { key: "extensions.done.install", args: { name: "Tidy" } } });
  await store.extensions.find();
  assert.equal(store.extensions.adding().kind, "native");
  assert.deepEqual(verbs(), ["home/folder", "plugins/look"]);
  await store.extensions.installNative();
  assert.deepEqual([presses.at(-1)!.row, presses.at(-1)!.payload], ["extensions", { path: "/work/tidy" }]);
  assert.equal(store.extensions.adding().kind, undefined);
  assert.equal(store.actions.operation("extensions", "install")?.reply?.outcome?.key, "extensions.done.install");
});

test("a refused installation keeps what the folder holds, and an installed one of several stays beside the others", async () => {
  const one = (id: string) => ({ id, title: id, format: "claude", skills: [], connectors: [], unused: [] });
  let refuse = true;
  const { store } = adding(({ verb }) => verb === "folder" ? chosen : verb === "look" ? { retryable: false, packages: [one("a"), one("b")] }
    : refuse ? { retryable: false, refusal: { words: { key: "views.denied" }, text: "It did not start." } } : { retryable: false });
  await store.extensions.find();
  await store.extensions.install(one("a"));
  assert.deepEqual(store.extensions.adding().packages?.map(p => p.installed), [undefined, undefined]);
  refuse = false;
  await store.extensions.install(one("a"));
  assert.deepEqual(store.extensions.adding().packages?.map(p => p.installed), ["/work/tidy", undefined]);
});

test("a dialog answered after the person put adding away reads nothing", async () => {
  let choose = (_: PressReply) => {};
  const { store, verbs } = adding(({ verb }) => verb === "folder" ? new Promise(done => { choose = done; }) : { retryable: false });
  const finding = store.extensions.find();
  store.extensions.dismiss();
  choose(chosen);
  await finding;
  assert.deepEqual(verbs(), ["home/folder"]);
  assert.equal(store.extensions.adding().kind, undefined);
});

test("only the last change to a thing is said, and a removal outlives the thing it removed", async () => {
  const { store } = adding(({ verb }) => ({ retryable: false, outcome: { key: "extensions.done." + verb, args: { name: "a" } } }));
  await store.extensions.turn("a", false);
  await store.extensions.turn("a", true);
  assert.deepEqual(store.extensions.about("extensions", "a").map(op => op.request.verb), ["enable"]);
  await store.extensions.removeNative("a");
  assert.equal(store.extensions.removed("extensions", ["a"]), undefined);
  assert.equal(store.extensions.removed("extensions", ["b"])?.reply?.outcome?.key, "extensions.done.remove");
});

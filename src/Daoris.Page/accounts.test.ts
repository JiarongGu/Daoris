// Adding a second account without touching the first, and what the page says while and after somebody signs in (note 201).
import { test } from "node:test";
import assert from "node:assert/strict";
import { createElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { createServer } from "vite";
import { begun, keep, keepingOf, moved, saveAccount, signsInNext, twinOf, type Definition } from "./src/core/accounts.ts";
import { change } from "./src/core/settings.ts";
import type { Store } from "./src/core/store.ts";
import type { AccountView, ProviderView } from "./src/gen/views.ts";
import { openFixture } from "./src/gallery/rows.ts";
import { components } from "./vite.config.ts";

async function load() {
  const vite = await createServer({ configFile: false, root: import.meta.dirname, esbuild: { jsx: "automatic" }, resolve: components,
    optimizeDeps: { noDiscovery: true, include: [] }, server: { middlewareMode: true, hmr: false, ws: false, watch: null } });
  try {
    const { Settings } = await vite.ssrLoadModule("/src/places/settings.tsx");
    const { setLanguage, ui } = await vite.ssrLoadModule("/src/core/translate.ts");
    const { standingOf } = await vite.ssrLoadModule("/src/molecules/account.tsx");
    return { Settings, setLanguage, ui, standingOf };
  } finally { await vite.close(); }
}
const { Settings, setLanguage, ui, standingOf } = await load();
setLanguage("en");

const maker = { provider: "Meadow", homeVariable: "MEADOW_HOME", siteHome: "~/.meadow", homes: "/desk/accounts/Meadow", ignoreCase: false };
const own: Definition = { name: "mine", env: {} };
const draw = (store: Store) => renderToStaticMarkup(createElement(Settings, { store, visit: assert.fail, leave: assert.fail }));
/// One account as it is drawn, and its words.
const card = (store: Store, target: string) => draw(store).split(`data-command="account/${target}"`)[1]?.split("</article>")[0] ?? "";
const words = (html: string) => html.replace(/<[^>]*>/g, " ").replace(/&#x27;/g, "'").replace(/\s+/g, " ");
const account = (store: Store, provider: string, name: string) => store.read().rows.get("accounts")!.providers!.find(p => p.provider === provider)!.accounts.find(a => a.name === name);

test("the first account uses the sign-in that is there and every further one is kept apart, in a folder of its own", () => {
  const first = begun(maker, []), second = begun(maker, [first]), third = begun(maker, [first, second]);
  assert.deepEqual([first, second, third].map(item => keepingOf(maker, item)), ["local", "apart", "apart"]);
  assert.deepEqual(first.env, {}, "nothing is written about a sign-in that is only used");
  assert.equal(new Set([first, second, third].map(item => item.name)).size, 3);
  assert.notEqual(second.env.MEADOW_HOME, third.env.MEADOW_HOME);
  // One whose name is taken by a later account does not get that name.
  assert.ok(!["A", first.name].includes(begun(maker, [{ ...own, name: third.name }, own]).name));
});

test("a sign-in can be kept apart, shared again or left in a chosen folder, on this system and another", () => {
  const apart = keep(maker, own, "apart"), there = moved(maker, { ...apart, env: { ...apart.env, PATH: "/tools", ROUTE: "kept" } }, "hill:1");
  assert.ok(apart.env.MEADOW_HOME!.startsWith("/desk/accounts/Meadow/"));
  assert.ok(there.env.MEADOW_HOME!.startsWith("~/.meadow-"), "it stays apart there, in a folder that system can open");
  assert.deepEqual([there.site, there.env.ROUTE, there.env.PATH], ["hill:1", "kept", undefined]);
  assert.equal(keepingOf(maker, there), "apart");
  assert.equal(keepingOf(maker, moved(maker, there)), "apart");
  assert.deepEqual(keep(maker, apart, "local").env, {});
  assert.equal(keep(maker, apart, "apart"), apart, "choosing what is chosen keeps the sign-in");
  assert.equal(keepingOf(maker, { name: "day", env: { MEADOW_HOME: "D:\\work\\day" } }), "chosen");
  assert.equal(keepingOf(maker, moved(maker, own, "hill:1")), "local");
  // Without a place of Daoris's own nothing is promised that a person would have to finish by hand.
  assert.equal(keepingOf(maker, begun({ ...maker, homes: undefined }, [own])), "local");
});

test("a sign-in comes next only where the folder is new", () => {
  const apart = keep(maker, own, "apart");
  assert.deepEqual([signsInNext(maker, apart), signsInNext(maker, own), signsInNext(maker, apart, own)], [true, false, true]);
  assert.equal(signsInNext(maker, { ...apart, name: "renamed" }, apart), false);
  assert.equal(signsInNext(maker, { name: "day", env: { MEADOW_HOME: "/work/day" } }), false, "a chosen folder may hold a sign-in, so it is looked at first");
});

test("only a later account with the same person is told apart from the first", () => {
  const one = (name: string, identity?: string) => ({ name, identity, enabled: true }) as AccountView;
  const accounts = [one("a", "you@example.org"), one("b", "you@example.org"), one("c", "chatgpt"), one("d", "chatgpt"), one("e")];
  assert.deepEqual(accounts.map(item => twinOf({ accounts }, item)?.name), [undefined, "a", undefined, undefined, undefined]);
});

test("an account at its limit says when its room comes back, or when it can be tried where nobody knows", () => {
  const until = "2026-12-01T04:12:05Z", said = (hold?: AccountView["hold"]) => standingOf({ name: "day", enabled: true, ready: false, busy: false, phase: "limited", usage: [], hold }).words as string;
  const [known, tried] = [said({ until, known: true }), said({ until, known: false })];
  assert.match(known, /^Limited until .*\d/);
  assert.match(tried, /tried again from .*\d/);
  assert.equal(said(), ui("accounts.limited"));
});

test("adding a second account goes from one press to its page, and the first is asked nothing", async () => {
  const store = await openFixture("settings-empty", paint => paint()), { actions, editor } = store;
  await editor.visit("accounts");
  const group = () => store.read().rows.get("accounts")!.providers!.find(p => p.provider === "Meadow") as ProviderView;
  const path = ["accounts", "Meadow"], list = { key: path.join("."), path, effective: { file: "", path: "" }, modified: false };
  async function add() {
    const items: Definition[] = group().accounts.map(({ name, local, home }) => ({ name, env: local ? {} : { MEADOW_HOME: home! } })), at = items.length;
    editor.begin(change(store.read().settings!, { ...list, json: JSON.stringify(items) }, JSON.stringify([...items, begun(group(), items)])), "Meadow/" + at);
    const label = words(card(store, "Meadow"));
    await saveAccount(store, group(), at);
    return { label, account: group().accounts[at]! };
  }
  const first = await add();
  assert.ok(first.label.includes(ui("accounts.shared", { place: ui("accounts.here") })) && !first.label.includes(ui("accounts.addAndSignIn")));
  assert.deepEqual([first.account.local, first.account.step], [true, undefined]);
  const second = await add();
  assert.ok(second.label.includes(ui("accounts.addAndSignIn")));
  assert.deepEqual([second.account.local, second.account.step], [false, "waiting"]);
  assert.equal(group().accounts[0]!.step, undefined);
  assert.equal(actions.draft("settings").key, undefined, "the form is gone");
});

test("each step of a sign-in says where it is and how to go on, and a failed one can be tried again in place", async () => {
  const store = await openFixture("settings-sign-in", paint => paint()), says = (target: string, ...keys: string[]) => {
    const said = words(card(store, target));
    for (const key of keys) assert.ok(said.includes(ui(key, { provider: target.split("/")[0]!, name: "home", was: "day@example.org", now: "night@example.org" })), target + " " + key);
    return said;
  };
  assert.match(card(store, "Meadow/studio"), /data-step="waiting"[^]*href="https:\/\/example.org\/login"/);
  says("Meadow/studio", "accounts.openPage", "accounts.copyLink", "accounts.pasted", "accounts.otherBrowser", "accounts.renew", "press.cancel");
  assert.ok(!says("Grove/code", "accounts.code", "accounts.codeHelp", "accounts.byPage").includes(ui("accounts.pasted")));
  assert.ok(!says("Grove/reading", "accounts.signedInReading").includes(ui("accounts.openPage")), "nobody is sent to a page they are done with");
  says("Grove/opening", "accounts.starting", "press.cancel");
  says("Meadow/late", "accounts.signInTimeout", "retry");
  says("Grove/missing", "accounts.noProgram", "accounts.lookAgain");
  says("Grove/swapped", "accounts.changed");
  says("Meadow/again", "accounts.twin");
  assert.ok(!words(card(store, "Meadow/home")).includes(ui("accounts.twin", { name: "again" })));
  assert.ok(words(card(store, "Grove/left")).includes(ui("accounts.lastTime", { was: "you@example.org" })));
  assert.equal(account(store, "Grove", "left")!.phase, "signedOut");
});

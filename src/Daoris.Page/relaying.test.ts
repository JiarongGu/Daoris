// The same companion going on with another model (note 173): how a conversation tells of it, what is known of those its role names, and the window that shows
// both. Over the Store and the presses the window uses.
import assert from "node:assert/strict";
import { after, test } from "node:test";
import { createElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { createServer } from "vite";
import { row } from "./src/gallery/row.ts";
import { settings as files } from "./src/gallery/settings.ts";
import type { Cast, Moved, PressRequest, Row, SettingsView } from "./src/gen/views.ts";
import { components } from "./vite.config.ts";

const server = await createServer({ configFile: false, root: import.meta.dirname.replaceAll("\\", "/"), logLevel: "error", esbuild: { jsx: "automatic" }, resolve: components,
  optimizeDeps: { noDiscovery: true, include: [] }, server: { middlewareMode: true, hmr: false, ws: false, watch: null } });
after(() => server.close());
const [{ entriesOf }, { setLanguage, ui }, { HandoffCard, ConversationProvider }, { RelayPanel }, { relayOf }, { Speaking },
  { ask }, { choosingAt }, { followersOf, heldFrom, openRelay, relayingAt }, { openParlour }] = await Promise.all(["/src/assistant/entries.ts", "/src/core/translate.ts", "@daoris/ui/conversation",
  "@daoris/ui/operations", "/src/organisms/relaying.tsx", "/src/assistant/speaking.tsx", "/src/core/pressing.ts", "/src/core/choosing.ts", "/src/core/relaying.ts", "/src/gallery/parlour.ts"]
  .map(path => server.ssrLoadModule(path)));
setLanguage("zh-Hans");

const orchard: Cast = { provider: "Orchard", model: "Summer" }, meadow: Cast = { provider: "Meadow", model: "Spring" }, id = "session/80";
const talk = (fields: Partial<Row> = {}) => row(id, "session", { version: 2, text: "The sign", section: "earlier", signal: "ok", who: "Orchard · Summer", named: "Wren", groups: { role: "writer" }, acts: ["send", "move"],
  evidence: { seq: 1, resolved: orchard, request: { session: "80", role: "writer", companion: "wren", folder: "/work/garden", brief: "", place: { names: [] }, lessons: [] } } as unknown as Row["evidence"], ...fields });
const move = (n: number, kind: string, detail: Row["detail"], fact: Partial<Moved>): Row => row(`${id}/limit/${n}`, "limit", { words: { key: "views.limit." + kind }, detail,
  evidence: { seq: n, moveReason: { key: "status.agent" }, move: { session: "80", from: orchard, to: meadow, why: "agent", pinned: false, except: [], ...fact } } });
const opening = move(3, "handover", { key: "views.move.opening", args: { from: "Orchard · Summer", to: "Meadow · Spring" } }, { byPerson: true });
const back = move(3, "back", { key: "views.move.back", args: { why: "没有登录", to: "Orchard · Summer" } }, { from: meadow, to: orchard, back: "没有登录" });

/// The card of a relay as the conversation draws it, in its words alone.
function card(line: Row, session = talk()) {
  const rows = new Map([session, line, row("place/" + id, "page", { children: [line.id] })].map(row => [row.id, row]));
  const entry = entriesOf(session, { rows, receipts: [], settings: files("settings").read({}) }).entries.find(({ id }: { id: string }) => id === line.id);
  return { entry, text: renderToStaticMarkup(createElement(ConversationProvider, { locale: "zh-CN" }, createElement(HandoffCard, { handoff: entry.handoff, defaultOpen: true }))).replace(/<[^>]+>/g, " ") };
}

test("a relay names the models in the direction it was asked for, whom it waits for and who stays", () => {
  const waits = card(opening), failed = card(back);
  assert.match(waits.text, /Orchard · Summer → Meadow · Spring/);
  assert.match(waits.text, /等 Meadow · Spring 接手/);
  // Meadow could not take it, so the work never went from Meadow to Orchard.
  assert.match(failed.text, /Orchard · Summer → Meadow · Spring/);
  assert.match(failed.text, /仍由 Orchard · Summer 继续：没有登录/);
  for (const { entry, text } of [waits, failed]) {
    assert.deepEqual([entry.handoff.from.name, entry.handoff.to.name], ["Wren", "Wren"]);
    assert.doesNotMatch(text, /换人|交给|交接/);
  }
});

test("a wait for a limit names who goes on afterwards and never says it has been taken", () => {
  const wait = row(`${id}/limit/4`, "limit", { words: { key: "views.limit.waiting" }, wait: { key: "views.limit.waiting" },
    evidence: { seq: 4, move: { session: "80", from: orchard, to: meadow, why: "agent", pinned: false, except: [] },
      waiting: { session: "80", attempt: 1, next: "2026-12-01T12:00:00Z", probe: false, reason: "day", onReset: { session: "80", from: orchard, to: meadow, why: "agent", pinned: false, except: [] } } } });
  const session = talk(), rows = new Map([session, wait, row("place/" + id, "page", { children: [wait.id] })].map(row => [row.id, row]));
  const [entry] = entriesOf(session, { rows, receipts: [] }).entries;
  assert.equal(entry.kind, "step");
  assert.match(entry.title, /到时由 Meadow · Spring 接着做/);
});

test("the same model on another account is told apart by the account", () => {
  const { entry, text } = card(move(3, "move", { key: "views.move.ran", args: { from: "Orchard · Summer", to: "Orchard · Summer" } }, { from: { ...orchard, account: "day" }, to: { ...orchard, account: "night" }, why: "account" }));
  assert.match(text, /Orchard · Summer · day → Orchard · Summer · night/);
  assert.equal(entry.handoff.from.id, entry.handoff.to.id);
});

test("those the role names are told with what is known of each, and with nothing where nothing is", () => {
  const account = (name: string, fields: object = {}) => ({ name, enabled: true, ready: true, busy: false, canConnect: true, phase: "signedIn", usage: [], ...fields });
  const rows = new Map([row("accounts", "accounts", { providers: [{ provider: "Orchard", accounts: [account("day"), account("team", { ready: false, phase: "expired" })] },
    { provider: "Brook", accounts: [account("day", { enabled: false })] }, { provider: "Meadow", accounts: [account("day", { ready: false, phase: "limited" })] }] as never })].map(row => [row.id, row]));
  const casts = (own: Cast, next: Cast[]) => ({ casts: [{ cast: {}, next: [meadow] }, { role: "writer", cast: own, next }] }) as Pick<SettingsView, "casts">;
  const states = (view: Pick<SettingsView, "casts">, on = talk()) => followersOf(view, rows, on).map(({ state, account }: { state: string; account?: { name: string } }) => [state, account?.name]);
  assert.deepEqual(states(casts(orchard, [orchard, { provider: "Orchard", model: "Spring" }, meadow, { provider: "Brook" }, { provider: "Harbor" }])),
    [["same", undefined], ["ready", "day"], ["off", "day"], ["off", undefined], ["unknown", undefined]]);
  // An account the role is pinned to holds for its other models too.
  assert.deepEqual(states(casts({ ...orchard, account: "team" }, [{ provider: "Orchard", model: "Spring" }])), [["off", "team"]]);
  // A role without words of its own goes by what every role starts from.
  assert.deepEqual(states({ casts: [{ cast: {}, next: [meadow] }] }), [["off", "day"]]);
});

const ways = { go() {}, visit() {}, end: 4 };
async function sample(state: string) {
  const { store } = await openParlour(state, (paint: () => void) => paint()), here = () => store.read().rows.get("session/70")!;
  const panel = async () => renderToStaticMarkup(createElement(Speaking, { store }, createElement(RelayPanel, relayOf({ store, row: here(), page: here().id }, await store.actions.query("settings", 1, "read"), ways)))).replace(/<[^>]+>/g, " ").replace(/\s+/g, " ");
  return { store, here, panel };
}

test("the window says who stays, who is asked next, what goes along and what really happened, and each way out leads on", async () => {
  const { store, here, panel } = await sample("relay"), text = await panel();
  assert.match(text, /Wren 现在用 Orchard · Spring/);
  assert.match(text, /Brook · Autumn 未登录.*Orchard · Spring 和现在是同一个.*Meadow · Summer 账号可用/);
  const original = here(), row = { ...original, folder: "/sessions/62", evidence: { ...original.evidence, request: { ...original.evidence.request, own: true, folder: "/sessions/62" } } };
  const files = relayOf({ store, row, page: row.id }, undefined, ways).keeps.find((item: { id: string }) => item.id === "files");
  assert.equal(files.label, "会话文件");
  assert.match(text, /保留的内容 Wren .*以 writer 的身份.*这段对话.*garden 里的文件.*随模型变化.*临时推理/);
  // The latest first, and the one that did not work in the direction it was asked for.
  assert.match(text, /Orchard · Spring → Brook · Autumn 没接成 · 仍由 Orchard · Spring 继续：没有登录.*Meadow · Summer → Orchard · Spring 接手了/);
  const gone: unknown[] = [], { steps, ways: out } = relayOf({ store, row: here(), page: here().id }, undefined, { ...ways, go: (line: string) => gone.push(line), visit: (...to: unknown[]) => gone.push(to) });
  assert.equal(relayingAt(store), here().id);
  steps[0].onOpen();
  assert.deepEqual([gone, relayingAt(store)], [["session/70/limit/6"], undefined]);
  assert.deepEqual(out.map(({ id }: { id: string }) => id), ["pick", "branch", "split", "order"]);
  out[0].onSelect();
  assert.equal(choosingAt(store), here().id, "the list a model is picked from is one step back");
  out[1].onSelect();
  assert.deepEqual(store.actions.draft("branch/session/70").from, { entry: 4 });
});

test("asking for the next in order asks once, and until the next model is there the conversation waits for it by name", async () => {
  const { store, here, panel } = await sample("relay"), sent: PressRequest[] = [], run = store.actions.run.bind(store.actions);
  store.actions.run = (...press: unknown[]) => { sent.push({ row: press[0], verb: press[2] } as PressRequest); return run(...press); };
  openRelay(store, here().id);
  assert.deepEqual([relayingAt(store), sent.length, heldFrom(store, here())], [here().id, 0, undefined]);
  await ask(store, here(), "move");
  assert.deepEqual(sent.map(({ row, verb }) => [row, verb]), [["session/70", "move"]]);
  assert.equal(store.actions.operation(here().id, "move"), undefined, "the window has told of it, so nothing is left over the box");
  await new Promise(done => setTimeout(done, 5));
  assert.equal(heldFrom(store, here())!.why, "等 Meadow · Summer 接手");
  const text = await panel();
  assert.match(text, /Wren 等 Meadow · Summer 接手/);
  assert.doesNotMatch(text, /现在用/);
});

test("what keeps a model from being changed is said as it is, and only work under way can be stopped for it", async () => {
  const { store, here } = await sample("relay"), why = (fields: Partial<Row>) => heldFrom(store, { ...here(), ...fields });
  assert.deepEqual(why({ acts: ["interrupt", "stop"] }), { why: ui("relay.held.running"), running: true });
  assert.deepEqual(why({ acts: [] }), { why: ui("relay.held.over") });
  assert.deepEqual(why({ acts: [], section: "active" }), { why: ui("relay.held.now") });
  assert.deepEqual(why({ acts: ["send"], evidence: { ...here().evidence, resolved: undefined } }), { why: ui("relay.held.unmet") });
  openRelay(store, here().id);
  assert.equal(relayingAt(store), here().id);
});

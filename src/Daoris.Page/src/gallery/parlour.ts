// Who a new conversation is with (note 159): the start with five companions to turn to, some with a picture and some with a letter, and a conversation with one of
// them, who can go on with another model (note 173). Every name, picture and word is made for the sample; no agent ran.
import type { BoardLesson, OpenReply, PressReply, Regular, RegularPlace, RoleCast, Row, SettingsView } from "../gen/views.ts";
import { choose, gather, meet } from "../core/opening.ts";
import { openRelay } from "../core/relaying.ts";
import { Store } from "../core/store.ts";
import { row } from "./row.ts";
import { settings } from "./settings.ts";

const alone = "session/70";
const at = (clock: string) => `2026-12-01T${clock}:00Z`, project = "garden", orchard = "Orchard · Spring";

/// A small drawn portrait: a sky, hair, a face and a coat.
const portrait = (sky: string, hair: string, skin: string, coat: string) => "data:image/svg+xml," + encodeURIComponent(`<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 64 64"><rect width="64" height="64" fill="${sky}"/>`
  + `<path d="M16 34c0-14 6-22 16-22s16 8 16 22v12H16z" fill="${hair}"/><path d="M10 64c2-12 10-17 22-17s20 5 22 17z" fill="${coat}"/><path d="M27 40h10v9c-3 3-7 3-10 0z" fill="${skin}"/>`
  + `<ellipse cx="32" cy="33" rx="10.5" ry="12.5" fill="${skin}"/><path d="M21 31c2-8 7-11 12-11 6 0 9 4 10 11-6-1-10-3-12-6-2 3-5 5-10 6z" fill="${hair}"/>`
  + `<circle cx="28" cy="34" r="1.3" fill="${hair}"/><circle cx="36.5" cy="34" r="1.3" fill="${hair}"/><path d="M29 39.5q3 2.4 6 0" fill="none" stroke="${hair}" stroke-width="1.3" stroke-linecap="round"/></svg>`);

const companions: SettingsView["companions"] = [
  { id: "wren", name: "Wren", instructions: "先听完，再用几句平常话回答。\n忘了什么会直说。", avatar: portrait("#cfe3dc", "#3b2f2a", "#f1cfb4", "#5d8a7a") },
  { id: "moss", name: "Moss", instructions: "先给答案，再说理由。" },
  { id: "fern", name: "Fern", instructions: "写给第一次来的人看，不用行话。", avatar: portrait("#f3d9c9", "#7a4a2b", "#f6d9c2", "#c26b4e") },
  { id: "reed", name: "Reed", instructions: "日期和数字都要对上原件。", avatar: portrait("#d5dcf0", "#22242c", "#d9a884", "#4c5f94") },
  { id: "ash", name: "Ash", instructions: "喜欢把一件大事拆成几件小事。" },
];
const people: Regular[] = [{ companion: "reed", role: "reviewer", for: "核对日期和数字" }, { companion: "wren", role: "writer", for: "写通知和介绍牌" }];
const regulars: RegularPlace[] = [{ workspace: project, people }, { workspace: "club", room: "读书会", people: [{ companion: "fern", role: "writer" }] }];
const roles: [string, string, string, string, string][] = [["writer", "Orchard", "Spring", "写稿，改到能直接用。", "team"], ["reviewer", "Meadow", "Summer", "对照要求核对，不动手改。", "day"], ["builder", "Brook", "Autumn", "在项目里动手改文件。", "one"]];

function view(): SettingsView {
  const read = settings("market").read({}) as unknown as SettingsView, plain = read.settings.filter(({ path }) => path?.[0] !== "roles");
  return { ...read, companions, regulars, casts: [...read.casts.filter(({ role }) => !role), ...roles.map(([role, provider, model, , account]): RoleCast => ({ role, cast: { provider, model, account }, next: [] }))],
    settings: [...plain, ...roles.map(([role, , , words]) => ({ ...read.settings[0]!, key: `roles.${role}.description`, path: ["roles", role, "description"], modified: false, effective: { file: "settings/machine.json", path: `roles.${role}.description`, value: words } }))] };
}

const seen = { position: 4, seen: 4, unread: false, pinned: false, archived: false, muted: false };
function talk(id: string, clock: string, text: string, latest: string, companion?: string, role = "writer", fields: Partial<Row> = {}) {
  const where = companion === "moss" ? {} : { workspace: project }, who = role === "reviewer" ? "Meadow · Summer" : orchard;
  return row(id, "session", { text, latest, who, named: companions.find(one => one.id === companion)?.name, section: "earlier", signal: "ok", detail: { key: "views.state.Replied" }, navigation: seen, acts: ["send"], at: at(clock), since: at(clock), groups: { role, ...where },
    evidence: { seq: 4, request: { session: id.slice(8), role, companion, brief: text, folder: "", place: { ...where, names: [] }, lessons: [] } } as unknown as Row["evidence"], ...fields });
}

const practice: BoardLesson = { id: "71", role: "writer", source: alone, text: "写给孩子看的牌子先画再写。", why: "第一版只有字。", sessions: [], at: at("11:47"), author: { key: "views.entry.text" }, audience: { key: "views.lesson.role" }, state: { key: "views.lesson.inForce" } };

function lines(): Row[] {
  const said = (n: number, clock: string, voice: "person" | "agent", text: string) => row(`${alone}/entry/${n}`, "entry", { words: { key: voice === "person" ? "views.entry.message" : "views.entry.text" }, voice, who: voice === "agent" ? orchard : undefined, text,
    since: at(clock), at: at(clock), evidence: { seq: n, entry: { n, kind: voice === "person" ? "message" : "text", text } } as Row["evidence"] });
  return [said(1, "11:42", "person", "开放日的入口想放一块牌子，写什么好？"), said(2, "11:43", "agent", "我会只留三句，站着就能看完：\n\n1. 这里谁都可以来种。\n2. 绿牌子的可以摘，红牌子的先别碰。\n3. 工具用完放回木架。"),
    said(3, "11:46", "person", "第二句怕小朋友看不懂。"), said(4, "11:47", "agent", "那就画出来：绿牌子旁边画一只**张开的手**，红牌子旁边画一只**背在身后的手**。字还是留着，给带孩子来的人看。")];
}

const relays = ["relay", "relay-waiting"], meadow = "Meadow · Summer";
/// The same conversation with the models that worked in it: Meadow began, its account ran out and Orchard went on, and Brook could not take it when the person asked.
/// `asked` is the next relay, on its way to Meadow.
function relayed(rows: Row[], asked: boolean): Row[] {
  const move = (n: number, clock: string, kind: string, detail: Row["detail"]) => row(`${alone}/limit/${n}`, "limit", { words: { key: "views.limit." + kind }, detail, at: at(clock), since: at(clock) });
  const first = move(5, "11:44", "move", { key: "views.move.ran", args: { from: meadow, to: orchard } }), back = move(6, "11:48", "back", { key: "views.move.back", args: { why: "没有登录", from: "Brook · Autumn", to: orchard } });
  const next = move(7, "11:50", "handover", { key: "views.move.opening", args: { from: orchard, to: meadow } }), moves = [first, back, ...asked ? [next] : []];
  const lines = rows.filter(({ id }) => id.startsWith(alone + "/entry/")), talk = rows.find(({ id }) => id === alone)!, order = [lines[0]!, lines[1]!, first, lines[2]!, lines[3]!, ...moves.slice(1)];
  const { evidence } = talk, [provider, model] = (asked ? meadow : orchard).split(" · ");
  return [...rows.filter(({ id }) => id !== alone && id !== "place/" + alone && !lines.some(line => line.id === id)), { ...lines[1]!, who: meadow }, lines[0]!, lines[2]!, lines[3]!, ...moves,
    { ...talk, version: talk.version + 1, who: asked ? meadow : orchard, acts: asked ? ["stop"] : ["send", "move", "split"], ...asked ? { section: "active" as const, signal: "live" as const, detail: { key: "views.relay.opening", args: { from: orchard, to: meadow } } } : {},
      evidence: { ...evidence, resolved: { provider, model, account: asked ? "day" : "team" }, request: { ...evidence.request!, folder: "/work/garden" } } },
    row("place/" + alone, "page", { version: talk.version + 1, children: order.map(({ id }) => id), relays: moves.map(({ id, at, words, detail }) => ({ line: id, at, words, detail: detail! })) })];
}

/// The start, or the conversation, as it opens over a host that takes every press.
export async function openParlour(id: string, schedule: (paint: () => void) => void = requestAnimationFrame): Promise<{ store: Store }> {
  const place = ["companion", "along", "keep", ...relays].includes(id) ? alone : "home", said = lines(), ok: PressReply = { retryable: false }, all = view();
  const garden = row("map/garden", "repository", { repository: { name: project, folder: "/work/garden", line: "main", workspace: project } });
  const providers = roles.map(([, provider, , , account]) => ({ provider, sites: [], reported: [], sharedResets: [], variables: [], accounts: [{ name: relays.includes(id) ? account : "day", enabled: true, ready: provider !== "Brook", busy: false, canConnect: true, phase: relays.includes(id) && provider === "Brook" ? "signedOut" : "signedIn", usage: [] }] }));
  if (relays.includes(id)) all.casts = all.casts.map(own => own.role === "writer" ? { ...own, next: [{ provider: "Brook", model: "Autumn" }, { provider: "Orchard", model: "Spring" }, { provider: "Meadow", model: "Summer" }] } : own);
  const talks = [talk(alone, "11:47", "入口的牌子写什么", said[3]!.text!, id === "keep" ? undefined : "wren"), talk("session/71", "10:20", "核对开放日的日期", "三处写的都是 14 日。", "reed", "reviewer"), talk("session/72", "09:05", "周六读书会先读哪一章", "从第三章开始。", "moss")];
  let rows = [row("place/home", "page", { version: 1 }), row("attention", "attention"), row("sessions", "list", { groupBy: "repository", children: talks.map(({ id }) => id) }), garden, row("accounts", "accounts", { providers: providers as never }),
    row("settings", "settings", { acts: ["read"] }), ...talks, ...said, row("place/" + alone, "page", { children: said.map(({ id }) => id) })];
  const plain = rows;
  if (relays.includes(id)) rows = relayed(plain, id === "relay-waiting");
  const store = new Store(async (): Promise<OpenReply> => ({ status: { stream: 1, revision: 1, ready: true, asks: [] }, snapshot: { place, seq: 1, rows } }), schedule, async () => ({ entries: [], waiting: [], runs: [], cuts: [], fill: 0, learned: id === "keep" ? [practice] : [] }),
    async ({ verb }): Promise<PressReply> => verb === "move" ? (setTimeout(() => {
      store.receive({ stream: 1, change: { seq: 2, upsert: relayed(plain, true).filter(({ id }) => id.startsWith(alone) || id === "place/" + alone), remove: [] } });
    }), ok) : verb === "read" ? { ...ok, settings: all } : verb === "inspect" ? { ...ok, index: { stamp: "parlour", artifacts: [], steps: [], tasks: [] } } : ok);
  await store.open({ place });
  await store.editor.inspect();
  if (["start-one", "start-checked", "start-several", "start-options"].includes(id)) choose(store, { kind: "project", repo: garden.repository! });
  if (id === "relay") openRelay(store, alone);
  if (id === "start-one") gather(store, ["wren"]);
  if (id === "start-along") meet(store, "wren", "writer", alone);
  if (id === "start-checked") { gather(store, ["reed"]); store.actions.edit("home", { direct: undefined, text: "把开放日通知里的日期再对一遍。" }); }
  if (id === "start-several" || id === "start-roles") { gather(store, ["wren", "reed", "fern"]); store.actions.edit("home", { text: "开放日只来得及做好一件事，你们会选哪一件？" }); }
  return { store };
}

// Somebody new in a project with no repository (note 226): what was left there stands beside the first talk and on their card, and goes on with them at a press. Every name
// and line is written for the sample and no agent ran.
import type { OpenReply, Permission, PressReply, Row } from "../gen/views.ts";
import { Store } from "../core/store.ts";
import { chooseFor } from "../core/unfinished.ts";
import { welcoming } from "./frames.ts";
import { row, stepRow, taskRow } from "./row.ts";
import { settings } from "./settings.ts";

const talk = "session/81", writer = "session/72", origin = "session/70", notice = "task/21", seats = "task/22", buses = "task/23", garden = "社区花园", at = (clock: string) => `2026-12-01T${clock}:00Z`;
const companions = [["wren", "Wren", "先听完再说。"], ["moss", "Moss", "先给结论，说话爽快。"]].map(([id, name, instructions]) => ({ id: id!, name: name!, instructions: instructions! }));
const nav = { position: 4, seen: 4, unread: false, pinned: false, archived: false, muted: false }, asks = "前两句写好了。三楼靠窗那间，还是里间？";

const session = (id: string, text: string, companion: string, role: string, fields: Partial<Row>) => row(id, "session", { text, who: role === "finisher" ? "Grove · Autumn" : "Meadow · Summer", named: companions.find(one => one.id === companion)!.name, since: at("09:00"), at: at("11:40"), groups: { workspace: garden, role },
  navigation: nav, acts: ["send", "split"], section: "earlier", signal: "rest", detail: { key: "views.state.Replied" }, ...fields, evidence: { seq: 4, resolved: role === "finisher" ? { provider: "Grove", model: "Autumn" } : { provider: "Meadow", model: "Summer" }, request: { session: id.slice(8), role, companion, brief: text, folder: "/daoris/rooms/" + id.slice(8), own: true,
    place: { workspace: garden, names: [] }, lessons: [], readOnly: false } } as unknown as Row["evidence"] });
const work = (id: string, text: string, fields: Partial<Row>, companion: string, more: object = {}) => taskRow(id.slice(5), text, at("09:10"), { at: at("11:20"), section: "needsYou", signal: "you", groups: { workspace: garden, role: "writer" }, navigation: nav, acts: ["note", "claim", "reassign", "stop", "redirect"], ...fields },
  { role: "writer", brief: text + "。两句话，给群里看。", companion, workspace: garden, revision: 7, ...more });
const said = (place: string, n: number, text: string, person: boolean, clock: string) => row(`${place}/entry/${n}`, "entry", { text, words: { key: person ? "views.entry.message" : "views.entry.text" }, at: at(clock), since: at(clock), voice: person ? "person" : "agent",
  who: person ? undefined : "Grove · Autumn", evidence: { seq: n, entry: { n, kind: person ? "message" : "text", text: "", pinned: false } } });

function compose(place: string): Row[] {
  const page = place === talk ? [said(talk, 1, "你刚来，先看看这里的情况，再说说有什么能接着做。", true, "11:38"),
    said(talk, 2, "看过了。这里每份通知都落款“风过白桦”，报价要先核对数量。\n\n有两件事停着：**读书会通知**写了前两句，在等你定房间；**座位表**的账号用完了，没有人在做。\n\n要我接哪一件？", false, "11:40")]
    : place.startsWith("task/") ? [stepRow(place, 1, "asked", { key: "views.entry.message" }, "person", at("09:10"), { text: "读书会通知。两句话，给群里看。" }), stepRow(place, 2, "started", { key: "views.who", args: { name: "Wren" } }, "live", at("09:11"), {}, { target: writer }),
      stepRow(place, 3, "asks", { key: "views.who", args: { name: "Wren" } }, "you", at("11:20"), { text: asks }, { target: writer })] : [];
  return [session(talk, "先认识一下花园", "moss", "finisher", { latest: page.at(-1)?.text }), session(origin, "周末读书会怎么安排", "wren", "writer", { children: [notice], detail: { key: "views.state.WaitingOnTeam" }, section: "active" }),
    session(writer, "读书会通知", "wren", "writer", { within: notice, section: "needsYou", signal: "you", question: asks, latest: asks, detail: { key: "views.now.asks", args: { who: "Wren" } } }),
    work(notice, "读书会通知", { detail: { key: "views.now.asks", args: { who: "Wren" } }, answers: origin, acts: ["note", "reassign", "pause", "stop", "redirect"], sessions: [writer] }, "wren", { holder: writer, answers: origin, talk: { row: writer, verb: "send" } }),
    work(seats, "座位表", { detail: { key: "views.now.failed", args: { why: "账号已达到用量上限" } }, at: at("10:30") }, "wren"),
    work(buses, "接驳车时刻", { section: "active", signal: "live", detail: { key: "views.now.working", args: { who: "Meadow · Summer" } }, acts: ["note", "reassign", "stop"] }, "wren", { holder: "session/74" }),
    ...page, row("place/" + place, "page", { outputs: 0, children: page.map(({ id }) => id) }), row("sessions", "list", { groupBy: "repository", children: [talk, origin, seats, buses] }), row("attention", "attention", { children: [notice, seats] }),
    row("settings", "settings", { acts: ["read", "write"] }), row("accounts", "accounts", { providers: [] })];
}

/// What the person gave to whom, for the check.
export const given: { row: string; payload: unknown }[] = [];

export async function openWelcoming(id: string, schedule: (paint: () => void) => void = requestAnimationFrame): Promise<{ store: Store }> {
  // On the card nobody has met them in the project yet.
  const [, give, ask, card] = welcoming, book = settings(id), ok: PressReply = { retryable: false }, start = id === card ? "settings" : id === give ? notice : talk;
  const asking = { seq: 90, version: 91, gate: 89, held: 88, kind: "act.reassign@1", subject: "81", session: "81", role: "finisher", action: { key: "door.reassign" }, input: JSON.stringify({ task: "21", text: "地点定三楼里间。" }),
    doors: ["reassign"], choices: [{ key: "once" }, { key: "refuse" }], deliversRefusalReason: true } as unknown as Permission;
  let seq = 1;
  given.length = 0;
  const store: Store = new Store(async ({ place }): Promise<OpenReply> => {
    const open = place === "workspace" ? start : place;
    return { status: { stream: 1, revision: 1, ready: true, asks: id === ask ? [asking] : [] }, snapshot: { place: open, seq, rows: compose(open).filter(row => id !== card || row.id !== talk) } };
  }, schedule, async () => ({ entries: [], waiting: [], runs: [], cuts: [], fill: 0 }), async ({ row: asked, verb, payload }): Promise<PressReply> => {
    if (verb === "read") return { ...ok, settings: book.read((payload ?? {}) as object) };
    if (verb === "write") return book.write(payload as object);
    if (verb === "inspect") return { ...ok, index: { stamp: "welcoming", artifacts: [], steps: [], tasks: [] } };
    if (verb !== "reassign") return ok;
    given.push({ row: asked, payload });
    const now = store.read().rows.get(asked)!, { companion } = payload as { companion?: string };
    setTimeout(() => store.receive({ stream: 1, change: { seq: ++seq, upsert: [{ ...now, version: now.version + 1, section: "active", signal: "live", detail: { key: "views.now.starting" }, task: { ...now.task!, companion, holder: undefined, revision: 8 } }], remove: [] } }));
    return { ...ok, outcome: { key: "tasks.done.reassign" } };
  });
  await store.open({ place: start });
  if (id === card) {
    await store.editor.visit("companions");
    store.actions.edit("settingsSearch", { key: "moss" });
  } else await store.editor.inspect();
  if (id === give) {
    chooseFor(store, store.read().rows.get(notice)!, { companion: "moss" });
  }
  if (id !== card) store.choosePane({ tab: "work" });
  return { store };
}

// Three companions in one chat with the person, in no project (note 152): one answered and was asked on, one answers the first question late, and one is still
// writing. Told as the host tells it. Every name and word is written for the sample; no agent ran.
import type { BoardLesson, Cast, ChatSeat, ContextReply, OpenReply, PressReply, Quote, Row } from "../gen/views.ts";
import { Store } from "../core/store.ts";
import { manyProviders } from "./models.ts";
import { row } from "./row.ts";
import { settings } from "./settings.ts";

export const chat = "session/60";
const at = (clock: string) => `2026-12-01T${clock}:00Z`, moss = "session/61", fern = "session/62", orchard = "Orchard · Summer 5.1", meadow = "Meadow · Autumn 5.1";
/// What each of them is on. Every seat has a model of its own, and is changed by itself.
const casts: Record<string, Cast> = { [chat]: { provider: "Orchard", model: "Summer 5.1", effort: "medium" }, [moss]: { provider: "Meadow", model: "Autumn 5.1", effort: "high" }, [fern]: { provider: "Orchard", model: "Summer 5.1", effort: "low" } };
const table: ChatSeat[] = [
  { row: chat, companion: "wren", named: "Wren", role: "writer", who: orchard, section: "earlier", signal: "ok", detail: { key: "views.state.Replied" }, at: at("11:46"), acts: ["send", "move"] },
  { row: moss, companion: "moss", named: "Moss", role: "reviewer", who: meadow, section: "earlier", signal: "ok", detail: { key: "views.state.Replied" }, at: at("11:47"), acts: ["send", "move"] },
  { row: fern, companion: "fern", named: "Fern", role: "writer", who: orchard, section: "active", signal: "live", detail: { key: "views.state.Working" }, at: at("11:42"), acts: ["send", "interrupt"] },
];

function lines(): Row[] {
  let n = 0;
  const said = (from: string, clock: string, text: string, to: string[]) => row(`${from}/entry/${++n}`, "entry", { words: { key: "views.entry.message" }, voice: "person", text, to, since: at(clock), at: at(clock),
    evidence: { seq: n, entry: { n, kind: "message", text } } as Row["evidence"] });
  const answer = (from: string, who: string, clock: string, replies: Row, text: string) => row(`${from}/entry/${++n}`, "entry", { words: { key: "views.entry.text" }, voice: "agent", who, seat: from, replies: replies.id, text,
    since: at(clock), at: at(clock), evidence: { seq: n, entry: { n, kind: "text", text } } as Row["evidence"] });
  const first = said(chat, "11:42", "社区花园的开放日，只来得及做好一件事。你们会选哪一件？", [chat, moss, fern]);
  const one = answer(chat, orchard, "11:43", first, "我选**入口的介绍牌**。第一次来的人先看见它，看完就知道能去哪、能碰什么。");
  const second = said(chat, "11:45", "牌子上写不下太多，你会留哪三句？", [chat]);
  const more = answer(chat, orchard, "11:46", second, "1. 这里谁都可以来种。\n2. 绿牌子的可以摘，红牌子的先别碰。\n3. 工具用完放回木架。");
  const late = answer(moss, meadow, "11:47", first, "先修那条**积水的小路**。上次下雨，两位老人走到一半就回去了。牌子可以晚一周。");
  return [first, one, second, more, late, row("stream", "stream", { voice: "agent", who: orchard, seat: fern, replies: first.id, text: "我会先问问常来的孩子", since: at("11:48") })];
}

// What two of them took from the same evening (note 153). Each keeps their own, under the words it came from and the name of whoever said them.
function learned(session: string, [first, one, , , late]: Row[]): BoardLesson[] {
  const quote = (said: Row, text: string, who?: Partial<Quote>): Quote => ({ session: said.id.split("/")[1]!, entry: said.evidence.entry!.n, seq: said.evidence.seq, at: said.at, author: who ? "session:" + said.id.split("/")[1] : "person", text, ...who });
  const lesson = (id: string, companion: string, clock: string, text: string, why: string, quotes: Quote[], more: Partial<BoardLesson> = {}): BoardLesson => ({ id, companion, text, why, quotes, at: at(clock), source: "session/" + session, sessions: [],
    audience: { key: "views.lesson.companion" }, author: { key: "views.entry.session", args: { name: session } }, state: { key: "views.lesson.inForce" }, ...more });
  const moved = quote(late!, "上次下雨，两位老人走到一半就回去了。", { companion: "moss", named: "Moss" });
  if (session === "60") return [
    lesson("84", "wren", "11:52", "先问谁会走不到，再想怎么让人看见。", "我只想着第一次来的人。听到有人走到一半就回去了，才想起先让人走得到。", [moved, quote(one!, "第一次来的人先看见它", { companion: "wren", named: "Wren" })], { replaces: "81" }),
    lesson("81", "wren", "11:49", "先想谁会走不到。", "被这句话点醒了。", [moved], { state: { key: "views.lesson.replaced" }, replacedBy: "84" })];
  return session === "61" ? [lesson("86", "moss", "11:53", "一次只修一处，修到能用为止。", "只来得及做好一件事，这正合我的习惯。", [quote(first!, "只来得及做好一件事")])] : [];
}
// The same chat in a project that has companions of its own (note 156): one of them is here, one works elsewhere in it, and one was never asked.
const project = "garden", regulars = [{ workspace: project, people: [{ companion: "wren", role: "writer" }, { companion: "reed", role: "reviewer", for: "核对日期和数字" }, { companion: "moss", for: "陪第一次来的人" }] }];

// The folder that chat works in, on a drive that went away between one start and the next. In the runtime's own words, as the window shows them.
const shared = "E:/花园/开放日";

/// The chat as it opens, over a host that takes every press. In `circle-absent` it was begun with Moss as well, for whom the
/// folder did not open. Asked again, Moss comes in.
export async function openCircle(schedule: (paint: () => void) => void = requestAnimationFrame, id = "circle"): Promise<{ store: Store }> {
  const usual = id === "regulars", absent = id === "circle-absent", alone = usual || absent, seats = alone ? table.slice(0, 1) : table, where = usual ? { workspace: project } : {};
  const book = settings("market"), said = alone ? lines().slice(0, 2) : lines(), ok: PressReply = { retryable: false }, nav = { position: 4, seen: 4, unread: false, pinned: false, archived: false, muted: false };
  const companions = ["Wren", "Moss", "Fern", "Reed"].map(name => ({ id: name.toLowerCase(), name, instructions: "Speaks from what they have seen." }));
  const on = { ...casts };
  const talk = (seat: ChatSeat, fields: Partial<Row>) => row(seat.row, "session", { who: seat.who, named: seat.named, section: seat.section, signal: seat.signal, detail: seat.detail, acts: seat.acts, since: at("11:42"),
    groups: { role: seat.role, ...where }, evidence: { seq: 4, request: { session: seat.row.slice(8), role: seat.role, companion: seat.companion, brief: said[0]!.text, folder: absent ? shared : "", place: { ...where, names: [] }, lessons: [] }, resolved: on[seat.row] ?? casts[fern] } as unknown as Row["evidence"], ...fields });
  const rows = [row("accounts", "accounts", { acts: ["inspect"], providers: manyProviders() }), row("sessions", "list", { groupBy: "repository", children: [chat] }), row("attention", "attention"), ...said, row("place/" + chat, "page", { children: said.map(({ id }) => id) }),
    talk(seats[0]!, alone ? { text: "开放日先做哪一件", navigation: nav, acts: ["send", "move", "split"], latest: said[1]!.text }
      : { text: "开放日先做哪一件", seats, sessions: [moss, fern], navigation: nav, section: "active", signal: "live", detail: table[2]!.detail, acts: ["send", "move", "stop"], latest: said[4]!.text }),
    ...usual ? [talk({ ...table[2]!, row: "session/63", companion: "reed", named: "Reed", role: "reviewer" }, { text: "核对开放日的日期", navigation: nav })] : [],
    ...seats.slice(1).map(seat => talk(seat, { circle: chat }))];
  const store = new Store(async (): Promise<OpenReply> => ({ status: { stream: 1, revision: 1, ready: true, asks: [] }, snapshot: { place: chat, seq: 1, rows } }), schedule,
    async (session): Promise<ContextReply> => ({ entries: [], waiting: [], runs: [], cuts: [], fill: 0, learned: alone ? [] : learned(session, said) }), async ({ row: asked, verb, payload }): Promise<PressReply> => verb === "move" ? (setTimeout(() => put(asked, payload as Cast)), ok) : verb === "read" ? { ...ok, settings: { ...book.read((payload ?? {}) as object), companions, ...usual && { regulars } } }
      : verb === "start" ? { ...ok, session: chat.slice(8), missed: ["companion/moss"], refusal: { words: { key: "views.partlySent" }, text: `Moss: '${shared}' is not there, or a folder on the way is not` } }
      : verb === "send" && absent ? (setTimeout(join), ok)
      : verb === "inspect" ? { ...ok, index: { stamp: "circle", artifacts: [], steps: [], tasks: [] } } : ok);
  // One of them goes on with what was picked for them. The others stay as they are.
  let seq = 1;
  const put = (id: string, to: Cast) => {
    const now = store.read().rows.get(id)!;
    on[id] = to;
    store.receive({ stream: 1, change: { seq: ++seq, upsert: [{ ...now, version: now.version + 1, evidence: { ...now.evidence, resolved: to } }], remove: [] } });
  };
  const join = () => {
    const now = store.read().rows.get(chat)!, comes: ChatSeat = { ...table[1]!, section: "active", signal: "live", detail: { key: "views.state.Working" }, acts: ["send", "interrupt"] };
    store.receive({ stream: 1, change: { seq: ++seq, upsert: [{ ...now, version: now.version + 1, seats: [table[0]!, comes], sessions: [moss], section: comes.section, signal: comes.signal, detail: comes.detail }, talk(comes, { circle: chat })], remove: [] } });
  };
  await store.open({ place: chat });
  await store.editor.inspect();
  if (usual) store.choosePane({ tab: "work" });
  if (absent) {
    store.actions.edit("home", { text: said[0]!.text!, materials: [{ name: "去年开放日.txt", text: "两位老人走到一半就回去了。" }], direct: true, companion: "wren", role: "writer", others: [{ companion: "moss", role: "reviewer" }] });
    await store.actions.run("home", 1, "start");
  }
  return { store };
}

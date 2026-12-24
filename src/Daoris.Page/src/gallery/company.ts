// A companion who turns to others without the person in between (note 169): one was asked, and asked on, one was brought in and asks somebody else in turn, a
// question nobody has taken yet, one that ended without an answer, and a helper who is back. The conversation belongs to no project, and those asked work in
// projects of their own. Told as the host tells it. Every name and word is written for the sample; no agent ran.
import type { Exchange, OpenReply, PressReply, Row, SessionSection, Signal, Words } from "../gen/views.ts";
import { Store } from "../core/store.ts";
import { row } from "./row.ts";
import { settings } from "./settings.ts";

export const asking = "session/90", asked = "session/91";
const time = (clock: string) => `2026-12-01T${clock}:00Z`, orchard = "Orchard · Spring", meadow = "Meadow · Summer", grove = "Grove · Autumn";
const state = (key: string): Words => ({ key: "views.state." + key }), stands = (key: string): Words => ({ key: "views.exchange." + key });
const nav = { position: 9, seen: 9, unread: false, pinned: false, archived: false, muted: false };
const names = [["wren", "Wren"], ["moss", "Moss"], ["fern", "Fern"], ["reed", "Reed"]] as const;

const wish = "周六开放日的通知，今天想定下来。需要问谁就直接去问，别等我。";
const first = "开放日页面上写的集合时间还是 9:00 吗？", second = "英文版页面上的时间也改了吗？";
const long = "雨天如果改到室内，温室和活动室加起来最多能同时进多少人，轮椅从哪个门进，提前多久要告诉来的人改地方，这几件事请对照去年的记录和今年新装的门禁一起核对";
const nine = "已经改成 **9:30** 了，上周四改的。旧的 9:00 只剩打印版，我在页面上加了一句提醒。";

/// `waits` leaves the question of the one down the line with the person, until they answered it.
function company(place: string, waits: boolean): Row[] {
  const talk = (id: string, companion: string | undefined, who: string, text: string, since: string, at: string, section: SessionSection, signal: Signal, detail: Words, fields: Partial<Row> = {}) => {
    const [provider, model] = who.split(" · "), role = fields.groups?.role ?? "writer";
    return row("session/" + id, "session", { text, who, since: time(since), at: time(at), section, signal, detail, navigation: nav, acts: section === "earlier" ? ["send"] : ["send", "stop"],
      evidence: { seq: 9, resolved: { provider, model }, request: { session: id, companion, role, lessons: [], brief: text, folder: "/daoris/rooms/" + id, own: !fields.groups?.repository, place: { ...fields.groups, names: [] }, readOnly: false,
        readerDoors: [], readerMay: [], avoid: [], sources: [] } } as unknown as Row["evidence"], ...fields });
  };
  const which = "活动室今年换了门禁，容量按哪一张图算？";
  const talks = [
    talk("90", "wren", orchard, "周六开放日的通知", "11:20", "11:44", "active", "rest", state("WaitingOnTeam"),
      { groups: { role: "writer" }, sessions: ["session/92", "session/94"], latest: "时间和英文版都对上了。还在等雨天的安排。" }),
    talk("91", "moss", meadow, "社区网站的开放日页面", "09:10", "11:31", "earlier", "ok", state("Replied"), { groups: { role: "builder", repository: "community-site", workspace: "社区" }, latest: "英文版也是 9:30。" }),
    talk("92", "fern", grove, long, "11:33", "11:44", "active", "rest", state("WaitingOnTeam"), { groups: { role: "guide", workspace: "温室" }, latest: "温室的人数核对完了，活动室的在问。" }),
    talk("93", "reed", grove, "活动室的登记", "11:36", "11:44", waits ? "needsYou" : "active", waits ? "you" : "live", waits ? state("WaitingOnPerson") : state("Working"), { groups: { role: "reviewer", workspace: "活动室" }, ...waits && { question: which }, latest: waits ? which : "按新图算。" }),
    talk("94", undefined, orchard, "核对去年来了多少人", "11:22", "11:26", "earlier", "ok", state("Done"), { groups: { role: "writer" }, acts: [], latest: "去年 86 人，其中 11 位带着孩子。" }),
  ];
  const act = (n: string, session = "90") => `session/${session}/act/1/${n}`, entry = (n: number, session = "90") => `session/${session}/entry/${n}`;
  const turn = (key: string, text: string, since: string, signal: Signal, section: SessionSection, detail: Words, exchange: Omit<Exchange, "help" | "by"> & Partial<Exchange>, fields: Partial<Row> = {}) =>
    row("exchange/" + key, "exchange", { text, since: time(since), at: fields.ended ?? time(since), signal, section, detail, exchange: { by: asking, help: false, ...exchange }, ...fields });
  const need: [Signal, SessionSection, Words] = waits ? ["you", "needsYou", state("WaitingOnPerson")] : ["live", "active", state("Working")];
  const turns = [
    turn("94", "核对去年来了多少人", "11:22", "ok", "earlier", stands("returned"), { to: "session/94", help: true, line: act("1"), entry: entry(1, "94") }, { ended: time("11:26"), latest: "去年 86 人，其中 11 位带着孩子。" }),
    turn("201", first, "11:27", "ok", "earlier", stands("answered"), { to: asked, companion: "moss", role: "builder", line: act("2"), entry: entry(3, "91"), reply: entry(3) }, { ended: time("11:29"), latest: nine, children: ["exchange/202"] }),
    turn("202", second, "11:30", "ok", "earlier", stands("answered"), { to: asked, companion: "moss", role: "builder", line: act("3"), entry: entry(5, "91"), reply: entry(4), after: "exchange/201" }, { ended: time("11:31"), latest: "英文版也是 9:30。" }),
    turn("203", "去年的签到表放在哪里？", "11:32", "fail", "earlier", stands("late"), { role: "archivist", line: act("4"), reply: entry(5) }, { ended: time("11:42") }),
    turn("92", long, "11:33", waits ? "you" : "rest", waits ? "needsYou" : "active", waits ? need[2] : state("WaitingOnTeam"), { to: "session/92", companion: "fern", role: "guide", line: act("5"), entry: entry(1, "92") }, { children: ["exchange/204"] }),
    turn("204", "活动室现在最多能同时进多少人？", "11:36", ...need, { by: "session/92", to: "session/93", companion: "reed", role: "reviewer", line: act("1", "92"), entry: entry(3, "93"), in: "exchange/92" }),
    turn("205", "通知发出去之前，谁来看一遍措辞？", "11:43", "rest", "active", stands("open"), { role: "reviewer", line: act("6") }, { until: time("12:13") }),
  ];

  const page: Row[] = [], own = place.slice(8), page0 = talks.find(({ id }) => id === place)!;
  const tell = (n: number, clock: string, kind: string, text: string, fields: Partial<Row> = {}) => page.push(row(entry(n, own), "entry", { text, words: { key: "views.entry." + kind }, at: time(clock), since: time(clock), voice: kind === "text" ? "agent" : kind === "message" || kind === "brief" ? "person" : "other",
    who: kind === "text" ? page0.who : undefined, evidence: { seq: n, entry: { n, kind, text: "", pinned: false } }, ...fields }));
  const work: Row[] = [], asks = (clock: string, ...acts: [n: string, title: string][]) => {
    work.push(...acts.map(([n, title]) => row(act(n, own), "act", { words: { key: "act.other" }, text: title, did: { does: "other" }, since: time(clock), at: time(clock), ended: time(clock) })));
    page.push(row(`${place}/work/${clock}`, "work", { who: page0.who, since: time(clock), at: time(clock), children: acts.map(([n]) => act(n, own)) }));
  };
  const over = (from: string, until: string) => page.push(row(`${place}/turn/${from}`, "turn", { who: page0.who, since: time(from), at: time(until), ended: time(until), state: { key: "status.yielded" } }));
  if (place === asking) {
    tell(1, "11:20", "brief", wish);
    asks("11:22", ["1", "核对去年来了多少人"]);
    asks("11:27", ["2", first]);
    tell(2, "11:27", "text", "去年来了 86 人。集合时间先问问做页面的 Moss。");
    over("11:20", "11:27");
    tell(3, "11:29", "answer", "Answer to 201\n" + nine);
    asks("11:30", ["3", second]);
    over("11:29", "11:30");
    tell(4, "11:31", "answer", "Answer to 202\n英文版也是 9:30。");
    asks("11:33", ["4", "去年的签到表放在哪里？"], ["5", long]);
    tell(7, "11:33", "text", "时间对上了，雨天的安排请 Fern 核对。");
    over("11:31", "11:33");
    tell(5, "11:42", "answer", "Answer to 203\nNobody answered in time.");
    asks("11:43", ["6", "通知发出去之前，谁来看一遍措辞？"]);
    tell(6, "11:44", "text", "集合时间定为 **9:30**，中英文页面都对上了。去年来了 86 人，这次按 100 人准备。\n\n雨天的安排还在核对，回来后我把通知合成一版给你看。");
    over("11:42", "11:44");
  } else if (place === asked) {
    tell(1, "09:10", "brief", "把开放日的页面做出来，中英文各一版。");
    tell(2, "09:40", "text", "两版都上线了，集合时间写的是 9:30。");
    over("09:10", "09:40");
    tell(3, "11:27", "question", first);
    tell(4, "11:29", "text", nine);
    over("11:27", "11:29");
    tell(5, "11:30", "question", second);
    tell(6, "11:31", "text", "英文版也是 9:30。");
    over("11:30", "11:31");
  } else tell(1, "11:33", "brief", page0.text!);
  // The host sends a page only what passed through it or came of that.
  const near = place === asking ? turns : turns.filter(({ exchange }) => exchange!.to === place || exchange!.by === place);
  return [...talks, ...near, row("exchanges", "exchanges", { children: near.map(({ id }) => id) }), ...work, ...page, row("place/" + place, "page", { outputs: 0, children: page.map(({ id }) => id) }),
    row("sessions", "list", { groupBy: "repository", children: [asking, asked, "session/93"] }), row("attention", "attention", { children: waits ? ["session/93"] : [] }), row("settings", "settings", { acts: ["read"] })];
}

/// The conversation that asked, or one of those it asked. Answering the question down the line sets everyone above it going again.
export async function openCompany(place = asking, schedule: (paint: () => void) => void = requestAnimationFrame): Promise<{ store: Store }> {
  let waits = true, seq = 1, at = place;
  const book = settings("market"), ok: PressReply = { retryable: false }, companions = names.map(([id, name]) => ({ id, name, instructions: "Speaks from what they have seen." }));
  const rows = () => company(at, waits).map(row => ({ ...row, version: seq }));
  const store: Store = new Store(async (request): Promise<OpenReply> => {
    at = request.place;
    return { status: { stream: 1, revision: 1, ready: true, asks: [] }, snapshot: { place: at, seq, rows: rows() } };
  }, schedule, async () => ({ entries: [], waiting: [], runs: [], cuts: [], fill: 0 }), async ({ row, verb, payload }): Promise<PressReply> => {
    if (verb === "read") return { ...ok, settings: { ...book.read((payload ?? {}) as object), companions } };
    if (verb === "inspect") return { ...ok, index: { stamp: "company", artifacts: [], steps: [], tasks: [] } };
    if (verb !== "send" || row !== "session/93") return ok;
    waits = false;
    store.receive({ stream: 1, change: { seq: ++seq, upsert: rows(), remove: [] } });
    return { ...ok, outcome: { key: "views.done.send" } };
  });
  await store.open({ place });
  return { store };
}

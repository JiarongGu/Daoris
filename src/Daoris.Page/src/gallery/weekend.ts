// A conversation with one agent that belongs to no project, and the work it gave to others: one part came back with files, one waits for the person, one stands
// at a limit with a part of its own, and one ended without a result. Told as the host tells it. Every name and figure is written for the sample; no agent ran.
import type { BoardResult, OpenReply, PressReply, PressRequest, Row, SessionSection, Signal, Words } from "../gen/views.ts";
import { Store } from "../core/store.ts";
import { row, stepRow, taskRow } from "./row.ts";
import { settings } from "./settings.ts";

const time = (clock: string) => `2026-12-01T${clock}:00Z`;
const lead = "session/40", orchard = "Orchard · Spring", meadow = "Meadow · Summer", grove = "Grove · Autumn";
const person: Words = { key: "views.entry.message" }, voice = (name: string): Words => ({ key: "views.who", args: { name } });
const now = (key: string, args?: Record<string, string>): Words => ({ key: "views.now." + key, args });
const fresh = { position: 4, seen: 4, unread: false, pinned: false, archived: false, muted: false };

type Ground = { workspace?: string; repository?: string; room?: string };
type Standing = { detail: Words; signal: Signal; section: SessionSection; until?: string; question?: string };
type Given = { id: string; title: string; brief: string; role: string; who: string; at: Ground; since: string; moved: string; stands: Standing; own?: Partial<Standing>;
  result?: BoardResult; answers?: string; children?: string[]; blockers?: { words: Words; target?: string; text?: string; next?: string }[]; latest?: string };

const route = `周六 8:20 在西门集合，8:30 出发，12:00 前回到停车场。

- 路线：西门、观景台、老茶亭，来回 7 公里，爬升 260 米。
- 雨天改走湖边平路，集合时间不变。
- 每人带 1.5 升水。茶亭周末不开。`;
const question = "周日的观鸟点选哪一个？\n\n1. 北岸芦苇荡：水鸟多，从停车场走 25 分钟。\n2. 南岸木栈道：走 5 分钟就到，老人和孩子方便，鸟少一些。";
const ok: Standing = { detail: now("done"), signal: "ok", section: "earlier" };

/// Everything the conversation gave away, in the order it did.
const parts = (answered: boolean): Given[] => [
  { id: "41", title: "周六的路线和集合", brief: "定下周六的路线、集合地点和时间，雨天怎么走也写清楚。", role: "领队", who: meadow, at: { workspace: "徒步社", room: "策划" }, since: "10:06", moved: "10:31",
    stands: ok, latest: "路线和集合都定了。", result: { text: route, answered: true, writer: "51", changes: 0, number: 1, reading: false, files: [{ name: "周六/路线图.md", bytes: 3_180 }, { name: "周六/集合表.csv", bytes: 912 }] } },
  { id: "42", title: "周日的观鸟点", brief: "选一个周日上午的观鸟点，老人和孩子也要走得到。", role: "向导", who: grove, at: { workspace: "观鸟社", room: "策划" }, since: "10:06", moved: "10:44",
    ...answered ? { stands: { detail: now("working", { who: grove }), signal: "live", section: "active" }, own: { detail: { key: "views.state.Working" } }, latest: "按南岸木栈道来排。" }
      : { stands: { detail: now("asks", { who: grove }), signal: "you", section: "needsYou" }, own: { detail: { key: "views.state.WaitingOnPerson" }, question }, latest: question } },
  { id: "43", title: "活动页", brief: "在社区网站上加一页周末活动，两天的安排都要有。", role: "builder", who: meadow, at: { repository: "community-site", workspace: "社区" }, since: "10:07", moved: "10:40",
    stands: { detail: now("limit", { who: meadow }), signal: "rest", section: "active", until: time("13:30") }, own: { detail: { key: "views.reset" } }, children: ["task/45"], latest: "页面的骨架好了，等两天的安排。" },
  { id: "45", title: "活动页的英文版", brief: "把活动页译成英文。", role: "builder", who: "", at: { repository: "community-site", workspace: "社区" }, since: "10:20", moved: "10:20", answers: "task/43",
    stands: { detail: now("waits", { task: "活动页" }), signal: "rest", section: "active" }, blockers: [{ words: { key: "tasks.wait.task" }, target: "task/43" }] },
  { id: "44", title: "租车报价", brief: "问两家租车公司周六一辆 20 座的价钱。", role: "writer", who: orchard, at: {}, since: "10:07", moved: "10:19",
    stands: { detail: now("abandoned"), signal: "rest", section: "earlier" }, own: { detail: { key: "views.state.Failed" }, signal: "fail" }, latest: "两家都要登录后才报价，我没有账号。" },
];

const wish = "帮我把这个周末排好：周六徒步社爬山，周日观鸟社看鸟，社区网站上放一页活动，再问问租车要多少钱。";
function compose(place: string, answered: boolean): Row[] {
  const given = parts(answered), of = (id: string) => given.find(part => "task/" + part.id === id), handed = given.filter(part => !part.answers);
  const rows = given.flatMap(({ id, title, brief, role, who, at, since, moved, stands, own, result, answers = lead, children = [], blockers = [], latest }) => {
    // The host names the line that brought a result back, or the last one before the work went out.
    const handedAt = answers === lead ? { given: lead + "/entry/2", back: result && lead + "/entry/3" } : undefined;
    const session = "session/" + (Number(id) + 10), [provider, model] = who.split(" · "), over = stands.section === "earlier";
    return [taskRow(id, title, time(since), { at: time(moved), ...stands, question: undefined, groups: { ...at, role }, answers, handedAt, children, sessions: who ? [session] : [], acts: over ? ["note", "learn", "redirect"] : ["note", "split", "stop", "redirect"] },
      { ...at, repository: at.repository ?? "", role, brief, answers, result, blockers, holder: over || !who ? undefined : session,
        talk: own?.question ? { row: session, verb: "send" } : { row: "task/" + id, verb: "redirect" } }),
      ...!who ? [] : [row(session, "session", { text: title, who, within: "task/" + id, since: time(since), at: time(moved), ...stands, ...own, latest, groups: { ...at, role }, navigation: fresh, acts: over ? [] : ["send", "stop"],
        evidence: { seq: 4, resolved: { provider, model }, request: { session: session.slice(8), role, lessons: [], brief, folder: "/daoris/rooms/" + id, own: true, place: { ...at, names: [] }, readOnly: false, readerDoors: [], readerMay: [], avoid: [], sources: [], task: id } } })]];
  });
  const waits = !answered, asks = rows.find(({ id }) => id === "task/42")!;
  rows.push(row(lead, "session", { text: "这个周末的安排", who: orchard, since: time("10:02"), at: time("10:44"), latest: "周六的安排回来了，8:20 在西门集合。其他的回来后我再合在一起。", navigation: fresh,
    acts: ["send", "stop", "split"], detail: waits ? asks.detail : { key: "views.state.WaitingOnTeam" }, section: waits ? "needsYou" : "active", signal: waits ? "you" : "rest", groups: { role: "assistant" },
    children: handed.map(({ id }) => "task/" + id), sessions: given.flatMap(({ id, who }) => who ? ["session/" + (Number(id) + 10)] : []),
    evidence: { seq: 9, resolved: { provider: "Orchard", model: "Spring", effort: "high" }, request: { session: "40", role: "assistant", lessons: [], brief: wish, folder: "/daoris/conversations/40", own: true,
      place: { names: [] }, readOnly: false, readerDoors: [], readerMay: [], avoid: [], sources: [] } } }));

  const page: Row[] = [], tell = (n: number, kind: string, text: string, at: string, fields: Partial<Row> = {}) => page.push(row(`${place}/entry/${n}`, "entry", { text, words: { key: "views.entry." + kind }, at: time(at), since: time(at),
    voice: kind === "text" ? "agent" : "person", who: kind === "text" ? orchard : undefined, evidence: { seq: n, entry: { n, kind, text: "", pinned: false } }, ...fields }));
  const task = of(place), talk = given.find(({ id }) => "session/" + (Number(id) + 10) === place);
  if (place === lead) {
    tell(1, "brief", wish, "10:02");
    tell(2, "text", "这四件事由四边分头去做，我来合在一起。路线和观鸟点交给两个社团各自的策划房间，活动页交给社区网站，租车我另外请人去问。", "10:06");
    tell(3, "service", route, "10:31", { voice: "other", text: route, words: { key: "views.entry.service", args: { name: "work" } }, groups: { workspace: "徒步社", room: "策划", role: "领队" }, returned: { task: "task/41", writer: "51" } });
    tell(4, "text", "周六的安排回来了，8:20 在西门集合。其他的回来后我再合在一起。", "10:32");
  } else if (task) {
    const { stands, brief, who, result, since, moved, latest } = task, target = "session/" + (Number(task.id) + 10);
    page.push(stepRow(place, 1, "asked", voice(orchard), "person", time(since), { text: brief }), ...who ? [stepRow(place, 2, "started", voice(who), "live", time(since), {}, { target })] : []);
    if (result) page.push(stepRow(place, 3, "result", voice(who), "live", time(moved), { text: result.text }, { target, draft: 1 }));
    else if (stands.signal === "you") page.push(stepRow(place, 3, "asks", voice(who), "you", time(moved), { text: question }, { target }));
    else if (stands.section === "earlier") page.push(stepRow(place, 3, "released", voice(who), "fail", time(moved), { text: latest }, { target }));
  } else if (talk) {
    tell(1, "brief", talk.brief, talk.since, { voice: "other" });
    if (talk.latest) tell(2, "text", talk.latest, talk.moved, { who: talk.who });
  }
  return [...rows, ...page, row("place/" + place, "page", { outputs: 0, children: page.map(({ id }) => id) }), row("sessions", "list", { groupBy: "repository", children: [lead] }),
    row("attention", "attention", { children: waits ? ["session/52"] : [] }), row("settings", "settings", { acts: ["read"] }),
    row("map/community-site", "repository", { repository: { name: "community-site", folder: "/work/community-site", line: "main", workspace: "社区" } })];
}

/// Opens the conversation. Answering the question that waits in one of its parts sets that part going again.
export async function openWeekend(place = lead, schedule: (paint: () => void) => void = requestAnimationFrame): Promise<{ store: Store; sent: PressRequest[] }> {
  let answered = false, seq = 1, at = place;
  const sent: PressRequest[] = [], book = settings("market"), ok: PressReply = { retryable: false };
  const rows = () => compose(at, answered).map(row => ({ ...row, version: seq }));
  const store: Store = new Store(async (request): Promise<OpenReply> => {
    at = request.place;
    return { status: { stream: 1, revision: 1, ready: true, asks: [] }, snapshot: { place: at, seq, rows: rows() } };
  }, schedule, async () => ({ entries: [], waiting: [], runs: [], cuts: [], fill: 0 }), async (request): Promise<PressReply> => {
    const { row, verb, payload } = request;
    if (verb === "read") return { ...ok, settings: book.read((payload ?? {}) as object) };
    if (verb === "inspect") {
      const { mode, path } = payload as { mode: string; path?: string };
      return mode === "index" || mode === "plan" || mode === "materials" ? { ...ok, index: { stamp: "weekend", artifacts: [], steps: [], tasks: [] } }
        : { ...ok, readAt: time("10:31"), page: path?.endsWith(".csv") ? { text: "谁,几个人,怎么来\n林,2,地铁\n周,4,开车\n" } : { text: "# 周六路线\n\n" + route } };
    }
    if (["send", "redirect", "stop", "split"].includes(verb)) sent.push(request);
    if (verb !== "send" || row !== "session/52") return ok;
    answered = true;
    store.receive({ stream: 1, change: { seq: ++seq, upsert: rows(), remove: [] } });
    return { ...ok, outcome: { key: "views.done.send" } };
  });
  await store.open({ place });
  return { store, sent };
}

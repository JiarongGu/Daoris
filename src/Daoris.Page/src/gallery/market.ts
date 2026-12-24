// One piece of work that has nothing to do with software, told the way the window receives it: a neighbourhood market, from the person's first words to
// the notice its stallholders get. Four makers share it. Every line, figure and name here is written for the sample; no agent ran.
//
// This stands where the host stands. It answers OPEN and PRESS, and each step of the story reaches the store as one CHANGE with only the rows that differ,
// so the page can't tell it from a real record. A press the window offers (start, answer, hand over, ask for a change) moves the story on by itself.
import type { BoardMaterial, BoardTask, Cast, EntryNavigation, OpenReply, PressReply, PressRequest, Row, StoryStep, Words } from "../gen/views.ts";
import { agentName } from "../core/branches.ts";
import { holdClock } from "../core/clock.ts";
import { sessionEdits, type Draft } from "../core/press.ts";
import { Store } from "../core/store.ts";
import { chapters } from "./frames.ts";
import { row, stepRow as step, taskRow } from "./row.ts";
import { navigated } from "./rows.ts";
import { settings } from "./settings.ts";

// The steps, by their place in `chapters`.
const start = 0, work = 1, question = 2, writing = 3, handover = 4, review = 5, changed = 6, result = 7;

const time = (clock: string) => `2026-12-01T${clock}:00Z`;
// Where each step is watched from, and the instant the page's clock holds there: a few minutes after the last thing that happened.
const places = ["home", "task/12", "task/12", "session/21", "session/21", "task/12", "task/12", "task/12"];
const nows = ["10:18", "10:31", "10:46", "11:03", "11:12", "11:34", "11:39", "11:48"].map(time);

/// What the person hands over. The files disagree with the wish in one place each, and somebody has to notice.
export const wish = `定下 12 月 19 日南湾冬集的方案
地点是老码头仓库。摊主报名、去年的复盘和场地约定都附上了。
我要两样东西：摊位和预算怎么安排，还有一页可以直接发给摊主的通知。`;
const materials: BoardMaterial[] = [
  { name: "摊主报名.csv", revision: 1, text: `摊主,卖什么,要用电,想要的位置,备注
林阿姨豆花,热豆花和姜茶,是,靠近门口,保温桶 1000 瓦
阿灿鱼丸,现煮鱼丸,否,通风的地方,自带明火炉
木作小陈,木勺和砧板,否,安静一些,现场刨木
海边书摊,旧书和明信片,否,室内,怕潮
小满花房,年花和多肉,否,靠近门口,要用水
晚风乐队,现场演奏,是,最里侧,音箱 600 瓦
` },
  { name: "去年复盘.md", revision: 1, text: `# 去年冬集复盘

- 下午三点下雨，门外五个摊位临时挪进仓库，过道堵了二十分钟。
- 两台电炉和音箱接在同一路电上，跳闸两次。
- 三位摊主不知道几点可以进场，早到的在门口等了很久。
- 实际花费 3,460 元，多出来的部分主要是临时租雨棚。
` },
  { name: "场地约定.txt", revision: 1, text: `老码头仓库，12 月 19 日 10:00 至 17:00
8:30 之后才能进场，18:00 前清场
室内最多 8 个摊位，主过道至少留 2 米
两路独立供电，每路不超过 3000 瓦
室内不能用明火
场地费 1,200 元，另付押金 800 元
` },
];

const ask = `有一处要你定：阿灿的鱼丸报的是明火炉，仓库里不允许。

1. 留在室内，改用电磁炉，要添一台，大约 260 元。
2. 放到门外屋檐下，可以用明火，但去年下午下过雨。

我倾向留在室内。你看呢？`;
const answer = "留在室内，改用电磁炉，费用算进预算。";
const change = "进场时间按场地约定写成 8:30，其他不动。";

const stalls = `从门口往里：

1. 林阿姨豆花：门口左侧，一路电
2. 小满花房：门口右侧，挨着水龙头
3. 阿灿鱼丸：通风窗旁，改用 2200 瓦的电磁炉，二路电
4. 木作小陈：中段靠墙
5. 海边书摊：中段靠墙，离窗最远，不受潮
6. 晚风乐队：最里侧，二路电

主过道留 2.4 米。一路用电 1,000 瓦，二路 2,800 瓦，都在 3,000 瓦以内。`;
const budget = `场地费 1,200 元
电磁炉一台 260 元
延长线和地贴 180 元
饮用水和热饮 240 元
印通知 60 元
合计 1,940 元

另付押金 800 元，清场后退回。摊位都在室内，不用租雨棚，比去年实际少花 1,520 元。`;
const notice = (entry: string) => `南湾冬集 · 给摊主的通知

12 月 19 日（周六）10:00 至 17:00，老码头仓库。全部摊位在室内，下雨照常。

进场：早上 ${entry} 开始，请在 9:45 前摆好。
撤场：17:00 收摊，18:00 前清场。
用电：豆花、鱼丸和乐队的插座已经分好，请不要自己换接。室内不能用明火。

你的位置
门口左侧：林阿姨豆花
门口右侧：小满花房
通风窗旁：阿灿鱼丸
中段靠墙：木作小陈、海边书摊
最里侧：晚风乐队

以上可以直接发出。下面是给你自己看的安排。

摊位：六个都在室内，主过道留 2.4 米，两路电各在 3,000 瓦以内。
预算：合计 1,940 元，另付押金 800 元，比去年实际少花 1,520 元。`;
const found = "通知写的是早上 8:00 进场，场地约定是 8:30 之后。去年就有三位摊主在门口白等，这一处要改。摊位、用电和预算都和附件对得上。";
const agreed = "进场时间已经是 8:30。六个摊位、两路用电和 1,940 元的合计都对得上，可以发出去。";

const orchard: Cast = { provider: "Orchard", model: "Spring", effort: "high" }, brook: Cast = { provider: "Brook", model: "Willow" };
const meadow: Cast = { provider: "Meadow", model: "Summer", effort: "medium" }, grove: Cast = { provider: "Grove", model: "Autumn", effort: "high" };
const name = (cast: Cast) => `${cast.provider} · ${cast.model}`;
const agent = (cast: Cast): Words => ({ key: "views.who", args: { name: name(cast) } });
const person: Words = { key: "views.entry.message" };
const now = (key: string, args?: Record<string, string>): Words => ({ key: "views.now." + key, args });
const makers = [orchard, brook, meadow, grove].map(({ provider }) => ({ provider: provider!, ignoreCase: false, variables: [], reported: [], sharedResets: [], byCode: false, sites: [],
  accounts: [{ name: "家里", enabled: true, phase: "signedIn" as const, ready: true, busy: false, canConnect: true, local: true, usage: [] }] }));

type Told = { text: string; at: string; step: number; materials?: BoardMaterial[] };
/// The words the person typed into this window, kept by the place they were typed at.
type Said = Record<string, Told[]>;
type Extra = { id: string; text: string; at: string; materials: BoardMaterial[] };

// Whose words a conversation's line carries, as `Row.Voice` sends it.
type Line = Partial<Row> & { voice?: "person" | "agent" | "other" };

function task(id: string, title: string, at: string, fields: Partial<Row>, given: Partial<BoardTask>): Row {
  return taskRow(id, title, at, { groups: { repository: "南湾", role: given.role }, ...fields }, { role: "统筹", ...given });
}

function conversation(id: string, within: string, title: string, role: string, cast: Cast, brief: string, at: string, fields: Partial<Row>, reads = false): Row {
  const { provider, model, effort } = cast;
  return row("session/" + id, "session", { text: title, who: name(cast), within, at, since: at, groups: { repository: "南湾", role }, acts: [], ...fields,
    evidence: { seq: Number(id), resolved: cast, attemptNumber: 1, ...fields.section === "earlier" && { ran: { provider: provider!, model, effort } },
      request: { session: id, role, lessons: [], brief, folder: "", place: { names: [] }, readOnly: reads, readerDoors: [], readerMay: [], avoid: [], sources: [], task: within.slice(5) } } });
}

function line(place: string, n: number, kind: "brief" | "message" | "text", text: string, at: string, state?: Words): Row {
  const fields: Line = { words: { key: "views.entry." + kind }, text, at, since: at, state, voice: kind === "text" ? "agent" : kind === "message" ? "person" : "other",
    evidence: { seq: n, entry: { n, kind, text: "", pinned: kind === "brief" } } };
  return row(`${place}/entry/${n}`, "entry", fields);
}

/// Everything on record at one step, for one place: the list, the tasks and conversations, and what the open page holds.
function compose(at: number, place: string, said: Said, extras: Extra[], marks: Map<string, EntryNavigation>, groupBy: string): Row[] {
  const [title] = wish.split("\n"), root = "task/12", site = "摊位和用电安排", money = "预算";
  const answered = said["session/22"]?.find(t => t.step === question)?.text ?? answer, asked = said[root]?.findLast(t => t.step === review)?.text ?? change;
  const mark = (id: string, news: number): Partial<Row> => {
    const kept = marks.get(id) ?? { position: 0, seen: 0, archived: false, muted: false, pinned: false, unread: false };
    return { navigation: { ...kept, position: news, completed: news, unread: !!kept.marked || news > kept.seen } };
  };
  const rows: Row[] = [];

  // Two older pieces of work, so the list reads as a person's week and not as a stage with one actor.
  rows.push(task("11", "读书会一月的三本书", time("08:40"), { detail: now("paused"), signal: "rest", section: "active", sessions: [], state: { key: "views.task.paused" }, ...mark("task/11", 0) },
    { brief: "挑三本，每本不超过三百页，图书馆里借得到。等我和大家定好日期再继续。" }),
  task("9", "把外婆的菜谱整理成小册子", "2026-11-29T09:12:00Z", { detail: now("done"), signal: "ok", section: "earlier", sessions: [], state: { key: "views.task.done" }, ...mark("task/9", 0) },
    { brief: "十四道菜，整理成可以打印的小册子，分量换成克。", result: { text: "十四道菜排成了冷盘、热菜、汤和点心四类，一共八页。\n“一调羹”按 15 克换算，拿不准的三处标了问号，请对着原稿看一眼。",
      writer: "9", changes: 0, number: 1, reading: false, verdict: { key: "views.review.pass" }, findings: "分量和步骤都和原稿一致，三处问号标得对。" } }));

  if (at >= work) {
    const waits = at === question, done = at === result, moved = at >= handover, lead = moved ? meadow : orchard;
    const back = at >= writing, returned = { section: "earlier" as const, signal: "ok" as const };
    const parts = { answers: root, role: "场地" };
    const revised = at === result ? 1 : 0;
    const standing = at === work ? { detail: now("parts", { number: "2" }), signal: "rest" as const, section: "active" as const }
      : waits ? { detail: now("asks", { who: name(brook) }), signal: "you" as const, section: "needsYou" as const }
      : at === review ? { detail: now("changes", { who: name(grove) }), signal: "you" as const, section: "needsYou" as const }
      : done ? { detail: now("done"), ...returned } : { detail: now("working", { who: name(lead) }), signal: "live" as const, section: "active" as const };
    const sessions = ["session/21", "session/22", ...back ? ["session/23"] : [], ...at >= review ? ["session/24"] : []];
    const states = ["", "waiting", "waiting", "working", "working", "person", "working", "done"], times = ["", "10:29", "10:43", "10:59", "11:09", "11:31", "11:37", "11:45"];
    rows.push(task("12", title!, time(times[at]!), { ...standing, sessions, children: ["task/13", "task/14"], acts: done ? [] : ["redirect"],
      state: { key: "views.task." + states[at] }, ...mark(root, [0, 0, 1, 1, 1, 2, 2, 3][at]!) },
      { brief: wish, materials, revision: 10 + at, holder: done ? undefined : "session/21", steering: done ? [] : [{ action: "redirect", single: true, count: back ? 1 : 3 }],
        talk: done ? undefined : { row: root, verb: "redirect" },
        result: at >= review ? { text: notice(revised ? "8:30" : "8:00"), writer: "21", changes: revised, number: revised + 1, reading: false,
          overtaken: at === changed ? { key: "views.result.changed" } : undefined,
          reader: { session: "24", ...grove, family: "grove", fallback: false }, verdict: { key: "views.review." + (revised ? "pass" : "fix") }, findings: revised ? agreed : found } : undefined }),
    task("13", site, time(back ? "10:52" : waits ? "10:43" : "10:27"), { sessions: ["session/22"], state: { key: "views.task." + (back ? "done" : "working") },
      ...back ? { detail: now("done"), ...returned } : waits ? { detail: now("asks", { who: name(brook) }), signal: "you", section: "needsYou" }
        : { detail: now("working", { who: name(brook) }), signal: "live", section: "active" } },
      { ...parts, brief: "按报名表和场地约定排好六个摊位，分好两路电，主过道至少留 2 米。", holder: back ? undefined : "session/22",
        talk: waits ? { row: "session/22", verb: "send" } : undefined, result: back ? { text: stalls, writer: "22", changes: 0, number: 1, reading: false } : undefined }),
    task("14", money, time(back ? "10:58" : "10:24"), { sessions: back ? ["session/23"] : [], state: { key: "views.task." + (back ? "done" : "waiting") },
      ...back ? { detail: now("done"), ...returned } : { detail: now("waits", { task: site }), signal: "rest", section: "active" } },
      { ...parts, role: "预算", brief: "按定下来的摊位算一份预算，和去年的实际花费对一下。",
        blockers: back ? [] : [{ words: { key: "tasks.wait.task" }, target: "task/13" }], result: back ? { text: budget, writer: "23", changes: 0, number: 1, reading: false } : undefined }));

    const busy = { section: "active" as const, signal: "live" as const, detail: { key: "views.state.Working" }, acts: ["send"] };
    rows.push(conversation("21", root, title!, "统筹", lead, wish, time(times[at]!), done ? { ...returned, detail: { key: "views.state.Done" }, latest: "进场时间改成 8:30，其余没有动。" }
      : at === work || waits ? { ...busy, signal: "rest", detail: { key: "views.state.WaitingOnTeam" }, latest: "两份都回来以后，我来写通知。" }
      : at === review ? { ...busy, signal: "rest", detail: { key: "views.state.WaitingOnTeam" }, latest: "通知写好了，连同安排和预算一起交回。" }
      : at === changed ? { ...busy, latest: "只改进场时间，其余照旧。" }
      : { ...busy, acts: moved ? ["send"] : ["send", "move"], latest: moved ? "我接手了，只写通知。" : "位置和预算都回来了，现在写通知。" }),
    conversation("22", "task/13", site, "场地", brook, "按报名表和场地约定排好六个摊位，分好两路电，主过道至少留 2 米。", time(back ? "10:52" : waits ? "10:43" : "10:27"),
      back ? { ...returned, detail: { key: "views.state.Done" }, latest: "六个位置都定了。" }
        : waits ? { section: "needsYou", signal: "you", detail: { key: "views.state.WaitingOnPerson" }, acts: ["send"], question: ask, latest: ask.split("\n")[0] }
        : { ...busy, latest: "先看场地约定里的限制。" }));
    if (back) rows.push(conversation("23", "task/14", money, "预算", { provider: "Meadow", model: "Spring" }, "按定下来的摊位算一份预算，和去年的实际花费对一下。", time("10:58"),
      { ...returned, detail: { key: "views.state.Done" }, latest: "合计 1,940 元，比去年实际少花 1,520 元。" }));
    if (at >= review) rows.push(conversation("24", root, title!, "核对", grove, "对照要求和三份附件，核对交回的结果。", time(done ? "11:45" : "11:31"),
      { ...returned, detail: { key: "views.state.Done" }, latest: done ? agreed : found }, true));
  }

  // What the person started here in their own words. The sample has nobody to give it to, and says so by leaving it unstarted.
  for (const { id, text, at: opened, materials } of extras) rows.push(task(id, text.trim().split("\n")[0]!.slice(0, 60), opened,
    { detail: now("unstarted"), signal: "rest", section: "active", sessions: [], state: { key: "views.task.ready" }, ...mark("task/" + id, 0) }, { brief: text, materials }));

  const listed = [...extras.map(e => "task/" + e.id).reverse(), ...at >= work ? [root] : [], "task/11", "task/9"];
  rows.push(row("sessions", "list", { groupBy, children: listed }),
    row("attention", "attention", { children: at === question ? ["session/22"] : at === review ? [root] : [] }),
    row("accounts", "accounts", { acts: ["inspect"], providers: makers }), row("settings", "settings", { acts: ["read", "write"] }));

  const page: Row[] = [];
  const tell = (from: number, key: string, who: Words, signal: Row["signal"], clock: string, fields?: Partial<Row>, more?: Omit<StoryStep, "who">) => {
    if (at >= from) page.push(step(place, page.length + 1, key, who, signal, time(clock), fields, more));
  };
  const say = (from: number, kind: "brief" | "message" | "text", text: string, clock: string) => {
    if (at >= from) page.push(line(place, page.length + 1, kind, text, time(clock)));
  };
  // Words typed beside the story. Nothing in the sample reads them, so in a conversation they wait for its next turn.
  const typed = (told: number) => (said[place] ?? []).flatMap((t, i) => t.step === told ? [] : [{ ...t, n: 100 + i }]);
  const exchange = { key: "views.move.ran", args: { from: name(orchard), to: name(meadow) } };
  if (place === root && at >= work) {
    tell(work, "asked", person, "person", "10:20", { text: wish }, { materials });
    tell(work, "started", agent(orchard), "live", "10:21", {}, { target: "session/21" });
    tell(work, "gave", agent(orchard), "move", "10:24", { text: site }, { target: "task/13" });
    tell(work, "gave", agent(orchard), "move", "10:24", { text: money }, { target: "task/14" });
    tell(writing, "returned", agent(brook), "ok", "10:52", { text: site }, { target: "task/13" });
    tell(writing, "returned", agent({ provider: "Meadow", model: "Spring" }), "ok", "10:58", { text: money }, { target: "task/14" });
    tell(writing, "continued", agent(orchard), "live", "10:59", {}, { target: "session/21" });
    tell(handover, "handover", person, "move", "11:07", { detail: exchange }, { target: "session/21" });
    tell(review, "result", agent(meadow), "live", "11:26", { text: notice("8:00") }, { target: "session/21", draft: 1 });
    tell(review, "fix", agent(grove), "fail", "11:31", { text: found }, { target: "session/24" });
    tell(changed, "redirect", person, "person", "11:36", { text: asked });
    tell(changed, "continued", agent(meadow), "live", "11:37", {}, { target: "session/21" });
    tell(result, "result", agent(meadow), "live", "11:42", { text: notice("8:30") }, { target: "session/21", draft: 2 });
    tell(result, "pass", agent(grove), "ok", "11:45", { text: agreed }, { target: "session/24" });
    page.push(...typed(review).map(t => step(place, t.n, "redirect", person, "person", t.at, { text: t.text }, { materials: t.materials })));
  } else if (place === "task/13") {
    tell(work, "asked", agent(orchard), "person", "10:24", { text: "按报名表和场地约定排好六个摊位，分好两路电，主过道至少留 2 米。" });
    tell(work, "started", agent(brook), "live", "10:25", {}, { target: "session/22" });
    tell(question, "asks", agent(brook), at === question ? "you" : "rest", "10:43", { text: ask }, { target: "session/22" });
    tell(writing, "answered", person, "person", "10:49", { text: answered }, { target: "session/22" });
    tell(writing, "result", agent(brook), "live", "10:52", { text: stalls }, { target: "session/22", draft: 1 });
  } else if (place === "task/14") {
    tell(work, "asked", agent(orchard), "person", "10:24", { text: "按定下来的摊位算一份预算，和去年的实际花费对一下。" });
    tell(writing, "started", agent({ provider: "Meadow", model: "Spring" }), "live", "10:53", {}, { target: "session/23" });
    tell(writing, "result", agent({ provider: "Meadow", model: "Spring" }), "live", "10:58", { text: budget }, { target: "session/23", draft: 1 });
  } else if (place === "task/11" || place === "task/9" || extras.some(e => "task/" + e.id === place)) {
    const { task: given, at } = rows.find(r => r.id === place)!;
    page.push(step(place, 1, "asked", person, "person", at, { text: given!.brief }, given!.materials.length ? { materials: given!.materials } : {}));
    if (place === "task/11") page.push(step(place, 2, "pause", person, "person", at));
    if (place === "task/9") page.push(step(place, 2, "result", agent(meadow), "live", at, { text: "十四道菜，八页。" }), step(place, 3, "pass", agent(orchard), "ok", at, { text: given!.result!.findings }));
  } else if (place === "session/21") {
    say(work, "brief", wish, "10:21");
    say(work, "text", "三份附件都读了。我把事情分成两块：摊位和用电先定，预算等位置定下来再算。两份都回来以后，我来写通知。", "10:24");
    say(writing, "text", "位置和预算都回来了，对得上。现在写通知，先答去年复盘里的三件事：几点进场、怎么用电、下雨怎么办。", "10:59");
    if (at >= handover) page.push(row(`${place}/limit/1`, "limit", { words: { key: "views.limit.handover" }, detail: exchange, at: time("11:07"), since: time("11:07"),
      evidence: { seq: 30, move: { session: "21", from: orchard, to: meadow, why: "agent", pinned: false, except: [], byPerson: true } } }));
    say(handover, "text", "我接手了。摊位和预算不重做，只写通知：句子短一点，摊主在手机上一眼能看完。", "11:09");
    say(review, "text", "通知写好了，连同摊位和预算一起交回。", "11:26");
    say(changed, "message", asked, "11:36");
    say(changed, "text", "只改进场时间，其余照旧。", "11:37");
    say(result, "text", "进场时间改成 8:30，其余没有动。", "11:42");
  } else if (place === "session/22") {
    say(work, "brief", "按报名表和场地约定排好六个摊位，分好两路电，主过道至少留 2 米。", "10:25");
    say(work, "text", "报名的有六个摊位，两个要用电。先看场地约定里的限制。", "10:27");
    say(question, "text", ask, "10:43");
    say(writing, "message", answered, "10:49");
    say(writing, "text", "好，鱼丸留在通风窗旁，用电磁炉，接二路电。六个位置都定了。", "10:52");
  } else if (place === "session/23") {
    say(writing, "brief", "按定下来的摊位算一份预算，和去年的实际花费对一下。", "10:53");
    say(writing, "text", budget, "10:58");
  } else if (place === "session/24") {
    say(review, "brief", "对照要求和三份附件，核对交回的结果。", "11:27");
    say(review, "text", found, "11:31");
    say(result, "text", agreed, "11:45");
  }
  if (place.startsWith("session/")) page.push(...typed(place === "session/22" ? question : -1).map(t =>
    line(place, t.n, "message", t.text, t.at, { key: t.step < at ? "status.nextTurn" : "status.queued" })));
  page.sort((a, b) => a.at.localeCompare(b.at));
  rows.push(...page, row("place/" + place, "page", { words: { key: place === "home" ? "views.home" : "views.request" }, children: page.map(r => r.id) }));
  return rows;
}

// The one place a sample answers about files: the conversation's folder holds what the person handed over.
function inspect({ mode, path }: { mode: string; path: string }): PressReply {
  if (mode === "plan" || mode === "index") return { retryable: false, index: { stamp: "market", artifacts: [], tasks: [], steps: [] } };
  const file = materials.find(m => m.name === path);
  if (path && !file) return { retryable: false, refusal: { words: { key: "inspect.missing" } } };
  const files = mode === "file" || mode === "preview" ? materials : [];
  return { retryable: false, readAt: nows[work], page: file ? { text: file.text } : { items: files.map(m => ({ path: m.name, folder: false, untracked: false })) } };
}

export type Market = { store: Store; next: () => void };

/// Opens the story at one of its steps. `moved` hears every step it takes afterwards, whether a press in the window or `next` took it.
export async function openMarket(chapter: string, moved: (chapter: string) => void = () => {},
  schedule: (paint: () => void) => void = requestAnimationFrame): Promise<Market> {
  let at = chapters.indexOf(chapter), place = places[at]!, seq = 1, groupBy = "repository";
  const said: Said = {}, extras: Extra[] = [], marks = new Map<string, EntryNavigation>(), book = settings("market");
  const ok: PressReply = { retryable: false }, invalid: PressReply = { retryable: false, refusal: { words: { key: "views.invalid" } } };
  // Every row as it was last painted. A row keeps its version until something in it differs.
  const painted = new Map<string, Row>();
  const same = (a: Row, b: Row) => JSON.stringify({ ...a, version: 0 }) === JSON.stringify({ ...b, version: 0 });

  function picture() {
    const changed: Row[] = [];
    const rows = compose(at, place, said, extras, marks, groupBy).map(next => {
      const prior = painted.get(next.id);
      if (prior && same(prior, next)) return prior;
      const row = { ...next, version: (prior?.version ?? 0) + 1 };
      painted.set(row.id, row);
      changed.push(row);
      return row;
    });
    return { rows, changed };
  }
  // The story only ever adds rows and alters them, so a change removes none.
  const paint = () => store.receive({ stream: 1, change: { seq: ++seq, upsert: picture().changed, remove: [] } });

  // Suggested words wait in the box they belong to. The person can send them as they are or write their own.
  function suggest() {
    const { actions } = store;
    if (at === start && !actions.draft("home").text) actions.edit("home", { text: wish, materials: materials.map(({ name, text }) => ({ name, text })) });
    if (at === question && !actions.draft("session/22").text) actions.edit("session/22", { text: answer });
    if (at === review && !actions.draft("task/12").text) actions.edit("task/12", { text: change });
  }

  function advance() {
    if (at === result) return;
    at++;
    holdClock(nows[at]!);
    paint();
    suggest();
    moved(chapters[at]!);
  }

  const keep = (row: string, { text, materials: files }: Draft) => {
    (said[row] ??= []).push({ text, at: nows[at]!, step: at, materials: files?.map(m => ({ ...m, revision: 1 })) });
  };

  async function press({ row: id, verb, version, payload }: PressRequest): Promise<PressReply> {
    const draft = (payload ?? {}) as Draft;
    if (verb === "read") return { ...ok, settings: book.read(draft) };
    if (verb === "write") return book.write(draft);
    if (verb === "select" || id === "accounts") return ok;
    if (verb === "inspect") return inspect(payload as { mode: string; path: string });
    if (verb === "groupBy") {
      groupBy = draft.text;
      paint();
      return ok;
    }
    if (sessionEdits.includes(verb)) {
      const nav = painted.get(id)?.navigation;
      if (!nav) return ok;
      marks.set(id, navigated(nav, verb, version, draft.text));
      paint();
      return ok;
    }
    if (verb === "open") {
      const { brief = "" } = payload as { brief?: string };
      if (!brief.trim()) return invalid;
      if (at === start && brief.trim() === wish) {
        advance();
        return { ...ok, taskId: "12" };
      }
      const opened = { id: String(20 + extras.length), text: brief, at: nows[at]!, materials: (draft.materials ?? []).map(m => ({ ...m, revision: 1 })) };
      extras.push(opened);
      paint();
      return { ...ok, taskId: opened.id };
    }
    if (verb === "move" && at === writing) {
      // The story goes on with one model alone. Another that is picked here has nobody to run it.
      const to = payload as Cast | undefined;
      if (to?.provider && agentName(to) !== agentName(meadow)) return { ...ok, refusal: { words: { key: "views.moveUnavailable" } } };
      advance();
      return { ...ok, outcome: { key: "views.done.move" } };
    }
    if (verb === "send" || verb === "redirect") {
      if (!draft.text?.trim()) return invalid;
      keep(id, draft);
      if (at === question && id === "session/22" || at === review && id === "task/12") advance();
      else paint();
      return verb === "send" ? { ...ok, outcome: { key: "views.done.send" } } : ok;
    }
    return invalid;
  }

  const store = new Store(async (request): Promise<OpenReply> => {
    place = request.place;
    return { status: { stream: 1, revision: 1, ready: true, asks: [] }, snapshot: { place, seq, rows: picture().rows } };
  }, schedule, async () => ({ entries: [], waiting: [], runs: [], cuts: [], fill: 0 }), press);

  holdClock(nows[at]!);
  await store.open({ place });
  suggest();
  return { store, next() {
    if (at === result) return;
    // Words still waiting in the suggested box were never sent. The sample's own stand in for them.
    const { actions } = store;
    if (at === start) actions.edit("home");
    if (at === question) actions.edit("session/22");
    if (at === review) actions.edit("task/12");
    advance();
    if (store.read().place !== places[at]) void store.open({ place: places[at]! });
  } };
}

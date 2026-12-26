/*
  模拟的宿主。几段对话各走各的，事先写好的经过一拍一拍放出来，没有模型、文件和网络。
  接真正的宿主时，用它送来的事件代替 tick；send、answer、pause、resume、handoff 换成交给它的请求。界面不用改。
*/
import type { ConversationEntry, ConversationListItem, HandoffData, MessageData, Participant, PlanItem, QuestionAnswer, QuestionData, Quote, RunState, ToolCallData } from "../../src/conversation/index.ts";
import type { FromConversationOptions, OutputItem } from "../../src/outputs/index.ts";
import type { PromptDraft, PromptQuote } from "../../src/prompt/index.ts";
import { costOf, counter, eastLog, endsReaders, flowFacts, listener, me, percent, readerName, readers, teller, tenth, voices, wayOf, ways, whole, writer, type FlowVersion } from "./material.ts";
import { costContent, costFile, flowContent, flowFile, proposalContent, proposalFile, readersContent, readersFile, voicesContent, voicesFile, type SavedFile } from "./Pages.tsx";
import { lengthOf, sameFacts, upTo, type Facts } from "./proposal.ts";

export interface Said { text: string; quote?: Quote }
export interface Talk extends ConversationListItem {
  lead: Participant;
  entries: ConversationEntry[];
  unread: number;
  unreadFrom?: string;
  /** 这一轮从什么时候开始。 */
  since?: number;
  /* 还没发出的，各会话留各的。 */
  words: PromptDraft;
  quotes: PromptQuote[];
  queue: (Said & { id: string })[];
}
export interface News { id: number; talk: string; title: string; description: string; path: string }
export interface Desk {
  /** 正在看哪一段。决定新的内容算不算没看过。 */
  here: string;
  talks: Talk[];
  sections: { id: string; title: string }[];
  facts: Facts;
  /** 每一版建议书写成时知道的事，第 1 版在最前。 */
  written: Facts[];
  costs: number;
  count: number;
  news: News[];
  /** 还没放出来的，以及停下时收着的。名字是会话的编号，后台的事另起一条。 */
  lanes: Readonly<Record<string, Beat[]>>;
  held: Readonly<Record<string, Beat[]>>;
}
type Beat = (desk: Desk) => Desk;
export const behindLane = "flow:behind";

/* ---------- 工具调用交出来的东西 ---------- */
interface DeskCall extends ToolCallData { /** 这一步做成了哪一份交付。 */ gives?: Partial<OutputItem>; behind?: boolean; /** 取回到本机时存成什么。 */ file?: () => SavedFile }
/** 交付跟着工具调用走，产出面板从对话里就认得出来，不必另外登记。 */
export const deliveries: FromConversationOptions = {
  background: call => !!(call as DeskCall).behind,
  adjust: (item, call) => ({ ...item, ...(call as DeskCall).gives }),
};
/** 一项产出存成文件是什么。读到的文字和后台的记录照原样存。 */
export function fileOf(desk: Desk, { id, session, title, content }: OutputItem): SavedFile | undefined {
  const calls = talkOf(desk, session).entries.flatMap(entry => entry.kind === "work" ? entry.work.calls : []);
  return (calls.find(call => call.id === id) as DeskCall | undefined)?.file?.() ?? (content && "text" in content && content.text ? { name: `${title.replaceAll("/", "-")}.txt`, text: content.text } : undefined);
}

/* ---------- 改动数据的几个小动作 ---------- */
export const talkOf = (desk: Desk, id: string): Talk => desk.talks.find(talk => talk.id === id)!;
export const change = (desk: Desk, id: string, how: (talk: Talk) => Talk): Desk => ({ ...desk, talks: desk.talks.map(talk => talk.id === id ? how(talk) : talk) });
const lane = (desk: Desk, name: string, beats: Beat[]): Desk => ({ ...desk, lanes: { ...desk.lanes, [name]: beats } });
const busy = (desk: Desk, name: string) => !!desk.lanes[name]?.length;
/** 接在后面做。停着的先收着，等人继续。 */
const append = (desk: Desk, name: string, beats: Beat[]): Desk => desk.held[name] ? { ...desk, held: { ...desk.held, [name]: [...desk.held[name], ...beats] } } : lane(desk, name, [...desk.lanes[name] ?? [], ...beats]);
/** 轮到它时才看当时的情形，决定接着做什么。 */
const expand = (name: string, make: (desk: Desk) => Beat[]): Beat => desk => lane(desk, name, [...make(desk), ...desk.lanes[name] ?? []]);
const rest = (beats: number): Beat[] => Array.from({ length: beats }, () => desk => desk);
const steps = (length: number, pace: number, from = 0): number[] => Array.from({ length: Math.max(0, Math.ceil((length - from) / pace) - 1) }, (_, at) => from + (at + 1) * pace);

/** 没有就加在最后，有就原地换掉。没变的条目还是同一个对象。 */
const put = (id: string, entry: ConversationEntry): Beat => desk => change(desk, id, talk => {
  const at = talk.entries.findIndex(one => one.id === entry.id), now = Date.now();
  return at < 0 ? { ...talk, at: now, entries: [...talk.entries, { ...entry, at: now }] } : { ...talk, entries: talk.entries.with(at, { ...entry, at: talk.entries[at]!.at }) };
});
const setCall = (id: string, entry: string, call: DeskCall): Beat => desk => change(desk, id, talk => ({ ...talk, entries: talk.entries.map(one => one.id === entry && one.kind === "work"
  ? { ...one, work: { ...one.work, calls: one.work.calls.some(old => old.id === call.id) ? one.work.calls.map(old => old.id === call.id ? call : old) : [...one.work.calls, call] } } : one) }));

const message = (id: string, from: Participant, text: string, state: MessageData["state"] = "done", quote?: Quote): ConversationEntry => ({ id, kind: "message", message: { id, from, text, state, quote } });
const work = (id: string, from: Participant, calls: DeskCall[]): ConversationEntry => ({ id, kind: "work", work: { id, from, calls } });
const speak = (talk: string, id: string, from: Participant, text: string, pace = 4): Beat[] => [...steps(text.length, pace).map(at => put(talk, message(id, from, upTo(text, at), "streaming"))), put(talk, message(id, from, text))];
const doing = (id: string, now?: string): Beat => desk => change(desk, id, talk => ({ ...talk, now, since: now ? talk.now ? talk.since : Date.now() : undefined }));
const read = (id: string, target: string, text: string, at: number): DeskCall => ({ id, kind: "read", target, state: "done", startedAt: at, endedAt: at + 1400, output: { type: "text", text } });

const mark = (id: string): Beat => desk => desk.here === id ? desk : change(desk, id, talk => ({ ...talk, unread: talk.unread + 1, unreadFrom: talk.unreadFrom ?? talk.entries.at(-1)?.id }));
/** 人不在这段对话里时，记一条未读，再告诉他一声。 */
const tell = (id: string, title: string, description: string, path: string): Beat => desk => desk.here === id ? desk
  : { ...mark(id)(desk), news: [...desk.news, { id: desk.news.length, talk: id, title, description, path }] };

/* ---------- 现在是什么情形 ---------- */
export const questionOf = (talk: Talk): QuestionData | undefined => {
  const entry = talk.entries.find(one => one.kind === "question" && one.question.state === "waiting");
  return entry?.kind === "question" ? entry.question : undefined;
};
export const stateOf = (desk: Desk, talk: Talk): RunState => busy(desk, talk.id) ? "running" : desk.held[talk.id] ? "stopped" : questionOf(talk) ? "needs-you" : "idle";
export const behindOf = (desk: Desk, talk: Talk): number => busy(desk, `${talk.id}:behind`) ? 1 : 0;
export const isMoving = (desk: Desk): boolean => Object.values(desk.lanes).some(beats => beats.length > 0) || desk.talks.some(talk => talk.queue.length > 0 && !desk.held[talk.id]);

/** 这件事分几块、各走到哪里。跨着四段对话，所以从各处的情形算。 */
export function planOf(desk: Desk): PlanItem[] {
  const { facts } = desk, cost = talkOf(desk, "cost"), asked = questionOf(cost);
  return [
    { id: "flow", title: "客流：对过 55 晚", state: facts.flow === 2 ? "done" : desk.held[behindLane] ? "stopped" : "running", now: facts.flow === 2 ? undefined : "小衡在补东门第六周" },
    { id: "voices", title: "访谈：14 位夜间读者", state: "done" },
    { id: "cost", title: "费用：五晚和两晚各要多少", state: facts.cost ? "done" : asked ? "needs-you" : busy(desk, "cost") ? "running" : "stopped", now: asked && "等你定由谁值守" },
    { id: "closing", title: "闭馆时间", state: facts.closing ? "done" : questionOf(talkOf(desk, "proposal")) ? "needs-you" : "queued" },
  ];
}

/* ---------- 建议书 ---------- */
function writeCall(version: number, facts: Facts, since: number, written?: number): DeskCall {
  const done = written === undefined;
  return {
    id: `proposal-${version}`, kind: "tool", name: "写建议书", target: `第 ${version} 版`, state: done ? "done" : "running", startedAt: since, ...done ? { endedAt: Date.now() } : {},
    gives: { kind: "report", title: "延时开放建议书", series: "proposal", version, place: "延时开放试点/建议书.md", now: written === undefined ? undefined : `写到第 ${written} 字`, content: proposalContent(facts, written) },
    file: () => proposalFile(facts, version, written),
  };
}
const writing = (entry: string, version: number, facts: Facts, since: number, pace: number, from = 0): Beat[] => [
  ...steps(lengthOf(facts), pace, from).map(at => setCall("proposal", entry, writeCall(version, facts, since, at))),
  desk => setCall("proposal", entry, writeCall(version, facts, since))(desk),
];

const closings: Record<string, string> = { early: "21:50 停止服务，22:00 关门", full: "22:00 停止服务并关门" };
const askClosing: Beat = expand("proposal", desk => desk.facts.closing || talkOf(desk, "proposal").entries.some(({ id }) => id === "p-q") ? [] : [
  put("proposal", { id: "p-q", kind: "question", question: {
    id: "p-q", from: writer, title: "闭馆时间写几点？", state: "waiting", open: true, delegable: true, description: "十点整关门，走到车站是 22:08，赶不上 22:05 的末班车。",
    options: [{ id: "early", label: closings.early!, description: "收拾好就走，22:03 能到车站", recommended: true }, { id: "full", label: closings.full!, description: "时间好记，末班车另外和公交公司商量" }],
  } }),
  tell("proposal", "建议书有一处要你定", "闭馆时间写几点", "建议书/闭馆"),
]);

function changesOf(was: Facts, now: Facts): string[] {
  const share = (flow: FlowVersion) => percent(flowFacts(flow).share);
  return [
    now.closing !== was.closing && `闭馆时间按你定的写：${now.closing}`,
    now.flow !== was.flow && `客流换成[补录后的汇总](客流/汇总@${now.flow})，周五、周六的占比由 ${share(was.flow)} 改为 ${share(now.flow)}`,
    now.cost && now.cost.version !== was.cost?.version && (was.cost ? `费用按新的客流[重算了一遍](费用/测算@${now.cost.version})` : `“一年要花多少”补上了：只开两晚是 [${whole(costOf(now.cost.way, now.cost.flow).two)} 元](费用/测算@${now.cost.version})，五晚全开的四成`),
    now.dissent && !was.dissent && "写进了不同意见，用的是[读者 05 的原话](访谈/05)，后面接了一条安排",
  ].filter(one => typeof one === "string");
}

/** 材料有了变化就出新的一版。正等人回答时先不动，免得一会儿出好几版；人直接要求的除外。 */
const revise = (asked = false): Beat => expand("proposal", desk => {
  const { facts } = desk, was = desk.written.at(-1)!;
  if (sameFacts(was, facts) || !asked && questionOf(talkOf(desk, "proposal"))) return [];
  const version = desk.written.length + 1, entry = `p-w${version}`, since = Date.now(), changed = changesOf(was, facts);
  return [
    doing("proposal", `正在写第 ${version} 版`),
    put("proposal", work(entry, writer, [writeCall(version, facts, since, 0)])),
    ...writing(entry, version, facts, since, Math.ceil(lengthOf(facts) / 48)),
    now => ({ ...now, written: [...now.written, facts] }),
    ...speak("proposal", `p-a${version}`, writer, changed.length > 1 ? `[第 ${version} 版](建议书@${version})好了：\n\n${changed.map(one => `- ${one}。`).join("\n")}` : `[第 ${version} 版](建议书@${version})好了。${changed[0] ?? ""}。`),
    doing("proposal"),
    tell("proposal", `建议书第 ${version} 版好了`, "改了哪几处，写在回复里", `建议书@${version}`),
    askClosing,
  ];
});

/* ---------- 费用 ---------- */
const handback = (way: string, version: number): Beat => desk => {
  const old = talkOf(desk, "proposal").entries.find(({ id }) => id === "p-h3");
  if (old?.kind !== "handoff") return desk;
  const money = costOf(way, desk.facts.flow);
  return put("proposal", { ...old, handoff: { ...old.handoff, state: "returned", endedAt: Date.now(), outcome: `按${wayOf(way).label}算，五晚全开一年 ${whole(money.five)} 元，只开两晚 **${whole(money.two)} 元**。[看费用测算](费用/测算@${version})` } })(desk);
};
const compute = (way: string): Beat => expand("cost", desk => {
  const version = desk.costs + 1, { flow } = desk.facts, money = costOf(way, flow), since = Date.now(), entry = `c-w${version}`, { label } = wayOf(way);
  const call = (done: boolean): DeskCall => ({
    id: `cost-${version}`, kind: "tool", name: "算一年的费用", target: label, state: done ? "done" : "running", startedAt: since, ...done ? { endedAt: Date.now() } : {},
    gives: { kind: "sheet", title: "费用测算", series: "cost", version, note: "三种值守", place: "延时开放试点/费用测算.xlsx", now: "五晚和两晚各算一遍", ...done ? { content: costContent(way, flow) } : {} },
    file: () => costFile(flow, version),
  });
  return [
    doing("cost", "正在算五晚和两晚各要多少"),
    put("cost", work(entry, teller, [read(`cost-read-${version}`, `客流/汇总 第 ${flow} 版`, `九点后平均每晚 ${tenth(flowFacts(flow).average)} 人；周五、周六平均 ${whole(flowFacts(flow).endsAverage)} 人。`, since), call(false)])),
    ...rest(30),
    now => setCall("cost", entry, call(true))(now),
    ...speak("cost", `c-a${version}`, teller, `${version > 1 ? "客流有了新的一版，重算了一遍。" : ""}按${label}，每晚 **${money.night} 元**。\n\n- 五晚全开，一年 ${whole(money.five)} 元，每人次 ${tenth(money.eachFive)} 元。\n- 只开周五、周六，一年 ${whole(money.two)} 元，每人次 ${tenth(money.eachTwo)} 元。\n\n[三种值守的对比在这里](费用/测算@${version})，已经交给写建议书的阿砚。`),
    now => ({ ...now, costs: version, facts: { ...now.facts, cost: { way, flow, version } } }),
    doing("cost"),
    tell("cost", "费用算好了", `只开两晚，一年 ${whole(money.two)} 元`, `费用/测算@${version}`),
    // 算的时候客流又换了一版，就接着再算一遍，不把旧的交出去。
    now => now.facts.flow !== flow ? append(now, "cost", [compute(way)]) : append(mark("proposal")(handback(way, version)(now)), "proposal", [revise()]),
  ];
});

/* ---------- 后台补录 ---------- */
const eastCall = (lines: number, since: number, done = false): DeskCall => ({
  id: "f-east", kind: "tool", name: "补录东门第六周", behind: true, state: done ? "done" : "running", startedAt: since, ...done ? { endedAt: Date.now() } : {},
  output: { type: "terminal", text: `对照保安手记第 2 页，逐条补录\n${eastLog.slice(0, lines).join("\n")}${done ? "\n五晚都补上了，共 10 条" : ""}` }, gives: { title: "补录东门第六周" },
});
const sheetCall = (version: FlowVersion, since: number, done = true): DeskCall => ({
  id: `flow-${version}`, kind: "tool", name: version === 1 ? "汇总客流" : "重新汇总客流", target: `第 ${version} 版`, state: done ? "done" : "running", startedAt: since, ...done ? { endedAt: Date.now() } : {},
  gives: { kind: "sheet", title: "客流汇总", series: "flow", version, note: "55 晚", place: "延时开放试点/客流汇总.xlsx", ...done ? { content: flowContent(version) } : {} },
  file: () => flowFile(version),
});
const backfill = (since: number, from: number): Beat[] => [
  ...eastLog.slice(from).flatMap((_, at): Beat[] => [...rest(26), setCall("flow", "f-w", eastCall(from + at + 1, since))]),
  ...rest(16),
  desk => setCall("flow", "f-w", eastCall(eastLog.length, since, true))(desk),
  expand(behindLane, () => {
    const began = Date.now();
    return [put("flow", work("f-w2", counter, [sheetCall(2, began, false)])), ...rest(20), desk => setCall("flow", "f-w2", sheetCall(2, began))(desk)];
  }),
  ...speak("flow", "f-a2", counter, `东门缺的五晚补完了，[汇总出了第 2 版](客流/汇总@2)。周五、周六的占比由 ${percent(flowFacts(1).share)} 变成 **${percent(flowFacts(2).share)}**，结论没有变。引用过第 1 版的地方我已经告诉阿砚。`),
  desk => ({ ...desk, facts: { ...desk.facts, flow: 2 } }),
  tell("flow", "东门第六周补好了", `客流汇总出了第 2 版，两晚占 ${percent(flowFacts(2).share)}`, "客流/汇总@2"),
  desk => {
    const told = mark("proposal")(put("proposal", message("p-east", counter, `东门第六周补上了，占比由 ${percent(flowFacts(1).share)} 变成 **${percent(flowFacts(2).share)}**，[汇总换成了第 2 版](客流/汇总@2)。建议书里引用的还是第 1 版。`))(desk));
    // 费用用到客流，要先重算；算完交回来时，建议书一次改齐。
    if (busy(told, "cost")) return told;
    return told.facts.cost ? append(told, "cost", [compute(told.facts.cost.way)]) : append(told, "proposal", [revise()]);
  },
];

/* ---------- 人做的事 ---------- */
/** 新开一段。已经有空着的就用它。 */
export function create(desk: Desk): { desk: Desk; id: string } {
  const blank = desk.talks.find(talk => !talk.entries.length), id = blank?.id ?? `talk-${desk.count}`;
  return { id, desk: blank ? desk : { ...desk, count: desk.count + 1, talks: [{ id, title: "", lead: writer, at: Date.now(), entries: [], unread: 0, words: [], quotes: [], queue: [], participants: [writer] }, ...desk.talks] } };
}
export const open = (desk: Desk, id: string): Desk => desk.here === id ? change(desk, id, talk => ({ ...talk, unread: 0 }))
  : { ...desk, here: id, talks: desk.talks.map(talk => talk.id === id ? { ...talk, unread: 0 } : talk.id === desk.here ? { ...talk, unreadFrom: undefined } : talk) };

function reply({ facts, count }: Desk, id: string, text: string): Beat[] {
  const from = id === "proposal" ? writer : undefined, say = (words: string) => expand(id, desk => speak(id, `${id}-r${count}`, from ?? talkOf(desk, id).lead, words));
  const answer = (): Beat[] => {
    if (!from) return [say("这是离线示例，这段对话的内容已经写好，不会接着往下做。正文里的链接都能点，会带你去材料所在的那段对话。")];
    if (/不同意|反对|相反/u.test(text)) return facts.dissent ? [say("已经写进去了，在“他们为什么来”那一节的末尾，用的是[读者 05 的原话](访谈/05)。")] : [desk => ({ ...desk, facts: { ...desk.facts, dissent: true } }), revise(true)];
    if (/三句|几句|缩短|简短/u.test(text)) return [expand(id, ({ facts: { flow, cost } }) => speak(id, `${id}-r${count}`, writer, [
      "给馆长的三句话：", "", `1. 试点 55 晚里，九点以后的读者有 [${percent(flowFacts(flow).share)} 集中在周五和周六](客流/汇总@${flow})。`, "2. 上班的人和带孩子的家长只有这两晚来得了，[原话在这里](访谈/原话)。",
      cost ? `3. 只留这两晚，一年 [${whole(costOf(cost.way, cost.flow).two)} 元](费用/测算@${cost.version})，是五晚全开的四成。` : "3. 费用还在算，算筹[等你定由谁值守](费用/值守)。",
    ].join("\n")))];
    return [say("这是离线示例，我没有真的去做这件事。可以让我把不同意见写进去，或者缩成三句话；也可以点正文里的编号，去看原话和原表。")];
  };
  return [doing(id, "正在看你说的"), ...rest(9), ...answer(), ...from ? [revise()] : [], doing(id)];
}
export function send(desk: Desk, id: string, { text, quote }: Said): Desk {
  const next = put(id, message(`${id}-m${desk.count}`, me, text, "done", quote))(resume(desk, id));
  return append({ ...change(next, id, talk => talk.title ? talk : { ...talk, title: text.slice(0, 18) }), count: desk.count + 1 }, id, reply(next, id, text));
}
export const enqueue = (desk: Desk, id: string, said: Said): Desk => ({ ...change(desk, id, talk => ({ ...talk, queue: [...talk.queue, { ...said, id: `q${desk.count}` }] })), count: desk.count + 1 });

export function answer(desk: Desk, id: string, { options, text, delegated }: QuestionAnswer): Desk {
  const next: Desk = { ...desk, talks: desk.talks.map(talk => ({ ...talk, entries: talk.entries.map(entry => entry.kind === "question" && entry.question.id === id ? { ...entry, question: { ...entry.question, state: "answered" as const, answer: { options, text, delegated, at: Date.now() } } } : entry) })) };
  const picked = options[0];
  if (id === "c-q") return append(next, "cost", [compute(picked ?? "mixed")]);
  const closing = [picked && closings[picked], text?.trim()].filter(Boolean).join("，") || closings.early!;
  return append({ ...next, facts: { ...next.facts, closing } }, "proposal", [revise()]);
}

const halted = (entry: ConversationEntry, behind: boolean): ConversationEntry => {
  if (entry.kind === "message" && entry.message.state === "streaming" && !behind) return { ...entry, message: { ...entry.message, state: "stopped" } };
  if (entry.kind !== "work" || !entry.work.calls.some(call => call.state === "running")) return entry;
  return { ...entry, work: { ...entry.work, calls: entry.work.calls.map(call => call.state === "running" && !!(call as DeskCall).behind === behind ? { ...call, state: "stopped" as const, endedAt: Date.now() } : call) } };
};
const laneTalk = (name: string) => name.split(":")[0]!;
/** 停下手上的，剩下的收着，随时能从断的地方接着来。 */
export function pause(desk: Desk, name: string): Desk {
  const beats = desk.lanes[name];
  if (!beats?.length) return desk;
  const behind = name.includes(":");
  return { ...change(desk, laneTalk(name), talk => ({ ...talk, now: behind ? talk.now : undefined, entries: talk.entries.map(entry => halted(entry, behind)) })), lanes: { ...desk.lanes, [name]: [] }, held: { ...desk.held, [name]: beats } };
}
export function resume(desk: Desk, name: string): Desk {
  const { [name]: beats, ...held } = desk.held;
  if (!beats) return desk;
  const next = lane({ ...desk, held }, name, beats);
  return name.includes(":") ? next : doing(name, "接着刚才的做")(next);
}

/** 收回交出去的事，或者再交一次。问到一半的问题跟着收起、重新提出。 */
export function handoff(desk: Desk, act: "recall" | "retry"): Desk {
  const back = act === "recall", stopped = back ? pause(desk, "cost") : desk, { cost: _, ...held } = stopped.held;
  const state: HandoffData["state"] = back ? "declined" : "working", asked: QuestionData["state"] = back ? "withdrawn" : "waiting";
  return { ...stopped, held, talks: stopped.talks.map(talk => ({ ...talk, entries: talk.entries.map(entry => entry.id === "p-h3" && entry.kind === "handoff" ? { ...entry, handoff: { ...entry.handoff, state, outcome: back ? "你收回了这件事。建议书里“一年要花多少”先空着。" : undefined } }
    : entry.id === "c-q" && entry.kind === "question" ? { ...entry, question: { ...entry.question, state: asked, answer: undefined } } : entry) })) };
}

/** 过一拍：每条线各放一步，排着队的话轮到就发。 */
export function tick(desk: Desk): Desk {
  let next = desk;
  for (const name of Object.keys(desk.lanes)) {
    const [beat, ...left] = next.lanes[name] ?? [];
    if (beat) next = beat(lane(next, name, left));
  }
  for (const { id, queue: [first, ...queue] } of next.talks) if (first && !busy(next, id) && !next.held[id]) next = send(change(next, id, talk => ({ ...talk, queue })), id, first);
  return next;
}

/* ---------- 打开时的样子：第 2 版正写到一半，后台在补录，费用停在一个问题上 ---------- */
export function firstDesk(): Desk {
  const now = Date.now(), ago = (minutes: number) => now - minutes * 60_000;
  const one: Facts = { flow: 1, quoted: false }, two: Facts = { flow: 1, quoted: true }, half = Math.round(lengthOf(two) * 0.42), share = percent(flowFacts(1).share);
  const at = (minutes: number, entry: ConversationEntry): ConversationEntry => ({ ...entry, at: ago(minutes) });
  const talk = (id: string, title: string, lead: Participant, minutes: number, entries: ConversationEntry[], more: Partial<Talk> = {}): Talk => ({ id, title, lead, at: ago(minutes), entries, unread: 0, words: [], quotes: [], queue: [], participants: [lead], ...more });
  const night = { section: "night", project: "延时开放试点" };
  const since = now - 21_000;

  const proposal = [
    at(96, message("p-1", me, "试点下周到期，周四要给馆长一页建议：晚上十点还开不开，开哪几天。客流、访谈、费用都有人在做，你来汇总。每个数都要能点回出处。")),
    at(95, { id: "p-h1", kind: "handoff", handoff: { id: "p-h1", from: writer, to: counter, title: "核对十一周的闸机客流", state: "returned", at: ago(95), endedAt: ago(61), items: [{ id: "1", kind: "file", label: "客流/汇总 第 1 版", description: "55 晚，按晚上和时段分" }], outcome: `55 晚都对过。九点后还在馆的人里，[周五、周六占 ${share}](客流/汇总@1)。第六周东门离线，还在补。` } }),
    at(94, { id: "p-h2", kind: "handoff", handoff: { id: "p-h2", from: writer, to: listener, title: `访谈 ${readers.length} 位夜间读者`, state: "returned", at: ago(94), endedAt: ago(48), items: [{ id: "1", kind: "file", label: "访谈/原话" }, { id: "2", kind: "file", label: "访谈/名单" }], outcome: "都整理好了。最要紧的四段[一字不改地摘了出来](访谈/原话)，标着谁、什么时候、在哪里说的。" } }),
    at(44, work("p-w1", writer, [read("p-r1", "客流/汇总 第 1 版", `九点后平均每晚 ${whole(flowFacts(1).average)} 人，周五、周六占 ${share}`, ago(44)), read("p-r2", "访谈/原话", voices.map(voice => `${readerName(voice.id)}：${voice.text}`).join("\n"), ago(43)), { ...writeCall(1, one, ago(42)), endedAt: ago(40) }])),
    at(40, message("p-a1", writer, `第 1 版写好了。我的建议是**周五、周六继续开到十点，其余三晚恢复九点闭馆**：\n\n- 九点以后还在馆里的人，[${share} 集中在这两晚](客流/汇总@1)。\n- 上班的人和带孩子的家长只有这时候来得了，比如[读者 07](访谈/07)。\n- 费用还没有数，那一节先空着。`)),
    at(3, message("p-2", me, "费用也要写进去。读者那一节别转述，直接用原话，写清楚是谁、什么时候说的。")),
    at(3, { id: "p-h3", kind: "handoff", handoff: { id: "p-h3", from: writer, to: teller, title: "算一年要花多少", state: "working", at: ago(3), reason: "五晚全开和只开两晚都算，再摊到每人次。", items: [{ id: "1", kind: "file", label: "客流/汇总 第 1 版" }, { id: "2", kind: "open", label: "九点以后由谁值守", description: "算筹在那边等你回答" }] } }),
    at(0.4, work("p-w2", writer, [read("p-r3", "访谈/原话", voices.map(voice => `${readerName(voice.id)}：${voice.text}`).join("\n"), since - 3000), read("p-r4", "访谈/名单", `${readers.length} 位，其中 ${endsReaders} 位常在周五或周六来`, since - 1500), writeCall(2, two, since, half)])),
  ];
  const flow = [
    at(94, message("f-1", me, "把十一周的闸机记录对一遍，算出每晚各时段有多少人在馆。缺的记录单独说明。")),
    at(93, work("f-w", counter, [
      read("f-r", "闸机记录/十一周合并.csv", "日期,门,时段,进,出\n第 1 周周二,南门,20–21,18,31\n第 1 周周二,东门,20–21,9,12\n第 1 周周二,南门,21–22,4,26\n…", ago(93)),
      { id: "f-check", kind: "tool", name: "逐晚核对", target: "55 晚", state: "done", startedAt: ago(92), endedAt: ago(70), output: { type: "terminal", text: "核对 55 晚，南门、东门两处闸机\n50 晚进出相符\n第 6 周东门离线，周二至周六共 5 晚缺记录\n第 9 周周四多记 1 人，已按出馆数更正" } },
      { ...sheetCall(1, ago(64)), endedAt: ago(62) }, eastCall(3, ago(6)),
    ])),
    at(61, message("f-a1", counter, `55 晚都对过了。九点后平均每晚有 [${whole(flowFacts(1).average)} 人在馆](客流/汇总@1)，周五、周六占 **${share}**。\n\n有一处缺口：第六周东门闸机离线五晚，[正按保安手记补](客流/补录)。补完会出第 2 版，引用过第 1 版的地方我来通知。`)),
  ];
  const heard = [
    at(90, message("v-1", me, "把 14 位夜间读者的访谈整理出来。要紧的话一字不改，标明是谁、什么时候、在哪里说的。")),
    at(89, work("v-w", listener, [
      read("v-r", "访谈录音/01–14", "14 段录音，共 2 小时 36 分", ago(89)),
      { id: "readers", kind: "tool", name: "整理名单", state: "done", startedAt: ago(80), endedAt: ago(66), gives: { kind: "sheet", title: "受访读者一览", place: "延时开放试点/受访读者.xlsx", content: readersContent }, file: readersFile },
      { id: "voices", kind: "tool", name: "摘录原话", state: "done", startedAt: ago(60), endedAt: ago(49), gives: { kind: "document", title: "原话摘录", note: "4 段", place: "延时开放试点/原话摘录.md", content: voicesContent }, file: voicesFile },
    ])),
    at(49, message("v-a", listener, `14 份都听完了，[名单在这里](访谈/名单)，有 ${endsReaders} 位常在周五或周六来。下面四段最要紧，一字没改。`)),
    ...voices.map(voice => at(48.8, message(`v-${voice.id}`, listener, `**${readerName(voice.id)}**，${voice.when}\n\n> ${voice.text}\n\n${voice.about}`))),
  ];
  const cost = [
    at(3, message("c-1", me, "按试点的开法算一年要花多少。五晚全开和只开周五、周六都算，再摊到每人次。")),
    at(2.8, work("c-w", teller, [read("c-r1", "客流/汇总 第 1 版", `九点后平均每晚 ${tenth(flowFacts(1).average)} 人`, ago(2.8)), read("c-r2", "值班单价/今年.csv", "项目,每晚\n馆员晚班,180 元\n外包保安,128 元\n保洁,60 元\n照明和空调,95 元", ago(2.7))])),
    at(2.5, { id: "c-q", kind: "question", question: { id: "c-q", from: teller, title: "九点以后由谁值守？", state: "waiting", delegable: true, description: "费用的大头是人，三种做法差得不少。保洁和水电都已经算在里面。", options: ways.map(({ id, label, detail }, n) => ({ id, label, description: detail, recommended: n === 0 })) } }),
  ];
  const brief = (id: string, lead: Participant, minutes: number, ask: string, done: string) => [at(minutes + 6, message(`${id}-1`, me, ask)), at(minutes, message(`${id}-2`, lead, done))];

  return {
    here: "proposal", count: 1, costs: 0, news: [], facts: two, written: [one, two], held: {}, sections: [{ id: "night", title: "延时开放试点" }],
    lanes: {
      proposal: [
        ...writing("p-w2", 2, two, since, 3, half),
        ...speak("proposal", "p-a2", writer, "[第 2 版](建议书@2)写好了。读者那一节换成了[原话](访谈/原话)，都写明是谁说的，点编号能回到访谈里那一段。\n\n有一处要你定：[读者 11](访谈/11) 说末班车是 22:05，走到车站要八分钟，十点整关门就赶不上。"),
        doing("proposal"), tell("proposal", "建议书第 2 版好了", "读者那一节换成了原话", "建议书@2"), askClosing,
      ],
      [behindLane]: backfill(ago(6), 3),
    },
    talks: [
      talk("proposal", "延时开放建议书", writer, 0.4, proposal, { ...night, rank: 0, now: "正在写第 2 版", since }),
      talk("cost", "值班成本测算", teller, 2.5, cost, { ...night, rank: 1 }),
      talk("flow", "闸机客流核对", counter, 61, flow, { ...night, rank: 2 }),
      talk("voices", "夜间读者访谈", listener, 48, heard, { ...night, rank: 3 }),
      talk("signs", "儿童区标识改版", listener, 60 * 5, brief("signs", listener, 60 * 5, "儿童区的指路牌，家长总说找不到绘本。帮我把字和位置理一遍。", "理好了。绘本、手工、哺乳室三块牌子各挪到转弯处，字高改到 6 厘米。施工单已经发给你确认过。"), { project: "馆内环境" }),
      talk("poster", "冬季讲座海报文案", writer, 60 * 26, brief("poster", writer, 60 * 26, "写三场冬季讲座的海报，每场一句话。", "三句都定了：看懂一张老地图、冬天的星空、怎样听一首弦乐四重奏。"), { project: "读者活动" }),
      talk("orders", "新书采购清单核对", counter, 60 * 74, brief("orders", counter, 60 * 74, "核对这个月的新书清单，和馆藏重复的挑出来。", "312 种里有 9 种已经有馆藏，单独列在最后一页，其余可以下单。"), { project: "采编" }),
    ],
  };
}

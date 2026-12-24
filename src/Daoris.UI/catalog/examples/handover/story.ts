// 示例的全部状态。每件事是一个 Act，step 由上一刻推出下一刻，不看时钟、不取随机数，所以同一串 Act 总能重放出同样的结果。
// 你的操作来自组件回调；type 为 beat 的是模拟的智能体，接上真实宿主时由它的事件代替。
import type { ConversationEntry, ExchangeData, Finding, HandoffData, HandoffItem, HandoffStop, Participant, PlanItem, QuestionAnswer, QuestionData, ReviewData, TeamMember, WorkData } from "../../../src/conversation/index.ts";
import { checkCrew, findLoop, type Attempt } from "../../../src/operations/index.ts";
import type { Annotation, TextBlock } from "../../../src/workspace/index.ts";
import { asPerson, crew, ear, lead, lines, materials, me, pen, quarrel, titles, whoIs } from "./cast.ts";

/** 智能体依次走的步子。limit 之后有两条路：转给别人（accept），或等额度恢复（wait）。 */
const beats = ["plan", "listen", "ask", "limit", "offer", "accept", "wonder", "wait", "excerpt", "write", "argue", "settle", "crash", "recover", "submit", "review", "fix", "recheck", "revise", "deliver"] as const;
export type Beat = typeof beats[number];

/** 一件要定的事。没有 answer 就是未决。source 说明它从哪来，entry 是对话里的位置。 */
export interface Matter {
  id: string;
  text: string;
  answer?: string;
  source: string;
  entry: string;
  /** 这个答案替你答过几次。 */
  used?: number;
  usedAt?: number;
}

export interface Story {
  clock: number;
  entries: ConversationEntry[];
  matters: Matter[];
  seats: Record<string, Partial<TeamMember>>;
  stops: HandoffStop[];
  attempts: Attempt[];
  title: string;
  /** 0 是还没有稿子。 */
  version: number;
  wishes: string[];
  /** 智能体自己接下来要做的一步。没有就是等你，或者已经结束。 */
  next?: Beat;
  stopped?: boolean;
  phase: "draft" | "working" | "ready" | "accepted";
}

export type Act =
  | { type: "say"; text: string; to?: string }
  | { type: "answer"; answer: QuestionAnswer }
  | { type: "recall" }
  | { type: "reassign"; to: string; note: string; items: string[] }
  | { type: "title"; title: string }
  | { type: "amend"; id: string; text: string }
  | { type: "finding"; review: string; id: string; act: "fix" | "dismiss" | "reopen"; note?: string }
  | { type: "decide"; approve: boolean; comment: string }
  | { type: "stop" } | { type: "resume" }
  | { type: "beat"; beat: Beat };

const minute = 60_000;
const opening = new Date(2026, 2, 2, 9, 0).getTime();
export const start: Story = { clock: opening, entries: [], matters: [], seats: {}, stops: [], attempts: [], title: "", version: 0, wishes: [], phase: "draft" };

// ---------- 读和改 ----------

interface Held { question: QuestionData; handoff: HandoffData; exchange: ExchangeData; review: ReviewData; work: WorkData }
export function held<K extends keyof Held>(s: Story, kind: K, id: string): Held[K] | undefined {
  const entry = s.entries.find((one) => one.kind === kind && one.id === id);
  return entry && (entry as unknown as Held)[kind];
}
/** 只改一条，其余的仍是原来的对象，对话流不会重画它们。 */
interface Edit {
  (s: Story, kind: "question", id: string, change: (now: QuestionData) => Partial<QuestionData>): Story;
  (s: Story, kind: "handoff", id: string, change: (now: HandoffData) => Partial<HandoffData>): Story;
  (s: Story, kind: "exchange", id: string, change: (now: ExchangeData) => Partial<ExchangeData>): Story;
  (s: Story, kind: "review", id: string, change: (now: ReviewData) => Partial<ReviewData>): Story;
  (s: Story, kind: "work", id: string, change: (now: WorkData) => Partial<WorkData>): Story;
}
const edit: Edit = (s: Story, kind: keyof Held, id: string, change: (now: never) => object): Story => ({
  ...s, entries: s.entries.map((one) => {
    if (one.kind !== kind || one.id !== id) return one;
    const now = (one as unknown as Held)[kind];
    return { ...one, [kind]: { ...now, ...change(now as never) } } as ConversationEntry;
  }),
});
const put = (s: Story, entry: ConversationEntry): Story => ({ ...s, entries: [...s.entries, { ...entry, at: s.clock }] });
const say = (s: Story, from: Participant, text: string, more: { to?: Participant; attachments?: typeof materials } = {}): Story => {
  const id = `m${s.entries.length}`;
  return put(s, { kind: "message", id, message: { id, from, text, ...more } });
};
const note = (s: Story, title: string, state: "done" | "stopped" | "failed" | "waiting" = "done"): Story => put(s, { kind: "step", id: `s${s.entries.length}`, title, state });
/** 占一个位置，画什么由 Demo 按此刻的状态给。推演里不放界面。 */
const nothing = () => null;
const slot = (s: Story, id: string): Story => put(s, { kind: "custom", id, render: nothing });
const seat = (s: Story, who: Participant, now: Partial<TeamMember>): Story => ({ ...s, seats: { ...s.seats, [who.id]: { held: undefined, ...now } } });
/** 不再接这份活，回到原来的安排。 */
const unseat = (s: Story, who: Participant): Story => seat(s, who, who.id === pen.id ? { state: "queued", part: "写前言和展签" } : { state: "idle" });
const settle = (s: Story, matter: Matter): Story => ({ ...s, matters: [...s.matters.filter((one) => one.id !== matter.id), matter] });
/** 手上的这一位在此刻放手：做完了，或者半途停下。 */
const release = (s: Story, state: "done" | "stopped"): Story => ({ ...s, stops: s.stops.map((one) => (one.endedAt ? one : { ...one, endedAt: s.clock, state })) });
const pass = (s: Story, who: Participant, title: string): Story => {
  const free = release(s, "done");
  return { ...free, stops: [...free.stops, { id: `p${free.stops.length}`, who, title, state: "running", startedAt: s.clock }] };
};
/** 拿已有的答案用一次，不再去问。 */
const reuse = (s: Story, id: string): Story => ({ ...s, matters: s.matters.map((one) => (one.id === id && one.answer ? { ...one, used: (one.used ?? 0) + 1, usedAt: s.clock } : one)) });
export const matterOf = (s: Story, id: string) => s.matters.find((one) => one.id === id);
export const clockText = (at: number) => new Date(at).toLocaleTimeString("zh-CN", { hour: "2-digit", minute: "2-digit" });

/** 转接时随行的东西：做好的文件、已答和未决的事，每件都写明来源。 */
const carry = ({ id, text, answer, source }: Matter): HandoffItem => ({ id, kind: answer ? "decision" : "open", label: text, detail: [answer, `来源：${source}`].filter(Boolean).join(" · ") });
export const cargo = (s: Story): HandoffItem[] => [
  { id: "notes", kind: "file", label: "前两段的摘录", detail: "4 条，都带时间码" },
  { id: "tape", kind: "file", label: "访谈三 何立冬 修收音机.m4a", detail: "听到 06:10" },
  ...s.matters.map(carry),
];
const taker = (s: Story) => held(s, "handoff", "handoff")?.to ?? ear;

/** 复核的人：没动过手，也不和执笔者同一家。规则用 operations 的 checkCrew，不另写一套。 */
export function reviewerFor(s: Story): Participant {
  const touched = new Set(s.stops.map((one) => one.who.id).concat(lead.id));
  const agents = crew.map((who) => ({ who, state: "free" as const }));
  const write = { id: "write", name: "执笔", holders: [pen.id] };
  return crew.find((who) => !touched.has(who.id) && !checkCrew([write, { id: "review", name: "复核", holders: [who.id], apartFrom: ["write"] }], agents).some((issue) => issue.kind === "same-maker")) ?? lead;
}

// ---------- 你的操作 ----------

const debtOptions = [
  { id: "keep", label: "放这一句", detail: "观众能明白她为什么日夜修伞" },
  { id: "drop", label: "不放", detail: "只留手艺" },
  { id: "hold", label: "先空着，我去问她", detail: "展签上留一行" },
];
const debtFallback = "不放。录音里她没说可以公开";

function answered(s: Story, answer: QuestionAnswer): Story {
  const asked = held(s, "question", "debt");
  if (asked?.state !== "waiting") return s;
  const said = answer.delegated ? debtFallback : [...debtOptions.filter((one) => answer.options.includes(one.id)).map((one) => one.label), answer.text].filter(Boolean).join("，");
  const matter: Matter = { ...matterOf(s, "debt")!, answer: said, source: `访谈二 18:20，${answer.delegated ? "你交给他们定" : "你"} ${clockText(s.clock)} 答` };
  const done = settle(edit(s, "question", "debt", () => ({ state: "answered", answer: { ...answer, at: s.clock } })), matter);
  // 活已经在路上时，答案跟着送到接手的人那里。
  return held(done, "handoff", "handoff") ? edit(done, "handoff", "handoff", ({ items = [] }) => ({ items: items.map((one) => (one.id === "debt" ? carry(matter) : one)) })) : done;
}

function said(s: Story, text: string, to?: string): Story {
  if (s.phase === "draft") {
    const begun = say({ ...s, phase: "working", next: "plan" }, me, text, { attachments: materials });
    return settle(begun, { id: "intent", text: "这次要做什么", answer: text, source: "你开头说的", entry: "m0" });
  }
  const who = to ? whoIs(to) : lead, told = say(s, me, text, to ? { to: who } : {}), entry = told.entries.at(-1)!.id;
  return say(settle(told, { id: entry, text: "你补充的话", answer: text, source: `你 ${clockText(s.clock)} 说的`, entry }), who, "记下了。之后接手的人都会带上这句，不用你再说一遍。");
}

function decided(s: Story, approve: boolean, comment: string): Story {
  if (s.phase !== "ready") return s;
  if (!approve) return { ...say(s, me, comment), wishes: [...s.wishes, comment], phase: "working", next: "revise" };
  const questions = s.entries.filter((one) => one.kind === "question").length, handed = s.entries.filter((one) => one.kind === "handoff").length;
  return put({ ...s, phase: "accepted", next: undefined }, { kind: "turn", id: "turn", turn: { id: "turn", state: "done", startedAt: opening, endedAt: s.clock, facts: [
    { label: "问过你", value: `${questions} 次` }, { label: "转接", value: `${handed} 次，已答和未决都带着来源` }, { label: "复核", value: `${reviewerOf(s).name}，没有参与写稿` }, { label: "成果", value: `展签文案第 ${s.version} 版` },
  ] } });
}

const reviewId = (s: Story) => `review-${s.version}`;
export const reviewerOf = (s: Story) => held(s, "handoff", "review-handoff")?.to ?? reviewerFor(s);

function perform(s: Story, act: Exclude<Act, { type: "beat" }>): Story {
  switch (act.type) {
    case "say": return said(s, act.text, act.to);
    case "answer": return answered(s, act.answer);
    case "stop": return s.next && !s.stopped ? { ...note(s, "你叫停了。做完的都存着", "stopped"), stopped: true } : s;
    case "resume": return s.stopped ? { ...note(s, "接着做，已经做完的没有重来"), stopped: false } : s;
    case "recall": {
      const going = held(s, "handoff", "handoff")?.state;
      if (going !== "offered" && going !== "working") return s;
      const back = edit(s, "handoff", "handoff", () => ({ state: "declined", endedAt: s.clock, outcome: "你撤回了。回声 14:00 恢复额度后，从 06:10 接着听。" }));
      return { ...unseat(release(back, "stopped"), taker(s)), next: "wait" };
    }
    case "reassign": {
      const now = held(s, "handoff", "handoff");
      const open = now?.state === "declined" ? s.next === "wait" : s.next === "accept" || s.next === "wonder" || s.next === "excerpt";
      if (!now || !open) return s;
      const cleared = unseat(release(s, "stopped"), now.to);
      return { ...edit(cleared, "handoff", "handoff", () => ({ to: whoIs(act.to), note: act.note || undefined, items: cargo(s).filter((one) => act.items.includes(one.id)), state: "offered", at: s.clock, endedAt: undefined, outcome: undefined, progress: undefined, reason: "你指定的。" })), next: "accept" };
    }
    case "title": return s.next === "settle" ? named(s, act.title, me, `你定了${act.title}。`) : s;
    case "amend": {
      const old = matterOf(s, act.id);
      if (!old?.answer || s.phase === "accepted") return s;
      const changed = settle({ ...s, title: old.id === "title" ? act.text : s.title }, { ...old, answer: act.text, source: `你 ${clockText(s.clock)} 改的` });
      // 稿子已经交出来的，要照新答案改一版并重新复核，旧结论不能算数。
      return s.phase === "ready" ? { ...note(changed, `“${old.text}”改了答案，稿子和复核跟着重走`), phase: "working", next: "revise" } : changed;
    }
    case "finding": {
      const { id, act: what, note: why } = act, review = act.review === reviewId(s) ? held(s, "review", act.review) : undefined;
      if (!review || s.phase === "accepted") return s;
      const turned = edit(s, "review", review.id, () => ({
        state: what === "reopen" ? "changes" : review.state,
        findings: review.findings.map((one): Finding => (one.id === id ? { ...one, state: what === "fix" ? "fixing" : what === "dismiss" ? "dismissed" : "open", reply: what === "dismiss" ? why ?? "你认为可以不改" : undefined } : one)),
      }));
      return what === "reopen" ? { ...turned, phase: "working", next: "fix" } : turned;
    }
    case "decide": return decided(s, act.approve, act.comment);
  }
}

/** 展名定下来，写明是谁依据什么定的，后面的人不再改回去。 */
function named(s: Story, title: string, by: Participant, why: string): Story {
  const closed = edit(s, "exchange", "title", () => ({ state: "settled", outcome: why }));
  return { ...settle(closed, { id: "title", text: "展名", answer: title, source: by.id === me.id ? `你 ${clockText(s.clock)} 定的` : "你开头说的", entry: "title" }), title, next: "crash" };
}

// ---------- 智能体自己往前走的每一步（固定的模拟） ----------

interface Move {
  /** 走这一步时，活动栏上写什么。 */
  now: string;
  minutes: number;
  /** 走之前多等一会儿，留时间给人插手。不插手也会自己往下走。 */
  grace?: boolean;
  run: (s: Story) => Story;
}

const script: Record<Beat, Move> = {
  plan: { now: "纸镇在看素材、分工", minutes: 3, run: (s) => {
    const told = say(s, lead, "先这样分：\n\n1. **回声**听三段访谈、摘原话，每条带时间码。它听方言最稳。\n2. **渡口**写前言和展签，只用摘出来的原话。\n3. 写完**换一个没动过手、也不同厂家的人**复核。\n\n拿不准又只有你能定的，我才来问。");
    const busy = seat(seat(seat(told, lead, { state: "running", part: "定分工，盯进度" }), ear, { state: "running", part: "听访谈、摘原话" }), pen, { state: "queued", part: "写前言和展签" });
    return { ...pass(busy, ear, "听访谈"), next: "listen" };
  } },
  listen: { now: "回声在听访谈", minutes: 34, run: (s) => ({
    ...seat(put(s, { kind: "work", id: "tapes", work: { id: "tapes", from: ear, calls: materials.slice(0, 3).map(({ id, name }, n) => ({ id, kind: "read", target: name, state: n < 2 ? "done" : "running" })) } }), ear, { state: "running", part: "听访谈、摘原话", latest: "两段听完，在听第三段", progress: { done: 2, total: 3 } }),
    next: "ask",
  }) },
  ask: { now: "回声遇到一件只有你能定的事", minutes: 2, run: (s) => {
    const asked = put(s, { kind: "question", id: "debt", question: { id: "debt", from: ear, title: "吴师傅说起欠债那两年，这句能放进展览吗？", detail: "访谈二 18:20：“那两年欠着钱，白天修伞，晚上也修伞。”录音里她没说能不能公开。\n\n等你的时候，别的部分照常往下做。", options: debtOptions, open: true, delegable: true, state: "waiting" } });
    const open = settle(asked, { id: "debt", text: "欠债那句能不能放", source: "访谈二 18:20", entry: "debt" });
    return { ...settle(open, { id: "year", text: "表铺是 1986 还是 1988 年开的", source: "访谈一 04:12 与访谈三 02:30 说法不同", entry: "tapes" }), next: "limit" };
  } },
  limit: { now: "回声在听第三段", minutes: 9, run: (s) => {
    const cut = edit(s, "work", "tapes", ({ calls }) => ({ calls: calls.map((one, n) => (n === 2 ? { ...one, state: "stopped", problem: "额度用完，停在 06:10" } : one)) }));
    return { ...seat(note(release(cut, "stopped"), "回声的额度用完，停在访谈三 06:10。前两段的摘录已经存下", "stopped"), ear, { state: "waiting", part: "听访谈、摘原话", held: "额度 14:00 恢复", progress: { done: 2, total: 3 } }), next: "offer" };
  } },
  offer: { now: "纸镇在找人接着听", minutes: 1, run: (s) => ({
    ...put(s, { kind: "handoff", id: "handoff", handoff: { id: "handoff", from: ear, to: pen, title: "接着听访谈三，从 06:10 开始", reason: "回声要到 14:00 才恢复。渡口有空，写展签前也正要读熟原话。", state: "offered", at: s.clock, items: cargo(s) } }), next: "accept",
  }) },
  accept: { now: "等对方接手，你也可以改派", minutes: 2, grace: true, run: (s) => ({ ...pass(seat(edit(s, "handoff", "handoff", () => ({ state: "working", progress: { done: 2, total: 3 } })), taker(s), { state: "running", part: "接着听访谈三", latest: "从 06:10 开始" }), taker(s), "接着听访谈三"), next: "wonder" }) },
  wonder: { now: "接手的人在读带来的事项", minutes: 4, run: (s) => {
    const answer = matterOf(s, "debt")?.answer, who = taker(s).name;
    return { ...(answer ? note(reuse(s, "debt"), `${who}也想问欠债那句。你答过“${answer}”，没有再问`) : note(s, `${who}也有欠债那句的疑问。已经在问你了，没有再发一遍`, "waiting")), next: "excerpt" };
  } },
  wait: { now: "等回声 14:00 恢复额度", minutes: 0, run: (s) => ({ ...pass(seat(note({ ...s, clock: Math.max(s.clock, opening + 300 * minute) }, "额度恢复，回声从 06:10 接着听，没有重来"), ear, { state: "running", part: "接着听访谈三" }), ear, "接着听访谈三"), next: "excerpt" }) },
  excerpt: { now: "在听第三段剩下的部分", minutes: 21, run: (s) => {
    const result = `三段都听完了，共 ${lines.length} 条原话，每条带时间码。访谈三从 06:10 接着听，前面没有重听。`, going = held(s, "handoff", "handoff")?.state === "working", listener = going ? taker(s) : ear;
    const listened = going ? edit(s, "handoff", "handoff", () => ({ state: "returned", endedAt: s.clock, outcome: result, progress: undefined })) : note(s, result);
    const freed = [ear, listener].reduce((all, who) => seat(all, who, { state: "done", part: "访谈已听完" }), listened);
    return { ...pass(seat(freed, pen, { state: "running", part: "写前言和展签" }), pen, "写展签"), next: "write" };
  } },
  write: { now: "渡口在写展签", minutes: 12, run: (s) => ({ ...put(s, { kind: "work", id: "draft", work: { id: "draft", from: pen, calls: [{ id: "file", kind: "create", target: "展签文案", state: "running" }] } }), next: "argue" }) },
  argue: { now: "渡口和纸镇在商量展名", minutes: 5, run: (s) => {
    const n = s.attempts.length, from = n % 2 ? lead : pen, text = quarrel[n]!, shape = titles[n % 2]!, line = { id: `t${n}`, from, text, at: s.clock };
    const talked = n ? edit(s, "exchange", "title", ({ lines }) => ({ lines: [...lines, line] })) : put(s, { kind: "exchange", id: "title", exchange: { id: "title", topic: "展名用哪个", state: "open", lines: [line] } });
    const attempts = [...s.attempts, { id: line.id, at: s.clock, text: `${from.name}改成${shape}`, result: "unclear" as const, shape }];
    // 绕没绕圈由 operations 的 findLoop 判断。看出来就停，不让他们再改一轮。
    const found = !!findLoop(attempts) || !quarrel[n + 1];
    return { ...(found ? slot(talked, "loop") : talked), attempts, next: found ? "settle" : "argue" };
  } },
  settle: { now: "展名在来回改，纸镇准备按你的原话定", minutes: 1, grace: true, run: (s) => named(reuse(s, "intent"), titles[0], lead, `不再来回改。你开头说：“${matterOf(s, "intent")?.answer}” 据此用${titles[0]}。`) },
  crash: { now: "渡口在写第 2 条展签", minutes: 8, run: (s) => ({ ...seat(note(s, "电脑重启，渡口写到第 2 条时断开", "failed"), pen, { state: "waiting", part: "写前言和展签", held: "正在恢复" }), next: "recover" }) },
  recover: { now: "正在恢复", minutes: 2, run: (s) => ({ ...seat(note(s, `已恢复。${s.title}、第 1 条展签和全部摘录都在，从第 2 条接着写`), pen, { state: "running", part: "写前言和展签", progress: { done: 1, total: 3 } }), next: "submit" }) },
  submit: { now: "渡口在写剩下的展签", minutes: 26, run: (s) => {
    const written = edit({ ...reuse(s, "debt"), version: 1 }, "work", "draft", ({ calls }) => ({ calls: calls.map((one) => ({ ...one, state: "done" })) })), who = reviewerFor(written);
    const handed = put(written, { kind: "handoff", id: "review-handoff", handoff: { id: "review-handoff", from: pen, to: who, title: "复核展签文案第 1 版", reason: `${who.name}没动过这份稿，也不是${pen.maker}的。`, state: "working", at: s.clock, items: [
      { id: "text", kind: "file", label: "展签文案第 1 版" }, { id: "tapes", kind: "file", label: "三段访谈原声" }, { id: "alone", kind: "context", label: "没有附渡口的自我评价", detail: "免得先入为主" }, ...s.matters.map(carry),
    ] } });
    return { ...pass(seat(seat(handed, pen, { state: "waiting", part: "写前言和展签", held: `等${who.name}复核` }), who, { state: "running", part: "对着录音逐句核对" }), who, "独立复核"), next: "review" };
  } },
  review: { now: "在对着录音逐句核对", minutes: 15, run: (s) => ({
    ...seat(put(s, { kind: "review", id: reviewId(s), review: { id: reviewId(s), from: reviewerOf(s), subject: "展签文案第 1 版", state: "changes", at: s.clock, summary: "展名和前言符合你开头的要求。有一句引文与录音不符，开业年份要写明是谁说的。", covered: ["每句引文对照录音", "人名与店名", "欠债那句照你的答复处理", "没有怀旧的说法"], findings: [
      { id: "quote", weight: "must", title: "吴师傅的引文多了“一辈子”", where: "访谈二 12:40", detail: "录音是“我就换一根，不劝人买新的”。加了字就不能放在引号里。", state: "open" },
      { id: "year", weight: "should", title: "开业年份两人说法不同", where: "访谈一 04:12", detail: "陈师傅说八六年，何师傅说八八年。", state: "open" },
    ] } }), pen, { state: "running", part: "按复核意见改" }), next: "fix",
  }) },
  fix: { now: "渡口在改复核指出的地方", minutes: 6, run: (s) => {
    const replies: Record<string, string> = { quote: "已照录音改回，一个字不加。", year: "改成“据陈师傅自述”，不替他们裁定。" };
    const review = held(s, "review", reviewId(s))!, fixes = review.findings.filter((one) => one.state === "open" || one.state === "fixing");
    const fixed = edit(s, "review", review.id, () => ({ findings: review.findings.map((one) => (fixes.includes(one) ? { ...one, state: "fixed", reply: replies[one.id] } : one)) }));
    return { ...(fixes.some((one) => one.id === "year") ? settle(fixed, { ...matterOf(s, "year")!, answer: "写成陈师傅自述，不裁定", source: `访谈一 04:12，${review.from.name}复核时提出` }) : fixed), next: "recheck" };
  } },
  recheck: { now: "复核的人在看改过的地方", minutes: 5, run: (s) => {
    const who = reviewerOf(s), passed = edit(edit(s, "review", reviewId(s), () => ({ state: "passed", summary: "改过的地方又对了一遍录音，可以交。" })), "handoff", "review-handoff", () => ({ state: "returned", endedAt: s.clock, outcome: "复核通过。每一处意见都有下文。" }));
    return { ...seat(seat(release(passed, "done"), who, { state: "done", part: "复核完成" }), pen, { state: "done", part: "文案已定" }), next: "deliver" };
  } },
  revise: { now: "渡口在按你的意见改", minutes: 14, run: (s) => {
    const next = { ...release(pass(s, pen, "按你的意见改"), "done"), version: s.version + 1 }, who = reviewerOf(s), id = reviewId(next);
    return { ...put(next, { kind: "review", id, review: { id, from: who, subject: `展签文案第 ${next.version} 版`, state: "passed", at: s.clock, findings: [], summary: "只动了你说的地方，其余与上一版一致。", covered: ["你的意见有没有落实", "引文没有被顺手改动"] } }), next: "deliver" };
  } },
  deliver: { now: "纸镇在整理交给你的稿子", minutes: 1, run: (s) => ({ ...seat(slot(say(s, lead, `第 ${s.version} 版可以看了。${reviewerOf(s).name}已经复核过，每句引文都能对回录音。`), `result${s.version}-${s.entries.length}`), lead, { state: "idle", part: "稿子已交给你" }), phase: "ready", next: undefined }) },
};

/** 智能体此刻能不能自己往前走。欠债那句没有答复，稿子就交不出去。 */
export const waitsForYou = (s: Story) => s.next === "submit" && !matterOf(s, "debt")?.answer;
export const upcoming = (s: Story): Beat | undefined => (s.stopped || waitsForYou(s) ? undefined : s.next);
export const hasGrace = (beat: Beat) => !!script[beat].grace;
export const doing = (s: Story) => (waitsForYou(s) ? "只差欠债那句，等你定" : s.next ? script[s.next].now : s.phase === "ready" ? "等你看成果" : "做完了");

/** 推出下一刻。此刻做不了的事原样返回，调用处据此知道没有发生。 */
export function step(s: Story, act: Act): Story {
  if (act.type !== "beat") return perform(s, act);
  if (act.beat !== upcoming(s)) return s;
  const move = script[act.beat];
  return move.run({ ...s, clock: s.clock + move.minutes * minute });
}

// ---------- 由状态算出的样子 ----------

export function planOf(s: Story): PlanItem[] {
  const at = s.next ? beats.indexOf(s.next) : beats.length;
  const parts: [string, Beat][] = [["听访谈、摘原话", "excerpt"], ["写前言和展签", "submit"], ["换人复核", "recheck"], ["交给你", "deliver"]];
  return parts.map(([title, last], n) => {
    const before = parts[n - 1], begun = !before || at > beats.indexOf(before[1]);
    return { id: last, title, state: at > beats.indexOf(last) ? "done" : begun ? "running" : "queued", now: doing(s) };
  });
}

/** 稿子的正文。答复、复核和修改都会改变它。 */
export function textOf(s: Story): TextBlock[] {
  const fixed = (id: string) => held(s, "review", "review-1")?.findings.some((one) => one.id === id && one.state === "fixed"), debt = matterOf(s, "debt")?.answer ?? "";
  const extra = debt.startsWith("放这一句") ? "“那两年欠着钱，白天修伞，晚上也修伞。”" : debt.startsWith("先空着") ? "［此处空一行，等吴师傅答应］" : !debt || debt.startsWith("不放") ? "" : `［模拟修改：按“${debt}”处理］`;
  return [
    { id: "title", kind: "heading", text: s.title },
    { id: "intro", text: "青石街上有三间修理铺，今天都还开着。这里不讲从前有多好，只看三位师傅怎样把一件东西修好。" },
    { id: "watch", text: `修表 · 陈桂生。“表停了不算坏，没人肯打开看才算坏。”${fixed("year") ? "据陈师傅自述，铺子是 1986 年开的。" : "铺子 1986 年开张。"}` },
    { id: "umbrella", text: `修伞 · 吴秀兰。“伞骨断一根，我就换一根，${fixed("quote") ? "" : "一辈子"}不劝人买新的。”${extra}` },
    { id: "radio", text: "修收音机 · 何立冬。“先听杂音，杂音会告诉你哪里松了。”" },
    { id: "way", text: "进门先看见工具，再听见录音，最后坐到桌边，把自己家里坏了的东西写在卡片上。" },
    ...s.wishes.map((wish, n) => ({ id: `wish${n}`, kind: "quote" as const, text: `［模拟修改］真实宿主会把“${wish}”改进正文。` })),
  ];
}

/** 正文里能对回录音的每一处。对不上的引文不会有出处，这正是复核要抓的。 */
export const sourcesOf = (s: Story): Annotation[] => textOf(s).flatMap((block) => lines.flatMap(({ id, source, text, cited = text }) => {
  const at = block.text.indexOf(cited);
  return at < 0 ? [] : [{ id, anchor: { blockId: block.id, start: at, end: at + cited.length, quote: cited }, comments: [{ id, author: asPerson(pen), at: s.clock, text: `${source}，原话：“${text}”` }] }];
}));

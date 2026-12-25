/*
  模拟的宿主。回复事先写好，一拍一拍放出来，没有模型、文件和网络。
  接真正的宿主时，用它送来的事件代替 tick；send、answer、pause、resume 换成交给它的请求。界面不用改。
*/
import type { Artifact, ArtifactVersion, GenerationProgress } from "../../../src/artifacts/index.ts";
import type { Attachment, ConversationEntry, PermissionAnswer, PermissionData, Quote, ReasoningData, ToolCallData } from "../../../src/conversation/index.ts";
import { diffText } from "../../../src/developer/index.ts";
import { newId } from "../../../src/foundation/index.ts";
import type { PromptAttachment, PromptDraft, PromptQuote, RunChoice } from "../../../src/prompt/index.ts";
import { helper, helpHeading, lastYear, letter, material, materialText, me, paperPath, paperTitle, rain, runName } from "./samples.ts";

/** 对话里自己的一种内容：某一版成稿。显示时换成产物卡片。 */
export interface PaperEntry { id: string; kind: "paper"; at: number; version: number }
export type TalkEntry = ConversationEntry | PaperEntry;

export interface Paper {
  artifact: Artifact;
  /** 每一版的正文。 */
  texts: Record<string, string>;
  /** 第一版已经写出的部分。 */
  live: string;
  progress?: GenerationProgress;
}

export interface Said { text: string; attachments?: Attachment[]; quote?: Quote; /** 从选区快捷动作来的。 */ action?: string }

export interface Talk {
  id: string;
  title: string;
  at: number;
  state: "idle" | "running" | "asking" | "paused";
  entries: TalkEntry[];
  unread: number;
  /* 还没发出的，各会话留各的。 */
  draft: PromptDraft;
  attachments: PromptAttachment[];
  quotes: PromptQuote[];
  choice: RunChoice;
  queue: (Said & { id: string })[];
  /* 产物，以及正在看哪一版。view 为空是最新一版。 */
  paper?: Paper;
  view?: string;
  /** 源文里有没保存的修改。 */
  dirty?: boolean;
  /** 只用来试草稿和切换，回复固定一句。 */
  brief?: boolean;
  /* 以下只有模拟用得到。 */
  beats: Beat[];
  branch?: (allowed: boolean) => Beat[];
  held: TalkEntry[];
  ran?: string;
}
type Beat = (talk: Talk) => Talk;

export const newTalk = (more: Partial<Talk> = {}): Talk => ({
  id: newId("talk"), title: "", at: Date.now(), state: "idle", entries: [], unread: 0, draft: [], attachments: [], quotes: [],
  choice: { model: "steady", effort: "medium" }, queue: [], beats: [], held: [], ...more,
});

/* ---------- 交给宿主的请求 ---------- */

/** 说一句话。手上还有没做完的，先停下。 */
export function send(talk: Talk, said: Said): Talk {
  const at = Date.now(), id = newId("message"), before = talk.state === "idle" ? talk : pause(talk);
  const next = put({ id, kind: "message", at, message: { id, from: me, ...said } })(before);
  return { ...next, at, state: "running", title: talk.title || said.text.slice(0, 18), held: [], branch: undefined, beats: reply(next, said) };
}

export const enqueue = (talk: Talk, said: Said): Talk => ({ ...talk, queue: [...talk.queue, { ...said, id: newId("queued") }] });

export function answer(talk: Talk, id: string, { choice, effect, note }: PermissionAnswer): Talk {
  const entry = talk.entries.find(one => one.id === id);
  if (talk.state !== "asking" || entry?.kind !== "permission") return talk;
  const allowed = effect === "allow", label = entry.permission.choices?.find(one => one.id === choice)?.label ?? choice;
  const settled = put({ ...entry, permission: { ...entry.permission, state: allowed ? "allowed" : "refused", answer: { label, note } } })(talk);
  return { ...settled, state: "running", branch: undefined, beats: [...talk.branch?.(allowed) ?? [], ...talk.beats] };
}

/** 停在半路。held 记下停之前的样子，继续时放回去。 */
export function pause(talk: Talk): Talk {
  const entries = talk.entries.map(halted);
  return { ...talk, state: "paused", entries, held: talk.entries.filter((entry, n) => entry !== entries[n]), paper: turned(talk.paper, "generating", "stopped") };
}
export function resume(talk: Talk): Talk {
  const entries = talk.entries.map(entry => talk.held.find(({ id }) => id === entry.id) ?? entry);
  return { ...talk, state: talk.branch ? "asking" : "running", entries, held: [], paper: turned(talk.paper, "stopped", "generating") };
}

/** 存成新的一版。助手改完、人直接改、恢复旧版，走的都是这里。 */
export function publish(talk: Talk, text: string, about: Omit<ArtifactVersion, "id" | "at" | "changes">): Talk {
  if (!talk.paper) return talk;
  const { artifact, texts } = talk.paper, id = newId("version"), at = Date.now(), first = !artifact.versions.length;
  const { additions, deletions } = diffText(textOf(talk.paper), text, { path: paperPath });
  const version: ArtifactVersion = { id, at, ...about, ...(first ? {} : { changes: { added: additions, removed: deletions } }) };
  return { ...talk, view: undefined, dirty: false, paper: { live: "", texts: { ...texts, [id]: text }, artifact: { ...artifact, status: "ready", updatedAt: at, versions: [...artifact.versions, version] } } };
}

/** 某一版的正文，不写是最新一版。第一版没写完时是已经写出的部分。 */
export const textOf = ({ artifact, texts, live }: Paper, version = artifact.versions.at(-1)?.id) => version ? texts[version] ?? "" : live;

/* ---------- 宿主送来的事件 ---------- */

/** 放出下一拍。这一轮放完，接着送排在后面的话。 */
export function tick(talk: Talk): Talk {
  if (talk.state !== "running") return talk;
  const [beat, ...beats] = talk.beats, [next, ...queue] = talk.queue;
  if (beat) return beat({ ...talk, beats });
  if (!next) return { ...talk, state: "idle" };
  const { id: _, ...said } = next;
  return send({ ...talk, state: "idle", queue }, said);
}

function reply(talk: Talk, said: Said): Beat[] {
  const startedAt = Date.now(), ran = runName(talk.choice), id = newId("turn");
  const body = talk.brief ? say("这个会话只用来试草稿和切换，回复是固定的一句。想看完整过程，请新建会话。") : talk.paper?.artifact.versions.length ? revise(said) : firstDraft(said);
  return [
    ...(talk.ran && talk.ran !== ran ? [put({ id: newId("step"), kind: "step", title: `改用 ${ran}` })] : []),
    ...body,
    now => ({ ...put({ id, kind: "turn", turn: { id, from: helper, state: "done", startedAt, endedAt: Date.now(), ran: `${ran}（模拟）` } })(now), ran }),
  ];
}

function firstDraft({ attachments = [] }: Said): Beat[] {
  const known = attachments.some(({ name }) => name === material.name);
  return [
    ...think("要写给同楼的邻居。先说哪天、在哪儿，再说怎么换，最后请人帮忙。规则不超过三条，多了没人读。"),
    ...(known ? [later(() => read(material.name, materialText))] : []),
    ...say(known ? "时间、场地和规则记录里都有，够写一页了。" : attachments.length ? "示例不会读取你选的文件，先用自带的时间和场地写一版。" : "你没有附材料，先用示例自带的时间和场地写一版。"),
    ask({
      title: "读取去年的通知", reason: "想沿用去年的称呼，只读这一个文件。", call: { kind: "read", target: lastYear.path },
      choices: [{ id: "once", label: "允许这一次", effect: "allow" }, { id: "refuse", label: "不允许", effect: "refuse" }],
    }, allowed => [
      ...(allowed ? read(lastYear.path, lastYear.text) : []),
      ...say(allowed ? "开头沿用去年的“各位邻居”。" : "好，不看去年的通知，直接从正文写起。"),
      ...write(letter(allowed)),
      ...say("写好了。点开卡片可以看全文，**选中一段**能就地改，也可以切到“源文”自己动手。"),
    ]),
  ];
}

const write = (text: string): Beat[] => {
  const id = newId("paper"), card: PaperEntry = { id, kind: "paper", at: Date.now(), version: 1 };
  return [
    // 上一次没写完的那张卡片不留。
    talk => put(card)({ ...talk, entries: talk.entries.filter(({ kind }) => kind !== "paper") }),
    ...growing(text).map((live): Beat => talk => ({
      ...talk, paper: { artifact: { id, title: paperTitle, kind: "document", format: "Markdown", status: "generating", versions: [] }, texts: {}, live, progress: { label: "正在写正文", value: live.length / text.length, detail: `${live.length} 字` } },
    })),
    talk => publish(talk, text, { by: byHelper, summary: "第一稿" }),
  ];
};

const revise = (said: Said): Beat[] => [
  talk => ({ ...talk, paper: talk.paper && { ...talk.paper, progress: { label: "正在修改" }, artifact: { ...talk.paper.artifact, status: "generating" } } }),
  ...think("先找到要改的地方，只动那里，其余保持原样。"),
  ...Array.from({ length: 12 }, (): Beat => talk => talk),
  later(talk => {
    const before = textOf(talk.paper!), { text, summary, words } = rewrite(before, said);
    if (text === before) return [now => ({ ...now, paper: turned(now.paper, "generating", "ready") }), ...say(words)];
    return [
      now => publish(now, text, { by: byHelper, summary, request: said.text }),
      now => put({ id: newId("paper"), kind: "paper", at: Date.now(), version: now.paper!.artifact.versions.length })(now),
      ...say(words),
    ];
  }),
];

/** 几种能照做的修改。其余的要求只记成备注，不假装听懂了。 */
function rewrite(text: string, { text: wish, quote, action }: Said): { text: string; summary: string; words: string } {
  const part = quote?.text ?? "", at = part ? text.indexOf(part) : -1, single = at >= 0 && at === text.lastIndexOf(part) && !part.includes("\n");
  const swap = (next: string) => text.slice(0, at) + next + text.slice(at + part.length);
  if (action && !single) return { text, summary: "", words: "没有改动。示例只会改同一段里、全文只出现一次的文字，请换一段选，或者多选几个字。" };
  if (action === "short") {
    const next = part.split(/[，；。]/)[0] + (part.endsWith("。") ? "。" : "");
    return { text: swap(next), summary: "缩短选中的内容", words: next === part ? "这一段已经不能再短，没有改动。" : "选中的那段只留了第一层意思，其余没动。" };
  }
  if (action === "bold") return { text: swap(`**${part}**`), summary: "加粗选中的内容", words: "选中的那句已经加粗，其余没动。" };
  if (wish.includes("雨") && !text.includes(rain)) {
    const place = text.indexOf(helpHeading);
    return { text: place < 0 ? `${text.trimEnd()}\n\n${rain}\n` : `${text.slice(0, place)}${rain}\n\n${text.slice(place)}`, summary: "加上下雨时的安排", words: "加了一节“遇到下雨”，改在一楼活动室，时间不变。" };
  }
  const end = at < 0 ? -1 : text.indexOf("\n\n", at + part.length), note = `> 备注：${wish.replace(/\s+/g, " ")}`;
  return {
    text: end < 0 ? `${text.trimEnd()}\n\n${note}\n` : `${text.slice(0, end)}\n\n${note}${text.slice(end)}`, summary: "把要求记成备注",
    words: `模拟的回复听不懂任意要求，所以原样记成了备注，放在${end < 0 ? "文末" : "那一段后面"}。接上真正的模型后，这里会是改好的内容。`,
  };
}

/* ---------- 一拍一拍 ---------- */

const byHelper = { name: helper.name, kind: "agent" } as const;
/** 每拍三个字，每一拍都带着前面的全文。 */
const growing = (text: string, size = 3) => Array.from({ length: Math.ceil(text.length / size) }, (_, n) => text.slice(0, (n + 1) * size));
const turned = (paper: Paper | undefined, from: Artifact["status"], to: Artifact["status"]): Paper | undefined => paper && paper.artifact.status === from ? { ...paper, artifact: { ...paper.artifact, status: to } } : paper;

/** 放进对话。已经有这一条就换掉，没变的条目保持同一个对象。 */
const put = (entry: TalkEntry): Beat => talk => ({
  ...talk, entries: talk.entries.some(({ id }) => id === entry.id) ? talk.entries.map(old => old.id === entry.id ? entry : old) : [...talk.entries, entry],
});
/** 轮到时才写好的几拍。 */
const later = (make: (talk: Talk) => Beat[]): Beat => talk => ({ ...talk, beats: [...make(talk), ...talk.beats] });

function say(text: string): Beat[] {
  const id = newId("message"), at = Date.now();
  const show = (text: string, state: "streaming" | "done") => put({ id, kind: "message", at, message: { id, from: helper, text, state } });
  return [...growing(text).map(part => show(part, "streaming")), show(text, "done")];
}
function think(text: string): Beat[] {
  const id = newId("reasoning"), startedAt = Date.now();
  const show = (rest: Pick<ReasoningData, "text" | "state" | "endedAt">) => put({ id, kind: "reasoning", at: startedAt, reasoning: { id, from: helper, startedAt, ...rest } });
  return [...growing(text).map(part => show({ text: part, state: "running" })), talk => show({ text, state: "done", endedAt: Date.now() })(talk)];
}
function read(target: string, text: string): Beat[] {
  const id = newId("work"), startedAt = Date.now();
  const show = (rest: Pick<ToolCallData, "state" | "endedAt" | "output">) => put({ id, kind: "work", at: startedAt, work: { id, from: helper, calls: [{ id, kind: "read", target, startedAt, ...rest }] } });
  return [...Array.from({ length: 14 }, () => show({ state: "running" })), talk => show({ state: "done", endedAt: Date.now(), output: { type: "text", text } })(talk)];
}
const ask = (permission: Omit<PermissionData, "id" | "from" | "state">, branch: Talk["branch"]): Beat => talk => {
  const id = newId("permission");
  return { ...put({ id, kind: "permission", at: Date.now(), permission: { ...permission, id, from: helper, state: "waiting" } })(talk), state: "asking", branch };
};

function halted(entry: TalkEntry): TalkEntry {
  if (entry.kind === "message" && entry.message.state === "streaming") return { ...entry, message: { ...entry.message, state: "stopped" } };
  if (entry.kind === "reasoning" && entry.reasoning.state === "running") return { ...entry, reasoning: { ...entry.reasoning, state: "stopped" } };
  if (entry.kind === "work" && entry.work.calls.some(({ state }) => state === "running")) return { ...entry, work: { ...entry.work, calls: entry.work.calls.map(call => ({ ...call, state: "stopped" })) } };
  if (entry.kind === "permission" && entry.permission.state === "waiting") return { ...entry, permission: { ...entry.permission, state: "expired" } };
  return entry;
}

/* ---------- 一开始就有的会话 ---------- */

const past = (at: number, from: typeof me, text: string): ConversationEntry => { const id = newId("message"); return { id, kind: "message", at, message: { id, from, text } }; };
export function firstTalks(): Talk[] {
  const hour = 3_600_000, now = Date.now();
  return [
    newTalk(),
    newTalk({
      title: "周六值班表", at: now - 2 * hour, brief: true, draft: ["第二组改到下午，"],
      entries: [past(now - 2 * hour, me, "六个人分三组，每组两小时。"), past(now - 2 * hour, helper, "分好了：\n\n- 第一组 9:00\n- 第二组 11:00\n- 第三组 14:00\n\n要不要给每组留一位熟悉场地的人？")],
    }),
    newTalk({
      title: "给摄影社回信", at: now - 27 * hour, brief: true, choice: { model: "swift", effort: "low" },
      entries: [past(now - 27 * hour, me, "帮我回一句：照片收到了，周一给他们答复。"), past(now - 27 * hour, helper, "照片已收到，谢谢。我们看过之后，周一给你们答复。")],
    }),
  ];
}

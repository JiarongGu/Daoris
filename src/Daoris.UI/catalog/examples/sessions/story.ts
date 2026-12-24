/* 会话怎么往下走。全是由旧到新的纯函数：发话、回话、回答、后台任务走一步。 */
import type { ConversationEntry, ConversationListItem, PermissionAnswer, QuestionAnswer } from "../../../src/conversation/index.ts";
import { me, type Job, type Outcome, type Talk, type World } from "./data.ts";

export const alive = ({ phase }: Job) => phase === "running" || phase === "starting" || phase === "stopping";
const asks = (entry: ConversationEntry) => entry.kind === "question" && entry.question.state === "waiting" || entry.kind === "permission" && entry.permission.state === "waiting";
export const asked = (talk: Talk) => talk.entries.findLast(asks)?.id;

/** 没人在说话时，这段对话处在什么状态。 */
const settled = (talk: Talk): Talk => {
  const waits = talk.entries.findLast(asks);
  if (waits) return { ...talk, state: "needs-you", now: waits.kind === "question" ? waits.question.title : waits.kind === "permission" ? waits.permission.title : undefined, startedAt: undefined };
  const held = talk.jobs.find(job => job.holds && alive(job));
  return held ? { ...talk, state: "running", now: held.title } : { ...talk, state: "done", now: undefined, startedAt: undefined };
};

/** 对方说一句。人不在这里时，记成没看过的。 */
export function tell(talk: Talk, text: string, here: boolean): Talk {
  const id = `${talk.id}-n${talk.entries.length}`, at = Date.now();
  const next = settled({ ...talk, at, entries: [...talk.entries, { id, kind: "message", at, message: { id, from: talk.helper, text } }] });
  return here ? next : { ...next, unread: (talk.unread ?? 0) + 1, unreadFrom: talk.unreadFrom ?? id };
}

export function say(talk: Talk, text: string): Talk {
  const id = `${talk.id}-n${talk.entries.length}`, at = Date.now();
  return { ...talk, at, title: talk.title || text.replace(/\s+/g, " ").slice(0, 16), archived: false, state: "running", now: "在看你刚说的", startedAt: talk.state === "running" ? talk.startedAt : at, unreadFrom: undefined, entries: [...talk.entries, { id, kind: "message", at, message: { id, from: me, text } }] };
}

const plain = "记下了。\n\n这里的回复是写好的。等的时候可以换到别的会话，回来时草稿和看到的地方都还在。";
export function reply(talk: Talk, here: boolean): Talk {
  const [next = plain, ...replies] = talk.replies ?? [];
  return tell({ ...talk, replies }, next, here);
}

export const answered = (talk: Talk, id: string, answer: QuestionAnswer): Talk => ({ ...talk, state: "running", now: "照你选的写", startedAt: Date.now(),
  entries: talk.entries.map(entry => entry.kind === "question" && entry.question.id === id ? { ...entry, question: { ...entry.question, state: "answered", answer: { ...answer, at: Date.now() } } } : entry) });

export const permitted = (talk: Talk, id: string, { choice, effect, note }: PermissionAnswer): Talk => ({ ...talk, state: "running", now: effect === "allow" ? "准备写入" : "收起来", startedAt: Date.now(),
  entries: talk.entries.map(entry => entry.kind === "permission" && entry.permission.id === id ? { ...entry, permission: { ...entry.permission, state: effect === "allow" ? "allowed" : "refused", answer: { label: entry.permission.choices?.find(one => one.id === choice)?.label ?? (effect === "allow" ? "允许" : "不允许"), by: me.name, at: Date.now(), note } } } : entry) });

/** 选完以后的下文：说一句，改的文件和定下的事一起记进详情。 */
export function followed(talk: Talk, { text, change, decided, job }: Outcome, here: boolean): Talk {
  const next = tell(talk, text, here), entry = next.entries.at(-1)!.id;
  const ready = { ...next, changes: change ? { ...next.changes, files: [...next.changes?.files ?? [], { ...change, entry }] } : next.changes, decided: decided ? [...next.decided ?? [], { text: decided, entry }] : next.decided };
  if (!job) return ready;
  const write: Job = { id: job, kind: "command", title: "写入样机", phase: "running", startedAt: Date.now(), progress: { done: 0, total: 8 }, holds: true, log: ["connect /dev/ttyUSB0", "erase 1.2 MB"], feed: ["write 160 KB  ok", "verify  ok"], closing: "写完了，样机已经重启，时间也对过了。下一次高潮是 18:42，晚上在码头可以直接对着看。" };
  return settled({ ...ready, startedAt: Date.now(), jobs: [...ready.jobs, write] });
}

/** 人叫停：这一轮和它等着的任务一起停。还有话要问的，回到等你。 */
export function halted(talk: Talk): Talk {
  const next = { ...talk, jobs: talk.jobs.map((job): Job => job.holds && alive(job) ? { ...job, phase: "stopped", endedAt: Date.now(), now: "你停下的" } : job) };
  return asked(talk) ? settled(next) : { ...next, state: "stopped", now: undefined, startedAt: undefined };
}

/** 后台的事走一小步。 */
export function beat(world: World, current: string): World {
  const moves = (job: Job) => job.phase === "running" && !!job.feed?.length;
  if (!world.talks.some(({ jobs }) => jobs.some(moves))) return world;
  return { ...world, talks: world.talks.map(talk => {
    if (!talk.jobs.some(moves)) return talk;
    const over: Job[] = [];
    const jobs = talk.jobs.map((job): Job => {
      if (!moves(job)) return job;
      const [line = "", ...rest] = job.feed!, done = job.progress && job.progress.done + 1, log = [...job.log, done ? `${done}/${job.progress!.total}  ${line}` : line].slice(-80);
      const next: Job = { ...job, log, feed: [...rest, line], progress: job.progress && { ...job.progress, done: done! } };
      if (!done || done < job.progress!.total) return next;
      const ended: Job = { ...next, phase: "done", endedAt: Date.now(), now: "做完了" };
      over.push(ended);
      return ended;
    });
    return over.reduce((talk, job) => {
      const checks = talk.changes?.checks?.map(check => check.id === job.id ? { ...check, state: "done" as const, detail: "都在 5 分钟以内" } : check), next = { ...talk, changes: talk.changes && { ...talk.changes, checks } };
      return job.closing ? tell(next, job.closing, talk.id === current) : settled(next);
    }, { ...talk, jobs });
  }) };
}

export function withJob(talk: Talk, id: string, change: Partial<Job>): Talk {
  const jobs = talk.jobs.map(job => job.id === id ? { ...job, ...change } : job), job = jobs.find(one => one.id === id), next = { ...talk, jobs };
  if (!job || !job.holds && talk.state !== "failed") return next;
  return job.phase === "stopped" ? { ...next, state: "stopped", now: undefined, startedAt: undefined } : job.phase === "running" ? { ...next, state: "running", now: job.title, startedAt: Date.now() } : next;
}

/** 列表里的一行。草稿只在别处标出来，眼前的这一段自己看得见。 */
export function row(talk: Talk, draft: string | undefined): ConversationListItem {
  const { id, title, at, state, now, unread, pinned, archived, project, section, rank, participants, entries, jobs } = talk, last = entries.findLast(entry => entry.kind === "message"), behind = state === "running" ? 0 : jobs.filter(alive).length;
  return { id, title, at, state, now, unread, pinned, archived, project, section, rank, participants, preview: last?.kind === "message" ? last.message.text : undefined, draft: !!draft, draftText: draft, background: behind || undefined };
}

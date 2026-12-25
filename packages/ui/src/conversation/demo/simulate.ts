// 照着写好的稿子演一轮：想、动手、说。只用来让示例动起来，换成真实的运行只需要换掉这里。
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import type { ActivityData, ConversationEntry, MessageData, Participant, PermissionAnswer, PlanItem, QuestionAnswer, Quote, ToolCallData } from "../types";
import { failedCall, lead, me, past, story, writer } from "./data";

let count = 0;
const fresh = (kind: string) => `${kind}-${++count}`;

interface Script { thought: string; calls: Partial<ToolCallData>[]; answer: string; now: string }

const scripts: { match: RegExp; script: Script }[] = [
  { match: /雨|天气/, script: { now: "正在看天气", thought: "下雨影响的只有门口排队。摊位本身都在室内，所以要看的是入口。", calls: [{ kind: "web", target: "19 日南湾天气" }, { kind: "read", target: "去年复盘.md" }],
    answer: "下雨也照常，六个摊位都在室内。要多准备两样：\n\n- 门口铺两块防滑垫，进门后右手边放伞架。\n- 豆花摊往里挪一米，排队的人就都能站在屋檐下。\n\n两样加起来大约 **90 元**，可以从省下的雨棚钱里出。" } },
  { match: /预算|钱|花费|多少/, script: { now: "正在核对预算", thought: "先把合计重新加一遍，再和去年的实际花费比。", calls: [{ kind: "read", target: "预算.csv" }, { kind: "command", target: "node 合计.mjs 预算.csv", output: { type: "terminal", text: "场地费 1200\n电磁炉 260\n延长线和地贴 180\n饮用水和热饮 240\n印通知 60\n\u001b[1m合计 1940\u001b[0m\n" } }],
    answer: "合计 **1,940 元**，另付押金 800 元，清场后退回。\n\n```csv\n项目,金额\n场地费,1200\n电磁炉一台,260\n延长线和地贴,180\n饮用水和热饮,240\n印通知,60\n```\n\n去年实际花了 3,460 元，多出来的主要是临时租雨棚。" } },
  { match: /./s, script: { now: "正在翻材料", thought: "先弄清楚这句话要改的是安排还是通知，再动手。\n\n安排已经定了，改动应该只落在通知上，不要顺手改别的。", calls: [{ kind: "read", target: "通知.md" }, { kind: "search", target: "进场" }, { kind: "edit", target: "通知.md", delta: { added: 2, removed: 1 }, output: { type: "diff", path: "通知.md", before: "进场：早上 8:00 开始。\n撤场：17:00 收摊。", after: "进场：早上 8:30 开始，请在 9:45 前摆好。\n门口只能临时停车 10 分钟。\n撤场：17:00 收摊。" } }],
    answer: "记下了，已经改进通知里，其他地方没有动。\n\n1. 进场时间写在第一行。\n2. 停车的提醒跟在后面。\n\n这是示例里写好的回答，所以不会真的回应你写的内容。试试问问`预算`或者`下雨怎么办`，会得到另外两份。" } },
];

const wait = (ms: number, signal: AbortSignal) => new Promise<void>((resolve, reject) => {
  if (signal.aborted) return reject(signal.reason);
  const stop = () => { clearTimeout(timer); reject(signal.reason); }, timer = setTimeout(() => { signal.removeEventListener("abort", stop); resolve(); }, ms);
  signal.addEventListener("abort", stop, { once: true });
});

/** 按三五个字一段吐出来，和真的流一样有快有慢。 */
async function stream(text: string, put: (text: string) => void, signal: AbortSignal, pace = 26) {
  const letters = [...text];
  for (let n = 0; n < letters.length;) {
    n += 2 + (n * 7) % 5;
    put(letters.slice(0, n).join(""));
    await wait(pace + (n * 13) % 40, signal);
  }
}

export type EarlierState = "more" | "loading" | "failed" | "none";

export function useStory() {
  const [entries, setEntries] = useState<ConversationEntry[]>(story), [activity, setActivity] = useState<ActivityData>(), [earlier, setEarlier] = useState<EarlierState>("more"), running = useRef<AbortController>(undefined), tried = useRef(false), versions = useRef(new Map<string, string[]>());
  useEffect(() => () => running.current?.abort(), []);
  const add = useCallback((entry: ConversationEntry) => setEntries(all => [...all, entry]), []);
  const patch = useCallback((id: string, change: (entry: ConversationEntry) => ConversationEntry) => setEntries(all => all.map(entry => entry.id === id ? change(entry) : entry)), []);
  const tell = useCallback((id: string, change: Partial<MessageData>) => patch(id, entry => entry.kind === "message" ? { ...entry, message: { ...entry.message, ...change } } : entry), [patch]);

  /** 演一轮。`into` 有值时把回答写回原来那一条，作为新的一版。 */
  const play = useCallback(async (asked: string, who: Participant = lead, into?: string, script = scripts.find(({ match }) => match.test(asked))!.script) => {
    running.current?.abort();
    const control = new AbortController(), { signal } = control, started = Date.now(), think = fresh("think"), work = fresh("work"), say = into ?? fresh("say");
    running.current = control;
    const plan: PlanItem[] = [{ id: "1", title: "弄清楚要什么", state: "running" }, { id: "2", title: "翻材料，动手改", state: "queued" }, { id: "3", title: "说清楚改了什么", state: "queued" }];
    const show = (now: string, step: number) => setActivity({ id: think, who, state: "running", now, startedAt: started, plan: plan.map((item, n) => ({ ...item, state: n < step ? "done" : n === step ? "running" : "queued" })) });
    let calls: ToolCallData[] = [], spoken = "";
    try {
      show("正在想怎么做", 0);
      await wait(350, signal);
      if (!into) add({ id: think, kind: "reasoning", at: Date.now(), reasoning: { id: think, from: who, state: "running", text: "", startedAt: Date.now() } });
      await stream(script.thought, text => patch(think, entry => entry.kind === "reasoning" ? { ...entry, reasoning: { ...entry.reasoning, text } } : entry), signal, 34);
      patch(think, entry => entry.kind === "reasoning" ? { ...entry, reasoning: { ...entry.reasoning, state: "done", endedAt: Date.now() } } : entry);
      if (!into) add({ id: work, kind: "work", at: Date.now(), work: { id: work, from: who, calls: [] } });
      const put = (next: ToolCallData[]) => { calls = next; patch(work, entry => entry.kind === "work" ? { ...entry, work: { ...entry.work, calls: next } } : entry); };
      for (const given of into ? [] : script.calls) {
        const call: ToolCallData = { id: fresh("call"), kind: "tool", ...given, output: undefined, delta: undefined, state: "running", startedAt: Date.now() };
        show(script.now, 1);
        put([...calls, call]);
        await wait(given.kind === "command" ? 2100 : 1100, signal);
        put(calls.map(one => one.id === call.id ? { ...call, output: given.output, delta: given.delta, state: "done", endedAt: Date.now() } : one));
      }
      show("正在写回答", 2);
      if (into) tell(say, { text: "", state: "streaming" }); else add({ id: say, kind: "message", at: Date.now(), message: { id: say, from: who, text: "", state: "streaming" } });
      await stream(script.answer, text => { spoken = text; tell(say, { text }); }, signal);
      tell(say, { state: "done" });
      if (!into) { const id = fresh("turn"); add({ id, kind: "turn", at: Date.now(), turn: { id, from: who, state: "done", startedAt: started, endedAt: Date.now(), ran: `${who.maker} ${who.model}`, changes: calls.filter(call => call.delta).map(call => ({ path: call.target!, ...call.delta! })) } }); }
      setActivity(undefined);
      return true;
    } catch {
      // 停在哪一步，就把哪一步写成停下。没来得及说的话不留一条空的。
      const now = Date.now();
      setEntries(all => all.flatMap((entry): ConversationEntry[] => {
        if (entry.id === think && entry.kind === "reasoning" && entry.reasoning.state === "running") return entry.reasoning.text ? [{ ...entry, reasoning: { ...entry.reasoning, state: "stopped", endedAt: now } }] : [];
        if (entry.id === work && entry.kind === "work") return [{ ...entry, work: { ...entry.work, calls: entry.work.calls.map(call => call.state === "running" ? { ...call, state: "stopped", endedAt: now } : call) } }];
        if (entry.id === say && entry.kind === "message" && entry.message.state === "streaming") return spoken ? [{ ...entry, message: { ...entry.message, state: "stopped" } }] : [];
        return [entry];
      }));
      if (running.current === control) setActivity(undefined);
      return false;
    }
  }, [add, patch, tell]);

  const send = useCallback((text: string, quote?: Quote) => {
    const id = fresh("mine");
    add({ id, kind: "message", at: Date.now(), message: { id, from: me, text, quote, state: "sending" } });
    // 写「断网」两个字，就能看见没有送达的样子。
    setTimeout(() => {
      if (/断网/.test(text)) return tell(id, { state: "failed", problem: "网络断开了，你写的还在" });
      tell(id, { state: "done" });
      void play(text);
    }, 500);
  }, [add, tell, play]);

  const stop = useCallback(async () => {
    setActivity(now => now && { ...now, state: "stopping" });
    await new Promise(resolve => setTimeout(resolve, 450));
    running.current?.abort();
  }, []);

  const acts = useMemo(() => ({
    retry: async (id: string, text: string, person: boolean) => {
      if (person) { tell(id, { state: "sending", problem: undefined }); await new Promise(resolve => setTimeout(resolve, 700)); tell(id, { state: "done" }); void play(text.replace("断网", "")); return; }
      const kept = versions.current.get(id) ?? [text];
      versions.current.set(id, [...kept, scripts[0]!.script.answer]);
      if (await play("雨", lead, id)) tell(id, { version: { current: kept.length + 1, count: kept.length + 1 } }); else versions.current.set(id, kept);
    },
    version: (id: string, n: number) => { const text = versions.current.get(id)?.[n - 1]; tell(id, { ...text !== undefined && { text }, version: { current: n, count: versions.current.get(id)?.length ?? 2 } }); },
    edit: async (id: string, text: string) => {
      await new Promise(resolve => setTimeout(resolve, 600));
      if (/断网/.test(text)) throw new Error("没有保存成，网络断开了");
      setEntries(all => { const at = all.findIndex(entry => entry.id === id); return all.slice(0, at + 1).map(entry => entry.id === id && entry.kind === "message" ? { ...entry, message: { ...entry.message, text, edited: true, state: "done" } } : entry); });
      void play(text);
    },
    answer: async (id: string, answer: QuestionAnswer) => {
      await new Promise(resolve => setTimeout(resolve, 600));
      patch(id, entry => entry.kind === "question" ? { ...entry, question: { ...entry.question, state: "answered", answer: { ...answer, at: Date.now() } } } : entry);
      void play("", lead, undefined, { now: "正在按你定的改", thought: "定了。把摊位安排和预算都跟着改掉，再把通知交给晚樱发。", calls: [{ kind: "edit", target: "摊位安排.md", delta: { added: 1, removed: 1 } }, { kind: "edit", target: "预算.csv", delta: { added: 1, removed: 0 } }],
        answer: answer.delegated ? "那我按建议的来：留在室内，改用电磁炉。260 元算进预算，两路电都还在上限以内。" : "好，按你说的办。摊位安排和预算都改好了，接下来让晚樱发通知。" }).then(done => { if (done) add({ id: "p1", kind: "permission", at: Date.now(), permission: { id: "p1", from: writer, title: "把通知发给六位摊主", reason: "通知已经复核过，摊主需要在今天之内知道进场时间。", state: "waiting", deadline: Date.now() + 9 * 60_000, call: { kind: "tool", name: "群发消息", target: "南湾冬集摊主群", input: { 收件人: "六位摊主", 标题: "南湾冬集进场通知", 附件: "通知.pdf" } } } }); });
    },
    permit: async (id: string, { effect, choice, note }: PermissionAnswer) => {
      await new Promise(resolve => setTimeout(resolve, 600));
      patch(id, entry => entry.kind === "permission" ? { ...entry, permission: { ...entry.permission, state: effect === "allow" ? "allowed" : "refused", answer: { label: choice === "once" ? "允许这一次" : choice === "session" ? "这次对话里都允许" : "不允许", note, at: Date.now() } } } : entry);
      void play("", writer, undefined, effect === "allow" ? { now: "正在发通知", thought: "可以发了。先发文字，再补附件。", calls: [{ kind: "tool", name: "群发消息", target: "南湾冬集摊主群" }], answer: "六位都发到了，林阿姨和小满已经回复收到。明天中午我再看一遍谁还没回。" }
        : { now: "正在收回", thought: "不发。把准备好的内容留着。", calls: [], answer: note ? `明白，先不发。你说的「${note}」我记在通知旁边了，改好再来问你。` : "明白，先不发。通知留在原处，什么时候要发跟我说一声。" });
    },
    loadEarlier: async () => {
      setEarlier("loading");
      await new Promise(resolve => setTimeout(resolve, 900));
      if (!tried.current) { tried.current = true; setEarlier("failed"); return; }
      setEntries(all => [...past, ...all]);
      setEarlier("none");
    },
    finding: async (review: string, finding: string, act: string, note?: string) => {
      if (act === "show") return;
      await new Promise(resolve => setTimeout(resolve, 500));
      const set = (state: "fixing" | "fixed" | "dismissed" | "open", reply?: string) => patch(review, entry => entry.kind !== "review" ? entry : { ...entry, review: (findings => ({ ...entry.review, findings, state: findings.some(({ state }) => state === "open" || state === "fixing") ? "changes" as const : "passed" as const, summary: findings.some(({ state }) => state === "open" || state === "fixing") ? entry.review.summary : "意见都处理完了，可以发出去。" }))(entry.review.findings.map(one => one.id === finding ? { ...one, state, reply } : one)) });
      if (act === "dismiss") return set("dismissed", note);
      if (act === "reopen") return set("open");
      set("fixing");
      setTimeout(() => set("fixed", "已经改好，重新核对过一遍。"), 2600);
    },
    trouble: () => add({ id: fresh("bad"), kind: "work", at: Date.now(), work: { id: fresh("bad"), from: writer, calls: [{ ...failedCall, id: fresh("call") }] } }),
  }), [tell, play, patch, add]);
  useEffect(() => { versions.current.set("m4", ["可以留到 2.6 米，再宽就要少放一个摊位。", story.find(entry => entry.id === "m4" && entry.kind === "message")?.kind === "message" ? (story.find(entry => entry.id === "m4") as Extract<ConversationEntry, { kind: "message" }>).message.text : ""]); }, []);
  return { entries, setEntries, activity, earlier, send, stop, add, ...acts };
}

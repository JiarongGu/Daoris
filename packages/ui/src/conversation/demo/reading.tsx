// 长问答：提问停在顶上，过程收成一行，跳走能回来，字写进来时眼前不动。
import { useCallback, useEffect, useRef, useState, type KeyboardEvent } from "react";
import { Button, IconButton } from "../../foundation/button.tsx";
import { ActivityBar, Conversation, ConversationFind, ConversationFlow, ConversationHeader, ConversationOutline, QuotedPassage, useConversationFind, type ActivityData, type ConversationEntry, type ConversationFlowHandle, type ConversationFlowProps, type MessageData, type Quote, type ToolCallData } from "../index";
import { composing } from "../core/hooks";
import { lead, me } from "./data";
import { givenTalk } from "./given-data";
import { lateTalk } from "./late-data";
import { reading, script } from "./reading-data";

let count = 0;
const fresh = (kind: string) => `reading-${kind}-${++count}`;
const pause = (ms: number, signal?: AbortSignal) => new Promise<void>((resolve, reject) => {
  const timer = setTimeout(resolve, ms);
  signal?.addEventListener("abort", () => { clearTimeout(timer); reject(signal.reason); }, { once: true });
});

/** 发一句，演一轮：想、查、说一句、动手、写长回答，最后问一件要人点头的事。 */
function useTurn(start: ConversationEntry[]) {
  const [entries, setEntries] = useState<ConversationEntry[]>(start), [activity, setActivity] = useState<ActivityData>(), run = useRef<AbortController>(undefined);
  useEffect(() => () => run.current?.abort(), []);
  const add = (entry: ConversationEntry) => setEntries(all => [...all, entry]);
  const patch = (id: string, change: (entry: ConversationEntry) => ConversationEntry) => setEntries(all => all.map(entry => entry.id === id ? change(entry) : entry));
  const tell = (id: string, change: Partial<MessageData>) => patch(id, entry => entry.kind === "message" ? { ...entry, message: { ...entry.message, ...change } } : entry);

  const play = async () => {
    run.current?.abort();
    const control = new AbortController(), { signal } = control, from = Date.now(), at = { think: fresh("think"), say: "" };
    run.current = control;
    const show = (now: string) => setActivity({ id: at.think, who: lead, state: "running", now, startedAt: from });
    const write = async (text: string, put: (text: string) => void, pace: number) => {
      const letters = [...text];
      for (let n = 0; n < letters.length;) { n += 3 + n % 4; put(letters.slice(0, n).join("")); await pause(pace, signal); }
    };
    const work = async (given: Partial<ToolCallData>[]) => {
      const id = fresh("work");
      let calls: ToolCallData[] = [];
      const put = (next: ToolCallData[]) => { calls = next; patch(id, entry => entry.kind === "work" ? { ...entry, work: { ...entry.work, calls: next } } : entry); };
      add({ id, kind: "work", at: Date.now(), work: { id, from: lead, calls } });
      for (const { delta, ...one } of given) {
        const call: ToolCallData = { id: fresh("call"), kind: "tool", ...one, state: "running", startedAt: Date.now() };
        put([...calls, call]);
        await pause(620, signal);
        put(calls.map(old => old.id === call.id ? { ...call, delta, state: "done", endedAt: Date.now() } : old));
      }
    };
    const speak = async (text: string, pace: number) => {
      at.say = fresh("say");
      const id = at.say;
      add({ id, kind: "message", at: Date.now(), message: { id, from: lead, text: "", state: "streaming" } });
      await write(text, text => tell(id, { text }), pace);
      tell(id, { state: "done" });
      at.say = "";
    };
    try {
      show("正在想怎么安排");
      add({ id: at.think, kind: "reasoning", at: from, reasoning: { id: at.think, from: lead, state: "running", text: "", startedAt: from } });
      await write(script.thought, text => patch(at.think, entry => entry.kind === "reasoning" ? { ...entry, reasoning: { ...entry.reasoning, text } } : entry), 40);
      patch(at.think, entry => entry.kind === "reasoning" ? { ...entry, reasoning: { ...entry.reasoning, state: "done", endedAt: Date.now() } } : entry);
      show("正在把定下的事找齐");
      await work(script.first);
      await speak(script.aside, 40);
      await work(script.second);
      show("正在写当天的流程");
      await speak(script.answer, 36);
      const turn = fresh("turn"), ask = fresh("ask");
      add({ id: turn, kind: "turn", at: Date.now(), turn: { id: turn, from: lead, state: "done", startedAt: from, endedAt: Date.now(), ran: "Orchard Spring", changes: [{ path: "当天流程.md", added: 32, removed: 0 }] } });
      add({ id: ask, kind: "permission", at: Date.now(), permission: { id: ask, from: lead, title: "把当天流程发到读书会的群里", reason: "何川和叶舟要提前到，今天说比较合适。", state: "waiting", call: { kind: "tool", name: "群消息", target: "周六读书会", input: { 附上: "当天流程.md" } } } });
    } catch {
      const now = Date.now();
      setEntries(all => all.map((entry): ConversationEntry => entry.kind === "reasoning" && entry.reasoning.state === "running" ? { ...entry, reasoning: { ...entry.reasoning, state: "stopped", endedAt: now } }
        : entry.kind === "work" && entry.work.calls.some(({ state }) => state === "running") ? { ...entry, work: { ...entry.work, calls: entry.work.calls.map(call => call.state === "running" ? { ...call, state: "stopped", endedAt: now } : call) } }
          : entry.id === at.say && entry.kind === "message" ? { ...entry, message: { ...entry.message, state: "stopped" } } : entry));
    }
    if (run.current === control) setActivity(undefined);
  };
  const send = (text: string, quote?: Quote) => { const id = fresh("mine"); add({ id, kind: "message", at: Date.now(), message: { id, from: me, text, quote } }); void play(); };
  const permit: ConversationFlowProps["onPermission"] = async (id, { effect, note }) => {
    await pause(400);
    patch(id, entry => entry.kind === "permission" ? { ...entry, permission: { ...entry.permission, state: effect === "allow" ? "allowed" : "refused", answer: { label: effect === "allow" ? "允许这一次" : "不允许", note } } } : entry);
  };
  /** 前面再接上一长段，看长对话里查找和跳转还稳不稳。 */
  const lengthen = () => setEntries(all => [...Array.from({ length: 1000 }, (_, n): ConversationEntry => { const id = fresh("long"), mine = n % 2 === 0; return { id, kind: "message", at: Date.now() - (2000 - n) * 60_000 - 30 * 86_400_000, message: { id, from: mine ? me : lead, text: mine ? `第 ${n / 2 + 1} 本书大家读完了吗？` : `读完的有 ${n % 11 + 2} 位。\n\n下次聊它的后半本，座位照旧，签到还是何川。` } }; }), ...all]);
  return { entries, activity, send, permit, lengthen, stop: () => run.current?.abort() };
}

const widths = [["wide", "宽"], ["middle", "中"], ["narrow", "窄"]] as const;

const talks = {
  asked: { name: "你来问", start: reading, title: "周六读书会的座位和流程", detail: "长提问、长回答、多步过程" },
  given: { name: "别处交来", start: givenTalk, title: "南湾冬集的进场安排", detail: "任务说明、另一处对话来的话、中途换人" },
  late: { name: "回信晚到", start: lateTalk, title: "南湾冬集的进场和海报", detail: "问了别的以后，前面派出去的才有回音" },
};

export function ReadingPage({ onSay }: { onSay: (words: string) => void }) {
  const [talk, setTalk] = useState<keyof typeof talks>("asked");
  return <Reading key={talk} talk={talk} onTalk={setTalk} onSay={onSay} />;
}

function Reading({ talk, onTalk, onSay }: { talk: keyof typeof talks; onTalk: (talk: keyof typeof talks) => void; onSay: (words: string) => void }) {
  const { start, title, detail } = talks[talk], { entries, activity, send, permit, lengthen, stop } = useTurn(start), flow = useRef<ConversationFlowHandle>(null), field = useRef<HTMLTextAreaElement>(null), [text, setText] = useState("把当天的流程写出来，谁几点做什么。"), [quote, setQuote] = useState<Quote>(), finding = useConversationFind(flow);
  const [width, setWidth] = useState<(typeof widths)[number][0]>("wide"), [open, setOpen] = useState(false), [foot, setFoot] = useState(false);
  const give = () => { if (!text.trim() || activity) return; send(text.trim(), quote); setText(""); setQuote(undefined); };
  const keyed = (event: KeyboardEvent) => { if (event.key === "Enter" && !event.shiftKey && !composing(event)) { event.preventDefault(); if (!event.repeat) give(); } };
  const cite = useCallback((one: Quote) => { setQuote(one); field.current?.focus(); }, []);
  const branch = useCallback(() => onSay("从这里另开一个对话"), [onSay]), again = useCallback(() => onSay("重新回答这一问"), [onSay]);
  return <div className="du-conversation-demo-reading" data-width={width} onKeyDown={finding.onKeyDown}>
    <div className="du-conversation-demo-settings"><div role="group" aria-label="话从哪里来">{(Object.keys(talks) as (keyof typeof talks)[]).map(id => <Button key={id} size="xs" variant={talk === id ? "soft" : "ghost"} aria-pressed={talk === id} onClick={() => onTalk(id)}>{talks[id].name}</Button>)}</div>
      <div role="group" aria-label="宽窄">{widths.map(([id, name]) => <Button key={id} size="xs" variant={width === id ? "soft" : "ghost"} aria-pressed={width === id} onClick={() => setWidth(id)}>{name}</Button>)}</div>
      <label><input type="checkbox" checked={open} onChange={event => setOpen(event.target.checked)} />过程总是摊开</label><label><input type="checkbox" checked={foot} onChange={event => setFoot(event.target.checked)} />跟着最末一行</label>
      {talk === "asked" && <><Button size="xs" variant="ghost" onClick={() => flow.current?.toEntry("a1")}>跳到座位那一答</Button><Button size="xs" variant="ghost" onClick={() => flow.current?.toEntry("w2")}>跳进收起的过程</Button></>}<Button size="xs" variant="ghost" onClick={lengthen}>前面接上一千条</Button></div>
    <div className="du-conversation-demo-stage"><Conversation header={<ConversationHeader title={title} detail={detail} state={activity ? "running" : undefined}><IconButton size="sm" icon="search" label="在对话里找" shortcut="Ctrl+F" pressed={finding.open} onClick={() => { if (finding.open) finding.hide(); else finding.show(); }} /></ConversationHeader>}
      dock={<>{activity && <ActivityBar activity={activity} onStop={stop} onShow={() => { const now = entries.at(-1); if (now) flow.current?.toEntry(now.id); }} />}
        <div className="du-conversation-demo-reply">{quote && <div><QuotedPassage quote={quote} onOpen={quote.message ? () => flow.current?.toEntry(quote.message!) : undefined} /><IconButton size="sm" icon="close" label="不引用了" onClick={() => setQuote(undefined)} /></div>}
          <textarea ref={field} rows={1} value={text} aria-label="写消息" placeholder="接着问，发出去会演一轮" onChange={event => setText(event.target.value)} onKeyDown={keyed} />
          <Button size="sm" variant="solid" disabled={!text.trim()} disabledReason={activity ? "这一轮结束后再发" : undefined} onClick={give}>发送</Button></div></>}>
      <ConversationFlow ref={flow} entries={entries} trails={open ? "open" : "folded"} sentTo={foot ? "foot" : "top"} onQuote={cite} onBranch={branch} onRetry={again} onPermission={permit}
        onOpenTarget={target => onSay(`打开 ${target}`)} onOpenChange={path => onSay(`查看 ${path} 的改动`)} onOpenAttachment={({ name }) => onSay(`打开 ${name}`)} onLink={href => onSay(`链接指向 ${href}`)}>
        {finding.open && <ConversationFind {...finding.bar} entries={entries} />}<ConversationOutline flow={flow} entries={entries} />
      </ConversationFlow></Conversation></div>
  </div>;
}

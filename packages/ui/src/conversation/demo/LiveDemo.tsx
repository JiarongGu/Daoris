// 完整的一页：左边是会话列表，中间是会动的对话，旁边可以打开成员或者交接。
import { useEffect, useRef, useState, type KeyboardEvent } from "react";
import { Button, IconButton } from "../../foundation/Button.tsx";
import { ActivityBar, Conversation, ConversationEmpty, ConversationFind, ConversationFlow, ConversationHeader, ConversationList, ConversationOutline, HandoffTrail, PresenceLine, QuotedPassage, TeamPanel, useConversationFind, type ConversationFlowHandle, type ConversationSummary, type Quote } from "../index";
import { composing } from "../core/hooks";
import { SwitchForm } from "../../operations/index.ts";
import { ago, carry, conversations, critic, handoffItems, lead, money, site, targets, team, unread, writer } from "./data";
import { useStory } from "./simulate";

/** 示例自用的一行输入。正式的编写框在 prompt 目录里。 */
function Reply({ quote, onDrop, onSend, busy }: { quote?: Quote; onDrop: () => void; onSend: (text: string) => void; busy: boolean }) {
  const [text, setText] = useState(""), field = useRef<HTMLTextAreaElement>(null);
  useEffect(() => { if (quote) field.current?.focus(); }, [quote]);
  const send = () => { if (text.trim() && !busy) { onSend(text.trim()); setText(""); } };
  const keyed = (event: KeyboardEvent) => { if (event.key === "Enter" && !event.shiftKey && !composing(event)) { event.preventDefault(); if (!event.repeat) send(); } if (event.key === "Escape" && quote) { event.preventDefault(); onDrop(); } };
  return <div className="du-conversation-demo-reply">
    {quote && <div><QuotedPassage quote={quote} /><IconButton size="sm" icon="close" label="不引用了" onClick={onDrop} /></div>}
    <textarea ref={field} rows={1} value={text} aria-label="写消息" placeholder="接着说，试试「预算」「下雨怎么办」或者「断网」" onChange={event => setText(event.target.value)} onKeyDown={keyed} />
    <Button size="sm" variant="solid" disabled={!text.trim() || busy} onClick={send} disabledReason={busy ? "这一轮结束后再发" : undefined}>发送</Button>
  </div>;
}

const pause = (ms: number) => new Promise(resolve => setTimeout(resolve, ms));

export function LiveDemo({ onSay }: { onSay: (words: string) => void }) {
  const story = useStory(), flow = useRef<ConversationFlowHandle>(null), [list, setList] = useState(conversations), [current, setCurrent] = useState("market"), [quote, setQuote] = useState<Quote>(), finding = useConversationFind(flow), [side, setSide] = useState<"team" | "handoff">(), [words, setWords] = useState(false), [listed, setListed] = useState(true);
  const item = list.find(({ id }) => id === current), change = (id: string, next: Partial<ConversationSummary>) => setList(all => all.map(one => one.id === id ? { ...one, ...next } : one)), here = current === "market";
  const messageOf = (id: string) => { const found = story.entries.find(entry => entry.id === id); return found?.kind === "message" ? found.message : undefined; };
  const create = () => { const id = `new-${Date.now()}`; setList(all => [{ id, title: "", at: Date.now() }, ...all]); setCurrent(id); };
  const people = [lead, site, money, critic, writer].map(who => ({ who, state: team.find(({ id }) => id === who.id)!.state }));

  return <div className="du-conversation-demo-live" data-listed={listed || undefined} onKeyDown={here ? finding.onKeyDown : undefined}>
    {listed && <div className="du-conversation-demo-side"><ConversationList items={list} current={current} onCreate={create} onOpen={(id, { aside }) => { setCurrent(id); change(id, { unread: 0 }); onSay(aside ? "在旁边打开" : `打开「${list.find(one => one.id === id)?.title || "新对话"}」`); }}
      onRename={async (id, title) => { await pause(300); if (/失败/.test(title)) throw new Error("名字没存成，再试一次"); change(id, { title }); }} onPin={(id, pinned) => change(id, { pinned })}
      onArchive={async (ids, archived) => { await pause(250); setList(all => all.map(one => ids.includes(one.id) ? { ...one, archived, pinned: false } : one)); }} onDelete={async ids => { await pause(500); setList(all => all.filter(({ id }) => !ids.includes(id))); if (ids.includes(current)) setCurrent("market"); }} /></div>}
    <Conversation header={<ConversationHeader title={item?.title ?? "南湾冬集的摊位和通知"} description={item?.project ?? "没有归到项目"} state={here ? story.activity ? "running" : item?.state : undefined} onRename={async title => { await pause(300); change(current, { title }); }} onBack={listed ? undefined : () => setListed(true)}
        menu={[{ id: "words", label: "只看说过的话", icon: "chat", checked: words, onSelect: () => setWords(!words) }, { id: "list", label: listed ? "收起会话列表" : "展开会话列表", icon: "lines", onSelect: () => setListed(!listed) }, { type: "separator" }, { id: "trouble", label: "演示一次失败", icon: "warning", onSelect: story.trouble }]}>
        <PresenceLine people={people} onOpen={() => setSide(side === "team" ? undefined : "team")} /><IconButton size="sm" icon="search" label="在对话里找" shortcut="Ctrl+F" pressed={finding.open} disabled={!here} onClick={() => { if (finding.open) finding.hide(); else finding.show(); }} /><IconButton size="sm" icon="swap" label="交给别人" pressed={side === "handoff"} onClick={() => setSide(side === "handoff" ? undefined : "handoff")} /></ConversationHeader>}
      dock={<>{story.activity && here && <ActivityBar activity={story.activity} onStop={story.stop} />}<Reply quote={quote} busy={!!story.activity} onDrop={() => setQuote(undefined)} onSend={text => { if (!here) setCurrent("market"); story.send(text, quote); setQuote(undefined); }} /></>}
      asideLabel={side === "handoff" ? "交给别人" : "谁在做"} asideOpen={!!side} onAsideClose={() => setSide(undefined)}
      aside={side === "handoff" ? <SwitchForm from={lead} targets={targets} items={carry} onCancel={() => setSide(undefined)} onSwitch={async request => {
        await pause(700);
        const to = targets.find(({ who }) => who.id === request.to)!.who, id = `handoff-${Date.now()}`;
        story.add({ id, kind: "handoff", at: Date.now(), handoff: { id, from: lead, to, title: "接着把冬集的事办完", note: request.note, items: handoffItems.filter(({ id }) => request.plan[id] !== "leave"), state: "offered", at: Date.now() } });
        setSide(undefined);
      }} /> : <div className="du-conversation-demo-stack"><TeamPanel members={team} heading={false} current="lead" onOpen={({ who }) => onSay(`打开${who.name}的对话`)} onSay={async (_, text) => { await pause(500); if (/失败/.test(text)) throw new Error("没送到，再试一次"); onSay(`已送到：${text}`); }} onStop={async id => { await pause(500); onSay(`停下 ${team.find(one => one.id === id)?.who.name}`); }} />
        <HandoffTrail current="lead" stops={[{ id: "1", who: lead, title: "排摊位", state: "done", startedAt: ago(1510), endedAt: ago(1482) }, { id: "2", who: money, title: "算预算", state: "done", startedAt: ago(1482), endedAt: ago(1466) }, { id: "3", who: writer, title: "写通知", state: "running", startedAt: ago(12) }]} /></div>}>
      {here ? <ConversationFlow ref={flow} entries={story.entries} unreadFrom={unread} view={words ? "words" : "full"} earlier={story.earlier} onLoadEarlier={() => void story.loadEarlier()}
        onQuote={setQuote} onEdit={story.edit} onVersion={story.version} onAnswer={story.answer} onPermission={story.permit} onFinding={story.finding} onRetry={id => { const message = messageOf(id); return message ? story.retry(id, message.text, message.from.kind === "person") : story.send("再试一次"); }}
        onBranch={id => { const title = `另开：${messageOf(id)?.text.slice(0, 12) ?? ""}`; setList(all => [{ id: `branch-${Date.now()}`, title, at: Date.now(), project: "南湾" }, ...all]); onSay("已从这里另开一个对话，列表里能看到"); }}
        onHandoff={(id, act) => { if (act === "open") return onSay("打开对方的对话"); if (act === "reassign") return setSide("handoff"); story.setEntries(all => all.map(entry => entry.kind === "handoff" && entry.handoff.id === id ? { ...entry, handoff: { ...entry.handoff, state: act === "recall" ? "declined" : "offered", outcome: act === "recall" ? "你把它收回了。" : undefined } } : entry)); }}
        onOpenAttachment={({ name }) => onSay(`打开 ${name}`)} onOpenTarget={target => onSay(`打开 ${target}`)} onOpenChange={path => onSay(`查看 ${path} 的改动`)} onOpenLink={href => onSay(`链接指向 ${href}`)} onOpenParticipant={({ name }) => onSay(`查看${name}`)}
        menu={({ text }) => [{ id: "aside", label: "另问一句", icon: "help", onSelect: () => { setQuote({ text }); onSay("引用好了，在下面接着问"); } }]}>
        {finding.open && <ConversationFind {...finding.bar} entries={story.entries} earlier={story.earlier} onLoadEarlier={() => void story.loadEarlier()} />}<ConversationOutline flow={flow} entries={story.entries} from={2} />
      </ConversationFlow> : <ConversationFlow key={current} entries={[]} empty={<ConversationEmpty title={item?.title ? "这里只存了标题" : undefined} description={item?.title ? "示例只写好了「南湾冬集」那一段，回去就能接着看。" : undefined} suggestions={[{ id: "预算一共多少？", title: "冬集要花多少钱", description: "看它怎么核对预算" }, { id: "下雨怎么办？", title: "下雨怎么办", description: "看它怎么查天气、给办法" }]} onSuggest={text => { setCurrent("market"); story.send(text); }} />} />}
    </Conversation>
  </div>;
}

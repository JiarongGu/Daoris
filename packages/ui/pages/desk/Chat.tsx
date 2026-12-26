/* 对话这一侧：标题和回来的路、消息、等你决定的事、输入栏。做了什么都用回调交出去。 */
import { use, useEffect, useMemo, useRef, type RefObject } from "react";
import {
  ActivityBar, Conversation, ConversationEmpty, ConversationFlow, ConversationHeader, ParticipantStack, TeamPanel, useReadingPlace,
  type ConversationFlowHandle, type ConversationMenuEntry, type MessageData, type TeamMember,
} from "../../src/conversation/index.ts";
import { Banner, Button, Callout, newId } from "../../src/foundation/index.ts";
import { Popover } from "../../src/navigation/index.ts";
import { OutputButton, outputOfCall, OutputTasks, useOutputs, withReplyOutputs, type OutputItem } from "../../src/outputs/index.ts";
import { Composer, ComposerBar, ComposerBox, ComposerEditor, ComposerShelf, FollowUps, isBlank, PromptQueue, QuoteStrip, SendControl, ToolMenu, type PromptEditorHandle, type PromptQuote } from "../../src/prompt/index.ts";
import { readerName, voiceOf, voices } from "./material.ts";
import { TracingContext } from "./Pages.tsx";
import { placeOf } from "./proposal.ts";
import { answer, change, enqueue, handoff, pause, planOf, questionOf, resume, send, stateOf, talkOf, type Desk, type Talk } from "./story.ts";

/** 到了一段对话之后停在哪里。每次去都是新的一个，同一处可以再去一遍。 */
export interface Landing { talk: string; entry?: string; output?: string; version?: number; /** 只是回来接着看，把焦点放回输入栏。 */ settle?: boolean }
/** 从哪一段对话的引用过来的。 */
export interface Origin { talk: string; name: string }

export interface ChatProps {
  desk: Desk;
  talk: Talk;
  flow: RefObject<ConversationFlowHandle | null>;
  landing: Landing | undefined;
  origin: Origin | undefined;
  onReturn: () => void;
  onOpen: (talk: string) => void;
  /** 把一段材料带去写建议书。 */
  onCarry: (quote: PromptQuote) => void;
  onChange: (how: (desk: Desk) => Desk) => void;
  onSay: (words: string) => void;
}

/** 要看的那一份产出。指明了版本就找那一版，没有就找最新的。 */
function aimed(items: readonly OutputItem[], { output, version }: Landing): OutputItem | undefined {
  const same = items.filter(item => output && (item.id === output || item.series === output));
  return same.find(item => item.version === version) ?? same.at(-1);
}

/** 谁在做、各在哪段对话。按一位就去他那里。 */
function Team({ desk, onOpen }: { desk: Desk; onOpen: (talk: string) => void }) {
  const members = desk.talks.filter(({ project }) => project === "延时开放试点").map((talk): TeamMember => {
    const state = stateOf(desk, talk);
    return { id: talk.id, who: talk.lead, state: state === "idle" ? talk.background ? "running" : "done" : state, part: talk.title, latest: talk.now, held: questionOf(talk)?.title, unread: talk.unread };
  });
  return (
    <Popover label="谁在做" align="end" flush className="desk-team" trigger={<Button size="sm" variant="ghost" aria-label="谁在做这件事"><ParticipantStack people={members.map(({ who }) => who)} size="xs" states={Object.fromEntries(members.map(({ who, state }) => [who.id, state === "done" ? "idle" : state]))} /></Button>}>
      {close => <TeamPanel members={members} current={desk.here} onOpen={({ id }) => { close(); onOpen(id); }} />}
    </Popover>
  );
}

export function Chat({ desk, talk, flow, landing, origin, onReturn, onOpen, onCarry, onChange, onSay }: ChatProps) {
  const { visit, citedBy } = use(TracingContext), { items, open } = useOutputs();
  const editor = useRef<PromptEditorHandle>(null);
  const state = stateOf(desk, talk), question = questionOf(talk), main = talk.id === "proposal", edit = (how: (talk: Talk) => Talk) => onChange(now => change(now, talk.id, how));
  useReadingPlace(flow, talk.id, { skip: landing?.talk === talk.id && !!landing.entry && !aimed(items, landing) });
  const entries = useMemo(() => withReplyOutputs(talk.entries, { items }), [talk.entries, items]);

  // 产出面板只管眼前这段对话，所以到了之后才打开要看的那一份。那一份还没有时，停在说到它的地方。
  const known = useRef(items);
  known.current = items;
  useEffect(() => {
    if (!landing || landing.talk !== talk.id) return;
    const { entry, settle } = landing, item = aimed(known.current, landing);
    if (item) { open(item.id); return; }
    const frame = requestAnimationFrame(() => { if (entry) flow.current?.toEntry(entry, { mark: true, focus: true }); else if (settle) editor.current?.focus("end"); });
    return () => cancelAnimationFrame(frame);
  }, [landing, talk.id, open, flow]);

  const quote = (added: PromptQuote) => { edit(now => ({ ...now, quotes: [...now.quotes.filter(({ id }) => id !== added.id), added] })); editor.current?.focus("end"); };
  const say = (text: string) => onChange(now => send(now, talk.id, { text }));
  const menu = (message: MessageData): ConversationMenuEntry[] => {
    const id = /^v-(\d\d)$/u.exec(message.id)?.[1];
    if (!id) return [];
    const path = `访谈/${id}`, version = citedBy(path);
    return [
      { id: "carry", label: "带去写建议书", icon: "arrowRight", onSelect: () => onCarry({ id: path, text: voiceOf(id).text, from: readerName(id) }) },
      ...version === undefined ? [] : [{ id: "cited", label: `建议书第 ${version} 版引用了它`, icon: "link" as const, onSelect: () => visit(`建议书@${version}`) }],
    ];
  };
  const { dissent, cost } = desk.facts, said = talk.entries.at(-1);
  const next = main && state === "idle" && said?.kind === "message" && said.message.from.kind !== "person" ? [...dissent ? [] : [{ id: "against", text: "把不同意见也写进去" }], { id: "short", text: "缩成给馆长的三句话" }] : [];

  return (
    <Conversation
      header={<>
        <ConversationHeader title={talk.title || "新对话"} description={talk.entries.length ? `${talk.lead.name}，${talk.lead.role}` : "离线示例"} state={state} onRename={title => edit(now => ({ ...now, title }))}>
          {talk.section && <Team desk={desk} onOpen={onOpen} />}<OutputButton />
        </ConversationHeader>
        {origin && <Banner tone="neutral" icon="link" actions={<Button size="xs" icon="arrowLeft" onClick={onReturn}>回去接着看</Button>}>从“{talkOf(desk, origin.talk).title}”来，看的是{origin.name}</Banner>}
      </>}
      dock={<>
        <OutputTasks />
        {state === "running" && <ActivityBar activity={{ id: talk.id, who: talk.lead, state: "running", now: talk.now ?? "正在做", startedAt: talk.since, plan: main ? planOf(desk) : undefined }} onStop={() => onChange(now => pause(now, talk.id))} />}
        {state === "needs-you" && question && <ActivityBar activity={{ id: talk.id, who: talk.lead, state: "needs-you", now: question.title, plan: main ? planOf(desk) : undefined }} onAnswer={() => { flow.current?.toEntry(question.id, { focus: true }); }} />}
        {state === "stopped" && <Callout live icon="circlePause" title="已经停下" actions={<Button size="sm" variant="solid" icon="play" onClick={() => onChange(now => resume(now, talk.id))}>接着做</Button>}>做到一半的都留着。也可以直接说新的要求，它会先把手上的做完。</Callout>}
        <PromptQueue items={talk.queue.map(({ id, text }) => ({ id, text, state: "waiting" }))} onRemove={id => edit(now => ({ ...now, queue: now.queue.filter(one => one.id !== id) }))}
          onEdit={id => edit(now => ({ ...now, words: [...now.words, now.queue.find(one => one.id === id)?.text ?? ""], queue: now.queue.filter(one => one.id !== id) }))} />
        {isBlank(talk.words) && !talk.quotes.length && <FollowUps items={next} onSelect={(text, now) => { if (now) say(text); else { edit(one => ({ ...one, words: [text] })); editor.current?.focus("end"); } }} />}
        <Composer key={talk.id} editorRef={editor} draft={talk.words} onDraftChange={words => edit(now => ({ ...now, words }))} quotes={talk.quotes} activity={state === "running" ? "running" : "idle"} onStop={() => onChange(now => pause(now, talk.id))}
          onSubmit={({ text, quotes, how }) => {
            const [first] = quotes, words = { text: text || "看看引用的这一段", quote: first && { text: first.text, from: first.from } };
            onChange(now => (how === "queue" ? enqueue : send)(change(now, talk.id, one => ({ ...one, quotes: [] })), talk.id, words));
          }}>
          <ComposerBox>
            {talk.quotes.length > 0 && <ComposerShelf><QuoteStrip quotes={talk.quotes} onRemove={id => edit(now => ({ ...now, quotes: now.quotes.filter(one => one.id !== id) }))}
              onNavigate={one => { if (placeOf(one.id)) visit(one.id); else if (one.message) flow.current?.toEntry(one.message, { mark: true, focus: true }); }} /></ComposerShelf>}
            <ComposerEditor placeholder={main ? "接着说，例如“把不同意见也写进去”" : "接着说"} />
            <ComposerBar start={<ToolMenu label="带上访谈里的原话" entries={voices.map(voice => ({ id: voice.id, label: readerName(voice.id), description: voice.text, icon: "quote" as const, onSelect: () => quote({ id: `访谈/${voice.id}`, text: voice.text, from: readerName(voice.id) }) }))} />}
              end={<SendControl ways={["queue"]} />} />
          </ComposerBox>
        </Composer>
      </>}>
      <ConversationFlow key={talk.id} ref={flow} entries={entries} unreadFrom={talk.unreadFrom} menu={menu} onOpenLink={visit}
        onQuote={one => quote({ ...one, id: newId("quote") })}
        onOpenTarget={(target, call) => { const item = outputOfCall(items, call); if (placeOf(target)) visit(target); else if (item) open(item.id); }}
        onAnswer={(id, given) => onChange(now => answer(now, id, given))}
        onHandoff={(id, act) => {
          if (act === "open") visit(id === "p-h1" ? "客流/汇总@1" : id === "p-h2" ? "访谈/原话" : cost ? `费用/测算@${cost.version}` : "费用/值守");
          else if (act === "reassign") onSay("示例里只有算筹会算费用，可以再交一次");
          else if (act === "recall" || act === "retry") onChange(now => handoff(now, act));
        }}
        empty={<ConversationEmpty title="想接着做什么？" description="这是离线示例，新对话只会回一句说明。要看材料怎么追，去“延时开放试点”里的四段对话。" />} />
    </Conversation>
  );
}

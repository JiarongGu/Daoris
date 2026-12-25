// 三段访谈怎样变成一份能上墙的展签文案。控件全部来自公开组件，这里只把状态交给它们，把回调交给 host。
// story.ts 推演状态，playback.ts 负责重放和模拟宿主，cast.ts 是素材。
import { useEffect, useMemo, useRef, useState } from "react";
import { StandingAnswers } from "../../../src/context/index.ts";
import {
  ActivityBar, AttachmentChip, Conversation, ConversationEmpty, ConversationFlow, ConversationHeader, ConversationProvider, HandoffForm, HandoffTrail,
  PresenceLine, QuotedPassage, TeamPanel, type ActivityData, type ConversationEntry, type ConversationFlowHandle, type HandoffAct, type TeamMember,
} from "../../../src/conversation/index.ts";
import { Badge, Button, Callout, CopyButton, Disclosure, DisclosureGroup, IconButton, InlineCode, Text, ToggleButton, useMedia } from "../../../src/foundation/index.ts";
import { findLoop, LoopNotice, OperationsProvider } from "../../../src/operations/index.ts";
import { AnnotatedText, Checklist, CommentComposer, Review, Timeline } from "../../../src/workspace/index.ts";
import { asPerson, candidates, crew, intent, lines, materials, me, titles } from "./cast.ts";
import { usePlayback } from "./playback.ts";
import { cargo, doing, held, planOf, reviewerOf, sourcesOf, start, textOf, waitsForYou, type Act, type Story } from "./story.ts";
import "./handover.css";

type Host = (act: Act) => Promise<void>;

/** 每种操作由哪个组件的哪个回调交出来。 */
const heard: Record<Exclude<Act["type"], "beat">, [told: string, callback: string]> = {
  say: ["说了一句话", "CommentComposer.onSubmit / TeamPanel.onSay"], answer: ["回答了提问", "ConversationFlow.onAnswer"],
  recall: ["撤回了转接", "ConversationFlow.onHandoff"], reassign: ["改派了接手的人", "HandoffForm.onSubmit"], title: ["定了展名", "LoopNotice.onChoose"],
  amend: ["改了以前的答案", "StandingAnswers.onEdit"], finding: ["处理了一条复核意见", "ConversationFlow.onFinding"], decide: ["对成果表了态", "Review.onDecide"],
  stop: ["叫停", "ActivityBar.onStop"], resume: ["让他们接着做", "Button.action"],
};

function activityOf(story: Story): ActivityData {
  const state = story.stopped ? "stopped" : waitsForYou(story) || story.phase === "ready" ? "needs-you" : story.next === "recover" ? "reconnecting" : story.next ? "running" : "done";
  return { id: "work", state, now: story.stopped ? "已停下" : doing(story), plan: planOf(story), startedAt: start.clock, endedAt: state === "done" || state === "stopped" ? story.clock : undefined };
}

export default function Demo() {
  const play = usePlayback(), { story, host } = play;
  const flow = useRef<ConversationFlowHandle>(null), form = useRef<HTMLDivElement>(null);
  const wide = useMedia("(min-width: 60rem)"), [side, setSide] = useState<boolean>(), [open, setOpen] = useState(["team", "matters"]), [handing, setHanding] = useState(false);
  const draft = story.phase === "draft", handoff = held(story, "handoff", "handoff");
  const members = crew.flatMap((who): TeamMember[] => { const now = story.seats[who.id]; return now?.state ? [{ ...now, id: who.id, who, state: now.state }] : []; });

  const show = (part: string) => { setHanding(false); setSide(true); setOpen((now) => [...now.filter((one) => one !== part), part]); };
  const closeForm = () => { setHanding(false); flow.current?.toEntry("handoff", { focus: true }); };
  useEffect(() => { if (handing) form.current?.querySelector<HTMLElement>("[role=radio][tabindex='0']")?.focus(); }, [handing]);

  const onHandoff = async (id: string, act: HandoffAct) => {
    if (act === "open") return show("trail");
    if (id !== "handoff" || !handoff) throw new Error("复核已经开始，撤回会丢掉看过的部分");
    if (act === "reassign") { setSide(true); setHanding(true); return; }
    return host(act === "retry" ? { type: "reassign", to: handoff.to.id, note: handoff.note ?? "", items: cargo(story).map((one) => one.id) } : { type: "recall" });
  };

  // 推演里只有占位，画面在这里按此刻的状态给：绕圈提醒只在没定下来时出现，成果只有最新一版能表态。
  const entries = useMemo(() => {
    const latest = story.entries.findLast((one) => one.id.startsWith("result"))?.id;
    return story.entries.flatMap((entry): ConversationEntry[] => entry.kind !== "custom" ? [entry]
      : entry.id === "loop" ? story.next === "settle" ? [{ ...entry, render: () => <Loop story={story} host={host} /> }] : []
      : [{ ...entry, render: () => entry.id === latest ? <Result story={story} host={host} /> : <Text tone="subtle" size="sm">这一版已经被后面的新版代替。</Text> }]);
    // host 每次渲染都是新的，但做的事不变，状态没动就不必重画。
  }, [story]);

  return <ConversationProvider now={story.clock}><OperationsProvider now={story.clock}><div className="handover">
    <Controls play={play} />
    <Conversation
      header={<ConversationHeader title="修理铺口述展" detail="青石街三间铺子，社区展厅，三月底开展" state={draft ? undefined : activityOf(story).state === "needs-you" ? "needs-you" : story.next ? "running" : "done"}>
        {members.length > 0 && <PresenceLine people={members.map(({ who, state }) => ({ who, state }))} onOpen={() => setSide(!(side ?? wide))} />}
      </ConversationHeader>}
      dock={<>
        {story.stopped && <Callout title="你叫停了" actions={<Button size="sm" action={() => host({ type: "resume" })}>接着做</Button>}>做完的都存着，接着做不会重来。</Callout>}
        {!draft && <ActivityBar activity={activityOf(story)} onStop={story.next && !story.stopped ? () => host({ type: "stop" }) : undefined} onAnswer={() => { flow.current?.toEntry(waitsForYou(story) ? "debt" : entries.findLast((one) => one.kind === "custom")?.id ?? "", { focus: true }); }} />}
        <CommentComposer key={draft ? "intent" : "say"} author={asPerson(me)} defaultText={draft ? intent : ""} people={crew.map(asPerson)} submitKey="enter" label={draft ? "想做什么" : "说一句"} submitLabel={draft ? "交给他们" : "发送"}
          placeholder="补充一句，@ 可以单独交代某一位。所有接手的人都会带上它"
          onSubmit={({ text, mentions }) => host({ type: "say", text, to: mentions[0] }).then(() => { if (draft) play.setPlaying(true); })} />
      </>}
      aside={handing && handoff
        ? <div ref={form}><HandoffForm key={handoff.at?.toString()} candidates={candidates} from={handoff.from.id} items={cargo(story)} initial={{ to: handoff.to.id, note: handoff.note }} onSubmit={(sent) => host({ type: "reassign", ...sent }).then(closeForm)} onCancel={closeForm} /></div>
        : <Background story={story} play={play} members={members} open={open} setOpen={setOpen} />}
      asideLabel={handing ? "换谁来接手" : "这件事的来龙去脉"} asideOpen={side ?? wide} onAsideClose={() => (handing ? closeForm() : setSide(false))}
    >
      <ConversationFlow ref={flow} entries={entries} label="展览筹备"
        empty={<ConversationEmpty icon="file" title="三段访谈，一间小展厅" detail="说清想要什么就可以交出去。怎么分工、谁来写、谁来查，由他们自己定。"><div className="handover-chips">{materials.map((one) => <AttachmentChip key={one.id} attachment={one} />)}</div></ConversationEmpty>}
        onAnswer={(_, answer) => host({ type: "answer", answer })} onHandoff={onHandoff} onOpenTarget={() => show("sources")} onOpenAttachment={() => show("sources")} onOpenParticipant={() => show("team")}
        onFinding={(review, id, act, note) => (act === "show" ? show("sources") : host({ type: "finding", review, id, act, note }))} />
    </Conversation>
  </div></OperationsProvider></ConversationProvider>;
}

function Controls({ play }: { play: ReturnType<typeof usePlayback> }) {
  const { acts, at, playing, canGo, failing, story } = play, past = at < acts.length;
  const idle = canGo ? undefined : story.phase === "draft" ? "先把想做的事交给他们" : story.stopped ? "你叫停了，先点“接着做”" : story.phase === "accepted" ? "已经收下了" : "在等你答复";
  return <div className="handover-bar" role="group" aria-label="演示控制">
    <Badge tone="warning">模拟</Badge>
    <Button size="sm" icon={playing ? "pause" : "play"} disabledReason={playing ? undefined : idle} onClick={() => play.setPlaying(!playing)}>{playing ? "暂停" : "自动走"}</Button>
    <IconButton size="sm" icon="chevronLeft" label="退回一步" disabled={at === 0} onClick={play.back} />
    <IconButton size="sm" icon="chevronRight" label="走一步" disabled={!canGo} onClick={play.forward} />
    <Button size="sm" variant="ghost" icon="refresh" disabled={!acts.length} onClick={play.replay}>从头重放</Button>
    <Button size="sm" variant="ghost" icon="trash" disabled={!acts.length} onClick={play.clear}>清空重来</Button>
    <ToggleButton size="sm" variant="ghost" pressed={failing} onPressedChange={play.setFailing}>下次送出失败</ToggleButton>
    <Text size="sm" tone="subtle" className="handover-at">{past ? `在看第 ${at} 步，共 ${acts.length} 步。现在操作会从这里另走一条` : `智能体的话和进度是固定脚本，你的操作会改变走向 · 第 ${at} 步`}</Text>
  </div>;
}

/** 绕圈的判断来自 findLoop，证据和出路交给 LoopNotice。你不管它，纸镇过几秒会按你的原话定。 */
function Loop({ story, host }: { story: Story; host: Host }) {
  const finding = findLoop(story.attempts);
  return finding && <LoopNotice paused finding={finding} attempts={story.attempts} onChoose={(choice, words) => host({ type: "title", title: choice === "own" ? `《${words}》` : choice })} choices={[
    { id: titles[0], title: `按我开头的话，用${titles[0]}`, detail: "你说过不要做成怀旧展。你不选，纸镇也会这样定", recommended: true },
    { id: titles[1], title: `就用${titles[1]}`, detail: "定了就不再讨论" },
    { id: "own", title: "我自己起一个", asks: "写下展名，不用加书名号" },
  ]} />;
}

function Result({ story, host }: { story: Story; host: Host }) {
  const accepted = story.phase === "accepted", blocks = textOf(story), name = `展签文案第 ${story.version} 版`;
  return <div className="handover-stack">
    <AnnotatedText label={name} blocks={blocks} annotations={sourcesOf(story)} now={story.clock} />
    {story.phase === "working" ? <Text tone="subtle" size="sm">正在改，改完重新复核后再交给你。</Text>
      : <Review key={story.version} title={`收下${name}吗`} reviewers={[{ person: asPerson(me), required: true, verdict: accepted ? "approve" : undefined, at: accepted ? story.clock : undefined }]} currentUserId={me.id} now={story.clock} closed={accepted}
        verdicts={["approve", "changes"]} wording={{ approve: { label: "收下", hint: "可以拿去制作" }, changes: { label: "再改一处", hint: "改完重新复核，再交给你" } }} onDecide={({ verdict, comment }) => host({ type: "decide", approve: verdict === "approve", comment })}>
        {reviewerOf(story).name}没有参与写稿，已经对着录音逐句看过。上面带编号的地方都能对回原话。
      </Review>}
    <div><CopyButton value={blocks.map((one) => one.text).join("\n\n")}>复制全文</CopyButton></div>
  </div>;
}

function Background({ story, play, members, open, setOpen }: { story: Story; play: ReturnType<typeof usePlayback>; members: TeamMember[]; open: string[]; setOpen: (open: string[]) => void }) {
  const { host, acts, states, at } = play, answered = story.matters.filter((one) => one.answer), waiting = story.matters.filter((one) => !one.answer);
  return <DisclosureGroup multiple value={open} onChange={setOpen}>
    <Disclosure id="team" title="成员" level={4}><TeamPanel heading={false} members={members} onSay={(to, text) => host({ type: "say", text, to })} /></Disclosure>
    <Disclosure id="matters" title="已答与未决" aside={waiting.length ? `${waiting.length} 件未决` : "没有未决"} level={4}><div className="handover-stack">
      {waiting.length > 0 && <Checklist title="未决" readOnly items={waiting.map(({ id, text, source }) => ({ id, text, done: false, note: `来源：${source}` }))} />}
      {answered.length > 0 ? <StandingAnswers answers={answered.map(({ id, text, answer = "", source, used, usedAt }) => ({ id, question: `${text}（${source}）`, answer, used, usedAt }))} onEdit={story.phase === "accepted" ? undefined : ({ id }, text) => host({ type: "amend", id, text })} /> : <Text tone="subtle" size="sm">你说过和答过的会记在这里，不会再问第二遍。</Text>}
    </div></Disclosure>
    <Disclosure id="trail" title="经手的人" aside={story.stops.length || undefined} level={4}><HandoffTrail stops={story.stops} current={story.stops.findLast((one) => one.state === "running")?.id} /></Disclosure>
    <Disclosure id="sources" title="录音原话" aside={lines.length} level={4}><div className="handover-stack">{lines.map(({ id, source, text }) => <QuotedPassage key={id} quote={{ from: source, text }} />)}</div></Disclosure>
    <Disclosure id="events" title="事件记录" description="你的操作经哪个回调交给宿主" level={4}>
      <Timeline label="事件记录" now={story.clock} initialCount={8} emptyText="还没有操作" events={acts.slice(0, at).map((act, n) => ({
        id: `${n}`, at: states[n + 1]!.clock, ...(act.type === "beat" ? { text: `模拟：${doing(states[n]!)}` } : { actor: asPerson(me), text: heard[act.type][0], detail: <InlineCode>{heard[act.type][1]}</InlineCode> }),
      }))} />
    </Disclosure>
  </DisclosureGroup>;
}

// Several agents on one piece of work: who is at it, what they said to each other, what one found in another's work, and several answers to one question.
import { cx } from "../foundation/utils.ts";
import type { RootProps } from "../foundation/utils.ts";
import { Area, Input } from "../foundation/Input.tsx";
import type { MenuEntryList } from "../navigation/overlay/Menu.tsx";
import { use, useId, useRef, useState, useSyncExternalStore, type CSSProperties, type KeyboardEvent } from "react";
import { Badge, Counter } from "../foundation/Status.tsx";
import { Button, IconButton } from "../foundation/Button.tsx";
import { duration } from "./core/clock";
import { composing, stride, useAction, useSize } from "./core/hooks";
import { EntryContext, SeekingContext, useFoldable } from "./core/Seek";
import { previewText } from "@daoris/documents";
import { Problem } from "./parts/Bar";
import { Elapsed } from "./parts/Elapsed";
import { Fold } from "./parts/Fold";
import { Icon } from "./parts/icon";
import { StateMark } from "./parts/StateMark";
import { WorkLine } from "./ToolCard";
import { ParticipantMark, ParticipantName, ParticipantStack } from "./parts/Person";
import { MessageProse } from "./MessageProse";
import { TimeOf } from "./Message";
import { useWords } from "./ConversationProvider";
import type { CompareData, ConversationHandlers, ConversationSize, ExchangeData, Finding, FindingAct, Handled, ReviewData, RunState, TeamMember } from "./types";
import "./base.css";
import "./team.css";
import { MenuButton } from "../navigation/overlay/MenuButton.tsx";
import "./tool-card.css";

type Standing = "needs" | "busy" | "held" | "idle" | "finished";
const standings: Standing[] = ["needs", "busy", "held", "idle", "finished"];
const standing = ({ state, held }: TeamMember): Standing => state === "needs-you" ? "needs" : held || state === "waiting" || state === "failed" ? "held" : state === "running" ? "busy" : state === "done" || state === "stopped" ? "finished" : "idle";

export interface TeamPanelProps extends RootProps<HTMLElement> {
  members: TeamMember[];
  current?: string;
  onOpen?: (member: TeamMember) => void;
  /** 只对一个成员说话。 */
  onSay?: (member: string, text: string) => Handled;
  /** 让一个成员停下。 */
  onStop?: (member: string) => Handled;
  /** 每个成员的三个点里另外的选项。 */
  menu?: (member: TeamMember) => MenuEntryList;
  /** 是否显示「几个在做」的标题行。 */
  heading?: boolean;
  size?: ConversationSize;
}

function SayLine({ member, onSay, onClose }: { member: TeamMember; onSay: NonNullable<TeamPanelProps["onSay"]>; onClose: () => void }) {
  const words = useWords(), [text, setText] = useState(""), say = useAction(onSay);
  const send = async () => { if (text.trim() && await say.run(member.id, text.trim())) onClose(); };
  const keyed = (event: KeyboardEvent) => {
    event.stopPropagation();
    if (composing(event)) return;
    if (event.key === "Enter" && !event.shiftKey) { event.preventDefault(); if (!event.repeat) void send(); }
    if (event.key === "Escape") { event.preventDefault(); onClose(); }
  };
  return <div className="du-conversation-member-say"><Area size="sm" minRows={1} autoFocus value={text} readOnly={say.busy} placeholder={words.team.say(member.who.name)} aria-label={words.team.say(member.who.name)} onChange={setText} onKeyDown={keyed} />
    <Button size="sm" variant="solid" busy={say.busy} disabled={!text.trim()} onClick={() => void send()}>{words.send}</Button><small>{words.team.sayHint}</small><Problem>{say.error}</Problem></div>;
}

function Member({ member, current, onOpen, onSay, onStop, menu }: { member: TeamMember; current: boolean } & Pick<TeamPanelProps, "onOpen" | "onSay" | "onStop" | "menu">) {
  const words = useWords(), [saying, setSaying] = useState(false), stop = useAction(onStop), press = useRef<HTMLButtonElement>(null), { who, state, part, latest, held, since, progress, unread = 0 } = member, live = state === "running" || state === "waiting" || state === "needs-you";
  const inner = <><ParticipantMark who={who} size="md" state={state} />
    <span className="du-conversation-member-words"><span><ParticipantName who={who} model={false} /><span className="du-foundation-hidden">{words.states[state]}</span>{unread > 0 && <Counter value={unread} tone="accent" strong label={words.team.unread(unread)} />}
      {progress && <small>{words.of(progress.done, progress.total)}</small>}<Elapsed from={since} live={live} /></span>
      {part && <span className="du-conversation-member-part">{part}</span>}{held ? <small data-held>{held}</small> : latest && <small>{previewText(latest, 160)}</small>}</span></>;
  return <li className="du-conversation-member" data-state={state} aria-current={current || undefined}>
    <div className="du-conversation-member-line">{onOpen ? <button type="button" className="du-conversation-member-open" onClick={() => onOpen(member)}>{inner}</button> : <div className="du-conversation-member-open">{inner}</div>}
      <span className="du-conversation-member-acts">{onSay && <IconButton size="xs" icon="chat" label={words.team.say(who.name)} pressed={saying} ref={press} onClick={() => setSaying(!saying)} />}
        {onStop && live && <IconButton size="xs" icon="stop" label={words.stop} busy={stop.busy} onClick={() => void stop.run(member.id)} />}<MenuButton size="xs" entries={menu?.(member) ?? []} /></span></div>
    <Problem>{stop.error}</Problem>
    {saying && onSay && <SayLine member={member} onSay={onSay} onClose={() => { setSaying(false); press.current?.focus(); }} />}
  </li>;
}

/** 一起做事的成员，等人决定的排在最前。 */
export function TeamPanel({ members, current, heading = true, size, className, style, ref, ...acts }: TeamPanelProps) {
  const words = useWords(), scale = useSize(size), say = words.team, [finished, setFinished] = useState(false), id = useId(), count = (state: Standing) => members.filter(member => standing(member) === state).length;
  return <section style={style} ref={ref} className={cx("du-conversation du-conversation-team", className)} data-size={scale} aria-label={say.title}>
    {heading && <header><h3>{say.title}</h3>{members.length > 0 && <small>{say.counts(count("busy"), count("needs"))}</small>}</header>}
    {!members.length && <p className="du-conversation-team-none">{say.none}</p>}
    {standings.map(state => {
      const these = members.filter(member => standing(member) === state), rows = <ul>{these.map(member => <Member key={member.id} member={member} current={member.id === current} {...acts} />)}</ul>;
      if (!these.length) return null;
      return state === "finished" && members.length > these.length ? <div key={state} className="du-conversation-team-part"><button type="button" className="du-conversation-team-fold" aria-expanded={finished} aria-controls={id} onClick={() => setFinished(!finished)}>
        <span className="du-conversation-turning"><Icon name="chevronRight" size="sm" /></span>{say[state]}<small>{these.length}</small></button><Fold open={finished} id={id}>{rows}</Fold></div>
        : <div key={state} className="du-conversation-team-part" data-standing={state}><h4>{say[state]}</h4>{rows}</div>;
    })}
  </section>;
}

export interface ExchangeCardProps extends RootProps<HTMLElement> { exchange: ExchangeData; onOpenLink?: ConversationHandlers["onOpenLink"]; onOpenParticipant?: ConversationHandlers["onOpenParticipant"]; defaultOpen?: boolean; size?: ConversationSize }

/** 智能体之间的往来。平时一行说清谈了什么、结果如何，想看再点开。 */
export function ExchangeCard({ exchange: { topic, lines, state, outcome }, onOpenLink, onOpenParticipant, defaultOpen = false, size, className, style, ref }: ExchangeCardProps) {
  const words = useWords(), scale = useSize(size), say = words.exchange, id = useId(), [open, turn] = useFoldable("lines", ({ part }) => part.startsWith("line/") || part === "outcome", undefined, defaultOpen), people = [...new Map(lines.map(({ from }) => [from.id, from])).values()], last = lines.at(-1);
  return <section style={style} ref={ref} className={cx("du-conversation du-conversation-exchange", className)} data-state={state} data-size={scale} data-open={open || undefined}>
    <button type="button" className="du-conversation-exchange-line" aria-expanded={open} aria-controls={id} onClick={turn}><ParticipantStack people={people} size="xs" />
      <span className="du-conversation-exchange-words"><b data-part="topic">{topic}</b><span>{outcome ?? (last && `${last.from.name}：${previewText(last.text, 140)}`)}</span></span>
      <Badge tone={state === "open" ? "accent" : undefined}>{state === "open" ? say.open : say.settled}</Badge><small>{say.lines(lines.length)}</small><span className="du-conversation-turning"><Icon name="chevronRight" size="sm" /></span></button>
    <Fold open={open} id={id}><ol className="du-conversation-exchange-lines">{lines.map((line, n) => <li key={line.id} data-kind={line.kind} data-side={people.findIndex(({ id }) => id === line.from.id) % 2 ? "far" : "near"}>
      {lines[n - 1]?.from.id === line.from.id ? <span style={{ width: 22 }} /> : <ParticipantMark who={line.from} size="sm" />}
      <div>{lines[n - 1]?.from.id !== line.from.id && <p className="du-conversation-exchange-who"><ParticipantName who={line.from} model={false} onOpen={onOpenParticipant} />{line.to && <small>{say.to(line.to.name)}</small>}{line.kind && <small>{say.kinds[line.kind]}</small>}<TimeOf at={line.at} /></p>}<MessageProse part={`line/${line.id}`} text={line.text} onOpenLink={onOpenLink} size={scale} /></div></li>)}</ol>
      {outcome && <p className="du-conversation-exchange-outcome" data-part="outcome"><Icon name="check" size="sm" />{outcome}</p>}</Fold>
  </section>;
}

export interface ReviewCardProps extends RootProps<HTMLElement> {
  review: ReviewData;
  onFinding?: (finding: string, act: FindingAct, note?: string) => Handled;
  /** 哪些问题可以带人去看位置。不写就是标了位置的那些。 */
  canShow?: (finding: Finding) => boolean;
  onOpenLink?: ConversationHandlers["onOpenLink"];
  onOpenParticipant?: ConversationHandlers["onOpenParticipant"];
  size?: ConversationSize;
}

const weightOrder = { must: 0, should: 1, note: 2 } as const, reviewMarks: Record<ReviewData["state"], RunState> = { running: "running", passed: "done", changes: "needs-you", failed: "failed", stopped: "stopped", superseded: "stopped" },
  reviewTones: Partial<Record<ReviewData["state"], "success" | "warning" | "danger" | "accent">> = { running: "accent", passed: "success", changes: "warning", failed: "danger" };

function FindingRow({ finding, onFinding, canShow, onOpenLink, size }: { finding: Finding } & Pick<ReviewCardProps, "onFinding" | "canShow" | "onOpenLink" | "size">) {
  const words = useWords(), say = words.review, act = useAction(onFinding), [pressed, setPressed] = useState<FindingAct>(), [why, setWhy] = useState<string>(), own = `finding/${finding.id}`, [open, turn] = useFoldable(own, ({ part }) => part === `${own}/detail` || part === `${own}/reply`, undefined, finding.weight === "must" && finding.state === "open"), id = useId();
  const { weight, title, description, where, state, reply } = finding, press = (one: FindingAct, note?: string) => { setPressed(one); return act.run(finding.id, one, note); };
  const acts: FindingAct[] = state === "open" ? ["fix", "dismiss"] : state === "dismissed" ? ["reopen"] : [];
  const head = <><Badge tone={state !== "open" ? undefined : weight === "must" ? "danger" : weight === "should" ? "warning" : undefined}>{state === "open" ? say.weights[weight] : say.findingStates[state]}</Badge><span className="du-conversation-finding-title" data-part={own}>{title}</span></>;
  return <li className="du-conversation-finding" data-state={state} data-weight={weight}>
    {description || reply ? <button type="button" className="du-conversation-finding-line" aria-expanded={open} aria-controls={id} onClick={turn}>{head}<span className="du-conversation-turning"><Icon name="chevronRight" size="sm" /></span></button> : <p className="du-conversation-finding-line">{head}</p>}
    {where && (onFinding && (canShow?.(finding) ?? true) ? <button type="button" data-part={`${own}/where`} className="du-conversation-finding-where du-conversation-path" onClick={() => void press("show")} title={say.acts.show}>{where}</button> : <span data-part={`${own}/where`} className="du-conversation-finding-where du-conversation-path">{where}</span>)}
    {(description || reply) && <Fold open={open} id={id}>{description && <MessageProse part={`${own}/detail`} text={description} onOpenLink={onOpenLink} size={size} />}{reply && <blockquote data-part={`${own}/reply`}>{reply}</blockquote>}</Fold>}
    <Problem>{act.error}</Problem>
    {why !== undefined ? <div className="du-conversation-member-say"><Input size="sm" autoFocus value={why} placeholder={say.why} aria-label={say.why} readOnly={act.busy} onChange={setWhy} onKeyDown={event => {
      event.stopPropagation();
      if (composing(event)) return;
      if (event.key === "Enter") void press("dismiss", why.trim() || undefined).then(done => { if (done) setWhy(undefined); });
      if (event.key === "Escape") setWhy(undefined);
    }} /><Button size="sm" busy={act.busy} onClick={() => void press("dismiss", why.trim() || undefined).then(done => { if (done) setWhy(undefined); })}>{say.acts.dismiss}</Button><Button size="sm" variant="ghost" disabled={act.busy} onClick={() => setWhy(undefined)}>{words.cancel}</Button></div>
      : onFinding && acts.length > 0 && <div className="du-conversation-acts">{acts.map(one => <Button size="xs" variant={one === "fix" && weight === "must" ? undefined : "ghost"} key={one} busy={act.busy && pressed === one} disabled={act.busy && pressed !== one} onClick={() => one === "dismiss" ? setWhy("") : void press(one)}>{say.acts[one]}</Button>)}</div>}
  </li>;
}

export function ReviewCard({ review: { from, subject, state, summary, findings, covered = [], at }, onFinding, canShow, onOpenLink, onOpenParticipant, size, className, style, ref }: ReviewCardProps) {
  const words = useWords(), scale = useSize(size), say = words.review, ids = useId(), behind = findings.filter(({ state }) => state === "fixed" || state === "dismissed");
  const [expanded, toggle] = useFoldable("report", ({ part }) => part === "summary" || part === "title");
  const [show, turnShow] = useFoldable("behind", ({ part }) => behind.some(({ id }) => part === `finding/${id}` || part.startsWith(`finding/${id}/`))), [checked, turnChecked] = useFoldable("covered", ({ part }) => part === "covered");
  const sorted = [...findings].sort((a, b) => weightOrder[a.weight] - weightOrder[b.weight]), waiting = sorted.filter(({ state }) => state === "open" || state === "fixing"), settled = sorted.filter(({ state }) => state === "fixed" || state === "dismissed"), open = waiting.filter(({ state }) => state === "open").length;
  const rows = (list: Finding[]) => <ul className="du-conversation-findings">{list.map(finding => <FindingRow size={scale} key={finding.id} finding={finding} onFinding={onFinding} canShow={canShow} onOpenLink={onOpenLink} />)}</ul>;
  if (state === "passed" && summary && !findings.length && !covered.length) {
    const said = [say.states[state], from.name, from.model].filter(Boolean).join(" · ");
    return <section style={style} ref={ref} className={cx("du-conversation du-conversation-report", className)} data-size={scale} aria-label={words.list([said, subject])}>
      <WorkLine said={said} open={expanded} controls={ids} onTurn={toggle}>
        <StateMark state="done" size="sm" /><span className="du-conversation-tool-words"><span>{said}</span></span>
      </WorkLine>
      <Fold open={expanded} id={ids}>
        <div className="du-conversation-report-body">
          <header><ParticipantName who={from} onOpen={onOpenParticipant} /><TimeOf at={at} /></header>
          <h4 data-part="title">{subject}</h4>
          <MessageProse part="summary" text={summary} onOpenLink={onOpenLink} size={scale} />
        </div>
      </Fold>
    </section>;
  }
  return <section style={style} ref={ref} className={cx("du-conversation du-conversation-card du-conversation-review", className)} data-state={state} data-size={scale} aria-label={words.list([from.name, subject, say.states[state]])}>
    <header><ParticipantMark who={from} size="sm" /><span><ParticipantName who={from} onOpen={onOpenParticipant} /><h4 data-part="title">{subject}</h4></span>
      <Badge tone={reviewTones[state]} icon={<StateMark state={reviewMarks[state]} size="xs" />}>{say.states[state]}</Badge>{open > 0 && <small>{say.open(open)}</small>}<TimeOf at={at} /></header>
    {summary && <MessageProse part="summary" text={summary} onOpenLink={onOpenLink} size={scale} />}
    {waiting.length > 0 && rows(waiting)}
    {!findings.length && state === "passed" && !summary && <p className="du-conversation-review-none">{say.none}</p>}
    {settled.length > 0 && <div><button type="button" className="du-conversation-team-fold" aria-expanded={show} aria-controls={`${ids}-s`} onClick={turnShow}><span className="du-conversation-turning"><Icon name="chevronRight" size="sm" /></span>{say.settled(settled.length)}</button><Fold open={show} id={`${ids}-s`}>{rows(settled)}</Fold></div>}
    {covered.length > 0 && <div><button type="button" className="du-conversation-team-fold" aria-expanded={checked} aria-controls={`${ids}-c`} onClick={turnChecked}><span className="du-conversation-turning"><Icon name="chevronRight" size="sm" /></span>{say.covered}<small>{covered.length}</small></button>
      <Fold open={checked} id={`${ids}-c`}><ul className="du-conversation-covered" data-part="covered">{covered.map((one, n) => <li key={n}><Icon name="check" size="sm" />{one}</li>)}</ul></Fold></div>}
  </section>;
}

export interface CompareAnswersProps extends RootProps<HTMLElement> { compare: CompareData; onSelect?: (answer: string) => Handled; onOpenLink?: ConversationHandlers["onOpenLink"]; size?: ConversationSize }

/** 同一个问题的几份回答。宽时并排，窄时一次看一份。 */
export function CompareAnswers({ compare: { question, answers, picked }, onSelect, onOpenLink, size, className, style, ref }: CompareAnswersProps) {
  const words = useWords(), scale = useSize(size), say = words.compare, [at, setAt] = useState(() => Math.max(0, answers.findIndex(({ id }) => id === picked))), pick = useAction(onSelect), [pressed, setPressed] = useState<string>(), ids = useId(), tabs = useRef<HTMLDivElement>(null);
  // What is gone to may be in an answer that is not the one shown while only one of them fits.
  const seeking = use(SeekingContext), entry = use(EntryContext), read = () => { const now = seeking.now(); return now?.entry === entry && now?.part.startsWith("answer/") ? now : undefined; }, sought = useSyncExternalStore(seeking.subscribe, read, read), [followed, setFollowed] = useState<typeof sought>();
  if (sought !== followed) { setFollowed(sought); const to = answers.findIndex(({ id }) => sought?.part === `answer/${id}` || sought?.part === `answer/${id}/gist`); if (to >= 0) setAt(to); }
  const shown = Math.min(at, answers.length - 1), move = (event: KeyboardEvent) => {
    const to = stride(event.key, shown, answers.length, "horizontal", true);
    if (to === undefined) return;
    event.preventDefault();
    setAt(to);
    tabs.current?.querySelectorAll<HTMLElement>("[role=tab]")[to]?.focus();
  };
  return <section ref={ref} className={cx("du-conversation du-conversation-compare", className)} data-size={scale} style={{ "--du-conversation-count": answers.length, ...style } as CSSProperties} aria-label={words.list([say.title, question])}>
    <p className="du-conversation-compare-asked"><Icon name="scales" /><span data-part="title">{question}</span></p>
    <div ref={tabs} role="tablist" aria-label={say.answers} className="du-conversation-compare-tabs" onKeyDown={move}>{answers.map((answer, n) => <button key={answer.id} type="button" role="tab" id={`${ids}-t${n}`} aria-controls={`${ids}-p${n}`} aria-selected={n === shown} tabIndex={n === shown ? 0 : -1} onClick={() => setAt(n)}>
      <ParticipantMark who={answer.from} size="xs" />{answer.from.name}{answer.id === picked && <Icon name="check" size="sm" />}</button>)}</div>
    <Problem>{pick.error}</Problem>
    <div className="du-conversation-compare-room">{answers.map((answer, n) => <article key={answer.id} id={`${ids}-p${n}`} data-shown={n === shown || undefined} data-picked={answer.id === picked || undefined} data-left={picked !== undefined && answer.id !== picked || undefined} aria-label={answer.from.name}>
      <header><ParticipantMark who={answer.from} size="sm" /><ParticipantName who={answer.from} />{answer.duration !== undefined && <span className="du-conversation-time">{duration(answer.duration, words)}</span>}</header>
      {answer.gist && <p className="du-conversation-compare-gist" data-part={`answer/${answer.id}/gist`}>{answer.gist}</p>}
      <div className="du-conversation-compare-text" tabIndex={0}><MessageProse part={`answer/${answer.id}`} text={answer.text} live={answer.state === "streaming"} onOpenLink={onOpenLink} size={scale} />{answer.state === "failed" && <Problem>{answer.error ?? words.states.failed}</Problem>}</div>
      <footer>{answer.id === picked ? <Badge tone="success" icon="check">{say.picked}</Badge>
        : onSelect && answer.state !== "failed" && <Button size="sm" variant={picked === undefined ? undefined : "ghost"} disabled={answer.state === "streaming" || pick.busy && pressed !== answer.id} busy={pick.busy && pressed === answer.id} onClick={() => { setPressed(answer.id); void pick.run(answer.id); }}>{say.pick}</Button>}</footer>
    </article>)}</div>
  </section>;
}

export interface PresenceLineProps extends RootProps { people: { state: RunState }[]; open?: boolean; onOpen?: () => void; size?: ConversationSize }

/** 同一模型可承担多个角色。标题栏数会话，点开再看各自的分工。 */
export function PresenceLine({ people, onOpen, open, size, className, style, ref }: PresenceLineProps) {
  const words = useWords(), scale = useSize(size), busy = people.filter(({ state }) => state === "running").length, needs = people.filter(({ state }) => state === "needs-you").length;
  const activity = needs || busy ? words.team.counts(busy, needs) : undefined;
  const label = words.list([words.team.title, words.team.people(people.length), ...(activity ? [activity] : [])]);
  const inner = <><Icon name="people" size="md" /><span>{people.length}</span>
    {activity && <StateMark state={needs ? "needs-you" : "running"} size="xs" />}</>;
  return <div style={style} ref={ref} className={cx("du-conversation du-conversation-presence", className)} data-size={scale} title={label}>
    {onOpen ? <button type="button" data-command="participants" aria-label={label} aria-expanded={open} onClick={onOpen}>{inner}</button>
      : <span role="img" aria-label={label}>{inner}</span>}
  </div>;
}

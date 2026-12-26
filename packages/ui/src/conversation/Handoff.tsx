// Work that goes from one agent to another: its line in the flow, the form that sends it, and everyone who has had it.
import { cx } from "../foundation/utils.ts";
import type { RootProps } from "../foundation/utils.ts";
import { useId, useRef, useState } from "react";
import { previewText } from "@daoris/documents";
import { type IconName, Icon } from "../foundation/Icon.tsx";
import { Button, IconButton } from "../foundation/Button.tsx";
import { useAction, useSize } from "./core/hooks";
import { useFoldable } from "./core/Seek";
import { longFold, rowsOf } from "./core/text";
import { Problem } from "./parts/Bar";
import { Elapsed } from "./parts/Elapsed";
import { Fold, FoldEnd } from "./parts/Fold";
import { StateMark } from "./parts/StateMark";
import { ParticipantMark, ParticipantName } from "./parts/Person";
import { MessageProse } from "./MessageProse";
import { useReadingWords } from "./reading-words";
import { WorkLine } from "./ToolCard";
import { useWords } from "./ConversationProvider";
import type { ConversationHandlers, ConversationSize, HandoffAct, HandoffData, HandoffItem, HandoffStop, Handled, RunState } from "./types";
import "./base.css";
import "./handoff.css";
import "./reading.css";

const itemIcons: Record<HandoffItem["kind"], IconName> = { file: "file", context: "lines", decision: "check", open: "help", branch: "branch" };
const marks: Record<HandoffData["state"], RunState> = { offered: "waiting", accepted: "done", working: "running", waiting: "waiting", "needs-you": "needs-you", returned: "done", declined: "stopped", failed: "failed" };

/** 交接在每种状态下还能做什么。 */
const offered: Record<HandoffData["state"], HandoffAct[]> = { offered: ["recall", "reassign"], accepted: ["open", "recall"], working: ["open", "recall"], waiting: ["open", "recall"], "needs-you": ["open"], returned: ["open"], declined: ["reassign", "retry"], failed: ["retry", "reassign"] };

function Items({ items, onOpen }: { items: HandoffItem[]; onOpen?: (item: HandoffItem) => void }) {
  const words = useWords();
  return <ul className="du-conversation-handoff-items" data-part="items">{items.map((item, index) => {
    const inner = <><Icon name={itemIcons[item.kind]} /><span><span>{item.label}</span>{item.description && <small>{item.description}</small>}</span></>;
    return <li key={`${index}/${item.id}`} title={words.handoff.kinds[item.kind]}>{onOpen && (item.kind === "file" || item.kind === "branch") ? <button type="button" onClick={() => onOpen(item)}>{inner}</button> : inner}</li>;
  })}</ul>;
}

/** 换模型时两边是同一位，分得开的是厂家和型号。 */
const modelOf = ({ maker, model, name }: HandoffData["from"]) => [maker, model].filter(Boolean).join(" · ") || name;

/** 一次交接用的说法，`way` 是从谁到谁。只是问一句时，说的是问和答复；只换模型时，说的是从哪个模型到哪个模型。 */
export function handoffWords({ handoff: { asked, relay: moved, ...say } }: ReturnType<typeof useWords>, { asks, relay, from, to }: Pick<HandoffData, "asks" | "relay" | "from" | "to">) {
  if (relay) return { ...say, way: moved.line(modelOf(from), modelOf(to)), states: { ...say.states, offered: moved.offered(modelOf(to)), failed: moved.failed } };
  return asks ? { ...say, way: asked.line(from.name, to.name), outcome: asked.outcome, states: { ...say.states, returned: asked.returned, failed: asked.failed } } : { ...say, way: say.line(from.name, to.name) };
}

export interface HandoffCardProps extends RootProps<HTMLElement> {
  handoff: HandoffData;
  onAction?: (act: HandoffAct) => Handled;
  /** 提供哪些操作。不写就按状态给出合适的几个。 */
  actions?: HandoffAct[];
  onOpenItem?: (item: HandoffItem) => void;
  onOpenParticipant?: ConversationHandlers["onOpenParticipant"];
  onOpenLink?: ConversationHandlers["onOpenLink"];
  /** 给了，展开后就能去看它的回信是在哪里读的。 */
  onToReply?: () => void;
  defaultOpen?: boolean;
  size?: ConversationSize;
}

/** 一次交接，不管走到哪一步都是同样高的一行，所以交回时后面的字不动。没成的原因直接写在下面，其余点开看，截短的标题也在里面说全。 */
export function HandoffCard({ handoff, onAction, actions, onOpenItem, onOpenParticipant, onOpenLink, onToReply, defaultOpen = false, size, className, style, ref }: HandoffCardProps) {
  const words = useWords(), reading = useReadingWords(), scale = useSize(size), say = handoffWords(words, handoff), id = useId(), act = useAction(onAction), [pressed, setPressed] = useState<HandoffAct>();
  const { from, to, title, reason, note, items = [], state, outcome, progress, at, endedAt } = handoff, moving = state === "offered" || state === "working" || state === "waiting", wrong = state === "declined" || state === "failed";
  const [open, turn] = useFoldable("note", () => true, undefined, defaultOpen), choices = onAction ? actions ?? offered[state] : [];
  // Told again under the line only where the line cuts it short. That is settled as it opens, so nothing in the fold moves when the state changes.
  const line = useRef<HTMLElement>(null), [whole, setWhole] = useState(true), press = () => { if (!open && line.current) setWhole(line.current.scrollWidth > line.current.clientWidth); turn(); };
  // What is said of the work right now is closer than the name of its state. The mark still tells that one.
  const now = (moving || state === "needs-you") && reason && !handoff.relay ? reason : say.states[state], { way } = say;
  return <section style={style} ref={ref} className={cx("du-conversation du-conversation-handoff-line", className)} data-size={scale} data-state={state} data-relay={handoff.relay || undefined} aria-label={words.list([way, title, say.states[state]])}>
    <div className="du-conversation-handoff-head">
      <WorkLine said={title} open={open} controls={id} onTurn={press}>
        <StateMark state={marks[state]} label={now !== say.states[state]} />
        <span className="du-conversation-handoff-words" title={[way, title, now].join(" · ")}><span>{way}</span><b ref={line} data-part={whole ? undefined : "title"}>{title}</b>
          <span><span>{now}</span>{progress && moving && progress.total > 0 && <span aria-label={words.activity.progress(progress.done, progress.total)}>{words.of(progress.done, progress.total)}</span>}<Elapsed from={at} to={endedAt} live={state === "working"} /></span></span>
      </WorkLine>
      {choices.length > 0 && <div className="du-conversation-acts">{choices.map((one, n) => {
        const action = { busy: act.busy && pressed === one, disabled: act.busy && pressed !== one, onClick: () => { setPressed(one); void act.run(one); } };
        return one === "open" && choices.length === 1
          ? <IconButton key={one} size="xs" icon="external" label={say.acts[one]} {...action} />
          : <Button key={one} size="xs" variant={n === 0 && wrong ? "outline" : "ghost"} {...action}>{say.acts[one]}</Button>;
      })}</div>}
    </div>
    {wrong && outcome && !open && <p className="du-conversation-handoff-trouble">{previewText(outcome, 240)}</p>}
    <Problem>{act.error}</Problem>
    <Fold open={open} id={id}><div className="du-conversation-handoff-detail">
      <div className="du-conversation-handoff-way"><ParticipantMark who={from} size="xs" /><ParticipantName who={from} onOpen={onOpenParticipant} /><Icon name="arrowRight" size="sm" /><ParticipantMark who={to} size="xs" /><ParticipantName who={to} onOpen={onOpenParticipant} /></div>
      {whole && <h4 data-part="title">{title}</h4>}
      {note && <MessageProse part="note" text={note} onOpenLink={onOpenLink} size={scale} />}
      {items.length > 0 && <Items items={items} onOpen={onOpenItem} />}
      {/* What came back takes the place of what was said while it was awaited, so nothing above it moves. */}
      {reason && <p data-part="reason">{reason}</p>}
      {outcome && <div className="du-conversation-handoff-outcome"><h5>{wrong ? say.why : say.outcome}</h5><MessageProse part="outcome" text={outcome} onOpenLink={onOpenLink} size={scale} /></div>}
      {onToReply && <button type="button" className="du-conversation-goto" onClick={onToReply}><Icon name="arrowDown" size="sm" />{reading.toReply}</button>}
      {rowsOf([note, reason, outcome].filter(Boolean).join("\n")) > longFold && <FoldEnd id={id} onTurn={press} />}
    </div></Fold>
  </section>;
}

export interface HandoffTrailProps extends RootProps { stops: HandoffStop[]; current?: string; onOpen?: (stop: HandoffStop) => void; size?: ConversationSize }

/** 这件事依次经过谁的手。宽时横排，窄时竖排。 */
export function HandoffTrail({ stops, current, onOpen, size, className, style, ref }: HandoffTrailProps) {
  const words = useWords(), scale = useSize(size);
  return <div style={style} ref={ref} className={cx("du-conversation du-conversation-trail-room", className)} data-size={scale}><ol className="du-conversation-trail" aria-label={words.handoff.trail}>{stops.map(stop => {
    const inner = <><ParticipantMark who={stop.who} size="md" state={stop.state} /><span className="du-conversation-trail-words"><b>{stop.who.name}</b><small>{stop.title ?? stop.who.role}</small><small>{words.states[stop.state]}<Elapsed from={stop.startedAt} to={stop.endedAt} live={stop.state === "running"} /></small></span></>;
    return <li key={stop.id} aria-current={stop.id === current ? "step" : undefined} data-state={stop.state}>{onOpen ? <button type="button" onClick={() => onOpen(stop)}>{inner}</button> : <div>{inner}</div>}</li>;
  })}</ol></div>;
}

import { useState } from "react";
import { Empty } from "../../foundation/empty.tsx";
import { Badge } from "../../foundation/status.tsx";
import { Button } from "../../foundation/button.tsx";
import { Icon, type IconName, type IconSource } from "../../foundation/icon.tsx";
import type { Tone } from "../../foundation/utils.ts";
import { useTask } from "../core/hooks.ts";
import { clamp, compactNumber, percent } from "../core/text.ts";
import type { Actor, Awaitable, RootProps, TimeInput } from "../core/types.ts";
import { useContextWords } from "../core/words.tsx";
import { ActorMark, Meta, Section } from "../parts/basics.tsx";
import "../parts/parts.css";
import { ChoiceMenu } from "../../navigation/overlay/MenuButton.tsx";
import { RadioGroup } from "../../forms/choice/Choice.tsx";
import { Area } from "../../foundation/input.tsx";
import { Field } from "../../forms/field/Field.tsx";
import { Callout } from "../../foundation/feedback.tsx";
import { Timestamp } from "../../foundation/time.tsx";
import "./window.css";

export type HandoverState = "same" | "latest" | "new" | "lost";

export interface HandoverWay {
  id: string;
  label: string;
  description?: string;
  icon?: IconSource;
  /** 新来的能看到什么、看不到什么。 */
  parts: readonly { id: string; label: string; state: HandoverState; detail?: string }[];
  tokens?: number;
  blocked?: string;
}

export interface HandoverPreviewProps extends RootProps {
  ways: readonly HandoverWay[];
  targets: readonly (Actor & { blocked?: string })[];
  defaultTarget?: string;
  defaultNote?: string;
  onHandOver: (handover: { way: string; target: string; note: string }) => Awaitable;
  onCancel?: () => void;
}

const stateTone: Record<HandoverState, Tone> = { same: "neutral", latest: "success", new: "accent", lost: "warning" };

/** 交接之前先看清楚：接手的会看到什么、看不到什么，再留一句话。 */
export function HandoverPreview({ ways, targets, defaultTarget, defaultNote = "", onHandOver, onCancel, className, id }: HandoverPreviewProps) {
  const { handover: w, common } = useContextWords();
  const [way, setWay] = useState(ways.find((each) => !each.blocked)?.id);
  const [target, setTarget] = useState(defaultTarget ?? targets.find((each) => !each.blocked)?.id ?? "");
  const [note, setNote] = useState(defaultNote);
  const task = useTask();
  const now = ways.find((each) => each.id === way);
  const row = (part: HandoverWay["parts"][number]) => (
    <li key={part.id}><Icon name={part.state === "lost" ? "minus" : "check"} size="md" /><span className="du-context-grow"><span>{part.label}</span>{part.detail && <span className="du-context-note">{part.detail}</span>}</span>{part.state !== "lost" && <Badge tone={stateTone[part.state]}>{w.states[part.state]}</Badge>}</li>
  );
  const gets = now?.parts.filter((part) => part.state !== "lost") ?? [];
  const misses = now?.parts.filter((part) => part.state === "lost") ?? [];
  return (
    <Section id={id} className={className} title={w.title} description={w.hint}>
      {!targets.some((each) => !each.blocked) ? <Empty art={<Icon name="agent" size="xl" />} title={w.noTarget} /> : (
        <>
          <RadioGroup layout="cards" size="sm" aria-label={w.ways} columns={2} value={way} onChange={setWay} options={ways.map((each) => ({ value: each.id, label: each.label, description: each.description, icon: each.icon, disabledReason: each.blocked, note: each.tokens !== undefined && w.weight(compactNumber(each.tokens)) }))} />
          <div className="du-context-handover" aria-live="polite">
            <div><h3 className="du-context-label">{w.gets}</h3><ul>{gets.map(row)}</ul></div>
            {misses.length > 0 && <div data-lost><h3 className="du-context-label">{w.misses}</h3><ul>{misses.map(row)}</ul></div>}
          </div>
          <div className="du-context-row du-context-wrap"><span className="du-context-label">{w.to}</span><ChoiceMenu label={w.to} size="md" value={target} onChange={setTarget} options={targets.map((each) => ({ value: each.id, label: each.name, hint: each.role, icon: <ActorMark actor={each} size="xs" />, blocked: each.blocked }))} /></div>
          <Field label={w.note} hint={w.noteHint} optional>{(field) => <Area {...field} minRows={2} value={note} placeholder={w.notePlaceholder} onChange={setNote} />}</Field>
          {task.error && <Callout size="sm" tone="danger" live>{task.error}</Callout>}
          <div className="du-context-actions du-context-end">
            {onCancel && <Button variant="ghost" onClick={onCancel} disabled={task.pending}>{common.cancel}</Button>}
            <Button variant="solid" disabled={!way || !target} action={() => task.run(() => onHandOver({ way: way!, target, note: note.trim() }))}>{w.confirm}</Button>
          </div>
        </>
      )}
    </Section>
  );
}

export type FlowEvent = "compacted" | "handed" | "cleared" | "added";
export interface FlowPoint { id: string; tokens: number; at?: TimeInput; event?: FlowEvent; label?: string }

export interface ContextFlowProps extends RootProps {
  points: readonly FlowPoint[];
  limit?: number;
  compactAt?: number;
  onSelect?: (point: FlowPoint) => void;
}

const eventIcon: Record<FlowEvent, IconName> = { compacted: "layers", handed: "agent", cleared: "trash", added: "attach" };

/** 一次长对话里上下文的起落。方向键逐轮看，能看出每次整理腾出了多少。 */
export function ContextFlow({ points, limit, compactAt, onSelect, className, id }: ContextFlowProps) {
  const { flow: w, common } = useContextWords();
  const [picked, setPicked] = useState<number>();
  const at = clamp(picked ?? points.length - 1, 0, Math.max(0, points.length - 1));
  const point = points[at];
  const top = Math.max(limit ?? 0, ...points.map((each) => each.tokens), 1);
  if (!point) return <Section id={id} className={className} level={3} title={w.title}><p className="du-context-note">{w.empty}</p></Section>;
  const x = (index: number) => (points.length === 1 ? 50 : (index / (points.length - 1)) * 100);
  const y = (tokens: number) => 100 - (tokens / top) * 100;
  const line = points.map((each, index) => `${index ? "L" : "M"}${x(index)} ${y(each.tokens)}`).join("");
  return (
    <Section id={id} className={className} level={3} title={w.title} description={w.hint}>
      <div className="du-context-flow" role="slider" tabIndex={0} aria-label={w.title} aria-valuemin={1} aria-valuemax={points.length} aria-valuenow={at + 1}
        aria-valuetext={`${w.round(at + 1)}，${common.tokens(compactNumber(point.tokens))}${point.event ? `，${w.events[point.event]}` : ""}`}
        onPointerMove={(event) => { const box = event.currentTarget.getBoundingClientRect(); setPicked(Math.round(clamp((event.clientX - box.left) / box.width, 0, 1) * (points.length - 1))); }}
        onPointerLeave={() => setPicked(undefined)} onClick={() => onSelect?.(point)}
        onKeyDown={(event) => {
          const step = { ArrowLeft: -1, ArrowRight: 1, ArrowDown: -1, ArrowUp: 1 }[event.key];
          if (step) setPicked(clamp(at + step, 0, points.length - 1));
          else if (event.key === "Home") setPicked(0);
          else if (event.key === "End") setPicked(points.length - 1);
          else if (event.key === "Enter") onSelect?.(point);
          else return;
          event.preventDefault();
        }}>
        <svg viewBox="0 0 100 100" preserveAspectRatio="none" aria-hidden="true">
          {compactAt && <line x1="0" x2="100" y1={y(compactAt)} y2={y(compactAt)} className="du-context-flow-limit" />}
          <path d={`${line}L${x(points.length - 1)} 100L${x(0)} 100Z`} className="du-context-flow-fill" />
          <path d={line} className="du-context-flow-line" />
        </svg>
        {points.map((each, index) => each.event && <span key={each.id} className="du-context-flow-event" style={{ left: `${x(index)}%`, top: `${y(each.tokens)}%` }} title={w.events[each.event]}><Icon name={eventIcon[each.event]} size="xs" /></span>)}
        <span className="du-context-flow-at" style={{ left: `${x(at)}%`, top: `${y(point.tokens)}%` }} />
      </div>
      <Meta hidden>
        <span>{w.round(at + 1)}</span><span className="du-context-num">{common.tokens(compactNumber(point.tokens))}{limit && `（${percent(point.tokens, limit)}）`}</span>{point.event && <span>{w.events[point.event]}</span>}{point.label && <span>{point.label}</span>}{point.at !== undefined && <Timestamp at={point.at} />}
      </Meta>
    </Section>
  );
}

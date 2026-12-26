import type { RootProps } from "../../foundation/utils.ts";
import { useState } from "react";
import { Icon, type IconName } from "../../foundation/Icon.tsx";
import { clamp, compactNumber, percent } from "../core/text.ts";
import type { TimeInput } from "../core/types.ts";
import { useContextWords } from "../core/words.tsx";
import { Meta, Section } from "../parts/Basics.tsx";
import "../parts/parts.css";
import { Timestamp } from "../../foundation/Time.tsx";
import "./window.css";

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
export function ContextFlow({ points, limit, compactAt, onSelect, className,  }: ContextFlowProps) {
  const { flow: w, common } = useContextWords();
  const [picked, setPicked] = useState<number>();
  const at = clamp(picked ?? points.length - 1, 0, Math.max(0, points.length - 1));
  const point = points[at];
  const top = Math.max(limit ?? 0, ...points.map((each) => each.tokens), 1);
  if (!point) return <Section className={className} level={3} title={w.title}><p className="du-context-note">{w.empty}</p></Section>;
  const x = (index: number) => (points.length === 1 ? 50 : (index / (points.length - 1)) * 100);
  const y = (tokens: number) => 100 - (tokens / top) * 100;
  const line = points.map((each, index) => `${index ? "L" : "M"}${x(index)} ${y(each.tokens)}`).join("");
  return (
    <Section className={className} level={3} title={w.title} description={w.hint}>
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

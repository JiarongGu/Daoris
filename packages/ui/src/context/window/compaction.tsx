import { MeterTrack } from "../../foundation/meter.tsx";
import { useId, useState, type CSSProperties } from "react";
import { Empty } from "../../foundation/empty.tsx";
import { Badge } from "../../foundation/status.tsx";
import { Button } from "../../foundation/button.tsx";
import { Icon } from "../../foundation/icon.tsx";
import { cx } from "../../foundation/utils.ts";
import { useTask } from "../core/hooks.ts";
import { compactNumber, estimateTokens, percent } from "../core/text.ts";
import type { Awaitable, RootProps, TimeInput } from "../core/types.ts";
import { useContextWords } from "../core/words.tsx";
import { Fold, Meta, Section } from "../parts/basics.tsx";
import "../parts/parts.css";
import { ChoiceMenu } from "../../navigation/overlay/MenuButton.tsx";
import { Switch } from "../../forms/choice/Choice.tsx";
import { Area, RangeInput } from "../../foundation/input.tsx";
import { Field } from "../../forms/field/Field.tsx";
import { ProgressBar } from "../../foundation/loading.tsx";
import { Callout } from "../../foundation/feedback.tsx";
import { Timestamp } from "../../foundation/time.tsx";
import "./window.css";

export type CompactionFate = "keep" | "summarize" | "drop";

export interface CompactionItem {
  id: string;
  label: string;
  description?: string;
  tokens: number;
  fate: CompactionFate;
  /** 写成要点后大约多少。 */
  summarized?: number;
  /** 一定保留，写明原因，例如“项目指令”。 */
  locked?: string;
}

export type CompactionPhase =
  | { kind: "idle" }
  | { kind: "running"; progress?: number; step?: string }
  | { kind: "review"; summary: string }
  | { kind: "done"; before: number; after: number; at?: TimeInput };

export interface CompactionPanelProps extends RootProps {
  items: readonly CompactionItem[];
  limit?: number;
  phase: CompactionPhase;
  onFateChange?: (item: CompactionItem, fate: CompactionFate) => void;
  /** 整理时要特别记住什么。 */
  focus?: string;
  onFocusChange?: (focus: string) => void;
  onStart: (focus: string) => Awaitable;
  onStop?: () => Awaitable;
  /** 人看过并可能改过的要点。 */
  onApply?: (summary: string) => Awaitable;
  onUndo?: () => Awaitable;
  /** 自动整理。at 是占窗口的比例。 */
  auto?: { enabled: boolean; at: number };
  onAutoChange?: (auto: { enabled: boolean; at: number }) => Awaitable;
}

const afterOf = (item: CompactionItem) => item.locked || item.fate === "keep" ? item.tokens : item.fate === "drop" ? 0 : item.summarized ?? Math.round(item.tokens * 0.12);

/** 整理上下文：先看会留下什么，再整理，再核对要点，最后还能恢复。 */
export function CompactionPanel({ items, limit, phase, onFateChange, focus, onFocusChange, onStart, onStop, onApply, onUndo, auto, onAutoChange, className, id }: CompactionPanelProps) {
  const { compaction: w, common } = useContextWords();
  const [own, setOwn] = useState("");
  const [edited, setEdited] = useState<{ from: string; text: string }>();
  const range = useId();
  const task = useTask();
  const wish = focus ?? own;
  const before = items.reduce((sum, item) => sum + item.tokens, 0);
  const after = items.reduce((sum, item) => sum + afterOf(item), 0);
  const scale = Math.max(limit ?? before, before, 1);
  const summary = phase.kind === "review" ? (edited?.from === phase.summary ? edited.text : phase.summary) : "";
  const start = () => task.run(() => onStart(wish.trim()));
  return (
    <Section id={id} className={className} title={w.title} description={w.hint}>
      {task.error && <Callout size="sm" tone="danger" live>{task.error}</Callout>}
      {phase.kind === "done" && <Callout size="sm" tone="success" live title={w.doneTitle} actions={onUndo && <Button size="sm" icon="undo" action={() => task.run(onUndo)}>{w.undo}</Button>}>{w.doneText(common.tokens(compactNumber(phase.before)), common.tokens(compactNumber(phase.after)))}{phase.at !== undefined && <>，<Timestamp at={phase.at} /></>}</Callout>}
      {phase.kind === "running" && (
        <div className="du-context-panel du-context-pad du-context-stack" role="status">
          <div className="du-context-row du-context-between"><span className="du-context-strong">{w.running}</span>{onStop && <Button size="sm" icon="stop" action={() => task.run(onStop)}>{w.stop}</Button>}</div>
          <ProgressBar size="sm" max={1} label={w.running} value={phase.progress} />
          {phase.step && <p className="du-context-note">{phase.step}</p>}
        </div>
      )}
      {phase.kind === "review" && (
        <div className="du-context-stack">
          <Field label={w.review} hint={w.reviewHint} action={`${common.about} ${common.tokens(compactNumber(estimateTokens(summary)))}`}>{(field) => <Area {...field} minRows={6} maxRows={16} value={summary} onChange={(next) => setEdited({ from: phase.summary, text: next })} />}</Field>
          <div className="du-context-actions du-context-end">
            <Button size="sm" variant="ghost" icon="refresh" action={start}>{w.redo}</Button>
            {onApply && <Button size="sm" variant="solid" disabled={!summary.trim()} action={() => task.run(() => onApply(summary.trim()))}>{w.apply}</Button>}
          </div>
        </div>
      )}
      {phase.kind === "idle" && (items.length === 0 ? <Empty art={<Icon name="layers" size="xl" />} title={w.nothing} /> : (
        <>
          <div className="du-context-compare">
            {([[w.before, before], [w.after, after]] as const).map(([label, tokens], at) => (
              <div key={label}><span className="du-context-note">{label}</span><MeterTrack label={label} share={tokens / scale} tone={at ? "accent" : "neutral"} text={compactNumber(tokens)} /><span className="du-context-num du-context-small">{compactNumber(tokens)}{limit && <span className="du-context-faint">（{percent(tokens, limit)}）</span>}</span></div>
            ))}
            <Badge tone="success">{w.saves(common.tokens(compactNumber(before - after)))}</Badge>
          </div>
          <ul className="du-context-lines">
            {items.map((item) => (
              <li key={item.id} className="du-context-fate" data-fate={item.locked ? "keep" : item.fate}>
                <div className="du-context-grow"><div className="du-context-clip">{item.label}</div>{(item.locked ?? item.description) && <p className="du-context-note">{item.locked ?? item.description}</p>}</div>
                <span className="du-context-num du-context-small du-context-faint">{compactNumber(item.tokens)}{afterOf(item) !== item.tokens && <> → <b>{compactNumber(afterOf(item))}</b></>}</span>
                {item.locked || !onFateChange ? <Badge icon={item.locked ? "lock" : undefined}>{w.fates[item.locked ? "keep" : item.fate]}</Badge>
                  : <ChoiceMenu variant="ghost" align="end" label={w.fateFor(item.label)} value={item.fate} onChange={(fate) => onFateChange(item, fate)} options={(["keep", "summarize", "drop"] as const).map((value) => ({ value, label: w.fates[value] }))} />}
              </li>
            ))}
          </ul>
          <Field label={w.focus} optional>{(field) => <Area {...field} minRows={2} maxRows={6} placeholder={w.focusPlaceholder} value={wish} onChange={(next) => { if (focus === undefined) setOwn(next); onFocusChange?.(next); }} />}</Field>
          <div className="du-context-actions du-context-end"><Button variant="solid" disabledReason={before - after <= 0 ? w.nothing : undefined} action={start}>{w.start}</Button></div>
        </>
      ))}
      {auto && (
        <div className="du-context-stack">
          <Switch trailing label={w.auto} description={w.autoHint(percent(auto.at, 1))} checked={auto.enabled} disabled={!onAutoChange} onChange={(enabled) => void task.run(() => onAutoChange?.({ ...auto, enabled }))} />
        {auto.enabled && onAutoChange && (
          <div className="du-context-row du-context-threshold">
            <label htmlFor={range} className="du-context-note">{w.threshold}</label>
            <RangeInput id={range} min={0.5} max={0.95} step={0.05} value={auto.at} aria-valuetext={percent(auto.at, 1)} style={{ "--_hue": "var(--du-accent)", "--_at": `${((auto.at - 0.5) / 0.45) * 100}%` } as CSSProperties} onChange={(next) => void onAutoChange({ ...auto, at: next })} />
            <span className="du-context-num du-context-small">{percent(auto.at, 1)}</span>
          </div>
        )}
        </div>
      )}
    </Section>
  );
}

export interface CompactionMarkProps extends RootProps {
  reason: "auto" | "manual" | "handover";
  before: number;
  after: number;
  at?: TimeInput;
  /** 留下的要点。 */
  summary?: string;
  /** 原文保留的几样。 */
  kept?: readonly string[];
  onUndo?: () => Awaitable;
}

/** 对话里的一道分界：从这里往前，智能体看到的是要点。 */
export function CompactionMark({ reason, before, after, at, summary, kept = [], onUndo, className, id }: CompactionMarkProps) {
  const { compaction: w, common } = useContextWords();
  const task = useTask();
  return (
    <div id={id} role="note" className={cx("du-context", "du-context-compacted", className)}>
      <div className="du-context-compacted-line"><span><Icon name="layers" size="sm" />{w.mark[reason]}<span className="du-context-faint du-context-num">{compactNumber(before)} → {compactNumber(after)}</span>{at !== undefined && <Timestamp at={at} className="du-context-faint" />}</span></div>
      {(summary || kept.length > 0) && (
        <Fold summary={w.markSummary} className="du-context-compacted-fold">
          <div className="du-context-revision-text du-context-stack du-context-stack-tight">
            {summary && <div className="du-context-text">{summary}</div>}
            {kept.length > 0 && <Meta><span>{w.keptWhole}</span>{kept.map((each) => <span key={each}>{each}</span>)}</Meta>}
            {onUndo && <div><Button size="xs" variant="ghost" icon="undo" action={() => task.run(onUndo)}>{w.undo}</Button></div>}
            {task.error && <Callout size="sm" tone="danger" live>{task.error}</Callout>}
          </div>
        </Fold>
      )}
      <span className="du-foundation-hidden">{w.doneText(common.tokens(String(before)), common.tokens(String(after)))}</span>
    </div>
  );
}

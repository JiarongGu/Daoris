import { useState, type ReactNode } from "react";
import { Empty } from "../../foundation/empty.tsx";
import { Badge } from "../../foundation/status.tsx";
import { Button, CopyButton } from "../../foundation/button.tsx";
import { Icon, type IconName } from "../../foundation/icon.tsx";
import { cx, isComposing, type Tone } from "../../foundation/utils.ts";
import { useTask } from "../core/hooks.ts";
import type { Actor, Awaitable, LoadStatus, Origin, RootProps, Scope, TimeInput } from "../core/types.ts";
import { useContextWords } from "../core/words.tsx";
import { ActorName, Fold, Load, Meta, originIcon, ScopeTag, scopeIcon, Section } from "../parts/basics.tsx";
import "../parts/parts.css";
import "../knowledge/knowledge.css";
import { ChoiceMenu } from "../../navigation/overlay/MenuButton.tsx";
import { Checkbox, Switch } from "../../forms/choice/Choice.tsx";
import { ConfirmDialog, Dialog } from "../../navigation/overlay/Dialog.tsx";
import { Area } from "../../foundation/input.tsx";
import { Field } from "../../forms/field/Field.tsx";
import { Callout } from "../../foundation/feedback.tsx";
import { Timestamp } from "../../foundation/time.tsx";
import "./memory.css";

export interface MemorySummarySection { id: string; title: string; text: string; /** 由几条记忆整理而来。 */ sources?: number }

export interface MemorySummaryProps extends RootProps {
  sections: readonly MemorySummarySection[];
  status?: LoadStatus;
  error?: string;
  onRetry?: () => void;
  updatedAt?: TimeInput;
  /** 概要之后又新增的记忆数。 */
  behind?: number;
  /** 直接说要改什么，由智能体去改相应的记忆。 */
  onAsk?: (request: string) => Awaitable;
  onRefresh?: () => Awaitable;
  onOpenSection?: (section: MemorySummarySection) => void;
}

/** 对一个人的了解，写成几段话。不满意就直接说，不用一条条翻。 */
export function MemorySummary({ sections, status = "ready", error, onRetry, updatedAt, behind = 0, onAsk, onRefresh, onOpenSection, className, id }: MemorySummaryProps) {
  const { summary: w } = useContextWords();
  const [text, setText] = useState("");
  const ask = useTask();
  const refresh = useTask();
  const send = () => { if (text.trim() && onAsk) void ask.run(() => onAsk(text.trim())).then((done) => { if (done) setText(""); }); };
  return (
    <Section id={id} className={className} title={w.title} description={w.hint} actions={onRefresh && <Button size="sm" variant="ghost" icon="refresh" busyLabel={w.refreshing} action={() => refresh.run(onRefresh)}>{w.refresh}</Button>}>
      {behind > 0 && <Callout size="sm" tone="info">{w.stale(behind)}</Callout>}
      {refresh.error && <Callout size="sm" tone="danger" live>{refresh.error}</Callout>}
      <Load status={status} filled={sections.length > 0} error={error} onRetry={onRetry}>
        {sections.length === 0 ? <Empty art={<Icon name="person" size="xl" />} title={w.empty} description={w.emptyHint} /> : (
          <div className="du-context-panel du-context-about" aria-busy={ask.pending || refresh.pending || undefined}>
            {sections.map((section) => (
              <section key={section.id}>
                <h3>{section.title}</h3>
                <p className="du-context-text">{section.text}</p>
                {section.sources !== undefined && (onOpenSection ? <button type="button" className="du-context-link du-context-small" onClick={() => onOpenSection(section)}>{w.sources(section.sources)}</button> : <span className="du-context-faint du-context-small">{w.sources(section.sources)}</span>)}
              </section>
            ))}
            {updatedAt !== undefined && <Timestamp at={updatedAt} prefix={`${w.updated} `} className="du-context-faint du-context-small" />}
          </div>
        )}
      </Load>
      {onAsk && (
        <form className="du-context-ask" onSubmit={(event) => { event.preventDefault(); event.stopPropagation(); send(); }}>
          <Area aria-label={w.ask} minRows={1} maxRows={6} value={text} readOnly={ask.pending} placeholder={w.askPlaceholder} onChange={setText}
            onKeyDown={(event) => { if (event.key === "Enter" && !event.shiftKey && !isComposing(event)) { event.preventDefault(); send(); } }} />
          <Button type="submit" variant="solid" disabled={!text.trim()} busy={ask.pending}>{w.send}</Button>
        </form>
      )}
      {ask.error && <Callout size="sm" tone="danger" live>{ask.error}</Callout>}
    </Section>
  );
}

export interface MemorySettings {
  enabled: boolean;
  /** 自己从对话里提炼。 */
  learn?: boolean;
  /** 自己学到的先给人看过。 */
  review?: boolean;
  /** 需要时查以前的对话。 */
  history?: boolean;
  /** 不同厂家的智能体共用。 */
  share?: boolean;
}

export interface MemoryControlsProps extends RootProps {
  settings: MemorySettings;
  /** 只改一项。没有在 settings 里给出的项不会出现。 */
  onChange: (change: Partial<MemorySettings>) => Awaitable;
  onImport?: () => void;
  onExport?: () => Awaitable;
  onReset?: () => Awaitable;
  /** 某一项由上级决定，写明原因。 */
  locked?: Partial<Record<keyof MemorySettings, string>>;
}

/** 记忆的几个开关，以及导入、导出和清空。关掉总开关时其余的跟着停下，但选择会留着。 */
export function MemoryControls({ settings, onChange, onImport, onExport, onReset, locked = {}, className, id }: MemoryControlsProps) {
  const { controls: w } = useContextWords();
  const [asking, setAsking] = useState(false);
  const task = useTask();
  const row = (key: keyof MemorySettings, label: string, hint: string) => settings[key] !== undefined && (
    <Switch key={key} trailing label={label} description={locked[key] ?? hint} checked={Boolean(settings[key])} disabled={Boolean(locked[key]) || (key !== "enabled" && !settings.enabled)} onChange={(on) => void task.run(() => onChange({ [key]: on }))} />
  );
  return (
    <Section id={id} className={className} title={w.title}>
      {task.error && <Callout size="sm" tone="danger" live>{task.error}</Callout>}
      <div className="du-context-panel du-context-switches">
        {row("enabled", w.enabled, w.enabledHint)}
        {row("learn", w.learn, w.learnHint)}
        {settings.learn !== false && row("review", w.review, w.reviewHint)}
        {row("history", w.history, w.historyHint)}
        {row("share", w.share, w.shareHint)}
      </div>
      <div className="du-context-actions">
        {onImport && <Button size="sm" icon="download" onClick={onImport}>{w.importIt}</Button>}
        {onExport && <Button size="sm" icon="upload" action={() => task.run(onExport)}>{w.exportIt}</Button>}
        <span className="du-context-grow" />
        {onReset && <Button size="sm" variant="ghost" tone="danger" onClick={() => setAsking(true)}>{w.reset}</Button>}
      </div>
      {asking && onReset && <ConfirmDialog open title={w.resetAsk} confirmLabel={w.reset} tone="danger" word={w.resetWord} onOpenChange={() => setAsking(false)} onConfirm={onReset}>{w.resetNote}</ConfirmDialog>}
    </Section>
  );
}

/** 把一段粘贴来的文字拆成一条条：每行一条，去掉项目符号、编号和小标题。 */
export function parseMemories(text: string): string[] {
  const seen = new Set<string>();
  return text.split(/\r?\n/u).map((line) => line.trim())
    .filter((line) => line && !/^#{1,6}\s/u.test(line) && !/^(```|---|\*\*[^*]+\*\*[:：]?$)/u.test(line) && !/^[^，。,.;；]{1,14}[:：]$/u.test(line))
    .map((line) => line.replace(/^(?:[-*•·–—]|\d{1,3}[.)、．]|[（(]\d{1,3}[)）]|\[[ x]\])\s*/iu, "").replace(/\*\*/gu, "").trim())
    .filter((line) => line.length > 1 && !seen.has(line) && Boolean(seen.add(line)));
}

export interface MemoryImportDialogProps {
  scopes: readonly Scope[];
  /** 已经记过的，会默认不选。 */
  isKnown?: (text: string) => boolean;
  onImport: (texts: string[], scope: Scope) => Awaitable;
  onClose: () => void;
}

/** 从别的助手搬记忆：给出该问的话，贴回答案，逐条挑过再导入。 */
export function MemoryImportDialog({ scopes, isKnown, onImport, onClose }: MemoryImportDialogProps) {
  const { transfer: w, common } = useContextWords();
  const [text, setText] = useState("");
  const [found, setFound] = useState<{ text: string; known: boolean; on: boolean }[]>();
  const [at, setAt] = useState("0");
  const task = useTask();
  const picked = found?.filter((each) => each.on) ?? [];
  const scope = scopes[Number(at)];
  const read = () => setFound(parseMemories(text).map((each) => { const known = Boolean(isKnown?.(each)); return { text: each, known, on: !known }; }));
  const submit = () => {
    if (!found) { if (text.trim()) read(); return; }
    if (picked.length && scope) void task.run(() => onImport(picked.map((each) => each.text), scope)).then((done) => { if (done) onClose(); });
  };
  return (
    <Dialog open className="du-context" title={w.title} description={w.hint} onOpenChange={onClose} busy={task.pending} error={task.error} dirty={Boolean(text.trim())} onSubmit={submit}
      footer={found
        ? <><Button variant="ghost" onClick={() => setFound(undefined)} disabled={task.pending}>{w.back}</Button><Button type="submit" variant="solid" busy={task.pending} disabled={picked.length === 0}>{w.confirm(picked.length)}</Button></>
        : <><Button onClick={onClose}>{common.cancel}</Button><Button type="submit" variant="solid" disabled={!text.trim()}>{w.read}</Button></>}>
      {!found ? (
        <div className="du-context-stack">
          <div className="du-context-panel du-context-pad du-context-stack du-context-stack-tight">
            <div className="du-context-row du-context-between"><span className="du-context-strong">{w.askTitle}</span><CopyButton value={w.prompt} /></div>
            <p className="du-context-note">{w.ask}</p>
            <blockquote className="du-context-quote">{w.prompt}</blockquote>
          </div>
          <Field label={w.paste}>{(field) => <Area {...field} data-autofocus="" minRows={6} maxRows={12} value={text} placeholder={w.pastePlaceholder} onChange={setText} />}</Field>
        </div>
      ) : found.length === 0 ? <Empty art={<Icon name="search" size="xl" />} title={w.none} /> : (
        <div className="du-context-stack">
          <div className="du-context-row du-context-between du-context-wrap">
            <Checkbox size="sm" aria-label={common.selectAll} label={w.found(found.length)} checked={picked.length === found.length} mixed={picked.length > 0} onChange={(on) => setFound(found.map((each) => ({ ...each, on })))} />
            {scopes.length > 1 && <span className="du-context-row du-context-small"><span className="du-context-faint">{w.scope}</span><ChoiceMenu label={w.scope} align="end" value={at} onChange={setAt} options={scopes.map((each, index) => ({ value: String(index), label: each.label ?? common.scope[each.kind], icon: scopeIcon[each.kind] }))} /></span>}
          </div>
          <ul className="du-context-lines du-context-import">{found.map((each, index) => <li key={each.text}><Checkbox size="sm" aria-label={each.text} checked={each.on} onChange={(on) => setFound(found.map((other, i) => (i === index ? { ...other, on } : other)))} label={<><span className="du-context-grow">{each.text}</span>{each.known && <Badge>{w.duplicate}</Badge>}</>} /></li>)}</ul>
        </div>
      )}
    </Dialog>
  );
}

export type ImpactState = "unknown" | "checking" | "fine" | "wrong" | "skipped";
export interface ImpactedWork { origin: Origin; state: ImpactState; /** 当时用的说法。 */ used?: string; note?: string }

export interface MemoryImpactProps extends RootProps {
  works: readonly ImpactedWork[];
  onRecheck?: (works: ImpactedWork[]) => Awaitable;
  onSkip?: (work: ImpactedWork) => Awaitable;
  onOpen?: (work: ImpactedWork) => void;
}

const impactTone: Record<ImpactState, Tone> = { unknown: "neutral", checking: "info", fine: "success", wrong: "danger", skipped: "neutral" };

/** 改正一条之后，哪些工作用过旧的说法。只说用过，不替人断定结果错了。 */
export function MemoryImpact({ works, onRecheck, onSkip, onOpen, className, id }: MemoryImpactProps) {
  const { impact: w } = useContextWords();
  const task = useTask();
  const waiting = works.filter((work) => work.state === "unknown");
  return (
    <Section id={id} className={className} level={3} title={w.title} description={works.length > 0 && w.hint} actions={onRecheck && waiting.length > 1 && <Button size="sm" icon="refresh" action={() => task.run(() => onRecheck(waiting))}>{w.all}</Button>}>
      {task.error && <Callout size="sm" tone="danger" live>{task.error}</Callout>}
      {works.length === 0 ? <p className="du-context-note">{w.none}</p> : (
        <ul className="du-context-lines">
          {works.map((work) => (
            <li key={work.origin.id} className="du-context-impact">
              <Icon name={originIcon[work.origin.kind]} size="md" className="du-context-faint" />
              <div className="du-context-grow">
                {onOpen ? <button type="button" className="du-context-link" onClick={() => onOpen(work)}>{work.origin.title}</button> : work.origin.title}
                <Meta>{work.origin.by && <ActorName actor={work.origin.by} mark={false} />}{work.origin.at !== undefined && <Timestamp at={work.origin.at} />}{work.used && <span>{w.used}“{work.used}”</span>}</Meta>
                {work.note && <p className="du-context-note">{work.note}</p>}
              </div>
              <Badge tone={impactTone[work.state]}>{w[work.state]}</Badge>
              {work.state === "unknown" && <div className="du-context-row">{onRecheck && <Button size="xs" action={() => task.run(() => onRecheck([work]))}>{w.recheck}</Button>}{onSkip && <Button size="xs" variant="ghost" action={() => task.run(() => onSkip(work))}>{w.skipped}</Button>}</div>}
            </li>
          ))}
        </ul>
      )}
    </Section>
  );
}

export interface MethodTrial {
  id: string;
  title: string;
  text: string;
  stage: "trial" | "adopted" | "retired";
  wins: number;
  losses: number;
  /** 证据够不够推广，由宿主说。 */
  ready?: boolean;
  /** 还要试到几次才好判断。 */
  needed?: number;
  /** 和原来比，例如“返工从 3 次降到 1 次”。 */
  against?: string;
  evidence?: readonly Origin[];
  by?: Actor;
  scope?: Scope;
}

export interface MethodTrialsProps extends RootProps {
  methods: readonly MethodTrial[];
  onAdopt?: (method: MethodTrial) => Awaitable;
  onRetire?: (method: MethodTrial) => Awaitable;
  onOpenEvidence?: (origin: Origin, method: MethodTrial) => void;
}

/** 新的做法先试再推广。证据够了才说可以推广，不够就说还差几次。 */
export function MethodTrials({ methods, onAdopt, onRetire, onOpenEvidence, className, id }: MethodTrialsProps) {
  const { methods: w } = useContextWords();
  const task = useTask();
  return (
    <Section id={id} className={className} title={w.title} description={w.hint}>
      {task.error && <Callout size="sm" tone="danger" live>{task.error}</Callout>}
      {methods.length === 0 ? <Empty art={<Icon name="tool" size="xl" />} title={w.empty} description={w.emptyHint} /> : (
        <ul className="du-context-methods">
          {methods.map((method) => {
            const tried = method.wins + method.losses;
            const missing = Math.max(0, (method.needed ?? tried) - tried);
            const good = missing === 0 && !!method.ready;
            return (
              <li key={method.id} className="du-context-panel du-context-pad du-context-stack" data-stage={method.stage}>
                <div className="du-context-row du-context-wrap"><h3 className="du-context-strong du-context-grow">{method.title}</h3><Badge tone={method.stage === "adopted" ? "success" : method.stage === "trial" ? "accent" : "neutral"}>{w.stages[method.stage]}</Badge></div>
                <p className="du-context-text">{method.text}</p>
                <div className="du-context-tries" role="img" aria-label={`${w.wins(method.wins)}，${w.losses(method.losses)}`}>{Array.from({ length: tried + (method.stage === "trial" ? missing : 0) }, (_, at) => <i key={at} data-kind={at < method.wins ? "win" : at < tried ? "loss" : "open"} />)}</div>
                <Meta>
                  <span>{w.wins(method.wins)}</span>{method.losses > 0 && <span>{w.losses(method.losses)}</span>}
                  {method.stage === "trial" && <span className={good ? "du-context-good" : undefined}>{missing > 0 ? w.notYet(missing) : good ? w.ready : w.weak}</span>}
                  {method.by && <ActorName actor={method.by} />}{method.scope && <ScopeTag scope={method.scope} />}
                </Meta>
                {method.against && <p className="du-context-note">{w.against}，{method.against}</p>}
                {method.evidence && method.evidence.length > 0 && <Fold summary={`${w.evidence}（${method.evidence.length}）`}><ul className="du-context-stack du-context-stack-tight">{method.evidence.map((origin) => <li key={origin.id} className="du-context-row du-context-small"><Icon name={originIcon[origin.kind]} size="sm" className="du-context-faint" />{onOpenEvidence ? <button type="button" className="du-context-link" onClick={() => onOpenEvidence(origin, method)}>{origin.title}</button> : origin.title}{origin.note && <span className="du-context-faint">{origin.note}</span>}</li>)}</ul></Fold>}
                {method.stage !== "retired" && (onAdopt || onRetire) && (
                  <div className="du-context-actions du-context-end">
                    {onRetire && <Button size="sm" variant="ghost" action={() => task.run(() => onRetire(method))}>{w.retire}</Button>}
                    {onAdopt && method.stage === "trial" && <Button size="sm" variant={good ? "solid" : "outline"} action={() => task.run(() => onAdopt(method))}>{w.adopt}</Button>}
                  </div>
                )}
              </li>
            );
          })}
        </ul>
      )}
    </Section>
  );
}

export interface SelfRule {
  id: string;
  text: string;
  by: Actor;
  at?: TimeInput;
  /** 它当时为什么这么定。 */
  reason?: string;
  effects?: { blocked?: number; asked?: number; slowed?: number };
  examples?: readonly Origin[];
  /** 宿主判断管得太宽。 */
  excessive?: boolean;
  /** 人已经认可。 */
  kept?: boolean;
}

export interface SelfRuleReviewProps extends RootProps {
  rules: readonly SelfRule[];
  onKeep: (rule: SelfRule) => Awaitable;
  onNarrow: (rule: SelfRule, text: string) => Awaitable;
  onDrop: (rule: SelfRule) => Awaitable;
  onOpen?: (origin: Origin, rule: SelfRule) => void;
  children?: ReactNode;
}

const effectIcon: Record<"blocked" | "asked" | "slowed", IconName> = { blocked: "ban", asked: "help", slowed: "clock" };

/** 智能体给自己立的规矩，以及因此没做成、多问了什么。过头的可以放宽，也可以撤掉。 */
export function SelfRuleReview({ rules, onKeep, onNarrow, onDrop, onOpen, children, className, id }: SelfRuleReviewProps) {
  const { rules: w, common } = useContextWords();
  const [editing, setEditing] = useState<{ id: string; text: string }>();
  const task = useTask();
  return (
    <Section id={id} className={className} title={w.title} description={w.hint}>
      {children}
      {task.error && <Callout size="sm" tone="danger" live>{task.error}</Callout>}
      {rules.length === 0 ? <Empty art={<Icon name="flag" size="xl" />} title={w.empty} /> : (
        <ul className="du-context-lines">
          {rules.map((rule) => {
            const draft = editing?.id === rule.id ? editing : undefined;
            const effects = (["blocked", "asked", "slowed"] as const).filter((key) => rule.effects?.[key]);
            return (
              <li key={rule.id} className={cx("du-context-pad", "du-context-stack", "du-context-stack-tight")}>
                <div className="du-context-row du-context-wrap"><p className="du-context-strong du-context-grow">{rule.text}</p>{rule.excessive && !rule.kept && <Badge tone="warning" icon="warning">{w.excessive}</Badge>}{rule.kept && <Badge tone="success" icon="check">{w.kept}</Badge>}</div>
                <Meta><ActorName actor={rule.by} /><span>{w.made}</span>{rule.at !== undefined && <Timestamp at={rule.at} />}</Meta>
                {rule.reason && <p className="du-context-note">{rule.reason}</p>}
                {effects.length > 0 && <div className="du-context-actions">{effects.map((key) => <Badge key={key} icon={effectIcon[key]}>{w.effects[key](rule.effects![key]!)}</Badge>)}</div>}
                {rule.examples && rule.examples.length > 0 && <Fold summary={w.examples}><ul className="du-context-stack du-context-stack-tight">{rule.examples.map((origin) => <li key={origin.id} className="du-context-small">{onOpen ? <button type="button" className="du-context-link" onClick={() => onOpen(origin, rule)}>{origin.title}</button> : origin.title}{origin.note && <span className="du-context-faint">　{origin.note}</span>}</li>)}</ul></Fold>}
                {draft ? (
                  <form className="du-context-stack du-context-stack-tight" onSubmit={(event) => { event.preventDefault(); event.stopPropagation(); if (draft.text.trim() && draft.text.trim() !== rule.text) void task.run(() => onNarrow(rule, draft.text.trim())).then((done) => { if (done) setEditing(undefined); }); }}
                    onKeyDown={(event) => { if (event.key === "Escape" && !isComposing(event)) { event.stopPropagation(); setEditing(undefined); } }}>
                    <Area autoFocus aria-label={w.narrowLabel} value={draft.text} onChange={(next) => setEditing({ id: rule.id, text: next })} />
                    <div className="du-context-actions du-context-end"><Button size="sm" variant="ghost" onClick={() => setEditing(undefined)}>{common.cancel}</Button><Button size="sm" type="submit" variant="solid" busy={task.pending} disabled={!draft.text.trim() || draft.text.trim() === rule.text}>{w.save}</Button></div>
                  </form>
                ) : (
                  <div className="du-context-actions du-context-end">
                    {!rule.kept && <Button size="sm" variant="ghost" action={() => task.run(() => onKeep(rule))}>{w.keep}</Button>}
                    <Button size="sm" onClick={() => setEditing({ id: rule.id, text: rule.text })}>{w.narrow}</Button>
                    <Button size="sm" tone="danger" action={() => task.run(() => onDrop(rule))}>{w.drop}</Button>
                  </div>
                )}
              </li>
            );
          })}
        </ul>
      )}
    </Section>
  );
}

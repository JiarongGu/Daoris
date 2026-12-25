import { useEffect, useRef, useState, type CSSProperties, type ReactNode } from "react";
import { useAct } from "../core/act.ts";
import { Button, cx, Icon, IconButton, isComposing, useControlled, type IconSource } from "../core/foundation.ts";
import { Floating } from "../core/overlay.tsx";
import type { Area, ContentTarget, Rect, Revision, RevisionRequest } from "../types.ts";
import { useArtifactWords } from "../words.tsx";
import { areaBetween, nudgeArea } from "./selection.ts";
import { Menu } from "../../navigation/overlay/Menu.tsx";
import { Timestamp } from "../../foundation/time.tsx";
import "./ask.css";

const targetIcons = { text: "text", element: "target", area: "expand", slide: "monitor", lines: "code" } as const;

/** 一块选中的内容，做成一枚小标签。 */
export function TargetChip({ target, onRemove, onReveal }: { target: ContentTarget; onRemove?: (() => void) | undefined; onReveal?: (() => void) | undefined }) {
  const t = useArtifactWords();
  const inner = <><Icon name={targetIcons[target.kind]} size="sm" /><span>{target.label}</span>{target.text && target.text !== target.label && <q>{target.text}</q>}</>;
  return (
    <span className="du-artifacts-target">
      {onReveal ? <button type="button" title={target.locator ?? target.text} onClick={onReveal}>{inner}</button> : <span title={target.locator ?? target.text}>{inner}</span>}
      {onRemove && <IconButton icon="close" label={t.ask.removeTarget(target.label)} size="xs" hint={false} onClick={onRemove} />}
    </span>
  );
}

export interface QuickAction {
  id: string;
  label: string;
  icon?: IconSource;
  /** 真正交给助手的话；不给就用 label。 */
  prompt?: string;
}

export interface SelectionAskProps {
  /** 选中的内容。 */
  target: ContentTarget;
  /** 选区在视口里的位置，工具条贴着它。 */
  rect: Rect;
  /** 快捷动作，前三个直接显示，其余收进菜单。 */
  actions?: readonly QuickAction[] | undefined;
  onAsk: (request: RevisionRequest) => unknown;
  /** 先留批注，之后一起处理。 */
  onAnnotate?: ((target: ContentTarget) => void) | undefined;
  /** 带到对话里接着聊。 */
  onQuote?: ((target: ContentTarget) => void) | undefined;
  onClose: () => void;
  /** 直接从写要求开始。 */
  defaultAsking?: boolean | undefined;
}

/** 选中内容旁边的工具条：一按就改，或者写一句想怎么改。 */
export function SelectionAsk({ target, rect, actions = [], onAsk, onAnnotate, onQuote, onClose, defaultAsking = false }: SelectionAskProps) {
  const t = useArtifactWords();
  const [asking, setAsking] = useState(defaultAsking);
  const [text, setText] = useState("");
  const act = useAct(onAsk);
  const send = async (request: RevisionRequest) => { if (await act.run(request)) onClose(); };
  const quick = (action: QuickAction) => void send({ text: action.prompt ?? action.label, targets: [target], action: action.id });
  const rest = actions.slice(3);

  return (
    <Floating key={asking ? "ask" : "bar"} anchor={() => rect} side="top" align="center" gap={8} focus={asking ? "first" : "none"} role={asking ? "dialog" : "toolbar"} label={asking ? t.ask.title : t.ask.toolbar}
      className={asking ? "du-artifacts-ask" : "du-artifacts-askbar"} onClose={onClose}
      onPointerDown={(event) => { if (!asking && !(event.target as HTMLElement).closest("textarea, input")) event.preventDefault(); }}>
      {asking ? (
        <>
          <TargetChip target={target} />
          <textarea data-autofocus rows={2} value={text} aria-label={t.ask.placeholder} placeholder={t.ask.placeholder} readOnly={act.busy} onChange={(event) => { setText(event.target.value); act.clear(); }}
            onKeyDown={(event) => {
              if (event.key !== "Enter" || event.shiftKey || isComposing(event)) return;
              event.preventDefault();
              if (text.trim()) void send({ text: text.trim(), targets: [target] });
            }} />
          {act.problem && <p role="alert">{act.problem}</p>}
          <div className="du-artifacts-ask-foot">
            {actions.slice(0, 3).map((action) => <Button key={action.id} size="xs" variant="soft" disabled={act.busy} onClick={() => quick(action)}>{action.label}</Button>)}
            <IconButton icon="arrowUp" label={t.ask.send} shortcut="enter" variant="solid" size="sm" round busy={act.busy} disabled={!text.trim()} onClick={() => void send({ text: text.trim(), targets: [target] })} />
          </div>
        </>
      ) : (
        <>
          <Button size="sm" variant="ghost" tone="accent" icon="sparkle" onClick={() => setAsking(true)}>{t.ask.edit}</Button>
          {(actions.length > 0) && <i aria-hidden="true" />}
          {actions.slice(0, 3).map((action) => <Button key={action.id} size="sm" variant="ghost" icon={action.icon} busy={act.busy} onClick={() => quick(action)}>{action.label}</Button>)}
          <Menu label={t.ask.more} align="end" trigger={<IconButton icon="more" label={t.ask.more} size="sm" />} entries={rest.map((action) => ({ id: action.id, label: action.label, icon: action.icon, onSelect: () => quick(action) }))} />
          {(onAnnotate || onQuote) && <i aria-hidden="true" />}
          {onAnnotate && <IconButton icon="chat" label={t.ask.annotate} size="sm" onClick={() => { onAnnotate(target); onClose(); }} />}
          {onQuote && <IconButton icon="quote" label={t.ask.quote} size="sm" onClick={() => { onQuote(target); onClose(); }} />}
        </>
      )}
    </Floating>
  );
}

export interface RevisionComposerProps {
  /** 这次要改的几处。空着就是对整个产物说。 */
  targets?: readonly ContentTarget[] | undefined;
  onRemoveTarget?: ((id: string) => void) | undefined;
  onRevealTarget?: ((target: ContentTarget) => void) | undefined;
  value?: string | undefined;
  onChange?: ((text: string) => void) | undefined;
  onSubmit: (request: RevisionRequest) => unknown;
  /** 助手正在改。这时仍能继续写，发送会排队。 */
  working?: boolean | undefined;
  onStop?: (() => unknown) | undefined;
  /** 点选元素的开关。 */
  picking?: boolean | undefined;
  onPickingChange?: ((picking: boolean) => void) | undefined;
  /** 什么都没写时给的几个起头。 */
  suggestions?: readonly string[] | undefined;
  placeholder?: string | undefined;
  /** 左侧另外的工具。 */
  tools?: ReactNode;
  /** 不能请求修改的原因，例如正在看旧版本。 */
  disabledReason?: string | undefined;
  className?: string | undefined;
}

/** 工作台底部的修改请求：写一句话，附上选中的几处。 */
export function RevisionComposer({ targets = [], onRemoveTarget, onRevealTarget, value, onChange, onSubmit, working, onStop, picking, onPickingChange, suggestions = [], placeholder, tools, disabledReason, className }: RevisionComposerProps) {
  const t = useArtifactWords();
  const [text, setText] = useControlled(value, "", onChange);
  const act = useAct(onSubmit);
  const ready = Boolean(text.trim()) && !disabledReason;
  const send = async () => {
    if (!ready) return;
    const sent = text;
    if (await act.run({ text: sent.trim(), targets: [...targets] })) setText("");
  };
  return (
    <div className={cx("du-artifacts-composer", className)} data-disabled={Boolean(disabledReason) || undefined}>
      {targets.length > 0 && (
        <div className="du-artifacts-composer-targets" role="group" aria-label={t.ask.targets(targets.length)}>
          {targets.map((target) => <TargetChip key={target.id} target={target} onRemove={onRemoveTarget && (() => onRemoveTarget(target.id))} onReveal={onRevealTarget && (() => onRevealTarget(target))} />)}
        </div>
      )}
      <textarea rows={Math.min(6, text.split("\n").length)} value={text} disabled={Boolean(disabledReason)} aria-label={placeholder ?? t.ask.whole} placeholder={disabledReason ?? placeholder ?? (targets.length > 0 ? t.ask.placeholder : t.ask.whole)}
        onChange={(event) => { setText(event.target.value); act.clear(); }}
        onKeyDown={(event) => { if (event.key === "Enter" && !event.shiftKey && !isComposing(event)) { event.preventDefault(); void send(); } }} />
      {act.problem && <p role="alert">{act.problem}</p>}
      <div className="du-artifacts-composer-foot">
        {onPickingChange && <IconButton icon="target" label={picking ? t.ask.pickingStop : t.ask.pick} pressed={picking} tone={picking ? "accent" : "neutral"} size="sm" disabled={Boolean(disabledReason)} onClick={() => onPickingChange(!picking)} />}
        {tools}
        {!text && !working && suggestions.length > 0 && !disabledReason && (
          <div className="du-artifacts-composer-ideas">{suggestions.map((idea) => <Button key={idea} size="xs" variant="soft" onClick={() => setText(idea)}>{idea}</Button>)}</div>
        )}
        <span className="du-artifacts-composer-end">
          {working && onStop && !text.trim()
            ? <IconButton icon="stop" label={t.ask.stop} variant="solid" tone="neutral" size="sm" round onClick={() => void onStop()} />
            : <IconButton icon="arrowUp" label={working ? t.ask.queue : t.ask.send} shortcut="enter" variant="solid" size="sm" round busy={act.busy} disabled={!ready} onClick={() => void send()} />}
        </span>
      </div>
    </div>
  );
}

export interface RevisionListProps {
  revisions: readonly Revision[];
  onCancel?: ((revision: Revision) => unknown) | undefined;
  onRetry?: ((revision: Revision) => unknown) | undefined;
  /** 撤回这次修改做成的那一版。 */
  onUndo?: ((revision: Revision) => unknown) | undefined;
  onOpenVersion?: ((versionId: string) => void) | undefined;
  onRevealTarget?: ((target: ContentTarget) => void) | undefined;
  className?: string | undefined;
}

const revisionIcons = { queued: "clock", working: "sparkle", done: "check", failed: "alert", cancelled: "ban" } as const;

/** 修改请求的来去：排队、正在改、改好了、没改成。 */
export function RevisionList({ revisions, onCancel, onRetry, onUndo, onOpenVersion, onRevealTarget, className }: RevisionListProps) {
  const t = useArtifactWords();
  const act = useAct((work: () => unknown) => work());
  if (revisions.length === 0) return <p className="du-artifacts-quiet">{t.revision.none}</p>;
  return (
    <ol className={cx("du-artifacts-revisions", className)} aria-live="polite">
      {act.problem && <li role="alert" className="du-artifacts-revisions-problem">{act.problem}</li>}
      {revisions.map((revision) => (
        <li key={revision.id} data-status={revision.status}>
          <span className="du-artifacts-revisions-mark"><Icon name={revisionIcons[revision.status]} size="sm" label={t.revision[revision.status]} /></span>
          <div>
            <p>{revision.text}</p>
            {revision.targets.length > 0 && <div className="du-artifacts-revisions-targets">{revision.targets.map((target) => <TargetChip key={target.id} target={target} onReveal={onRevealTarget && (() => onRevealTarget(target))} />)}</div>}
            {revision.status === "working" ? <small className="du-artifacts-shimmer">{revision.reply ?? t.revision.working}</small>
              : (revision.problem ?? revision.reply) && <small data-problem={revision.status === "failed" || undefined}>{revision.problem ?? revision.reply}</small>}
            <div className="du-artifacts-revisions-foot">
              {revision.at !== undefined && <Timestamp at={revision.at} />}
              {revision.status === "done" && revision.versionId && onOpenVersion && <Button size="xs" variant="ghost" onClick={() => onOpenVersion(revision.versionId ?? "")}>{t.revision.open}</Button>}
              {revision.status === "done" && onUndo && <Button size="xs" variant="ghost" icon="undo" onClick={() => void act.run(() => onUndo(revision))}>{t.revision.undo}</Button>}
              {revision.status === "failed" && onRetry && <Button size="xs" variant="ghost" icon="refresh" onClick={() => void act.run(() => onRetry(revision))}>{t.revision.retry}</Button>}
              {(revision.status === "queued" || revision.status === "working") && onCancel && <Button size="xs" variant="ghost" onClick={() => void act.run(() => onCancel(revision))}>{revision.status === "queued" ? t.revision.cancel : t.revision.stop}</Button>}
            </div>
          </div>
        </li>
      ))}
    </ol>
  );
}

export interface RegionPickerProps {
  /** 打开时盖在内容上，光标变成十字。 */
  active: boolean;
  onPick: (area: Area) => void;
  onCancel: () => void;
}

const middle: Area = { x: 0.35, y: 0.35, width: 0.3, height: 0.3 };

/** 在画面上框一块。鼠标拖；键盘按回车先放一个框，方向键挪，Shift 加方向键改大小，再按回车选定。 */
export function RegionPicker({ active, onPick, onCancel }: RegionPickerProps) {
  const t = useArtifactWords();
  const box = useRef<HTMLDivElement>(null);
  const from = useRef<{ x: number; y: number }>(undefined);
  const [area, setArea] = useState<Area>();
  useEffect(() => { if (active) box.current?.focus({ preventScroll: true }); else setArea(undefined); }, [active]);
  if (!active) return null;
  const measure = (event: { clientX: number; clientY: number }) =>
    from.current && box.current ? areaBetween(box.current.getBoundingClientRect(), from.current, { x: event.clientX, y: event.clientY }) : undefined;
  return (
    <div ref={box} role="application" tabIndex={0} aria-label={t.ask.region} className="du-artifacts-region"
      onPointerDown={(event) => { if (event.button !== 0) return; event.preventDefault(); event.currentTarget.setPointerCapture(event.pointerId); event.currentTarget.focus(); from.current = { x: event.clientX, y: event.clientY }; setArea(undefined); }}
      onPointerMove={(event) => { const next = measure(event); if (next) setArea(next); }}
      onPointerUp={(event) => {
        const next = measure(event);
        from.current = undefined;
        if (!next) return;
        // 只点了一下，当作在那一处放一个小框。
        if (next.width < 0.01 && next.height < 0.01) onPick({ x: Math.max(0, next.x - 0.04), y: Math.max(0, next.y - 0.04), width: Math.min(0.08, 1 - next.x), height: Math.min(0.08, 1 - next.y) });
        else onPick(next);
      }}
      onPointerCancel={() => { from.current = undefined; setArea(undefined); }}
      onKeyDown={(event) => {
        const step = 0.02;
        const move = { ArrowLeft: [-step, 0], ArrowRight: [step, 0], ArrowUp: [0, -step], ArrowDown: [0, step] }[event.key];
        if (event.key === "Escape") onCancel();
        else if (event.key === "Enter" || event.key === " ") { if (area) onPick(area); else setArea(middle); }
        else if (move) setArea(area ? nudgeArea(area, move[0] ?? 0, move[1] ?? 0, event.shiftKey) : middle);
        else return;
        event.preventDefault();
        event.stopPropagation();
      }}>
      {area
        ? <span className="du-artifacts-region-box" style={{ left: `${area.x * 100}%`, top: `${area.y * 100}%`, width: `${area.width * 100}%`, height: `${area.height * 100}%` } as CSSProperties} />
        : <span className="du-artifacts-region-hint">{t.ask.regionHint}</span>}
    </div>
  );
}

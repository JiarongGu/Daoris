import { useId, useMemo, useRef, useState, type KeyboardEvent } from "react";
import { Button } from "../../foundation/Button.tsx";
import { useControlled } from "../../foundation/hooks.ts";
import { MeterTrack } from "../../foundation/MeterTrack.tsx";
import { cx, isComposing, type Tone, type RootProps } from "../../foundation/utils.ts";
import { useTask } from "../core/hooks.ts";
import { compactNumber } from "../core/text.ts";
import type { Actor, Awaitable, TimeInput } from "../core/types.ts";
import { useContextWords } from "../core/words.tsx";
import { ActorName, Fold, Load, Meta } from "../parts/Basics.tsx";
import { TextDiff } from "../../documents/review/TextDiff.tsx";
import "../parts/parts.css";
import "./instructions.css";
import { MenuButton } from "../../navigation/overlay/MenuButton.tsx";
import { Dialog } from "../../navigation/overlay/Dialog.tsx";
import { Area } from "../../foundation/Input.tsx";
import { Callout } from "../../foundation/Feedback.tsx";
import { Timestamp } from "../../foundation/Time.tsx";
import "../window/window.css";

export interface InstructionIssue {
  id: string;
  /** 说清楚哪里值得改。 */
  message: string;
  tone?: Extract<Tone, "info" | "warning" | "danger">;
  /** 出问题的原文，点“定位”会选中它。 */
  quote?: string;
}

export interface InstructionEditorProps extends RootProps {
  /** 已经保存的内容。 */
  value: string;
  /** 还没读到内容时不给编辑，免得对着空白重写一份。默认 ready。 */
  loading?: boolean;
  error?: string;
  onRetry?: () => void;
  /** 正在写的内容。给了就由宿主保管草稿，关掉面板也不丢。 */
  draft?: string;
  onDraftChange?: (draft: string) => void;
  /** 返回的 Promise 拒绝时，草稿留着并显示原因。 */
  onSave: (text: string) => Awaitable;
  savedAt?: TimeInput;
  savedBy?: Actor;
  /** 编辑期间别人保存的版本。给了就请人决定，不会悄悄覆盖。 */
  incoming?: { text: string; by?: Actor; at?: TimeInput };
  /** 接受新版本。宿主应随后把 value 换成它。 */
  onTakeIncoming?: () => void;
  /** 词元上限；超出时不能保存。 */
  limit?: number;
  /** 数一段文字占多少词元。不给就不显示数目，也不管上限。 */
  countTokens?: (text: string) => number;
  templates?: readonly { id: string; label: string; hint?: string; text: string }[];
  issues?: readonly InstructionIssue[];
  readOnly?: boolean;
  label?: string;
  placeholder?: string;
  minRows?: number;
}

/** 写指令。Ctrl+S 保存；别人同时改了会先给你看差别。 */
export function InstructionEditor({
  value, loading, error, onRetry, draft, onDraftChange, onSave, savedAt, savedBy, incoming, onTakeIncoming, limit, countTokens, templates, issues = [], readOnly, label, placeholder, minRows = 8, className, style, ref,
}: InstructionEditorProps) {
  const { instruction: w, common } = useContextWords();
  const [text, setText] = useControlled(draft, value, onDraftChange);
  const [base, setBase] = useState(value);
  const [comparing, setComparing] = useState(false);
  const input = useRef<HTMLTextAreaElement>(null);
  const status = useId();
  const task = useTask();
  if (base !== value) {
    setBase(value);
    // 外面换了内容而自己没动过，就跟着换
    if (draft === undefined && text === base) setText(value);
  }
  const dirty = text !== value;
  const tokens = useMemo(() => countTokens?.(text), [countTokens, text]);
  const over = limit !== undefined && tokens !== undefined && tokens > limit;
  const near = limit !== undefined && tokens !== undefined && !over && tokens > limit * 0.85;
  const clash = incoming && incoming.text !== value && dirty;
  const save = () => { if (dirty && !over && !readOnly) void task.run(() => onSave(text)); };
  const key = (event: KeyboardEvent) => {
    if ((event.ctrlKey || event.metaKey) && !event.shiftKey && event.key.toLowerCase() === "s" && !isComposing(event)) {
      event.preventDefault();
      event.stopPropagation();
      if (clash) compare(); else save();
    }
  };
  const locate = (quote: string) => {
    const at = text.indexOf(quote);
    if (at < 0 || !input.current) return;
    input.current.focus();
    input.current.setSelectionRange(at, at + quote.length);
  };
  const compare = () => { task.clear(); setComparing(true); };
  if ((loading || error !== undefined) && !value && !text) {
    return <div style={style} ref={ref} className={cx("du-context", "du-context-editor", className)}><Load loading={loading} filled={false} error={error} onRetry={onRetry}>{null}</Load></div>;
  }
  return (
    <div style={style} ref={ref} className={cx("du-context", "du-context-editor", className)} data-dirty={dirty || undefined} onKeyDown={key}>
      {clash && !comparing && (
        <Callout size="sm" tone="warning" live title={w.incomingTitle} actions={<Button size="sm" onClick={compare}>{w.compare}</Button>}>
          {incoming.by && w.incomingBy(incoming.by.name)}{w.incomingNote}
        </Callout>
      )}
      <div className="du-foundation-field" data-stack data-tone={over ? "danger" : undefined}>
        <Area bare ref={input} aria-label={label ?? w.title} aria-describedby={status} value={text} readOnly={readOnly} minRows={minRows} maxRows={26} spellCheck={false} placeholder={placeholder ?? w.placeholder} onChange={setText} />
        <footer className="du-context-editor-bar">
          <Meta id={status} className="du-context-grow">
            {dirty ? <span className="du-context-dirty">{w.unsaved}</span> : savedAt !== undefined && <Timestamp at={savedAt} prefix={`${w.savedAt} `} />}
            {!dirty && savedBy && <ActorName actor={savedBy} mark={false} />}
            {tokens !== undefined && <span className="du-context-num">{common.about} {common.tokens(compactNumber(tokens))}{limit !== undefined && ` / ${compactNumber(limit)}`}</span>}
          </Meta>
          {!readOnly && (
            <div className="du-context-actions">
              {templates && templates.length > 0 && (
                <MenuButton label={w.templates} variant="ghost" entries={[{ type: "label", label: w.templateNote }, ...templates.map((each) => ({ id: each.id, label: each.label, description: each.hint, onSelect: () => { setText(text.trim() ? `${text.trimEnd()}\n\n${each.text}` : each.text); input.current?.focus(); } }))]}>{w.templates}</MenuButton>
              )}
              {dirty && <Button size="sm" variant="ghost" disabled={task.pending} onClick={() => { setText(value); task.clear(); }}>{w.revert}</Button>}
              <Button size="sm" variant={dirty ? "solid" : "outline"} disabled={!dirty} disabledReason={over ? w.over : undefined} shortcut={dirty ? w.shortcut : undefined} busy={task.pending} onClick={() => (clash ? compare() : save())}>{common.save}</Button>
            </div>
          )}
        </footer>
        {limit !== undefined && (near || over) && <MeterTrack size="sm" share={tokens! / Math.max(1, limit)} tone={over ? "danger" : "warning"} label={w.title} text={over ? w.over : w.near} />}
      </div>
      {(near || over) && <p className={over ? "du-context-field-error" : "du-context-field-hint"}>{over ? w.over : w.near}</p>}
      {task.error && !comparing && <Callout size="sm" tone="danger" live>{task.error}</Callout>}
      {issues.length > 0 && (
        <Fold open summary={w.issues(issues.length)}>
          <ul className="du-context-stack du-context-stack-tight">
            {issues.map((issue) => (
              <li key={issue.id}><Callout size="sm" tone={issue.tone ?? "info"} actions={issue.quote && text.includes(issue.quote) && <Button size="xs" variant="ghost" onClick={() => locate(issue.quote!)}>{w.show}</Button>}>{issue.message}</Callout></li>
            ))}
          </ul>
        </Fold>
      )}
      {!readOnly && <p className="du-context-field-hint">{w.applies}</p>}
      {comparing && incoming && (
        <Dialog open className="du-context" title={w.compareTitle} description={w.compareHint} width="lg" onOpenChange={() => setComparing(false)} busy={task.pending} error={task.error}
          footer={(
            <>
              <Button variant="ghost" onClick={() => setComparing(false)}>{w.keepEditing}</Button>
              {onTakeIncoming && <Button onClick={() => { setText(incoming.text); onTakeIncoming(); setComparing(false); }}>{w.takeTheirs}</Button>}
              <Button variant="solid" disabled={over} action={() => task.run(() => onSave(text)).then((done) => { if (done) setComparing(false); })}>{w.keepMine}</Button>
            </>
          )}>
          <div className="du-context-revision-text"><TextDiff before={incoming.text} after={text} /></div>
        </Dialog>
      )}
    </div>
  );
}

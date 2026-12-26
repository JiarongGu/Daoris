import { useMemo, useState } from "react";
import { Button } from "../../foundation/button.tsx";
import { useControlled } from "../../foundation/hooks.ts";
import type { IconSource } from "../../foundation/icon.tsx";
import { cx, isComposing, type RootProps } from "../../foundation/utils.ts";
import { useTask } from "../core/hooks.ts";
import type { Actor, Awaitable, TimeInput } from "../core/types.ts";
import { useContextWords } from "../core/words.tsx";
import { ActorName, Meta } from "../parts/basics.tsx";
import { TextDiff } from "../../documents/review/TextDiff.tsx";
import "../parts/parts.css";
import "./instructions.css";
import { RadioGroup } from "../../forms/choice/Choice.tsx";
import { Area } from "../../foundation/input.tsx";
import { Field } from "../../forms/field/Field.tsx";
import { Callout } from "../../foundation/feedback.tsx";
import { Timestamp } from "../../foundation/time.tsx";
import "../window/window.css";

export interface GuidanceReach {
  id: string;
  label: string;
  /** 会影响到谁。 */
  description?: string;
  icon?: IconSource;
  /** 长期记住的需要原因；只对这一次说的不用。 */
  needsReason?: boolean;
  /** 选中后展示的后果，例如“正在工作的 2 个智能体不会立刻知道”。 */
  effect?: string;
  /** 按钮上的话，默认“告诉它”或“记住”。 */
  action?: string;
  blocked?: string;
}

export interface GuidanceDraft { text: string; reason: string; reach: string }

export interface GuidanceComposerProps extends RootProps<HTMLFormElement> {
  /** 能管到的范围，从窄到宽。由宿主按当前的会话与任务给出。 */
  reaches: readonly GuidanceReach[];
  defaultReach?: string;
  /** 给了就是改正这一条。 */
  replaces?: { text: string; by?: Actor; at?: TimeInput };
  draft?: GuidanceDraft;
  onDraftChange?: (draft: GuidanceDraft) => void;
  /** 写的时候由宿主找到的相近内容，免得重复记。 */
  similar?: readonly { id: string; text: string }[];
  onUseSimilar?: (id: string) => void;
  onSubmit: (draft: GuidanceDraft) => Awaitable;
  onCancel?: () => void;
}

/** 说一句话，选它管到哪里：这个智能体、这件任务、这个项目或这个角色。补充与改正用同一张表。 */
export function GuidanceComposer({ reaches, defaultReach, replaces, draft, onDraftChange, similar = [], onUseSimilar, onSubmit, onCancel, className, style, ref }: GuidanceComposerProps) {
  const { guidance: w, common } = useContextWords();
  const blank = useMemo<GuidanceDraft>(() => ({ text: replaces?.text ?? "", reason: "", reach: defaultReach ?? reaches.find((each) => !each.blocked)?.id ?? "" }), [replaces, defaultReach, reaches]);
  const [value, setValue] = useControlled(draft, blank, onDraftChange);
  const [tried, setTried] = useState(false);
  const task = useTask();
  const reach = reaches.find((each) => each.id === value.reach);
  const text = value.text.trim();
  const same = Boolean(replaces) && text === replaces!.text.trim();
  const needsReason = Boolean(reach?.needsReason) && !value.reason.trim();
  const submit = () => {
    setTried(true);
    if (!text || same || needsReason || !reach) return;
    void task.run(() => onSubmit({ ...value, text, reason: value.reason.trim() })).then((done) => { if (done) { setTried(false); setValue(replaces ? { ...value, text } : blank); } });
  };
  return (
    <form style={style} ref={ref} className={cx("du-context", "du-context-stack", "du-context-section", className)} noValidate onSubmit={(event) => { event.preventDefault(); event.stopPropagation(); submit(); }}
      onKeyDown={(event) => {
        if (isComposing(event)) return;
        if (event.key === "Enter" && (event.ctrlKey || event.metaKey)) { event.preventDefault(); event.stopPropagation(); submit(); }
        if (event.key === "Escape" && onCancel && !value.reason && (same || !text)) { event.stopPropagation(); onCancel(); }
      }}>
      {replaces && (
        <div className="du-context-field">
          <div className="du-context-field-top"><span>{w.original}</span><Meta>{replaces.by && <ActorName actor={replaces.by} />}{replaces.at !== undefined && <Timestamp at={replaces.at} />}</Meta></div>
          <blockquote className="du-context-quote">{replaces.text}</blockquote>
        </div>
      )}
      <Field label={replaces ? w.text : w.textAdd} error={tried && (!text ? common.required : same && w.unchanged)}>
        {(field) => <Area {...field} data-autofocus="" value={value.text} minRows={2} maxRows={10} placeholder={w.textPlaceholder} onChange={(next) => setValue({ ...value, text: next })} />}
      </Field>
      {replaces && text && !same && (
        <div className="du-context-field"><div className="du-context-field-top"><span>{w.preview}</span></div><div className="du-context-revision-text"><TextDiff before={replaces.text} after={text} /></div></div>
      )}
      {similar.length > 0 && text && (
        <Callout size="sm" tone="info" title={w.similar}>
          <ul className="du-context-stack du-context-stack-tight">
            {similar.map((each) => <li key={each.id} className="du-context-row"><span className="du-context-grow">{each.text}</span>{onUseSimilar && <Button size="xs" onClick={() => onUseSimilar(each.id)}>{w.useExisting}</Button>}</li>)}
          </ul>
        </Callout>
      )}
      <div className="du-context-field">
        <div className="du-context-field-top"><span>{w.reach}</span></div>
        <RadioGroup layout="cards" size="sm" aria-label={w.reach} columns={2} value={value.reach} onChange={(next) => setValue({ ...value, reach: next })} options={reaches.map((each) => ({ value: each.id, label: each.label, description: each.description, icon: each.icon, disabledReason: each.blocked }))} />
      </div>
      <Field label={w.why} optional={!reach?.needsReason} error={tried && needsReason && w.whyRequired}>
        {(field) => <Area {...field} value={value.reason} minRows={1} maxRows={6} placeholder={w.whyPlaceholder} onChange={(next) => setValue({ ...value, reason: next })} />}
      </Field>
      {reach?.effect && <Callout size="sm" title={w.effect}>{reach.effect}</Callout>}
      {task.error && <Callout size="sm" tone="danger" live>{task.error}</Callout>}
      <div className="du-context-actions du-context-end">
        {onCancel && <Button variant="ghost" onClick={onCancel} disabled={task.pending}>{common.cancel}</Button>}
        <Button type="submit" variant="solid" busy={task.pending} shortcut="mod+enter">{replaces ? w.saveCorrection : reach?.action ?? (reach?.needsReason ? w.remember : w.send)}</Button>
      </div>
    </form>
  );
}

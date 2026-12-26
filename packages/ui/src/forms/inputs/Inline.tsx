import { useId, useLayoutEffect, useRef, useState, type KeyboardEvent } from "react";
import { Hint } from "../../foundation/Hint.tsx";
import { Spinner } from "../../foundation/Spinner.tsx";
import { isComposing, type RootProps } from "../../foundation/utils.ts";
import { cx, useControlled } from "../core/base.ts";
import { useWords } from "../core/words.tsx";
import "../styles/base.css";
import "../styles/field.css";

export interface InlineFieldProps extends RootProps<HTMLSpanElement> {
  value: string;
  /** 读屏听到的名字，例如“重命名”。 */
  label: string;
  /** 名字定了。返回 false 或抛错表示没改成，框留着并说明原因；可以是异步的。 */
  onCommit: (value: string) => unknown;
  /** 改完了或不改了。byKey 为假是点到了别处，这时不该把焦点抢回来。 */
  onClose: (byKey: boolean, saved: boolean) => void;
  /** 返回一句话就不能保存。 */
  check?: ((value: string) => string | null | undefined) | undefined;
  /** 不挡保存的提醒，例如扩展名变了。 */
  warn?: ((value: string) => string | null | undefined) | undefined;
  /** 文件名：先只选中主名，F2 在主名、全名和扩展名之间换。 */
  stem?: boolean | undefined;
  /** 空着也算改了。默认当作不改。 */
  allowEmpty?: boolean | undefined;
  /** 正在起第一个名字：不改也算确定。 */
  fresh?: boolean | undefined;
  placeholder?: string | undefined;
  maxLength?: number | undefined;
}

const stemOf = (name: string) => { const dot = name.lastIndexOf("."); return dot > 0 ? dot : name.length; };

/** 就地改字，打开着的那一刻。回车保存，Esc 放弃，点到别处时能保存就保存。 */
export function InlineField({ value, label, onCommit, onClose, check, warn, stem, allowEmpty, fresh, placeholder, maxLength = 200, className, style, ref }: InlineFieldProps) {
  const [text, setText] = useState(value), [busy, setBusy] = useState(false), [failed, setFailed] = useState<string>(), [tried, setTried] = useState(false);
  const box = useRef<HTMLInputElement>(null), done = useRef(false), refused = useRef(false), round = useRef(0), note = useId();
  const next = text.trim(), changed = fresh || next !== value, wrong = changed ? check?.(next) : undefined, problem = failed ?? (tried ? wrong : undefined), said = problem ?? (changed ? warn?.(next) : undefined);
  useLayoutEffect(() => {
    const node = box.current;
    done.current = false;
    node?.focus({ preventScroll: true });
    node?.setSelectionRange(0, stem ? stemOf(node.value) : node.value.length);
    // 只在打开时选一次。
  }, []);
  const close = (byKey: boolean, saved: boolean) => { if (!done.current) { done.current = true; onClose(byKey, saved); } };
  const finish = async (byKey: boolean) => {
    if (done.current || busy) return;
    if (!changed || !next && !allowEmpty) { close(byKey, false); return; }
    if (wrong) { if (byKey) setTried(true); else close(false, false); return; }
    // 同一个名字刚被拒过，点到别处不再交一遍。
    if (refused.current && !byKey) return;
    setBusy(true);
    try {
      // 等的时候人可能已经去了别处，存好了也不叫回来。
      if (await onCommit(next) !== false) { close(byKey && document.activeElement === box.current, true); return; }
    } catch (reason) {
      setFailed(reason instanceof Error ? reason.message : String(reason));
    }
    // 焦点不去动：按回车的本来就在框里，点到别处的已经在做别的事。
    refused.current = true;
    setBusy(false);
  };
  const press = (event: KeyboardEvent<HTMLInputElement>) => {
    event.stopPropagation();
    if (isComposing(event)) return;
    if (event.key === "Enter") { event.preventDefault(); void finish(true); }
    else if (event.key === "Escape") { event.preventDefault(); if (!busy) close(true, false); }
    else if (event.key === "F2" && stem) {
      event.preventDefault();
      round.current = (round.current + 1) % 3;
      const cut = stemOf(text), [from, to] = round.current === 0 ? [0, cut] : round.current === 1 ? [0, text.length] : [Math.min(cut + 1, text.length), text.length];
      event.currentTarget.setSelectionRange(from, to);
    }
  };
  const halt = (event: { stopPropagation: () => void }) => event.stopPropagation();
  return (
    <span style={style} ref={ref} className={cx("du-forms-inline is-editing", problem && "is-wrong", className)} onPointerDown={halt} onClick={halt} onDoubleClick={halt}>
      {/* 与文字同一格，宽度跟着内容走，不会跳 */}
      <span className="du-forms-inline-size" aria-hidden="true">{text || placeholder || " "}</span>
      <input ref={box} value={text} aria-label={label} aria-invalid={problem ? true : undefined} aria-describedby={said ? note : undefined} placeholder={placeholder} maxLength={maxLength} readOnly={busy} spellCheck={false} autoComplete="off"
        onChange={(event) => { refused.current = false; setText(event.target.value); setFailed(undefined); setTried(true); }} onBlur={() => void finish(false)} onKeyDown={press} />
      {busy && <Spinner size="xs" />}
      {said && <span id={note} role={problem ? "alert" : "status"} data-tone={problem ? "danger" : "warning"} className="du-forms-inline-note">{said}</span>}
    </span>
  );
}

export interface InlineEditProps extends Omit<InlineFieldProps, "onClose"> {
  disabled?: boolean | undefined;
  /** 由外面打开编辑，例如菜单里的“重命名”。 */
  editing?: boolean | undefined;
  onEditingChange?: ((editing: boolean) => void) | undefined;
}

/** 点一下就地改字：标题、文件名、会话名。按 F2 也行。 */
export function InlineEdit({ value, label, placeholder, disabled, editing, onEditingChange, className, ...field }: InlineEditProps) {
  const words = useWords(), back = useRef<HTMLButtonElement>(null);
  const [open, setOpen] = useControlled(editing, false, onEditingChange), byKeys = useRef(false);
  // 字又画出来的那一刻才还得了焦点。
  useLayoutEffect(() => { if (!open && byKeys.current) { byKeys.current = false; back.current?.focus(); } }, [open]);
  if (open && !disabled) return <InlineField {...field} value={value} label={label} placeholder={placeholder} className={className}
    onClose={(byKey) => { byKeys.current = byKey; setOpen(false); }} />;
  return (
    <Hint content={disabled ? undefined : words.editInline(label)}>
      <button ref={back} type="button" disabled={disabled} className={cx("du-forms-inline", !value && "is-empty", className)} aria-label={`${words.editInline(label)}：${value || words.emptyInline}`}
        onClick={() => setOpen(true)} onKeyDown={(event) => { if (event.key === "F2") { event.stopPropagation(); setOpen(true); } }}>
        {value || placeholder || words.emptyInline}
      </button>
    </Hint>
  );
}

import { useLayoutEffect, useRef, useState, type KeyboardEvent } from "react";
import { cx, isComposing } from "./base.ts";
import "./canvas.css";

export interface InlineTextProps {
  value: string;
  editing: boolean;
  /** 回车换行，Ctrl/⌘ + 回车写完；否则回车就写完，Shift + 回车换行。 */
  multiline?: boolean;
  placeholder?: string;
  /** 输入框的名字。 */
  label: string;
  className?: string;
  onCommit: (value: string) => void;
  /** refocus：由键盘写完或取消，焦点该回到节点。 */
  onFinish: (refocus: boolean) => void;
}

/** 原地改字：平时是文字，编辑时同一处变成输入，尺寸随内容长。 */
export function InlineText({ value, editing, placeholder = "", className, ...rest }: InlineTextProps) {
  if (editing) return <InlineEditor value={value} placeholder={placeholder} className={className} {...rest} />;
  return (
    <span className={cx("du-canvas-text", className)} data-empty={value ? undefined : ""}>
      {value || placeholder || "\u200b"}
    </span>
  );
}

function InlineEditor({ value, multiline = false, placeholder, label, className, onCommit, onFinish }: Omit<InlineTextProps, "editing">) {
  const [draft, setDraft] = useState(value);
  const field = useRef<HTMLTextAreaElement>(null);
  const settled = useRef(false);

  useLayoutEffect(() => {
    settled.current = false;
    field.current?.focus({ preventScroll: true });
    field.current?.select();
  }, []);

  const settle = (save: boolean, refocus: boolean) => {
    if (settled.current) return;
    settled.current = true;
    if (save && draft !== value) onCommit(draft);
    onFinish(refocus);
  };

  const onKeyDown = (event: KeyboardEvent<HTMLTextAreaElement>) => {
    if (isComposing(event)) return;
    if (event.key === "Escape") {
      event.preventDefault();
      event.stopPropagation();
      settle(false, true);
      return;
    }
    const done = multiline ? event.ctrlKey || event.metaKey : !event.shiftKey;
    if (event.key === "Enter" && done) {
      event.preventDefault();
      event.stopPropagation();
      settle(true, true);
    }
  };

  return (
    <span className={cx("du-canvas-text", "du-canvas-editor", className)}>
      <span aria-hidden="true" className="du-canvas-editor-mirror">{(draft || placeholder) + "\u200b"}</span>
      <textarea ref={field} value={draft} rows={1} aria-label={label} placeholder={placeholder} spellCheck={false}
        onChange={(event) => setDraft(event.target.value)} onKeyDown={onKeyDown} onBlur={() => settle(true, false)} />
    </span>
  );
}

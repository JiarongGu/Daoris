import { Area } from "../../foundation/input.tsx";
import { useEffect, useId, useRef, useState, type FormHTMLAttributes, type ReactNode } from "react";
import { Button } from "../../foundation/button.tsx";
import { useControlled } from "../../foundation/hooks.ts";
import { commandKey, cx, isComposing, isThenable } from "../../foundation/utils.ts";
import { useWords } from "../../foundation/words.tsx";
import { useDocumentWords } from "../words.tsx";
import "./comments.css";

export interface CommentComposerProps extends Omit<FormHTMLAttributes<HTMLFormElement>, "onSubmit" | "onChange"> {
  /** 发出去。返回 Promise 时等它完成；失败就把字留着，说一声没发出去。 */
  onSubmit: (text: string) => unknown;
  onCancel?: (() => void) | undefined;
  /** 草稿交给外面保存时用。 */
  value?: string | undefined;
  onChange?: ((text: string) => void) | undefined;
  initial?: string;
  placeholder?: string;
  submitLabel?: string;
  autoFocus?: boolean;
  /** 平时只有一行，点进去才展开。 */
  folded?: boolean;
  /** 允许交空的，例如“留空就是删除”。 */
  allowEmpty?: boolean;
  /** 现在还不能发，例如一个字都没改。 */
  blocked?: boolean;
  /** 输入框与按钮之间的内容。 */
  children?: ReactNode;
  /** 与按钮同一行、靠另一边的动作，例如删除。 */
  extra?: ReactNode;
}

/** 写批注、回复和建议的小输入框。Ctrl 加回车发出，Escape 收起。 */
export function CommentComposer({
  onSubmit, onCancel, value, onChange, initial = "", placeholder, submitLabel, autoFocus, folded, allowEmpty, blocked, children, extra, className, ...rest
}: CommentComposerProps) {
  const words = useDocumentWords();
  const common = useWords();
  const field = useRef<HTMLTextAreaElement>(null);
  const problem = useId();
  const mounted = useRef(false);
  const [text, setText] = useControlled(value, initial, onChange);
  const [open, setOpen] = useState(!folded || Boolean(autoFocus));
  const [state, setState] = useState<"idle" | "sending" | "failed">("idle");
  useEffect(() => { mounted.current = true; return () => { mounted.current = false; }; }, []);
  useEffect(() => {
    if (!autoFocus) return;
    const node = field.current;
    node?.focus({ preventScroll: true });
    node?.setSelectionRange(node.value.length, node.value.length);
  }, [autoFocus]);

  const ready = !blocked && (allowEmpty || text.trim() !== "") && state !== "sending";
  const done = () => { setText(""); setState("idle"); if (folded) setOpen(false); };
  const submit = () => {
    if (!ready) return;
    const result = onSubmit(text.trim());
    if (!isThenable(result)) { done(); return; }
    setState("sending");
    result.then(() => { if (mounted.current) done(); }, () => { if (mounted.current) { setState("failed"); field.current?.focus(); } });
  };
  const cancel = () => {
    setState("idle");
    if (folded) { setText(""); setOpen(false); }
    onCancel?.();
  };
  const shown = open || text !== "";
  return (
    <form {...rest} className={cx("du-documents-composer", className)} data-open={shown || undefined} onSubmit={(event) => { event.preventDefault(); submit(); }}>
      <Area size="sm" ref={field} minRows={shown ? 2 : 1} maxRows={9} value={text} placeholder={placeholder ?? words.commentPlaceholder} aria-label={placeholder ?? words.commentPlaceholder} readOnly={state === "sending"}
        aria-invalid={state === "failed" || undefined} aria-describedby={state === "failed" ? problem : undefined}
        onFocus={() => setOpen(true)} onChange={(next) => { setText(next); if (state === "failed") setState("idle"); }}
        onKeyDown={(event) => {
          if (isComposing(event)) return;
          if (event.key === "Enter" && commandKey(event)) { event.preventDefault(); submit(); }
          else if (event.key === "Escape" && (onCancel || folded)) { event.preventDefault(); event.stopPropagation(); cancel(); if (folded) field.current?.blur(); }
        }} />
      {shown && children}
      {state === "failed" && <p id={problem} role="alert" className="du-documents-composer-problem">{words.sendFailed}</p>}
      {shown && (
        <div className="du-documents-composer-acts">
          {extra && <span>{extra}</span>}
          {(onCancel || folded) && <Button type="button" size="xs" variant="ghost" onClick={cancel}>{common.cancel}</Button>}
          <Button type="submit" size="xs" variant="solid" shortcut="mod+enter" busy={state === "sending"} disabled={!ready && state !== "sending"}>{submitLabel ?? words.send}</Button>
        </div>
      )}
    </form>
  );
}

/** 敲命令，或回答正在跑的程序的那一行。只交出文字，跑不跑、排不排队由外面定。 */
import { useImperativeHandle, useRef, type KeyboardEvent, type ReactNode, type Ref } from "react";
import { cx, isComposing, type RootProps } from "../../foundation/utils.ts";
import { useWords } from "../words.ts";
import "../styles/base.css";
import "../styles/terminal.css";

export interface CommandInputHandle { focus: () => void; insert: (text: string) => void }

export interface CommandInputProps extends Pick<RootProps, "className" | "style"> {
  value: string;
  onChange: (text: string) => void;
  onSubmit: () => void;
  /** 敲的字是给正在跑的程序的，不是新命令。 */
  answering?: boolean;
  /** 现在不能敲。只是不收字，不停用，状态来回换时焦点还在这里。 */
  readOnly?: boolean;
  label?: string;
  placeholder?: string;
  /** 光标后面浅色的补全，右方向键或 Tab 接受。 */
  hint?: string;
  /** 首行按上、末行按下时翻历史，见 `useRecall`。没有可翻的返回 `undefined`。 */
  onRecall?: (way: 1 | -1) => string | undefined;
  /** 给了，没选着字时 Ctrl+C 就打断；没给就清掉已敲的。 */
  onStop?: () => void;
  /** 给了，空着时 Ctrl+D 就告诉程序没有更多输入。 */
  onEnd?: () => void;
  onClear?: () => void;
  /** 写在输入行上面，例如当前目录。 */
  above?: ReactNode;
  /** 输入行后面的按钮。 */
  children?: ReactNode;
  ref?: Ref<CommandInputHandle>;
}

/** 翻以前敲过的，旧的在前。正敲着的那句等在末尾，翻回来还在。 */
export function useRecall(lines: readonly string[], value: string): { recall: (way: 1 | -1) => string | undefined; rest: () => void; walking: () => boolean } {
  const at = useRef({ lines, back: 0, unsent: "" });
  if (at.current.lines !== lines) at.current = { lines, back: 0, unsent: "" };
  return {
    recall: (way) => {
      const now = at.current;
      const next = now.back - way;
      if (next < 0 || next > lines.length) return undefined;
      if (now.back === 0) now.unsent = value;
      now.back = next;
      return next === 0 ? now.unsent : lines[lines.length - next];
    },
    rest: () => { at.current.back = 0; },
    walking: () => at.current.back > 0,
  };
}

export function CommandInput({
  value, onChange, onSubmit, answering, readOnly, label, placeholder, hint = "", onRecall, onStop, onEnd, onClear, above, children, className, ref, style,
}: CommandInputProps) {
  const words = useWords();
  const input = useRef<HTMLTextAreaElement>(null);
  const write = (text: string) => {
    onChange(text);
    requestAnimationFrame(() => input.current?.setSelectionRange(input.current.value.length, input.current.value.length));
  };
  useImperativeHandle(ref, () => ({
    focus: () => input.current?.focus(),
    insert: (piece) => { write(value ? `${value} ${piece}` : piece); input.current?.focus(); },
  }));
  const press = (event: KeyboardEvent<HTMLTextAreaElement>) => {
    if (isComposing(event) || event.altKey || event.metaKey) return;
    const { selectionStart: from, selectionEnd: to } = event.currentTarget;
    const plain = !event.ctrlKey && !event.shiftKey;
    const key = event.key.toLowerCase();
    const recall = (way: 1 | -1) => { const line = onRecall?.(way); if (line !== undefined) write(line); };
    if (event.key === "Enter" && plain) { if (!event.repeat && !readOnly) onSubmit(); }
    else if (event.key === "ArrowUp" && plain && onRecall && !value.slice(0, from).includes("\n")) recall(-1);
    else if (event.key === "ArrowDown" && plain && onRecall && !value.slice(to).includes("\n")) recall(1);
    else if (hint && plain && from === value.length && (event.key === "ArrowRight" || event.key === "Tab")) write(value + hint);
    else if (event.ctrlKey && key === "c" && from === to && (onStop || value)) { if (onStop) onStop(); else onChange(""); }
    else if (event.ctrlKey && key === "d" && onEnd && !value) onEnd();
    else if (event.ctrlKey && key === "l" && onClear) onClear();
    else return;
    event.preventDefault();
    event.stopPropagation();
  };
  return (
    <div style={style} className={cx("du-developer-prompt", className)} data-answering={answering || undefined} data-readonly={readOnly || undefined}
      onClick={(event) => { if (!(event.target as HTMLElement).closest("button")) input.current?.focus(); }}>
      {above && <span className="du-developer-prompt-above">{above}</span>}
      <div>
        <span className="du-developer-term-prompt" aria-hidden="true">{answering ? "›" : "❯"}</span>
        <span className="du-developer-prompt-field">
          <span aria-hidden="true">{value}<i>{hint}</i>{"\u200b"}</span>
          <textarea
            ref={input} value={value} rows={1} spellCheck={false} autoCapitalize="off" autoComplete="off" readOnly={readOnly}
            placeholder={placeholder ?? words.commandPlaceholder} aria-label={label ?? words.command} onChange={(event) => onChange(event.target.value)} onKeyDown={press}
          />
        </span>
        {children && <span className="du-developer-prompt-acts">{children}</span>}
      </div>
      {hint && <span className="du-foundation-hidden" role="status">{words.completion(value + hint)}</span>}
    </div>
  );
}

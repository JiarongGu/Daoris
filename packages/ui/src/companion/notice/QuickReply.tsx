import type { RootProps } from "../../foundation/utils.ts";
import { useState, type KeyboardEvent } from "react";
import { cx, IconButton, InlineMessage, isComposing, TextArea, useActing, useControlled } from "../base.ts";
import type { Handled } from "../types.ts";
import { useCompanionWords } from "../words.tsx";
import "./reply.css";

export interface QuickReplyProps extends RootProps {
  /** 读屏用的名字，说清楚在回谁。 */
  label: string;
  placeholder?: string;
  /** 一按就能用的短句。 */
  suggestions?: readonly string[];
  /** send 按下短句就发出；fill 只放进输入框，再由人发。 */
  suggest?: "send" | "fill";
  value?: string;
  defaultValue?: string;
  onChange?: (text: string) => void;
  /** 没有收下就抛错或让 Promise 失败，写的字会留着。 */
  onSend: (text: string) => Handled;
  /** 按了 Esc。要留住写了一半的字，用 value 与 onChange 自己拿着。 */
  onCancel?: () => void;
  autoFocus?: boolean;
  disabled?: boolean;
}

/** 就地回一句。要换模型、带附件、写长文字时，用槽位放完整的输入栏。 */
export function QuickReply({ label, placeholder, suggestions, suggest = "send", value, defaultValue = "", onChange, onSend, onCancel, autoFocus, disabled, className, style, ref }: QuickReplyProps) {
  const words = useCompanionWords();
  const acting = useActing(words.failed);
  const [text, setText] = useControlled(value, defaultValue, onChange);
  const [via, setVia] = useState<string>();
  const send = (what: string) => {
    if (!what.trim() || disabled) return;
    setVia(what);
    void acting.run("send", () => onSend(what.trim()), () => { if (what === text) setText(""); });
  };
  const keys = (event: KeyboardEvent) => {
    if (isComposing(event)) return;
    if (event.key === "Enter" && !event.shiftKey && !event.altKey) {
      event.preventDefault();
      if (!event.repeat) send(text);
    } else if (event.key === "Escape" && onCancel) {
      event.preventDefault();
      event.stopPropagation();
      onCancel();
    }
  };
  const busy = acting.busy !== undefined;
  return (
    <div style={style} ref={ref} className={cx("du-companion-reply", className)}>
      {!!suggestions?.length && (
        <div role="group" aria-label={label} className="du-companion-reply-ready">
          {suggestions.map((item) => (
            <button key={item} type="button" disabled={disabled || busy} data-going={busy && via === item ? "" : undefined} onClick={() => { if (suggest === "send") send(item); else setText(item); }}>{item}</button>
          ))}
        </div>
      )}
      <div className="du-companion-reply-field">
        <TextArea size="sm" minRows={1} maxRows={4} aria-label={label} placeholder={placeholder ?? words.notice.placeholder} value={text} onChange={(next) => { acting.clear(); setText(next); }}
          onKeyDown={keys} disabled={disabled} readOnly={busy} autoFocus={autoFocus} enterKeyHint="send" />
        <IconButton size="sm" variant="solid" icon="arrowUp" label={words.notice.send} shortcut="enter" busy={busy} disabled={disabled || !text.trim()} onClick={() => send(text)} />
      </div>
      {acting.error && <InlineMessage tone="danger">{acting.error}</InlineMessage>}
    </div>
  );
}

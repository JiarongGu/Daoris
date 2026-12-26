import { useLayoutEffect, useRef, useState } from "react";
import { Icon } from "../../foundation/Icon.tsx";
import { isComposing, type RootProps, cx } from "../../foundation/utils.ts";
import type { PromptQuote } from "../types.ts";
import { usePromptWords } from "../words.tsx";
import "../styles/attach.css";

export interface QuoteStripProps extends RootProps<HTMLUListElement> {
  quotes: readonly PromptQuote[];
  onRemove?: (id: string) => void;
  /** 回到引用的原文。 */
  onNavigate?: (quote: PromptQuote) => void;
  /** 给某一段单独写一句话。给了才能写。 */
  onNote?: (id: string, note: string) => void;
}

function Note({ quote, onNote }: { quote: PromptQuote; onNote: (id: string, note: string) => void }) {
  const words = usePromptWords();
  const [open, setOpen] = useState(false);
  const box = useRef<HTMLInputElement>(null);
  useLayoutEffect(() => { if (open) box.current?.focus(); }, [open]);
  if (!open && !quote.note) return <button type="button" className="du-prompt-quote-add" onClick={() => setOpen(true)}><Icon name="edit" size="xs" />{words.quote.addNote}</button>;
  return (
    <input ref={box} type="text" className="du-prompt-quote-note" aria-label={words.quote.note} placeholder={words.quote.note} value={quote.note ?? ""}
      onChange={event => onNote(quote.id, event.target.value)} onBlur={() => { if (!quote.note) setOpen(false); }}
      onKeyDown={event => {
        if (isComposing(event) || (event.key !== "Enter" && event.key !== "Escape")) return;
        event.preventDefault();
        event.stopPropagation();
        event.currentTarget.blur();
      }} />
  );
}

/** 从消息、文档或代码里引过来的几段。 */
export function QuoteStrip({ quotes, onRemove, onNavigate, onNote, className, style, ref }: QuoteStripProps) {
  const words = usePromptWords();
  if (quotes.length === 0) return null;
  return (
    <ul style={style} ref={ref} className={cx("du-prompt-quotes", className)} aria-label={words.quote.plain}>
      {quotes.map(quote => {
        const from = quote.from ? words.quote.from(quote.from) : words.quote.plain;
        return (
          <li key={quote.id} className="du-prompt-quote">
            <div className="du-prompt-quote-body">
              <span className="du-prompt-quote-from">{from}</span>
              {onNavigate ? <button type="button" className="du-prompt-quote-text" title={words.quote.go} onClick={() => onNavigate(quote)}>{quote.text}</button> : <span className="du-prompt-quote-text">{quote.text}</span>}
              {onNote && <Note quote={quote} onNote={onNote} />}
            </div>
            {onRemove && <button type="button" className="du-prompt-quote-remove" aria-label={`${words.quote.remove}：${quote.text.slice(0, 24)}`} title={words.quote.remove} onClick={() => onRemove(quote.id)}><Icon name="close" size="sm" /></button>}
          </li>
        );
      })}
    </ul>
  );
}

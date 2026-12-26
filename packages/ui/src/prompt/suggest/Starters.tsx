import { cx } from "../../foundation/utils.ts";
import type { RootProps } from "../../foundation/utils.ts";
import { useMemo, useState } from "react";
import { TextButton } from "../../foundation/Button.tsx";
import { Icon, renderIcon } from "../../foundation/Icon.tsx";
import { useRoving } from "../../foundation/hooks.ts";
import type { PromptDraft, StarterPrompt } from "../types.ts";
import { usePromptWords } from "../words.tsx";
import "../styles/pickers.css";
import { Segments } from "../../foundation/Segments.tsx";
import "../styles/suggest.css";

export interface StarterPromptsProps extends RootProps<HTMLElement> {
  items: readonly StarterPrompt[];
  onSelect: (item: StarterPrompt, draft: string | PromptDraft) => void;
  /** cards 卡片，chips 一排小按钮，lines 一行一条。 */
  variant?: "cards" | "chips" | "lines";
  /** 一次显示几条，多的可以换一批。 */
  count?: number;
  title?: string | false;
}

/** 空对话里的开头建议。点了是填进输入框，不直接发出去。 */
export function StarterPrompts({ items, onSelect, variant = "cards", count = 4, title, className, style, ref }: StarterPromptsProps) {
  const words = usePromptWords();
  const categories = useMemo(() => [...new Set(items.flatMap(item => item.category ? [item.category] : []))], [items]);
  const [category, setCategory] = useState("");
  const [turn, setTurn] = useState(0);
  const pool = category ? items.filter(item => item.category === category) : items;
  const pages = Math.max(1, Math.ceil(pool.length / count));
  const from = (turn % pages) * count;
  const shown = pool.slice(from, from + count);
  const head = title === undefined ? words.starters.title : title;
  if (items.length === 0) return null;
  return (
    <section style={style} ref={ref} className={cx("du-prompt-starters", className)} data-variant={variant} aria-label={head || words.starters.title}>
      {(head || categories.length > 1 || pages > 1) && (
        <header>
          {categories.length > 1 ? <Segments size="sm" label={words.starters.title} value={category} options={[{ value: "", label: words.starters.all }, ...categories.map(id => ({ value: id, label: id }))]} onChange={id => { setCategory(id); setTurn(0); }} /> : <span>{head}</span>}
          {pages > 1 && <TextButton tone="neutral" icon="refresh" onClick={() => setTurn(turn + 1)} className="du-prompt-link">{words.starters.another}</TextButton>}
        </header>
      )}
      <ul>
        {shown.map(item => (
          <li key={item.id}><button type="button" onClick={() => onSelect(item, item.draft ?? item.title)}>
            {item.icon && <span className="du-prompt-starter-icon">{renderIcon(item.icon, variant === "cards" ? "lg" : "md")}</span>}
            <span className="du-prompt-starter-text"><span>{item.title}</span>{item.description && variant !== "chips" && <small>{item.description}</small>}</span>
            {variant === "lines" && <Icon name="arrowUpRight" size="sm" />}
          </button></li>
        ))}
      </ul>
    </section>
  );
}

export interface FollowUpsProps extends RootProps {
  items: readonly { id: string; text: string }[];
  /** 点一下填进去；按住主修饰键点是直接发送。 */
  onSelect: (text: string, send: boolean) => void;
  onDismiss?: () => void;
  busy?: boolean;
}

/** 回答之后接着问什么。一排只占一个 Tab 位。 */
export function FollowUps({ items, onSelect, onDismiss, busy, className, style, ref }: FollowUpsProps) {
  const words = usePromptWords();
  const roving = useRoving({ selector: "[data-follow]", loop: false });
  if (!items.length && !busy) return null;
  return (
    <div style={style} ref={ref} className={cx("du-prompt-follow", className)} role="group" aria-label={words.follow.title} aria-busy={busy || undefined} onKeyDown={roving}>
      {busy && !items.length ? <><i /><i /><i /></> : items.map((item, i) => <button key={item.id} type="button" data-follow="" tabIndex={i === 0 ? 0 : -1} onClick={event => onSelect(item.text, event.ctrlKey || event.metaKey)}><Icon name="arrowUpRight" size="sm" /><span>{item.text}</span></button>)}
      {onDismiss && items.length > 0 && <button type="button" data-follow="" tabIndex={-1} className="du-prompt-follow-close" aria-label={words.follow.dismiss} title={words.follow.dismiss} onClick={onDismiss}><Icon name="close" size="xs" /></button>}
    </div>
  );
}

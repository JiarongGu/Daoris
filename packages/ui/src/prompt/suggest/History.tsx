import { cx } from "../../foundation/utils.ts";
import type { RootProps } from "../../foundation/utils.ts";
import { useMemo, useState } from "react";
import { IconButton } from "../../foundation/Button.tsx";
import { useNow } from "../../foundation/hooks.ts";
import { draftOf, draftText } from "../core/draft.ts";
import { momentText } from "../core/format.ts";
import { OptionList } from "../core/Options.tsx";
import type { PromptDraft, PromptRecord } from "../types.ts";
import { usePromptWords } from "../words.tsx";
import "../styles/suggest.css";

export interface PromptHistoryProps extends RootProps {
  records: readonly PromptRecord[];
  onSelect: (draft: PromptDraft, record: PromptRecord) => void;
  onPin?: (id: string, pinned: boolean) => void;
  onRemove?: (id: string) => void;
  /** 应用自己检索更早的内容时用；给了它，这里就不再过滤。 */
  query?: string;
  onQueryChange?: (query: string) => void;
  busy?: boolean;
}

/** 说过的话。固定的在最前，其余新的在前。 */
export function PromptHistory({ records, onSelect, onPin, onRemove, query, onQueryChange, busy, className, style, ref }: PromptHistoryProps) {
  const words = usePromptWords();
  const now = useNow(60_000);
  const [own, setOwn] = useState("");
  const text = query ?? own;
  const items = useMemo(() => [...records.filter(record => record.pinned), ...records.filter(record => !record.pinned)].map(record => ({ record, text: draftText(draftOf(record.draft)).replace(/\s+/g, " ").trim() })), [records]);
  return (
    <OptionList style={style} ref={ref} className={cx("du-prompt-history", className)} label={words.history.title} search={words.history.search} query={text} onQueryChange={next => { setOwn(next); onQueryChange?.(next); }} filter={query === undefined} {...(busy ? { busy } : {})}
      empty={records.length ? words.history.nothing : words.history.empty}
      onSelect={id => { const found = records.find(record => record.id === id); if (found) onSelect(draftOf(found.draft), found); }}
      items={items.map(({ record, text: line }) => ({
        id: record.id, label: line, description: record.where, group: record.pinned ? words.history.pinned : undefined,
        end: (
          <span className="du-prompt-history-trail">
            {record.at !== undefined && <time>{momentText(record.at, now, words)}</time>}
            {(onPin || onRemove) && (
              // 行里的小按钮不触发整行。
              <span onClick={event => event.stopPropagation()}>
                {onPin && <IconButton tabIndex={-1} size="xs" icon="pin" pressed={!!record.pinned} label={record.pinned ? words.history.unpin : words.history.pin} onClick={() => onPin(record.id, !record.pinned)} />}
                {onRemove && <IconButton tabIndex={-1} size="xs" icon="trash" label={words.history.remove} onClick={() => onRemove(record.id)} />}
              </span>
            )}
          </span>
        ),
      }))} />
  );
}

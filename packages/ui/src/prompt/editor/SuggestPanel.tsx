import { useRef } from "react";
import { announce } from "../../foundation/announce.ts";
import { Icon } from "../../foundation/icon.tsx";
import { Kbd } from "../../foundation/shortcut.tsx";
import { Spinner } from "../../foundation/spinner.tsx";
import { OptionRow, useCount, useVisibleRow, type OptionCursor } from "../core/options.tsx";
import type { SuggestItem } from "../types.ts";
import { usePromptWords } from "../words.tsx";
import type { SuggestState } from "./useSuggest.ts";
import "../styles/editor.css";
import "../styles/options.css";

export interface SuggestPanelProps {
  id: string;
  state: SuggestState;
  cursor: OptionCursor;
  onSelect: (at: number) => void;
  onLeave: () => void;
}

/** @ 与 / 的面板。焦点一直在编辑器里，这里只画。 */
export function SuggestPanel({ id, state, cursor, onSelect, onLeave }: SuggestPanelProps) {
  const words = usePromptWords();
  const list = useRef<HTMLDivElement>(null);
  const { groups, flat, path, busy, retry } = state;
  useVisibleRow(list, cursor.active, flat);
  useCount(flat.length, busy ? "" : words.suggest.count(flat.length), announce);
  const current: SuggestItem | undefined = flat[cursor.active]?.item;
  const several = groups.length > 1;
  let at = -1;
  return (
    <div className="du-prompt-suggest">
      {path.length > 0 && (
        <button type="button" tabIndex={-1} className="du-prompt-suggest-path" aria-label={words.suggest.up} onMouseDown={event => event.preventDefault()} onClick={onLeave}>
          <Icon name="chevronLeft" size="sm" />
          {path.map((item, i) => <span key={item.id}>{i > 0 && <i>/</i>}{item.label}</span>)}
        </button>
      )}
      <div ref={list} id={id} role="listbox" aria-label={words.suggest.label(words.list(groups.map(group => group.source.title)))} aria-busy={busy || undefined} className="du-prompt-options-list">
        {groups.map(({ source, items, rest, busy: waiting, failed }) => {
          if (several && !items.length && !waiting && failed === undefined) return null;
          let inner: string | undefined;
          return (
            <div key={source.id} role="group" aria-label={source.title}>
              {several && <div className="du-prompt-options-group" aria-hidden="true">{source.title}{waiting && items.length > 0 && <Spinner size="xs" />}</div>}
              {items.map(item => {
                at += 1;
                const own = at;
                const head = item.group !== undefined && item.group !== inner ? item.group : undefined;
                inner = item.group;
                return (
                  <div key={item.id} role="presentation">
                    {head && <div className="du-prompt-options-group" aria-hidden="true">{head}</div>}
                    <OptionRow id={`${id}-${own}`} active={own === cursor.active} onSelect={() => onSelect(own)} onHover={() => cursor.setActive(own)}
                      item={{ id: item.id, label: item.label, description: item.description, icon: item.icon, ranges: item.ranges, unavailable: item.unavailable, more: item.more, end: item.hint ?? (item.args ? <code>{item.args}</code> : undefined) }} />
                  </div>
                );
              })}
              {failed !== undefined ? (
                <p role="alert" className="du-prompt-suggest-note du-prompt-suggest-failed">{words.suggest.failed(source.title)}{failed && ` · ${failed}`}
                  <button type="button" tabIndex={-1} onMouseDown={event => event.preventDefault()} onClick={retry}>{words.retry}</button></p>
              ) : waiting && !items.length ? <div className="du-prompt-suggest-wait" aria-hidden="true"><i /><i /><i /></div>
                : !items.length ? <p className="du-prompt-suggest-note">{source.empty ?? words.none}</p>
                : rest > 0 ? <p className="du-prompt-suggest-note">{words.suggest.rest(rest)}</p> : null}
            </div>
          );
        })}
        {groups.length > 1 && !flat.length && !busy && groups.every(group => group.failed === undefined) && <p className="du-prompt-options-empty">{words.none}</p>}
      </div>
      <div className="du-prompt-options-foot du-prompt-suggest-foot" aria-hidden="true">
        <span><Kbd>↵</Kbd>{current?.more ? words.suggest.enter : words.suggest.pick}</span>
        {path.length > 0 && <span><Kbd>⌫</Kbd>{words.suggest.up}</span>}
        <span><Kbd>Esc</Kbd>{words.suggest.dismiss}</span>
      </div>
    </div>
  );
}

/*
  可以上下走的一列。模型、账号、权限、分支、历史、@ 与 / 都用它，键盘规矩因此只有一套：
  上下键移动，Home、End 到头尾，PageUp、PageDown 跳八行，回车选中。不能选的也走得到，看得到原因。
  能几个一起要的，行尾有一枚加号：点它或按 Ctrl+回车是加上或去掉，列表不关；点这一行仍是只要它。
*/
import { Badge } from "../../foundation/status.tsx";
import { useEffect, useId, useLayoutEffect, useMemo, useRef, useState, type KeyboardEvent, type ReactNode, type RefObject } from "react";
import { matchText } from "../../forms/core/match.ts";
import { stride } from "../../foundation/focus.ts";
import { useLatest, useTypeahead } from "../../foundation/hooks.ts";
import { Icon, renderIcon, type IconSource } from "../../foundation/icon.tsx";
import { findByPrefix } from "../../foundation/search.ts";
import { clamp, cx, isComposing, type RootProps } from "../../foundation/utils.ts";
import { usePromptWords } from "../words.tsx";
import "../styles/options.css";

export interface OptionItem {
  id: string;
  label: string;
  description?: ReactNode;
  icon?: IconSource | undefined;
  /** 名字后面的小标签。 */
  tags?: readonly string[] | undefined;
  /** 行尾：时间、快捷键、数字。 */
  end?: ReactNode;
  group?: string | undefined;
  keywords?: readonly string[] | undefined;
  unavailable?: string | undefined;
  tone?: "neutral" | "accent" | "warning" | "danger" | undefined;
  /** 往里还有一层，行尾画箭头。 */
  more?: boolean | undefined;
  /** 可以和别的一起要。行尾的加号说的是这句话。 */
  also?: string | undefined;
  ranges?: readonly (readonly [number, number])[] | undefined;
}

export function filterOptions<T extends { label: string; keywords?: readonly string[] | undefined; description?: ReactNode }>(items: readonly T[], query: string): (T & { ranges?: readonly (readonly [number, number])[] })[] {
  if (!query.trim()) return [...items];
  return items
    .map((item, at) => ({ item, at, match: matchText(item.label, query, [...item.keywords ?? [], ...(typeof item.description === "string" ? [item.description] : [])]) }))
    .filter(row => row.match)
    .sort((a, b) => b.match!.score - a.match!.score || a.at - b.at)
    .map(({ item, match }) => ({ ...item, ranges: match!.ranges }));
}

export function Marked({ text, ranges }: { text: string; ranges?: readonly (readonly [number, number])[] | undefined }) {
  if (!ranges?.length) return <>{text}</>;
  const out: ReactNode[] = [];
  let at = 0;
  ranges.forEach(([from, to], i) => {
    if (from > at) out.push(text.slice(at, from));
    out.push(<mark key={i} className="du-prompt-hit">{text.slice(Math.max(from, at), to)}</mark>);
    at = Math.max(at, to);
  });
  out.push(text.slice(at));
  return <>{out}</>;
}

export interface OptionCursor {
  active: number;
  setActive: (at: number) => void;
  onKeyDown: (event: KeyboardEvent) => boolean;
}

/** 只管光标在第几行。处理了的按键返回 true。 */
export function useOptionCursor(count: number, start: number, onPick: (at: number) => void, reset: unknown): OptionCursor {
  const [active, setActive] = useState(start);
  const [seen, setSeen] = useState(reset);
  if (seen !== reset) { setSeen(reset); setActive(start); }
  const at = count === 0 ? -1 : clamp(active, 0, count - 1);
  const pick = useLatest(onPick);
  return {
    active: at, setActive,
    onKeyDown(event) {
      if (isComposing(event) || event.altKey || event.ctrlKey || event.metaKey || count === 0) return false;
      if (event.key === "Enter") { event.preventDefault(); pick(at); return true; }
      // Home、End 归搜索框里的光标，没有搜索框的列表另外接。
      const to = event.key === "Home" || event.key === "End" ? null : stride(event.key, at, count, { page: 8 });
      if (to === null) return false;
      event.preventDefault();
      setActive(to);
      return true;
    },
  };
}

/** 让第几行看得见，只滚这一列，不带动页面。 */
export function useVisibleRow(list: RefObject<HTMLElement | null>, active: number, key: unknown) {
  useLayoutEffect(() => {
    const box = list.current;
    const row = box?.querySelector<HTMLElement>("[data-active='true']");
    if (!box || !row) return;
    const reveal = () => {
      const view = box.getBoundingClientRect(), own = row.getBoundingClientRect();
      if (!view.height || !own.height) return;
      if (own.top < view.top + 28) box.scrollTop -= view.top + 28 - own.top;
      else if (own.bottom > view.bottom - 4) box.scrollTop += own.bottom - view.bottom + 6;
    };
    reveal();
    // 窄窗里筛选栏移到列表上方，列表变短时选中项本身并没有变。
    const sizes = new ResizeObserver(reveal);
    sizes.observe(box);
    return () => sizes.disconnect();
  }, [list, active, key]);
}

export interface OptionRowProps {
  item: OptionItem;
  id: string;
  active: boolean;
  selected?: boolean | undefined;
  multiple?: boolean | undefined;
  onSelect: () => void;
  onAlso?: (() => void) | undefined;
  onHover: () => void;
}

export function OptionRow({ item, id, active, selected, multiple, onSelect, onAlso, onHover }: OptionRowProps) {
  return (
    <div id={id} role="option" aria-selected={!!selected} aria-disabled={item.unavailable ? true : undefined} data-active={active} data-tone={item.tone}
      className="du-prompt-option"
      // 焦点留在搜索框或列表上，按下不抢。
      onMouseDown={event => event.preventDefault()}
      onPointerMove={() => { if (!active) onHover(); }}
      onClick={onSelect}>
      {multiple && <span className="du-prompt-option-box" aria-hidden="true">{selected && <Icon name="check" size="xs" />}</span>}
      {item.icon && <span className="du-prompt-option-icon">{renderIcon(item.icon, "md")}</span>}
      <span className="du-prompt-option-body">
        <span className="du-prompt-option-line">
          <span className="du-prompt-option-label"><Marked text={item.label} ranges={item.ranges} /></span>
          {item.tags?.map(tag => <Badge key={tag} size="sm" tone="accent">{tag}</Badge>)}
        </span>
        {(item.description || item.unavailable) && <span className="du-prompt-option-detail">{item.unavailable ?? item.description}</span>}
      </span>
      {item.end !== undefined && item.end !== "" && <span className="du-prompt-option-trail">{item.end}</span>}
      {item.more ? <Icon name="chevronRight" size="sm" className="du-prompt-option-more" />
        // 读屏听到的是这一行选没选、怎么加上，这一枚只给鼠标和手指。
        : onAlso && item.also && (selected || !item.unavailable) ? <span className="du-prompt-option-also" aria-hidden="true" title={item.also} data-on={selected || undefined} onClick={event => { event.stopPropagation(); onAlso(); }}><Icon name={selected ? "check" : "plus"} size="md" /></span>
        : !multiple && selected ? <Icon name="check" size="md" className="du-prompt-option-check" /> : null}
    </div>
  );
}

export interface OptionListProps extends RootProps {
  label: string;
  items: readonly OptionItem[];
  value?: string | readonly string[] | null | undefined;
  onSelect: (id: string) => void;
  /** 给了就能几个一起要，见 `also`。 */
  onAlso?: ((id: string) => void) | undefined;
  multiple?: boolean;
  /** 给了占位字就带搜索框。 */
  search?: string | undefined;
  query?: string;
  onQueryChange?: (query: string) => void;
  /** 外面自己检索时设为 false。 */
  filter?: boolean;
  empty?: ReactNode;
  busy?: boolean;
  /** 列表与搜索之间固定不动的内容。 */
  header?: ReactNode;
  footer?: ReactNode;
}

export function OptionList({ label, items, value, onSelect, onAlso, multiple, search, query, onQueryChange, filter = true, empty, busy, header, footer, className, style, ref }: OptionListProps) {
  const words = usePromptWords();
  const id = useId();
  const list = useRef<HTMLDivElement>(null);
  const [own, setOwn] = useState("");
  const text = query ?? own;
  const shown = useMemo(() => filter ? filterOptions(items, text) : [...items] as OptionItem[], [items, text, filter]);
  const isOn = (option: string) => Array.isArray(value) ? value.includes(option) : value === option;
  const start = Math.max(0, text ? 0 : shown.findIndex(item => isOn(item.id)));
  const pick = (at: number) => {
    const item = shown[at];
    if (item && !item.unavailable) onSelect(item.id);
  };
  const cursor = useOptionCursor(shown.length, start, pick, text);
  useVisibleRow(list, cursor.active, shown);

  // 没有搜索框时，打字直接跳到开头相符的一行。
  const typed = useTypeahead();
  const jump = (event: KeyboardEvent) => {
    if (event.key.length !== 1 || event.ctrlKey || event.metaKey || event.altKey) return;
    if (event.key === " ") { event.preventDefault(); pick(cursor.active); return; }
    const found = findByPrefix(shown, cursor.active, typed(event.key), item => item.label);
    if (found >= 0) cursor.setActive(found);
  };
  const join = (at: number) => {
    const item = shown[at];
    if (item?.also && (isOn(item.id) || !item.unavailable)) onAlso?.(item.id);
  };
  const keys = (event: KeyboardEvent) => {
    if (onAlso && event.key === "Enter" && (event.ctrlKey || event.metaKey) && !isComposing(event)) { event.preventDefault(); join(cursor.active); return; }
    if (cursor.onKeyDown(event)) return;
    if (search !== undefined || isComposing(event)) return;
    if (event.key === "Home") { event.preventDefault(); cursor.setActive(0); }
    else if (event.key === "End") { event.preventDefault(); cursor.setActive(shown.length - 1); }
    else jump(event);
  };
  const current = cursor.active >= 0 ? `${id}-${cursor.active}` : undefined;
  let group: string | undefined;
  return (
    <div style={style} ref={ref} className={cx("du-prompt-options", className)}>
      {search !== undefined && (
        <label className="du-prompt-search">
          <Icon name="search" size="md" />
          <input data-autofocus type="text" role="combobox" aria-expanded="true" aria-controls={id} aria-activedescendant={current} aria-label={search} aria-autocomplete="list"
            placeholder={search} value={text} spellCheck={false} autoComplete="off"
            onChange={event => { setOwn(event.target.value); onQueryChange?.(event.target.value); }} onKeyDown={keys} />
        </label>
      )}
      {header}
      <div ref={list} id={id} role="listbox" aria-label={label} aria-multiselectable={multiple || !!onAlso || undefined} aria-busy={busy || undefined} className="du-prompt-options-list"
        {...(search === undefined ? { tabIndex: 0, "data-autofocus": "", "aria-activedescendant": current, onKeyDown: keys } : {})}>
        {shown.map((item, at) => {
          const head = !text && item.group !== group ? item.group : undefined;
          group = item.group;
          return (
            <div key={item.id} role="presentation">
              {head && <div className="du-prompt-options-group" role="presentation">{head}</div>}
              <OptionRow item={item} id={`${id}-${at}`} active={at === cursor.active} selected={isOn(item.id)} multiple={multiple} onSelect={() => pick(at)} onAlso={onAlso && (() => join(at))} onHover={() => cursor.setActive(at)} />
            </div>
          );
        })}
        {shown.length === 0 && <p className="du-prompt-options-empty">{busy ? words.loading : empty ?? words.none}</p>}
      </div>
      {footer && <div className="du-prompt-options-foot">{footer}</div>}
    </div>
  );
}

/** 打开时读一遍结果数。 */
export function useCount(count: number, text: string, say: (text: string) => void) {
  const speak = useLatest(say);
  useEffect(() => {
    const timer = setTimeout(() => speak(text), 500);
    return () => clearTimeout(timer);
  }, [count, text, speak]);
}

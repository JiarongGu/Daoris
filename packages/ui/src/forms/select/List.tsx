import { CheckMark } from "../../foundation/Check.tsx";
import { useEffect, useLayoutEffect, useMemo, useRef, useState } from "react";
import type { KeyboardEvent, MouseEvent, ReactNode } from "react";
import { Spinner } from "../../foundation/Spinner.tsx";
import { Icon } from "../../foundation/Icon.tsx";
import { TextButton } from "../../foundation/Button.tsx";
import { cx, useEvent } from "../core/base.ts";
import { useWords } from "../core/words.tsx";
import { canPick } from "./options.ts";
import type { OptionValue, Row, Source } from "./options.ts";
import "../styles/base.css";
import "../styles/choice.css";
import "../styles/select.css";

/** 加重命中的字 */
export function Marked({ text, ranges }: { text: string; ranges: readonly [number, number][] }) {
  if (!ranges.length) return text;
  const parts: ReactNode[] = [];
  let at = 0;
  for (const [from, to] of ranges) {
    if (from > at) parts.push(text.slice(at, from));
    parts.push(<mark key={from} className="du-forms-hit">{text.slice(from, to)}</mark>);
    at = to;
  }
  parts.push(text.slice(at));
  return parts;
}

export interface Walk<V extends OptionValue> {
  id: string;
  rows: readonly Row<V>[];
  active: number;
  row: Row<V> | undefined;
  setActive: (at: number) => void;
  /** 处理上下、翻页、首尾键；用掉了返回 true */
  onKey: (event: KeyboardEvent) => boolean;
  rowId: (at: number) => string;
  /** 记一次由键盘引起的移动，列表据此滚动 */
  jump: number;
}

/** 列表里“当前是哪一项”。焦点留在输入框，移动的只是这个标记。 */
export function useWalk<V extends OptionValue>(rows: readonly Row<V>[], { id, start, reset }: {
  id: string;
  /** 打开时停在哪一项：已选的那个 */
  start?: (row: Row<V>) => boolean;
  /** 变了就回到起点：查询词、开合 */
  reset: unknown;
}): Walk<V> {
  const [key, setKey] = useState<string | null>(null);
  const [jump, setJump] = useState(0);
  const origin = () => {
    const chosen = start ? rows.findIndex((row) => canPick(row) && start(row)) : -1;
    return chosen >= 0 ? chosen : rows.findIndex(canPick);
  };
  const first = useEvent(origin);
  useLayoutEffect(() => {
    const at = first();
    setKey(at < 0 ? null : rows[at]!.key);
    setJump((last) => last + 1);
    // 只在查询或开合变化时复位
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [reset, first]);
  let active = key === null ? -1 : rows.findIndex((row) => row.key === key);
  if (active < 0) active = origin();
  const go = (from: number, way: 1 | -1, loop: boolean) => {
    for (let step = 0, at = from; step < rows.length; step += 1, at += way) {
      if (at < 0 || at >= rows.length) {
        if (!loop) return;
        at = way > 0 ? 0 : rows.length - 1;
      }
      if (canPick(rows[at])) {
        setKey(rows[at]!.key);
        setJump((last) => last + 1);
        return;
      }
    }
  };
  return {
    id, rows,
    active,
    row: rows[active],
    jump,
    setActive: (at) => {
      if (canPick(rows[at])) setKey(rows[at]!.key);
    },
    rowId: (at) => `${id}-${at}`,
    onKey: (event) => {
      if (event.key === "ArrowDown") go(active + 1, 1, true);
      else if (event.key === "ArrowUp") go(active - 1, -1, true);
      else if (event.key === "PageDown") go(Math.min(active + 8, rows.length - 1), active + 8 >= rows.length ? -1 : 1, false);
      else if (event.key === "PageUp") go(Math.max(active - 8, 0), active - 8 <= 0 ? 1 : -1, false);
      else if (event.key === "Home") go(0, 1, false);
      else if (event.key === "End") go(rows.length - 1, -1, false);
      else return false;
      event.preventDefault();
      return true;
    },
  };
}

export interface OptionListProps<V extends OptionValue> {
  walk: Walk<V>;
  source: Source<V>;
  query: string;
  picked: (value: V) => boolean;
  onSelect: (row: Row<V>) => void;
  multiple?: boolean;
  label?: string;
  minQuery?: number;
  /** 一个选项都没有时说什么 */
  empty?: ReactNode;
}

const many = 100;

export function OptionList<V extends OptionValue>({ walk, source, query, picked, onSelect, multiple, label, minQuery = 0, empty }: OptionListProps<V>) {
  const { id, rows } = walk;
  const words = useWords();
  const box = useRef<HTMLDivElement>(null);
  const [view, setView] = useState({ top: 0, height: 360 });
  const [scale, setScale] = useState(1);
  const sparse = rows.length > many;

  /** 每行顶边的位置，长列表据此只画看得见的 */
  const tops = useMemo(() => {
    if (!sparse) return null;
    const out = new Float64Array(rows.length + 1);
    rows.forEach((row, at) => {
      const height = row.kind === "group" ? 28 : row.kind === "option" && (row.option.description || typeof row.option.disabled === "string") ? 50 : 34;
      out[at + 1] = out[at]! + Math.round(height * scale);
    });
    return out;
  }, [rows, sparse, scale]);

  const seen = useRef(-1);
  useLayoutEffect(() => {
    const node = box.current;
    if (!node) return;
    setScale(parseFloat(getComputedStyle(node).getPropertyValue("--du-scale")) || 1);
    setView({ top: node.scrollTop, height: node.clientHeight || 360 });
  }, []);
  useLayoutEffect(() => {
    const node = box.current;
    if (!node || walk.active < 0 || seen.current === walk.jump) return;
    seen.current = walk.jump;
    if (tops) {
      const top = tops[walk.active]!;
      const bottom = tops[walk.active + 1]!;
      if (top < node.scrollTop) node.scrollTop = Math.max(0, top - 8);
      else if (bottom > node.scrollTop + node.clientHeight) node.scrollTop = bottom - node.clientHeight + 8;
      setView({ top: node.scrollTop, height: node.clientHeight || 360 });
    } else {
      const row = node.querySelector<HTMLElement>(`[data-at="${walk.active}"]`);
      if (!row) return;
      // 第一项前面还有组名，一并露出来
      const lead = walk.active > 0 && rows[walk.active - 1]?.kind === "group" ? 28 : 4;
      if (row.offsetTop - lead < node.scrollTop) node.scrollTop = row.offsetTop - lead;
      else if (row.offsetTop + row.offsetHeight + 4 > node.scrollTop + node.clientHeight) {
        node.scrollTop = row.offsetTop + row.offsetHeight + 4 - node.clientHeight;
      }
    }
  });

  const tail = useEvent(() => {
    const node = box.current;
    if (node && node.scrollHeight - node.scrollTop - node.clientHeight < 120) source.more();
  });
  // 第一页就没有填满，也接着取
  useEffect(tail, [rows, tail]);

  let from = 0;
  let to = rows.length;
  if (tops) {
    while (from < rows.length && tops[from + 1]! < view.top - 200) from += 1;
    to = from;
    while (to < rows.length && tops[to]! < view.top + view.height + 200) to += 1;
  }
  const total = rows.reduce((sum, row) => sum + (row.kind === "group" ? 0 : 1), 0);

  const status = source.state === "failed" ? (
    <div className="du-forms-list-state is-failed" role="alert">
      <Icon name="alert" />
      <span>{words.loadFailed}</span>
      <TextButton onMouseDown={(event) => event.preventDefault()} onClick={source.retry}>{words.retry}</TextButton>
    </div>
  ) : source.state === "short" ? (
    <div className="du-forms-list-state">{words.typeMore(Math.max(1, minQuery - query.trim().length))}</div>
  ) : source.state === "loading" && !rows.length ? (
    <div className="du-forms-list-state"><Spinner size="sm" />{words.loading}</div>
  ) : !rows.length ? (
    <div className="du-forms-list-state">{query.trim() ? words.noMatch(query.trim()) : empty ?? words.noOptions}</div>
  ) : null;

  const draw = (row: Row<V>, at: number) => {
    const style = tops ? { position: "absolute" as const, insetInline: 0, top: tops[at], height: tops[at + 1]! - tops[at]! } : undefined;
    if (row.kind === "group") return <div key={row.key} role="presentation" className="du-forms-list-group" style={style}>{row.label}</div>;
    const active = at === walk.active;
    const shared = {
      id: walk.rowId(at),
      role: "option",
      "data-at": at,
      style,
      // 移动才算，免得列表在指针下滚过时抢走键盘的位置
      onPointerMove: () => {
        if (!active) walk.setActive(at);
      },
      // 焦点留在输入框
      onMouseDown: (event: MouseEvent) => event.preventDefault(),
    } as const;
    if (row.kind === "create") {
      return (
        <div key={row.key} {...shared} aria-selected={false} className={cx("du-forms-item is-create", active && "is-active")} onClick={() => onSelect(row)}>
          <span className="du-forms-slot"><Icon name="plus" /></span>
          <span className="du-forms-item-label">{words.create(row.text)}</span>
        </div>
      );
    }
    const { option, ranges } = row;
    const on = picked(option.value);
    const second = typeof option.disabled === "string" ? option.disabled : option.description;
    return (
      <div
        key={row.key}
        {...shared}
        aria-selected={on}
        aria-disabled={option.disabled ? true : undefined}
        aria-setsize={tops ? total : undefined}
        aria-posinset={tops ? at + 1 : undefined}
        className={cx("du-forms-item", active && "is-active", on && "is-picked", option.disabled && "is-disabled")}
        onClick={() => {
          if (!option.disabled) onSelect(row);
        }}
      >
        {multiple ? <CheckMark checked={on} /> : null}
        {option.icon ? <span className="du-forms-slot">{option.icon}</span> : null}
        <span className="du-forms-item-words">
          <span className="du-forms-item-label" title={option.label}><Marked text={option.label} ranges={ranges} /></span>
          {second ? <span className="du-forms-item-about" title={second}>{second}</span> : null}
        </span>
        {option.end ? <span className="du-forms-item-end">{option.end}</span> : null}
        {multiple ? null : <span className="du-forms-item-check">{on ? <Icon name="check" /> : null}</span>}
      </div>
    );
  };

  return (
    <>
      <div
        ref={box}
        id={id}
        role="listbox"
        // 能滚动的块会被浏览器放进 Tab 次序；这里的键盘由输入框管
        tabIndex={-1}
        aria-label={label ?? words.choose}
        aria-multiselectable={multiple || undefined}
        aria-busy={source.state === "loading" || undefined}
        className={cx("du-forms-list du-forms-scroll", source.state === "loading" && rows.length > 0 && "is-stale")}
        onScroll={(event) => {
          if (tops) setView({ top: event.currentTarget.scrollTop, height: event.currentTarget.clientHeight });
          tail();
        }}
      >
        {tops ? <div style={{ position: "relative", height: tops[rows.length] }}>{rows.slice(from, to).map((row, at) => draw(row, from + at))}</div> : rows.map(draw)}
        {source.state === "more" ? <div className="du-forms-list-state"><Spinner size="sm" />{words.loading}</div> : null}
      </div>
      {status}
      <span className="du-foundation-hidden" role="status">{query.trim() && source.state === "ready" ? words.results(total) : ""}</span>
    </>
  );
}

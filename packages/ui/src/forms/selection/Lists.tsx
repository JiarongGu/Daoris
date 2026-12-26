import type { RootProps } from "../../foundation/utils.ts";
import { CheckMark } from "../../foundation/check.tsx";
import { useId, useMemo, useRef, useState } from "react";
import type { PointerEvent, ReactNode } from "react";
import { Button, IconButton } from "../../foundation/button.tsx";
import { cx, mod, useControlled } from "../core/base.ts";
import type { ChangeMeta, ValueChange } from "../core/base.ts";
import { matchText } from "../core/match.ts";
import { useWords } from "../core/words.tsx";
import { useControl } from "../field/Field.tsx";
import type { ControlProps } from "../field/Field.tsx";
import { SearchField } from "../inputs/Text.tsx";
import { Marked } from "../select/List.tsx";
import type { Option } from "../select/options.ts";
import { useSelection } from "./useSelection.ts";
import type { Selection, SelectionOptions } from "./useSelection.ts";
import "../styles/base.css";
import "../styles/choice.css";
import "../styles/select.css";
import "../styles/combine.css";

export interface SelectableListProps<T> extends Omit<SelectionOptions, "keys" | "canSelect" | "columns">, RootProps {
  items: readonly T[];
  keyOf: (item: T) => string;
  /** 每一项的名字，读屏用 */
  nameOf: (item: T) => string;
  renderItem: (item: T, state: { selected: boolean; index: number }) => ReactNode;
  disabledOf?: (item: T) => boolean;
  /** 前面显示勾选框 */
  checks?: boolean;
  /** 按下空白处拖出一个框，框到的都选上 */
  marquee?: boolean;
  layout?: "list" | "grid";
  /** 选中之后顶上的一条：几项、能做什么 */
  actions?: (selection: Selection) => ReactNode;
  empty?: ReactNode;
  "aria-label": string;
}

interface Frame {
  left: number;
  top: number;
  width: number;
  height: number;
}

/** 能多选的列表或网格。样子由 renderItem 定，选择规则由它负责。 */
export function SelectableList<T>(props: SelectableListProps<T>) {
  const {
    items, keyOf, nameOf, renderItem, disabledOf, checks, marquee, layout = "list", actions, empty, className, "aria-label": label, ...rest
  } = props;
  const words = useWords();
  const box = useRef<HTMLDivElement>(null);
  const table = useMemo(() => new Map(items.map((item) => [keyOf(item), item])), [items, keyOf]);
  const keys = useMemo(() => [...table.keys()], [table]);
  const selection = useSelection({
    ...rest,
    keys,
    behavior: rest.behavior ?? (checks ? "toggle" : "replace"),
    canSelect: (key) => !disabledOf?.(table.get(key)!),
    columns: layout === "grid" ? () => {
      const nodes = [...(box.current?.querySelectorAll<HTMLElement>("[data-select-key]") ?? [])];
      const top = nodes[0]?.offsetTop;
      return Math.max(1, nodes.findIndex((node) => node.offsetTop !== top) < 0 ? nodes.length : nodes.findIndex((node) => node.offsetTop !== top));
    } : undefined,
  });
  const [frame, setFrame] = useState<Frame | null>(null);
  const start = useRef<{ x: number; y: number; base: readonly string[]; live: boolean } | null>(null);

  const sweep = (event: PointerEvent<HTMLDivElement>) => {
    const from = start.current;
    const node = box.current;
    if (!from || !node) return;
    const area = node.getBoundingClientRect();
    const x = event.clientX - area.left + node.scrollLeft;
    const y = event.clientY - area.top + node.scrollTop;
    if (!from.live && Math.hypot(x - from.x, y - from.y) < 5) return;
    if (!from.live) node.setPointerCapture(event.pointerId);
    from.live = true;
    const next = { left: Math.min(x, from.x), top: Math.min(y, from.y), width: Math.abs(x - from.x), height: Math.abs(y - from.y) };
    setFrame(next);
    if (event.clientY > area.bottom - 20) node.scrollTop += 10;
    if (event.clientY < area.top + 20) node.scrollTop -= 10;
    const hit = [...node.querySelectorAll<HTMLElement>("[data-select-key]")].filter((one) => {
      const rect = one.getBoundingClientRect();
      const left = rect.left - area.left + node.scrollLeft;
      const top = rect.top - area.top + node.scrollTop;
      return left < next.left + next.width && left + rect.width > next.left && top < next.top + next.height && top + rect.height > next.top
        && one.getAttribute("aria-disabled") !== "true";
    }).map((one) => one.dataset.selectKey!);
    selection.set([...from.base, ...hit], "drag");
  };

  return (
    <div style={props.style} ref={props.ref} className={cx("du-forms-selectable", className)}>
      {actions ? <SelectionBar selection={selection}>{selection.value.length ? actions(selection) : null}</SelectionBar> : null}
      <div
        ref={box}
        role="listbox"
        aria-label={label}
        aria-multiselectable={!rest.single || undefined}
        data-layout={layout}
        className="du-forms-selectable-body du-forms-scroll"
        {...selection.box}
        onPointerDown={(event) => {
          if (!marquee || rest.single || event.button !== 0 || (event.target as HTMLElement).closest("[data-select-key]")) return;
          const area = event.currentTarget.getBoundingClientRect();
          // 按在滚动条上不算
          if (event.clientX > area.left + event.currentTarget.clientWidth) return;
          event.preventDefault();
          const keep = mod(event) || event.shiftKey;
          start.current = {
            x: event.clientX - area.left + event.currentTarget.scrollLeft, y: event.clientY - area.top + event.currentTarget.scrollTop,
            base: keep ? selection.value : [], live: false,
          };
          if (!keep) selection.clear();
        }}
        onPointerMove={sweep}
        onPointerUp={() => {
          start.current = null;
          setFrame(null);
        }}
        onPointerCancel={() => {
          start.current = null;
          setFrame(null);
        }}
      >
        {items.length ? items.map((item, index) => {
          const key = keyOf(item);
          const off = disabledOf?.(item);
          const selected = selection.has(key);
          return (
            <div
              key={key}
              role="option"
              aria-label={nameOf(item)}
              aria-disabled={off || undefined}
              className={cx("du-forms-selectable-item", selected && "is-picked", off && "is-disabled")}
              {...selection.item(key)}
            >
              {checks ? <CheckMark checked={selected} /> : null}
              {renderItem(item, { selected, index })}
            </div>
          );
        }) : <div className="du-forms-list-state">{empty ?? words.noOptions}</div>}
        {frame ? <i className="du-forms-marquee" style={frame} /> : null}
      </div>
    </div>
  );
}

export interface SelectionBarProps extends RootProps {
  selection: Selection;
  /** 选中之后能做的事 */
  children?: ReactNode;
}

/** 选了几项、全选、清空，和对这几项的动作。没选的时候只剩全选。 */
export function SelectionBar({ selection, children, className, style, ref }: SelectionBarProps) {
  const words = useWords();
  const count = selection.value.length;
  return (
    <div style={style} ref={ref} className={cx("du-forms-selection-bar", count > 0 && "is-on", className)}>
      <button
        type="button"
        role="checkbox"
        aria-checked={selection.state === "all" ? true : selection.state === "some" ? "mixed" : false}
        className="du-forms-selection-all"
        onClick={() => (selection.state === "all" ? selection.clear() : selection.all())}
      >
        <CheckMark checked={selection.state === "some" ? "mixed" : selection.state === "all"} />
        <span role="status">{count ? words.selectedCount(count) : words.selectAll}</span>
      </button>
      <span className="du-forms-grow" />
      {children}
      {count ? (
        <IconButton size="xs" icon="close" label={words.clearSelection} hint={`${words.clearSelection}（Esc）`} onClick={selection.clear} />
      ) : null}
    </div>
  );
}

export interface TransferListProps extends ControlProps, RootProps {
  options: readonly Option<string>[];
  value?: readonly string[];
  defaultValue?: readonly string[];
  onChange?: ValueChange<string[]>;
  searchable?: boolean;
  /** 右边按加入的先后排；默认按原来的次序 */
  keepOrder?: boolean;
  titles?: [string, string];
}

/** 左右两栏，把要的挪到右边。双击或回车直接挪一项，选几项一起挪。 */
export function TransferList(props: TransferListProps) {
  const { options, value, defaultValue, onChange: onValueChange, searchable = true, keepOrder, titles, className, ...rest } = props;
  const words = useWords();
  const control = useControl(rest);
  const [now, set] = useControlled<readonly string[], [ChangeMeta]>(
    value, defaultValue ?? [], onValueChange as ((next: readonly string[], meta: ChangeMeta) => void) | undefined,
  );
  const inside = new Set(now);
  const still = control.disabled || control.readOnly;
  const left = options.filter((option) => !inside.has(option.value));
  const right = keepOrder
    ? now.flatMap((one) => options.find((option) => option.value === one) ?? [])
    : options.filter((option) => inside.has(option.value));
  const add = (keys: readonly string[]) => set([...now, ...keys.filter((key) => !inside.has(key))], { reason: "pick" });
  const drop = (keys: readonly string[]) => set(now.filter((one) => !keys.includes(one)), { reason: "remove" });
  return (
    <div style={props.style} ref={props.ref} {...control.region} role="group" data-tone={control.tone} className={cx("du-forms-transfer", control.disabled && "is-disabled", className)}>
      <TransferSide title={titles?.[0] ?? words.available} options={left} searchable={searchable} still={still} act={words.moveRight} onMove={add} />
      <TransferSide title={titles?.[1] ?? words.chosen} options={right} searchable={searchable} still={still} act={words.moveLeft} onMove={drop} back />
    </div>
  );
}

function TransferSide({ title, options, searchable, still, act, onMove, back }: {
  title: string;
  options: readonly Option<string>[];
  searchable: boolean;
  still: boolean;
  act: string;
  onMove: (keys: readonly string[]) => void;
  back?: boolean;
}) {
  const words = useWords();
  const heading = useId();
  const [query, setQuery] = useState("");
  const [picked, setPicked] = useState<readonly string[]>([]);
  const shown = options.flatMap((option) => {
    const match = matchText(option.label, query, option.keywords);
    return match ? [{ option, ranges: match.ranges }] : [];
  });
  const table = new Map(options.map((option) => [option.value, option]));
  const chosen = picked.filter((key) => table.has(key));
  const move = (keys: readonly string[]) => {
    const live = keys.filter((key) => !table.get(key)?.disabled);
    if (still || !live.length) return;
    onMove(live);
    setPicked(chosen.filter((key) => !live.includes(key)));
  };
  const selection = useSelection({
    keys: shown.map(({ option }) => option.value),
    value: chosen,
    onChange: setPicked,
    canSelect: (key) => !still && !table.get(key)?.disabled,
    onOpen: (key) => move(chosen.includes(key) ? chosen : [key]),
  });
  return (
    <section className={cx("du-forms-transfer-side", back && "is-back")} aria-labelledby={heading}>
      <header>
        <h4 id={heading}>{title}<small>{options.length}</small></h4>
        <Button size="sm" icon="arrowRight" disabled={still || !chosen.length} hint={act} aria-label={`${act}（${chosen.length}）`} onClick={() => move(chosen)}>{chosen.length || null}</Button>
      </header>
      {searchable ? <SearchField aria-label={`${words.search} ${title}`} size="sm" value={query} onChange={setQuery} disabled={still} /> : null}
      <div role="listbox" aria-multiselectable aria-labelledby={heading} className="du-forms-list du-forms-scroll" {...selection.box}>
        {shown.length ? shown.map(({ option, ranges }) => (
          <div
            key={option.value}
            role="option"
            aria-disabled={option.disabled ? true : undefined}
            className={cx("du-forms-item", selection.has(option.value) && "is-active", option.disabled && "is-disabled")}
            {...selection.item(option.value)}
          >
            {option.icon ? <span className="du-forms-slot">{option.icon}</span> : null}
            <span className="du-forms-item-words">
              <span className="du-forms-item-label"><Marked text={option.label} ranges={ranges} /></span>
              {option.description ? <span className="du-forms-item-about">{option.description}</span> : null}
            </span>
          </div>
        )) : <div className="du-forms-list-state">{query.trim() ? words.noMatch(query.trim()) : words.noRows}</div>}
      </div>
    </section>
  );
}

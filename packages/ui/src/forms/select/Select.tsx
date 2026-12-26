import { Spinner } from "../../foundation/Spinner.tsx";
import type { RootProps } from "../../foundation/utils.ts";
import { useId, useMemo, useRef, useState } from "react";
import type { KeyboardEvent, ReactNode, Ref } from "react";
import { Icon } from "../../foundation/Icon.tsx";
import { IconButton, TextButton } from "../../foundation/Button.tsx";
import { useTypeahead } from "../../foundation/hooks.ts";
import { findByPrefix } from "../../foundation/search.ts";
import { composing, cx, mod, useControlled, useMergedRef } from "../core/base.ts";
import type { ChangeMeta, ValueChange } from "../core/base.ts";
import { Popup, type Placement } from "../core/Popup.tsx";
import { useWords } from "../core/words.tsx";
import { useControl } from "../field/Field.tsx";
import type { ControlProps } from "../field/Field.tsx";
import { Frame } from "../inputs/Frame.tsx";
import { OptionList, useWalk } from "./List.tsx";
import { buildRows, useRemembered, useSource } from "./options.ts";
import type { Filter, Loader, Option, OptionValue, Row } from "./options.ts";
import "../../foundation/input.css";
import "../styles/base.css";
import "../styles/field.css";
import "../styles/select.css";

interface SourceProps<V extends OptionValue> {
  options?: readonly Option<V>[];
  /** 按查询去取选项；给了它就不再在本地筛 */
  load?: Loader<V>;
  /** 至少输入几个字才去取 */
  minQuery?: number;
  /** 自定筛选；false 表示不筛 */
  filter?: Filter<V>;
  /** 没有可选项时说什么 */
  empty?: ReactNode;
}

export interface SelectProps<V extends OptionValue> extends ControlProps, SourceProps<V>, Pick<RootProps, "className" | "style"> {
  value?: V | null;
  defaultValue?: V | null;
  onChange?: ValueChange<V | null>;
  /** 需要整个选项而不只是值时 */
  onSelect?: (option: Option<V>) => void;
  placeholder?: string;
  /** 打开后先给一个搜索框；默认选项超过 8 个或远程取选项时才有 */
  searchable?: boolean;
  clearable?: boolean;
  /** 远程选项里，已选值还没取回来时用它写名字 */
  selected?: Option<V>;
  /** 收起时怎么显示已选项 */
  renderValue?: (option: Option<V>) => ReactNode;
  /** 找不到时用输入的字新建；返回新的选项就选中它 */
  onCreate?: (text: string) => Option<V> | void | Promise<Option<V> | void>;
  /** field 是表单里的一格；quiet 没有边框，放在工具栏和撰写框底部 */
  variant?: "field" | "quiet";
  placement?: Placement;
  /** 列表宽度；默认与触发处一样宽，quiet 时随内容 */
  listWidth?: number;
  start?: ReactNode;
  /** 列表下方固定的一行，例如“管理模型…” */
  footer?: ReactNode | ((close: () => void) => ReactNode);
  onOpenChange?: (open: boolean) => void;
  ref?: Ref<HTMLButtonElement>;
}

export function Select<V extends OptionValue = string>(props: SelectProps<V>) {
  const {
    options, load, minQuery, filter, empty, value, defaultValue = null, onChange: onValueChange, onSelect, placeholder, searchable, clearable,
    selected, renderValue, onCreate, variant = "field", placement, listWidth, start, footer, onOpenChange, className, ref, ...rest
  } = props;
  const words = useWords();
  const control = useControl(rest);
  const listId = useId();
  const [now, set] = useControlled<V | null, [ChangeMeta]>(value, defaultValue, onValueChange);
  const [open, setOpenState] = useState(false);
  const [query, setQuery] = useState("");
  const trigger = useRef<HTMLButtonElement>(null);
  const outline = useRef<HTMLDivElement>(null);
  const merged = useMergedRef(trigger, ref);
  const typed = useTypeahead();

  const source = useSource({ options, load, query, open, minQuery });
  const memory = useRemembered(source.options, useMemo(() => (selected ? [selected] : undefined), [selected]));
  const rows = useMemo(
    () => buildRows(source.options, query, load && filter === undefined ? false : filter, onCreate !== undefined && source.state !== "loading"),
    [source.options, source.state, query, filter, load, onCreate],
  );
  const walk = useWalk(rows, { id: listId, reset: `${open}:${query}`, start: (row) => !query && row.kind === "option" && row.option.value === now });
  const search = searchable ?? (load !== undefined || onCreate !== undefined || (options?.length ?? 0) > 8);
  const still = control.disabled || control.readOnly;
  const chosen = now === null ? null : memory.find(now);

  const setOpen = (next: boolean, withQuery = "") => {
    if (next && still) return;
    setQuery(next ? withQuery : "");
    if (next !== open) {
      setOpenState(next);
      onOpenChange?.(next);
    }
  };
  const pick = async (row: Row<V> | undefined) => {
    if (!row || row.kind === "group") return;
    setOpen(false);
    let option: Option<V> | void;
    if (row.kind === "create") option = await onCreate?.(row.text);
    else option = row.option;
    if (!option || option.disabled) return;
    memory.keep(option);
    set(option.value, { reason: row.kind === "create" ? "create" : "pick" });
    onSelect?.(option);
  };

  const onListKey = (event: KeyboardEvent) => {
    if (composing(event)) return;
    if (event.key === "Enter" || (event.key === " " && !search)) {
      event.preventDefault();
      void pick(walk.row);
    } else if (event.key === "Tab") {
      // 与系统下拉一致：Tab 就是选中当前项
      if (search) event.preventDefault();
      void pick(walk.row);
    } else if (event.altKey && event.key === "ArrowUp") {
      event.preventDefault();
      setOpen(false);
    } else if (search && (event.key === "Home" || event.key === "End")) {
      // 留给搜索框移动光标
    } else walk.onKey(event);
  };

  /** 收着的时候打字：直接跳到对应的一项 */
  const typeahead = (char: string) => {
    const list = (options ?? []).filter((option) => !option.disabled);
    const at = list.findIndex((option) => option.value === (open && walk.row?.kind === "option" ? walk.row.option.value : now));
    const hit = list[findByPrefix(list, at, typed(char), (option) => option.label)];
    if (!hit) return;
    if (open) walk.setActive(rows.findIndex((row) => row.kind === "option" && row.option.value === hit.value));
    else {
      set(hit.value, { reason: "pick" });
      onSelect?.(hit);
    }
  };

  const face = chosen ? (
    renderValue ? renderValue(chosen) : (
      <>
        {chosen.icon ? <span className="du-forms-slot">{chosen.icon}</span> : null}
        <span className="du-forms-select-label">{chosen.label}</span>
      </>
    )
  ) : <span className="du-forms-select-label du-forms-hintish">{placeholder ?? words.choose}</span>;

  const popup = {
    role: "combobox",
    "aria-expanded": open,
    "aria-controls": open ? listId : undefined,
    "aria-activedescendant": open && walk.active >= 0 ? walk.rowId(walk.active) : undefined,
  } as const;

  return (
    <div style={props.style} className={cx("du-forms-select", variant === "quiet" && "is-quiet", className)}>
      <div
        ref={outline}
        className={cx("du-foundation-field du-forms-frame", open && "is-active", control.disabled && "is-disabled", control.readOnly && "is-readonly", variant === "quiet" && "is-quiet")}
        data-size={control.size}
        data-tone={control.tone}
      >
        <button
          {...control.native}
          {...(search ? { "aria-haspopup": "listbox", "aria-expanded": open } : { ...popup, "aria-haspopup": "listbox" })}
          ref={merged}
          type="button"
          className="du-forms-input du-forms-select-face"
          disabled={control.disabled}
          aria-required={control.required || undefined}
          title={chosen && !renderValue ? chosen.label : undefined}
          onClick={() => setOpen(!open)}
          onKeyDown={(event) => {
            if (still || composing(event)) return;
            const char = event.key.length === 1 && !mod(event) && !event.altKey && event.key !== " ";
            if (open && !search) {
              if (char) typeahead(event.key);
              else onListKey(event);
            } else if (!open && (event.key === "ArrowDown" || event.key === "ArrowUp")) {
              event.preventDefault();
              setOpen(true);
            } else if (!open && char) {
              if (search) {
                event.preventDefault();
                setOpen(true, event.key);
              } else typeahead(event.key);
            } else if (!open && clearable && (event.key === "Backspace" || event.key === "Delete")) {
              set(null, { reason: "clear" });
            }
          }}
        >
          {start ? <span className="du-forms-slot">{start}</span> : null}
          {face}
        </button>
        {clearable && now !== null && !still ? (
          <IconButton size="xs" icon="close" label={words.clear} tabIndex={-1} onClick={() => set(null, { reason: "clear" })} className="du-forms-clear" />
        ) : null}
        {control.busy ? <span className="du-forms-slot du-forms-busy"><Spinner size="sm" /></span> : null}
        <span className="du-forms-select-arrow" aria-hidden="true">
          {variant === "quiet" ? <Icon name="chevronDown" size="sm" /> : <Icon name="chevronUpDown" size="sm" />}
        </span>
      </div>
      <Popup
        open={open}
        onClose={() => setOpen(false)}
        anchor={outline}
        focus={search ? "first" : "none"}
        placement={placement}
        width={listWidth ?? (variant === "quiet" ? undefined : "least")}
        className="du-forms-picker"
      >
        {search ? (
          <div className="du-forms-picker-search">
            <Icon name="search" size="sm" />
            <input
              {...popup}
              aria-autocomplete="list"
              aria-label={words.searchOptions}
              data-autofocus
              autoComplete="off"
              spellCheck={false}
              placeholder={words.search}
              value={query}
              onChange={(event) => setQuery(event.target.value)}
              onKeyDown={onListKey}
            />
          </div>
        ) : null}
        <OptionList
          walk={walk}
          source={source}
          query={query}
          minQuery={minQuery}
          empty={empty}
          label={rest["aria-label"]}
          picked={(one) => one === now}
          onSelect={(row) => void pick(row)}
        />
        {footer ? <div className="du-forms-picker-foot">{typeof footer === "function" ? footer(() => setOpen(false)) : footer}</div> : null}
      </Popup>
    </div>
  );
}

export interface MultiSelectProps<V extends OptionValue> extends ControlProps, SourceProps<V>, Pick<RootProps, "className" | "style"> {
  value?: readonly V[];
  defaultValue?: readonly V[];
  onChange?: ValueChange<V[]>;
  selected?: readonly Option<V>[];
  placeholder?: string;
  /** 最多选几项；到了上限其余自动停用，并说明原因 */
  max?: number;
  /** 框里最多摆几个，再多收成“另有 N 项”；得到焦点时全部展开 */
  visible?: number;
  /** 列表底部的全选与清空 */
  bulk?: boolean;
  onCreate?: (text: string) => Option<V> | void | Promise<Option<V> | void>;
  ref?: Ref<HTMLInputElement>;
}

/** 多选。选中的摆成小块，打字就筛；空着按退格先点中最后一个，再按一次移除。 */
export function MultiSelect<V extends OptionValue = string>(props: MultiSelectProps<V>) {
  const {
    options, load, minQuery, filter, empty, value, defaultValue, onChange: onValueChange, selected, placeholder, max = Infinity, visible = 6,
    bulk = true, onCreate, className, ref, ...rest
  } = props;
  const words = useWords();
  const control = useControl(rest);
  const listId = useId();
  const [now, set] = useControlled<readonly V[], [ChangeMeta]>(
    value, defaultValue ?? [], onValueChange as ((next: readonly V[], meta: ChangeMeta) => void) | undefined,
  );
  const [open, setOpen] = useState(false);
  const [query, setQuery] = useState("");
  const [inside, setInside] = useState(false);
  const [aimed, setAimed] = useState(-1);
  const frame = useRef<HTMLDivElement>(null);
  const input = useRef<HTMLInputElement>(null);
  const merged = useMergedRef(input, ref);
  const still = control.disabled || control.readOnly;

  const source = useSource({ options, load, query, open, minQuery });
  const memory = useRemembered(source.options, selected);
  const full = now.length >= max;
  const offered = useMemo(
    () => (full ? source.options.map((option) => (now.includes(option.value) || option.disabled ? option : { ...option, disabled: words.limitReached(max) })) : source.options),
    [full, source.options, now, max, words],
  );
  const rows = useMemo(
    () => buildRows(offered, query, load && filter === undefined ? false : filter, onCreate !== undefined && !full && source.state !== "loading"),
    [offered, query, filter, load, onCreate, full, source.state],
  );
  const walk = useWalk(rows, { id: listId, reset: `${open}:${query}` });
  const shown = rows.flatMap((row) => (row.kind === "option" && !row.option.disabled ? [row.option] : []));
  const allShown = shown.length > 0 && shown.every((option) => now.includes(option.value));

  const drop = (at: number) => {
    set(now.filter((_, index) => index !== at), { reason: "remove" });
    setAimed(-1);
  };
  const toggle = async (row: Row<V> | undefined) => {
    if (!row || row.kind === "group") return;
    if (row.kind === "create") {
      const option = await onCreate?.(row.text);
      setQuery("");
      if (option && !now.includes(option.value)) {
        memory.keep(option);
        set([...now, option.value], { reason: "create" });
      }
      return;
    }
    const { option } = row;
    memory.keep(option);
    if (now.includes(option.value)) set(now.filter((one) => one !== option.value), { reason: "remove" });
    else if (!full) set([...now, option.value], { reason: "pick" });
    // 搜到一个选一个：选完把查询词选中，接着打字就是下一次搜索
    if (query) input.current?.select();
  };

  const tags = inside || now.length <= visible + 1 ? now : now.slice(0, visible);
  return (
    <div style={props.style}
      className={cx("du-forms-multi", className)}
      onFocus={() => setInside(true)}
      onBlur={(event) => {
        if (event.currentTarget.contains(event.relatedTarget)) return;
        setInside(false);
        setOpen(false);
        setQuery("");
        setAimed(-1);
      }}
    >
      <Frame
        ref={frame}
        control={control}
        multiline
        className={cx("is-tags", open && "is-active")}
        end={now.length > 1 && !still ? (
          <IconButton size="xs" icon="close" label={words.clearSelection} tabIndex={-1} onMouseDown={(event) => event.preventDefault()} onClick={() => set([], { reason: "clear" })} className="du-forms-clear" />
        ) : undefined}
      >
        <div
          className="du-forms-tags"
          onClick={() => {
            if (!still) setOpen(true);
          }}
        >
          {tags.map((one, at) => {
            const option = memory.find(one);
            return (
              <span key={String(one)} className={cx("du-forms-token", aimed === at && "is-aimed")}>
                {option.icon ? <span className="du-forms-slot">{option.icon}</span> : null}
                <span className="du-forms-token-label" title={option.label}>{option.label}</span>
                {still ? null : (
                  <button
                    type="button"
                    tabIndex={-1}
                    aria-label={words.removeItem(option.label)}
                    onMouseDown={(event) => event.preventDefault()}
                    onClick={(event) => {
                      event.stopPropagation();
                      drop(at);
                    }}
                  >
                    <Icon name="close" size="xs" />
                  </button>
                )}
              </span>
            );
          })}
          {tags.length < now.length ? <span className="du-forms-token is-rest">{words.andMore(now.length - tags.length)}</span> : null}
          <input
            {...control.native}
            ref={merged}
            role="combobox"
            aria-autocomplete="list"
            aria-haspopup="listbox"
            aria-expanded={open}
            aria-controls={open ? listId : undefined}
            aria-activedescendant={open && walk.active >= 0 ? walk.rowId(walk.active) : undefined}
            aria-required={control.required || undefined}
            autoComplete="off"
            spellCheck={false}
            className="du-forms-input"
            // 空着的时候只占一点位置，不把输入框挤到下一行
            size={Math.max(2, query.length + 1)}
            placeholder={now.length ? undefined : placeholder ?? words.choose}
            disabled={control.disabled}
            readOnly={control.readOnly}
            value={query}
            onChange={(event) => {
              setQuery(event.target.value);
              setAimed(-1);
              setOpen(true);
            }}
            onKeyDown={(event) => {
              if (still || composing(event)) return;
              const edge = event.currentTarget.selectionEnd === 0;
              if (event.key === "Backspace" && query === "" && now.length) {
                event.preventDefault();
                if (aimed >= 0) {
                  drop(aimed);
                  setAimed(Math.min(aimed, now.length - 2));
                } else setAimed(now.length - 1);
              } else if (event.key === "Delete" && aimed >= 0) {
                event.preventDefault();
                drop(aimed);
              } else if (event.key === "ArrowLeft" && edge && now.length) {
                event.preventDefault();
                setAimed(aimed < 0 ? now.length - 1 : Math.max(0, aimed - 1));
              } else if (event.key === "ArrowRight" && aimed >= 0) {
                event.preventDefault();
                setAimed(aimed + 1 < now.length ? aimed + 1 : -1);
              } else if (!open) {
                if (event.key === "ArrowDown" || event.key === "ArrowUp" || (event.altKey && event.key === "ArrowDown")) {
                  event.preventDefault();
                  setOpen(true);
                }
              } else if (event.key === "Enter") {
                event.preventDefault();
                void toggle(walk.row);
              } else if (event.key === "Tab") setOpen(false);
              else if (event.key !== "Home" && event.key !== "End") walk.onKey(event);
            }}
          />
        </div>
      </Frame>
      <Popup open={open && !still} onClose={() => setOpen(false)} anchor={frame} width="equal" className="du-forms-picker">
        <OptionList
          walk={walk}
          source={source}
          query={query}
          minQuery={minQuery}
          empty={empty}
          label={rest["aria-label"]}
          multiple
          picked={(one) => now.includes(one)}
          onSelect={(row) => void toggle(row)}
        />
        {bulk ? (
          <div className="du-forms-picker-foot">
            <span>{Number.isFinite(max) ? words.pickedOf(now.length, max) : words.picked(now.length)}</span>
            {!Number.isFinite(max) && shown.length > 1 ? (
              <TextButton onMouseDown={(event) => event.preventDefault()} onClick={() => {
                  // 只作用于筛出来的这些
                  for (const option of shown) memory.keep(option);
                  const these = new Set(shown.map((option) => option.value));
                  set(allShown ? now.filter((one) => !these.has(one)) : [...new Set([...now, ...these])], { reason: allShown ? "clear" : "pick" });
                }}>
                {allShown ? words.clearSelection : words.selectAll}
              </TextButton>
            ) : null}
          </div>
        ) : null}
      </Popup>
    </div>
  );
}

export interface ComboboxProps extends ControlProps, SourceProps<string>, Pick<RootProps, "className" | "style"> {
  /** 框里的字。选项只是建议，写什么都可以 */
  value?: string;
  defaultValue?: string;
  onChange?: ValueChange<string>;
  onSelect?: (option: Option<string>) => void;
  onCommit?: (value: string) => void;
  placeholder?: string;
  start?: ReactNode;
  clearable?: boolean;
  ref?: Ref<HTMLInputElement>;
}

/** 可以随便写，也可以从建议里挑。只能从选项里挑的，用 Select。 */
export function Combobox(props: ComboboxProps) {
  const {
    options, load, minQuery, filter, empty, value, defaultValue = "", onChange: onValueChange, onSelect, onCommit, placeholder, start, clearable,
    className, ref, ...rest
  } = props;
  const words = useWords();
  const control = useControl(rest);
  const listId = useId();
  const [now, set] = useControlled<string, [ChangeMeta]>(value, defaultValue, onValueChange);
  const [open, setOpen] = useState(false);
  // 刚打开时给全部建议；动了字才开始筛
  const [typing, setTyping] = useState(false);
  const [aimed, setAimed] = useState(false);
  const frame = useRef<HTMLDivElement>(null);
  const box = useRef<HTMLInputElement>(null);
  const merged = useMergedRef(box, ref);
  const given = useRef(now);
  const query = typing ? now : "";
  const source = useSource({ options, load, query, open, minQuery });
  const rows = useMemo(() => buildRows(source.options, query, load && filter === undefined ? false : filter), [source.options, query, filter, load]);
  const walk = useWalk(rows, { id: listId, reset: `${open}:${query}`, start: (row) => row.kind === "option" && row.option.label === now });
  const still = control.disabled || control.readOnly;
  const visible = open && !still && (rows.length > 0 || source.state !== "ready" || empty !== undefined);

  const show = () => {
    setTyping(false);
    setAimed(false);
    setOpen(true);
  };
  const commit = (text: string) => {
    if (given.current === text) return;
    given.current = text;
    onCommit?.(text);
  };
  const pick = (row: Row<string> | undefined) => {
    if (row?.kind !== "option") return;
    set(row.option.label, { reason: "pick" });
    setOpen(false);
    onSelect?.(row.option);
    commit(row.option.label);
  };

  return (
    <div style={props.style} className={cx("du-forms-combo", className)}>
      <Frame
        ref={frame}
        control={control}
        start={start}
        onClear={clearable && now !== "" ? () => {
          set("", { reason: "clear" });
          commit("");
          box.current?.focus();
        } : false}
        end={(
          <IconButton size="xs" icon="chevronDown" label={words.expand} tabIndex={-1} disabled={still} onMouseDown={(event) => event.preventDefault()} onClick={() => {
              box.current?.focus();
              if (open) setOpen(false);
              else show();
            }} />
        )}
      >
        <input
          {...control.native}
          ref={merged}
          role="combobox"
          aria-autocomplete="list"
          aria-haspopup="listbox"
          aria-expanded={visible}
          aria-controls={visible ? listId : undefined}
          aria-activedescendant={visible && aimed && walk.active >= 0 ? walk.rowId(walk.active) : undefined}
          aria-required={control.required || undefined}
          autoComplete="off"
          spellCheck={false}
          className="du-forms-input"
          placeholder={placeholder}
          disabled={control.disabled}
          readOnly={control.readOnly}
          value={now}
          onFocus={() => {
            given.current = now;
          }}
          onChange={(event) => {
            set(event.target.value, { reason: "type" });
            setTyping(true);
            setAimed(false);
            setOpen(true);
          }}
          onBlur={() => {
            setOpen(false);
            commit(now);
          }}
          onKeyDown={(event) => {
            if (still || composing(event)) return;
            if (!visible) {
              if (event.key === "ArrowDown" || event.key === "ArrowUp") {
                event.preventDefault();
                show();
              } else if (event.key === "Enter") commit(now);
              return;
            }
            if (event.key === "Enter") {
              // 没有用方向键点过建议，回车就是采用自己写的
              if (aimed) {
                event.preventDefault();
                pick(walk.row);
              } else {
                setOpen(false);
                commit(now);
              }
            } else if (event.key === "Tab") setOpen(false);
            else if (event.key === "ArrowDown" && !aimed) {
              event.preventDefault();
              setAimed(true);
            } else if (event.key !== "Home" && event.key !== "End" && walk.onKey(event)) setAimed(true);
          }}
        />
      </Frame>
      <Popup open={visible} onClose={() => setOpen(false)} anchor={frame} width="equal" className={cx("du-forms-picker", !aimed && "is-loose")}>
        <OptionList
          walk={walk}
          source={source}
          query={query}
          minQuery={minQuery}
          empty={empty}
          label={rest["aria-label"]}
          picked={(one) => rows.some((row) => row.kind === "option" && row.option.value === one && row.option.label === now)}
          onSelect={pick}
        />
      </Popup>
    </div>
  );
}

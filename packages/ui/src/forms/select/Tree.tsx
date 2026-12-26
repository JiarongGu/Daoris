import { useMergedRef } from "../../foundation/hooks.ts";
import type { RootProps } from "../../foundation/utils.ts";
import { useWords as useCommonWords } from "../../foundation/words.tsx";
import { Badge } from "../../foundation/Status.tsx";
import { CheckMark } from "../../foundation/Check.tsx";
import { useId, useLayoutEffect, useMemo, useRef, useState } from "react";
import type { CSSProperties, KeyboardEvent, ReactNode, Ref } from "react";
import { Spinner } from "../../foundation/Spinner.tsx";
import { Icon } from "../../foundation/Icon.tsx";
import { IconButton, TextButton } from "../../foundation/Button.tsx";
import { composing, cx, useControlled, useEvent } from "../core/base.ts";
import type { ChangeMeta, ValueChange } from "../core/base.ts";
import { matchText } from "../core/match.ts";
import { Popup } from "../core/Popup.tsx";
import { useWords } from "../core/words.tsx";
import { useControl } from "../field/Field.tsx";
import type { Control, ControlProps } from "../field/Field.tsx";
import { Marked } from "./List.tsx";
import "../../foundation/input.css";
import "../styles/base.css";
import "../styles/field.css";
import "../styles/choice.css";
import "../styles/select.css";

export interface TreeNode {
  value: string;
  label: string;
  description?: string;
  icon?: ReactNode;
  disabled?: boolean;
  keywords?: readonly string[];
  children?: readonly TreeNode[];
  /** 有下级但还没取；展开时通过 loadChildren 去取 */
  lazy?: boolean;
}

interface Line {
  node: TreeNode;
  depth: number;
  parent: number;
  open: boolean;
  branch: boolean;
  ranges: [number, number][];
  at: number;
  of: number;
}

const leavesOf = (node: TreeNode): string[] =>
  node.children?.length ? node.children.flatMap(leavesOf) : node.disabled ? [] : [node.value];

export type Ticked = "all" | "some" | "none";

export function tickOf(node: TreeNode, picked: ReadonlySet<string>): Ticked {
  const leaves = leavesOf(node);
  const count = leaves.filter((leaf) => picked.has(leaf)).length;
  return !leaves.length || !count ? (picked.has(node.value) ? "all" : "none") : count === leaves.length ? "all" : "some";
}

/** 整棵都选中的只说最上面那一个名字。 */
export function summarize(nodes: readonly TreeNode[], picked: ReadonlySet<string>): TreeNode[] {
  return nodes.flatMap((node) => {
    const tick = tickOf(node, picked);
    return tick === "all" ? [node] : tick === "some" && node.children ? summarize(node.children, picked) : [];
  });
}

export interface TreeListProps extends RootProps {
  nodes: readonly TreeNode[];
  /** 选中的末级值。单选时最多一个，也可以是有下级的那一层 */
  value: readonly string[];
  onChange: (value: string[], meta: ChangeMeta) => void;
  multiple?: boolean;
  /** 单选时只能选末级，点上级是展开 */
  leavesOnly?: boolean;
  query?: string;
  loadChildren?: (node: TreeNode) => Promise<readonly TreeNode[]>;
  defaultOpen?: readonly string[];
  disabled?: boolean;
  id?: string;
  "aria-label"?: string;
  "aria-labelledby"?: string;
  /** 焦点在外面的搜索框时，由它把键盘交进来 */
  keys?: { current: ((event: KeyboardEvent) => void) | null };
  onActive?: (id: string | undefined) => void;
}

/** 可展开的多级列表。多选时勾上级等于勾齐下级；搜索时只留下命中的枝。 */
export function TreeList(props: TreeListProps) {
  const {
    nodes, value, onChange: onValueChange, multiple, leavesOnly, query = "", loadChildren, defaultOpen, disabled, id, keys, onActive, className, ...names
  } = props;
  const words = useWords();
  const own = useId();
  const base = id ?? own;
  const picked = useMemo(() => new Set(value), [value]);
  const [opened, setOpened] = useState<ReadonlySet<string>>(() => {
    const start = new Set(defaultOpen ?? []);
    // 已选的那几项一打开就看得见
    const walk = (list: readonly TreeNode[]): boolean =>
      list.reduce((any, node) => {
        const inside = node.children ? walk(node.children) : false;
        if (inside) start.add(node.value);
        return any || inside || value.includes(node.value);
      }, false);
    walk(nodes);
    return start;
  });
  const [fetched, setFetched] = useState<ReadonlyMap<string, readonly TreeNode[] | "loading" | "failed">>(new Map());
  const [active, setActive] = useState<string | null>(null);
  const box = useRef<HTMLDivElement>(null);
  const outer = useMergedRef(box, props.ref);
  const focused = useRef(false);

  const lines = useMemo(() => {
    const out: Line[] = [];
    const wanted = query.trim();
    const visit = (list: readonly TreeNode[], depth: number, parent: number, under: boolean): boolean => {
      let any = false;
      list.forEach((raw, at) => {
        const got = fetched.get(raw.value);
        const node = Array.isArray(got) ? { ...raw, children: got as readonly TreeNode[] } : raw;
        const hit = wanted ? matchText(node.label, wanted, node.keywords) : null;
        const branch = Boolean(node.children?.length) || (node.lazy === true && !Array.isArray(got));
        const mine = out.length;
        const line: Line = { node, depth, parent, branch, open: false, ranges: hit?.ranges ?? [], at: at + 1, of: list.length };
        out.push(line);
        let inside = false;
        if (node.children?.length && (wanted || opened.has(node.value))) {
          line.open = true;
          inside = visit(node.children, depth + 1, mine, under || Boolean(hit));
        }
        if (wanted && !hit && !inside && !under) out.length = mine;
        else {
          any = true;
          // 自己命中、下级没命中时收着，不把整枝摊开
          if (wanted && hit && !inside) {
            out.length = mine + 1;
            line.open = false;
          }
          if (!node.children?.length && branch) line.open = opened.has(node.value);
        }
      });
      return any;
    };
    visit(nodes, 0, -1, false);
    return out;
  }, [nodes, opened, fetched, query]);

  const found = lines.findIndex((line) => line.node.value === active);
  const here = found >= 0 ? found : Math.max(0, lines.findIndex((line) => picked.has(line.node.value)));
  const nodeId = (at: number) => `${base}-${at}`;
  const report = useEvent(() => onActive?.(lines.length ? nodeId(here) : undefined));
  useLayoutEffect(report, [here, lines.length, report]);

  const fetchInto = (node: TreeNode) => {
    if (!loadChildren || fetched.get(node.value) === "loading") return;
    setFetched((last) => new Map(last).set(node.value, "loading"));
    loadChildren(node).then(
      (children) => setFetched((last) => new Map(last).set(node.value, children)),
      () => setFetched((last) => new Map(last).set(node.value, "failed")),
    );
  };
  const expand = (line: Line, on: boolean) => {
    const next = new Set(opened);
    if (on) next.add(line.node.value);
    else next.delete(line.node.value);
    setOpened(next);
    if (on && line.node.lazy && !line.node.children && !Array.isArray(fetched.get(line.node.value))) fetchInto(line.node);
  };
  const pick = (line: Line) => {
    const { node } = line;
    if (disabled || node.disabled) return;
    if (!multiple) {
      if (leavesOnly && line.branch) return expand(line, !line.open);
      return onValueChange([node.value], { reason: "pick" });
    }
    const leaves = leavesOf(node);
    // 还没取下级的，先当作一个整体
    const these = leaves.length ? leaves : [node.value];
    const next = new Set(picked);
    const off = tickOf(node, picked) === "all";
    for (const leaf of these) {
      if (off) next.delete(leaf);
      else next.add(leaf);
    }
    onValueChange([...next], { reason: off ? "remove" : "pick" });
  };

  const goTo = (at: number) => {
    const line = lines[at];
    if (!line) return;
    setActive(line.node.value);
    const row = box.current?.querySelector<HTMLElement>(`[id="${CSS.escape(nodeId(at))}"]`);
    row?.scrollIntoView({ block: "nearest" });
    if (focused.current) row?.focus({ preventScroll: true });
  };
  const onKey = useEvent((event: KeyboardEvent) => {
    const line = lines[here];
    if (!line || composing(event)) return;
    const typing = (event.target as HTMLElement).tagName === "INPUT";
    if (event.key === "ArrowDown") goTo(Math.min(here + 1, lines.length - 1));
    else if (event.key === "ArrowUp") goTo(Math.max(here - 1, 0));
    else if (event.key === "ArrowRight" && line.branch && !(typing && query)) {
      if (!line.open) expand(line, true);
      else goTo(here + 1);
    } else if (event.key === "ArrowLeft" && !(typing && query)) {
      if (line.branch && line.open) expand(line, false);
      else if (line.parent >= 0) goTo(line.parent);
      else return;
    } else if (event.key === "Home" && !typing) goTo(0);
    else if (event.key === "End" && !typing) goTo(lines.length - 1);
    else if (event.key === "Enter" || (event.key === " " && !typing)) pick(line);
    else if (event.key === "*" && !typing) {
      // 展开同一层的全部
      setOpened(new Set([...opened, ...lines.filter((one) => one.parent === line.parent && one.branch && !one.node.lazy).map((one) => one.node.value)]));
    } else return;
    event.preventDefault();
  });
  useLayoutEffect(() => {
    if (keys) keys.current = onKey;
  }, [keys, onKey]);

  return (
    <div style={props.style}
      {...names}
      ref={outer}
      id={base}
      role="tree"
      aria-multiselectable={multiple || undefined}
      aria-disabled={disabled || undefined}
      className={cx("du-forms-tree du-forms-scroll", className)}
      onFocus={() => {
        focused.current = !keys;
      }}
      onBlur={() => {
        focused.current = false;
      }}
      onKeyDown={keys ? undefined : onKey}
    >
      {lines.length ? lines.map((line, at) => {
        const { node } = line;
        const tick = multiple ? tickOf(node, picked) : picked.has(node.value) ? "all" : "none";
        const state = fetched.get(node.value);
        return (
          <div
            key={node.value}
            id={nodeId(at)}
            role="treeitem"
            aria-level={line.depth + 1}
            aria-posinset={line.at}
            aria-setsize={line.of}
            aria-expanded={line.branch ? line.open : undefined}
            aria-selected={multiple ? undefined : tick === "all"}
            aria-checked={multiple ? (tick === "some" ? "mixed" : tick === "all") : undefined}
            aria-disabled={node.disabled || disabled || undefined}
            tabIndex={keys || disabled ? -1 : at === here ? 0 : -1}
            className={cx("du-forms-item du-forms-tree-item", at === here && "is-active", tick !== "none" && !multiple && "is-picked", (node.disabled || disabled) && "is-disabled")}
            style={{ "--du-forms-depth": line.depth } as CSSProperties}
            onMouseDown={(event) => {
              if (keys) event.preventDefault();
            }}
            onClick={() => {
              setActive(node.value);
              pick(line);
            }}
          >
            {line.branch ? (
              <button
                type="button"
                tabIndex={-1}
                className={cx("du-forms-twist", line.open && "is-open")}
                aria-label={line.open ? words.collapse : words.expand}
                onMouseDown={(event) => {
                  if (keys) event.preventDefault();
                }}
                onClick={(event) => {
                  event.stopPropagation();
                  setActive(node.value);
                  expand(line, !line.open);
                }}
              >
                {state === "loading" ? <Spinner size="xs" /> : <Icon name="chevronRight" size="sm" />}
              </button>
            ) : <span className="du-forms-twist" />}
            {multiple ? <CheckMark checked={tick === "some" ? "mixed" : tick === "all"} /> : null}
            {node.icon ? <span className="du-forms-slot">{node.icon}</span> : null}
            <span className="du-forms-item-words">
              <span className="du-forms-item-label" title={node.label}><Marked text={node.label} ranges={line.ranges} /></span>
              {node.description ? <span className="du-forms-item-about">{node.description}</span> : null}
            </span>
            {state === "failed" ? (
              <TextButton tone="danger" icon="alert" tabIndex={-1} onClick={(event) => {
                  event.stopPropagation();
                  fetchInto(node);
                }}>{words.retry}
              </TextButton>
            ) : null}
            {!multiple && tick === "all" ? <span className="du-forms-item-check"><Icon name="check" /></span> : null}
          </div>
        );
      }) : <div className="du-forms-list-state">{query.trim() ? words.noMatch(query.trim()) : words.noOptions}</div>}
    </div>
  );
}

const pathTo = (nodes: readonly TreeNode[], value: string): TreeNode[] | null => {
  for (const node of nodes) {
    if (node.value === value) return [node];
    const rest = node.children ? pathTo(node.children, value) : null;
    if (rest) return [node, ...rest];
  }
  return null;
};

export interface TreeSelectProps extends ControlProps, RootProps {
  nodes: readonly TreeNode[];
  value?: readonly string[];
  defaultValue?: readonly string[];
  onChange?: ValueChange<string[]>;
  multiple?: boolean;
  leavesOnly?: boolean;
  searchable?: boolean;
  clearable?: boolean;
  placeholder?: string;
  /** 单选时把上级也写出来：“华东 / 上海” */
  showPath?: boolean;
  loadChildren?: TreeListProps["loadChildren"];
  defaultOpen?: readonly string[];
}

function TreeButton({ ref, control, open, popup, title, show, close, clear, children }: {
  ref: Ref<HTMLDivElement>;
  control: Control;
  open: boolean;
  popup: "tree" | "dialog";
  title?: string;
  show: () => void;
  close: () => void;
  clear?: () => void;
  children: ReactNode;
}) {
  const words = useWords();
  const still = control.disabled || control.readOnly;
  return (
    <div
      ref={ref}
      className={cx("du-foundation-field du-forms-frame", open && "is-active", control.disabled && "is-disabled", control.readOnly && "is-readonly")}
      data-size={control.size}
      data-tone={control.tone}
    >
      <button
        {...control.native}
        type="button"
        className="du-forms-input du-forms-select-face"
        aria-haspopup={popup}
        aria-expanded={open}
        disabled={control.disabled}
        title={title}
        onClick={() => {
          if (open) close();
          else if (!still) show();
        }}
        onKeyDown={(event) => {
          if (!open && !still && (event.key === "ArrowDown" || event.key === "ArrowUp")) {
            event.preventDefault();
            show();
          }
        }}
      >
        {children}
      </button>
      {clear && !still ? (
        <IconButton size="xs" icon="close" label={words.clear} tabIndex={-1} onClick={clear} className="du-forms-clear" />
      ) : null}
      <span className="du-forms-select-arrow" aria-hidden="true"><Icon name="chevronUpDown" size="sm" /></span>
    </div>
  );
}

export function TreeSelect(props: TreeSelectProps) {
  const { list: listed } = useCommonWords();
  const {
    nodes, value, defaultValue, onChange: onValueChange, multiple, leavesOnly, searchable = true, clearable, placeholder, showPath, loadChildren,
    defaultOpen, className, ...rest
  } = props;
  const words = useWords();
  const control = useControl(rest);
  const treeId = useId();
  const [now, set] = useControlled<readonly string[], [ChangeMeta]>(
    value, defaultValue ?? [], onValueChange as ((next: readonly string[], meta: ChangeMeta) => void) | undefined,
  );
  const [open, setOpen] = useState(false);
  const [query, setQuery] = useState("");
  const [active, setActive] = useState<string>();
  const outline = useRef<HTMLDivElement>(null);
  const keys = useRef<((event: KeyboardEvent) => void) | null>(null);
  const names = useMemo(() => {
    if (multiple) return summarize(nodes, new Set(now)).map((node) => node.label);
    const path = now[0] === undefined ? null : pathTo(nodes, now[0]);
    return path ? [showPath ? path.map((node) => node.label).join(" / ") : path[path.length - 1]!.label] : now.slice(0, 1);
  }, [nodes, now, multiple, showPath]);
  const close = () => {
    setOpen(false);
    setQuery("");
  };
  return (
    <div style={props.style} ref={props.ref} className={cx("du-forms-select", className)}>
      <TreeButton
        ref={outline} control={control} open={open} popup="tree"
        title={listed(names)} show={() => setOpen(true)} close={close}
        clear={clearable && now.length ? () => set([], { reason: "clear" }) : undefined}
      >
        <span className={cx("du-forms-select-label", !names.length && "du-forms-hintish")}>
          {names.length ? listed(names.slice(0, 3)) : placeholder ?? words.choose}
        </span>
        {names.length > 3 ? <Badge size="sm">+{names.length - 3}</Badge> : null}
      </TreeButton>
      <Popup open={open} onClose={close} anchor={outline} width="least" focus="first" className="du-forms-picker">
        {searchable ? (
          <div className="du-forms-picker-search">
            <Icon name="search" size="sm" />
            <input
              role="combobox"
              data-autofocus
              aria-expanded
              aria-controls={treeId}
              aria-activedescendant={active}
              aria-label={words.searchOptions}
              placeholder={words.search}
              autoComplete="off"
              spellCheck={false}
              value={query}
              onChange={(event) => setQuery(event.target.value)}
              onKeyDown={(event) => {
                if (event.key === "Tab" && !composing(event)) {
                  event.preventDefault();
                  close();
                } else keys.current?.(event);
              }}
            />
          </div>
        ) : null}
        <TreeList
          id={treeId}
          nodes={nodes}
          value={now}
          query={query}
          multiple={multiple}
          leavesOnly={leavesOnly}
          loadChildren={loadChildren}
          defaultOpen={defaultOpen}
          keys={searchable ? keys : undefined}
          onActive={setActive}
          aria-label={rest["aria-label"] ?? words.choose}
          onChange={(next, meta) => {
            set(next, meta);
            if (!multiple) close();
          }}
        />
        {multiple ? (
          <div className="du-forms-picker-foot">
            <span>{words.picked(now.length)}</span>
            {now.length ? <TextButton onClick={() => set([], { reason: "clear" })}>{words.clearSelection}</TextButton> : null}
          </div>
        ) : null}
      </Popup>
    </div>
  );
}

export interface CascaderProps extends ControlProps, RootProps {
  nodes: readonly TreeNode[];
  /** 从最上级到选中一级的值 */
  value?: readonly string[];
  defaultValue?: readonly string[];
  onChange?: ValueChange<string[]>;
  placeholder?: string;
  clearable?: boolean;
}

/** 级联：一级一列，左右键换列，上下键换行。打字就在整条路径里搜。 */
export function Cascader(props: CascaderProps) {
  const { nodes, value, defaultValue, onChange: onValueChange, placeholder, clearable, className, ...rest } = props;
  const words = useWords();
  const control = useControl(rest);
  const base = useId();
  const [now, set] = useControlled<readonly string[], [ChangeMeta]>(
    value, defaultValue ?? [], onValueChange as ((next: readonly string[], meta: ChangeMeta) => void) | undefined,
  );
  const [open, setOpen] = useState(false);
  const [query, setQuery] = useState("");
  // 正在看的路径，最后一个是键盘所在
  const [trail, setTrail] = useState<readonly string[]>([]);
  const [hit, setHit] = useState(0);
  const outline = useRef<HTMLDivElement>(null);
  const panel = useRef<HTMLDivElement>(null);

  const along = (path: readonly string[]) => {
    const out: TreeNode[] = [];
    let list: readonly TreeNode[] | undefined = nodes;
    for (const step of path) {
      const node: TreeNode | undefined = list?.find((one) => one.value === step);
      if (!node) break;
      out.push(node);
      list = node.children;
    }
    return out;
  };
  const chosen = along(now);
  const walked = along(trail);
  const columns = [nodes, ...walked.flatMap((node) => (node.children?.length ? [node.children] : []))];

  const flat = useMemo(() => {
    if (!query.trim()) return [];
    const out: { path: TreeNode[]; label: string; ranges: [number, number][]; score: number }[] = [];
    const visit = (list: readonly TreeNode[], path: TreeNode[]) => {
      for (const node of list) {
        const here = [...path, node];
        if (node.children?.length) visit(node.children, here);
        else {
          const label = here.map((one) => one.label).join(" / ");
          const match = matchText(label, query, here.flatMap((one) => one.keywords ?? []));
          if (match && !here.some((one) => one.disabled)) out.push({ path: here, label, ranges: match.ranges, score: match.score });
        }
      }
    };
    visit(nodes, []);
    return out.sort((a, b) => b.score - a.score).slice(0, 60);
  }, [nodes, query]);

  const start = () => {
    setTrail(now.length ? now : nodes.find((node) => !node.disabled) ? [nodes.find((node) => !node.disabled)!.value] : []);
    setQuery("");
    setHit(0);
    setOpen(true);
  };
  const finish = (path: readonly TreeNode[]) => {
    set(path.map((node) => node.value), { reason: "pick" });
    setOpen(false);
  };
  useLayoutEffect(() => {
    panel.current?.querySelectorAll(".is-active, .is-trail").forEach((node) => node.scrollIntoView({ block: "nearest", inline: "nearest" }));
  }, [trail, hit, open]);

  const onKey = (event: KeyboardEvent) => {
    if (composing(event)) return;
    if (event.key === "Tab") {
      event.preventDefault();
      return setOpen(false);
    }
    if (query.trim()) {
      if (event.key === "ArrowDown") setHit(Math.min(hit + 1, flat.length - 1));
      else if (event.key === "ArrowUp") setHit(Math.max(hit - 1, 0));
      else if (event.key === "Enter") {
        if (flat[hit]) finish(flat[hit].path);
      } else return;
      return event.preventDefault();
    }
    const last = walked[walked.length - 1];
    const list = (walked.length > 1 ? walked[walked.length - 2]!.children! : nodes).filter((node) => !node.disabled);
    const at = last ? list.indexOf(last) : -1;
    if (event.key === "ArrowDown" || event.key === "ArrowUp") {
      const next = list[(at + (event.key === "ArrowDown" ? 1 : -1) + list.length) % list.length];
      if (next) setTrail([...trail.slice(0, Math.max(0, walked.length - 1)), next.value]);
    } else if (event.key === "ArrowRight") {
      const child = last?.children?.find((node) => !node.disabled);
      if (child) setTrail([...trail, child.value]);
    } else if (event.key === "ArrowLeft") {
      if (walked.length > 1) setTrail(trail.slice(0, -1));
    } else if (event.key === "Enter") {
      const child = last?.children?.find((node) => !node.disabled);
      if (child) setTrail([...trail, child.value]);
      else if (last) finish(walked);
    } else return;
    event.preventDefault();
  };

  return (
    <div style={props.style} ref={props.ref} className={cx("du-forms-select", className)}>
      <TreeButton
        ref={outline} control={control} open={open} popup="dialog"
        show={start} close={() => setOpen(false)}
        clear={clearable && now.length ? () => set([], { reason: "clear" }) : undefined}
      >
        <span className={cx("du-forms-select-label", !chosen.length && "du-forms-hintish")}>
          {chosen.length ? chosen.map((node) => node.label).join(" / ") : placeholder ?? words.choose}
        </span>
      </TreeButton>
      <Popup open={open} onClose={() => setOpen(false)} anchor={outline} focus="first" role="dialog" label={rest["aria-label"] ?? words.choose} className="du-forms-picker">
        <div className="du-forms-picker-search">
          <Icon name="search" size="sm" />
          <input
            data-autofocus
            role="combobox"
            aria-expanded
            aria-controls={`${base}-panel`}
            aria-activedescendant={query.trim() ? (flat[hit] ? `${base}-f${hit}` : undefined) : walked.length ? `${base}-${walked.length - 1}-${walked[walked.length - 1]!.value}` : undefined}
            aria-label={words.searchOptions}
            placeholder={words.search}
            autoComplete="off"
            spellCheck={false}
            value={query}
            onChange={(event) => {
              setQuery(event.target.value);
              setHit(0);
            }}
            onKeyDown={onKey}
          />
        </div>
        <div ref={panel} id={`${base}-panel`} className="du-forms-cascade">
          {query.trim() ? (
            <div role="listbox" tabIndex={-1} aria-label={words.search} className="du-forms-list du-forms-scroll">
              {flat.length ? flat.map((line, at) => (
                <div
                  key={line.label}
                  id={`${base}-f${at}`}
                  role="option"
                  aria-selected={false}
                  className={cx("du-forms-item", at === hit && "is-active")}
                  onPointerMove={() => setHit(at)}
                  onMouseDown={(event) => event.preventDefault()}
                  onClick={() => finish(line.path)}
                >
                  <span className="du-forms-item-label"><Marked text={line.label} ranges={line.ranges} /></span>
                </div>
              )) : <div className="du-forms-list-state">{words.noMatch(query.trim())}</div>}
            </div>
          ) : columns.map((list, depth) => (
            <div key={depth} role="listbox" tabIndex={-1} aria-label={depth ? walked[depth - 1]!.label : words.choose} className="du-forms-list du-forms-scroll">
              {list.map((node) => {
                const on = trail[depth] === node.value;
                return (
                  <div
                    key={node.value}
                    id={`${base}-${depth}-${node.value}`}
                    role="option"
                    aria-selected={now[depth] === node.value}
                    aria-disabled={node.disabled || undefined}
                    className={cx("du-forms-item", on && (depth === walked.length - 1 ? "is-active" : "is-trail"), now[depth] === node.value && "is-picked", node.disabled && "is-disabled")}
                    onMouseDown={(event) => event.preventDefault()}
                    onClick={() => {
                      if (node.disabled) return;
                      const path = [...trail.slice(0, depth), node.value];
                      setTrail(path);
                      if (!node.children?.length) finish(along(path));
                    }}
                  >
                    {node.icon ? <span className="du-forms-slot">{node.icon}</span> : null}
                    <span className="du-forms-item-label">{node.label}</span>
                    <span className={cx("du-forms-item-check", Boolean(node.children?.length) && "is-onward")}>
                      {node.children?.length ? <Icon name="chevronRight" size="sm" /> : now[depth] === node.value ? <Icon name="check" /> : null}
                    </span>
                  </div>
                );
              })}
            </div>
          ))}
        </div>
      </Popup>
    </div>
  );
}

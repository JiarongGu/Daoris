import { useMemo, useRef, useState, type KeyboardEvent, type ReactNode } from "react";
import { IconButton, CopyButton } from "../../foundation/Button.tsx";
import { Icon } from "../../foundation/Icon.tsx";
import { cx, isComposing, writeClipboard, type RootProps } from "../../foundation/utils.ts";
import { useVirtual } from "../core/virtual.ts";
import { useDataWords } from "../core/words.tsx";
import "../styles/base.css";
import "../styles/table.css";
import { SearchField } from "../../forms/inputs/Text.tsx";
import "../styles/panel.css";

export interface DataTreeProps extends RootProps {
  label: string;
  /** 任何能写成 JSON 的内容。 */
  value: unknown;
  /** 一开始展开几层。 */
  depth?: number;
  height?: number;
  /** 搜索键名和值。 */
  search?: boolean;
  onPathOpen?: (path: string, value: unknown) => void;
}

interface TreeLine { path: string; parent: string | null; name: string | null; value: unknown; level: number; size: number | null; list: boolean }

const isBranch = (value: unknown): value is object => typeof value === "object" && value !== null && !(value instanceof Date);
const childrenOf = (value: object): [string, unknown][] => Array.isArray(value) ? value.map((item, index) => [String(index), item]) : Object.entries(value);
const joinPath = (path: string, key: string, list: boolean) => list ? `${path}[${key}]` : /^[\p{L}_$][\p{L}\p{N}_$]*$/u.test(key) ? `${path}.${key}` : `${path}[${JSON.stringify(key)}]`;
const row = 26;

function plain(value: unknown): string {
  if (typeof value === "string") return value;
  if (value instanceof Date) return value.toISOString();
  return value === undefined ? "undefined" : JSON.stringify(value);
}

function collect(value: unknown, isOpen: (path: string, level: number) => boolean): TreeLine[] {
  const lines: TreeLine[] = [];
  const walk = (name: string | null, item: unknown, path: string, parent: string | null, level: number, list: boolean) => {
    const branch = isBranch(item) ? childrenOf(item) : null;
    lines.push({ path, parent, name, value: item, level, size: branch?.length ?? null, list });
    if (branch && isOpen(path, level)) for (const [key, child] of branch) walk(key, child, joinPath(path, key, Array.isArray(item)), path, level + 1, Array.isArray(item));
  };
  walk(null, value, "$", null, 0, false);
  return lines;
}

/** 命中的行和它们的所有上级。只留这些，别的先收起来。 */
function matching(value: unknown, term: string): { keep: Set<string>; hits: Set<string> } {
  const keep = new Set<string>(), hits = new Set<string>();
  for (const line of collect(value, () => true)) {
    const own = (line.name !== null && !line.list && line.name.toLowerCase().includes(term)) || (line.size === null && plain(line.value).toLowerCase().includes(term));
    if (own) { hits.add(line.path); keep.add(line.path); }
  }
  // 上级一定排在下级前面，倒着走一遍就能把整条路径带上。
  for (const line of collect(value, () => true).reverse()) if (keep.has(line.path) && line.parent !== null) keep.add(line.parent);
  return { keep, hits };
}

/** 结构化内容的查看器。键盘按树的习惯走，几万个节点也只画看得见的。 */
export function DataTree({ label, value, depth = 1, height = 320, search = true, onPathOpen, className, style, ref }: DataTreeProps) {
  const w = useDataWords();
  const scroller = useRef<HTMLDivElement>(null);
  const [turned, setTurned] = useState<ReadonlyMap<string, boolean>>(new Map());
  const [level, setLevel] = useState(depth);
  const [query, setQuery] = useState("");
  const [active, setActive] = useState("$");
  const term = query.trim().toLowerCase();
  const found = useMemo(() => term ? matching(value, term) : null, [value, term]);
  const lines = useMemo(() => {
    const open = (path: string, at: number) => turned.get(path) ?? (found ? found.keep.has(path) : at < level);
    const all = collect(value, open);
    return found ? all.filter((line) => found.keep.has(line.path) || (line.parent !== null && found.hits.has(line.parent))) : all;
  }, [value, turned, level, found]);
  const at = lines.findIndex((line) => line.path === active);
  const virtual = useVirtual({ count: lines.length, estimate: row, scroller, keep: at });
  const isOpen = (index: number) => (lines[index + 1]?.level ?? -1) > lines[index]!.level;
  const turn = (path: string, open: boolean) => setTurned((old) => new Map(old).set(path, open));
  const all = (open: boolean) => { setTurned(new Map()); setLevel(open ? 99 : 1); };
  const go = (index: number) => { const next = lines[Math.max(0, Math.min(lines.length - 1, index))]; if (next) { setActive(next.path); virtual.scrollTo(lines.indexOf(next)); } };
  const keyed = (event: KeyboardEvent) => {
    if (isComposing(event) || event.target !== event.currentTarget) return;
    const line = lines[at];
    if ((event.ctrlKey || event.metaKey) && event.key === "c" && line && !window.getSelection()?.toString()) { event.preventDefault(); void writeClipboard(isBranch(line.value) ? JSON.stringify(line.value, null, 2) : plain(line.value)); return; }
    const page = Math.max(1, Math.floor(height / row) - 1);
    const moves: Record<string, () => void> = {
      ArrowDown: () => go(at + 1), ArrowUp: () => go(at - 1), Home: () => go(0), End: () => go(lines.length - 1), PageDown: () => go(at + page), PageUp: () => go(at - page),
      ArrowRight: () => { if (line?.size) { if (isOpen(at)) go(at + 1); else turn(line.path, true); } },
      ArrowLeft: () => { if (line?.size && isOpen(at)) turn(line.path, false); else if (line?.parent) go(lines.findIndex((one) => one.path === line.parent)); },
      Enter: () => { if (!line) return; if (onPathOpen) onPathOpen(line.path, line.value); else if (line.size) turn(line.path, !isOpen(at)); },
    };
    const move = moves[event.key];
    if (move) { event.preventDefault(); move(); }
  };
  const paint = (text: string): ReactNode => {
    const from = term ? text.toLowerCase().indexOf(term) : -1;
    return from < 0 ? text : <>{text.slice(0, from)}<mark>{text.slice(from, from + term.length)}</mark>{text.slice(from + term.length)}</>;
  };
  const current = lines[at];
  return <div style={style} ref={ref} className={cx("du-data-json", className)}>
    <div className="du-data-json-head">{search ? <SearchField size="sm" value={query} onChange={(next) => { setQuery(next); setTurned(new Map()); }} /> : <strong>{label}</strong>}{found && <span className="du-data-quiet" role="status">{w.items(found.hits.size)}</span>}
      <IconButton size="xs" icon="plus" label={w.expandAll} onClick={() => all(true)} /><IconButton size="xs" icon="minus" label={w.collapseAll} onClick={() => all(false)} /><CopyButton size="xs" value={() => JSON.stringify(value, null, 2)} label={w.copyValue} /></div>
    <div ref={scroller} className="du-data-json-scroll" style={{ maxHeight: height }} role="tree" tabIndex={0} aria-label={label} aria-activedescendant={at >= 0 ? `${label}-${at}` : undefined} onScroll={virtual.onScroll} onKeyDown={keyed}>
      <div style={{ height: virtual.total, position: "relative" }}>{virtual.indexes.map((index) => {
        const line = lines[index];
        if (!line) return null;
        const open = isOpen(index), kind = line.value === null || line.value === undefined ? "none" : line.value instanceof Date ? "string" : typeof line.value;
        return <div key={line.path} id={`${label}-${index}`} role="treeitem" className="du-data-json-line" aria-level={line.level + 1} aria-expanded={line.size ? open : undefined} aria-selected={index === at} data-active={index === at || undefined}
          style={{ top: virtual.offset(index), height: row, paddingInlineStart: 8 + line.level * 16 }} onClick={() => { setActive(line.path); if (line.size) turn(line.path, !open); }} onDoubleClick={() => onPathOpen?.(line.path, line.value)}>
          {line.size ? <span className="du-data-fold" data-open={open || undefined}><Icon name="chevronRight" size="xs" /></span> : <span className="du-data-fold-space" />}
          {line.name !== null && <><span className="du-data-json-key" data-list={line.list || undefined}>{line.list ? line.name : paint(line.name)}</span><span className="du-data-json-colon">:</span></>}
          {line.size === null ? <span className="du-data-json-value du-data-cell-text" data-kind={kind}>{paint(typeof line.value === "string" ? JSON.stringify(line.value) : plain(line.value))}</span>
            : <span className="du-data-json-size">{Array.isArray(line.value) ? `[ ${w.items(line.size)} ]` : `{ ${w.fields(line.size)} }`}</span>}
        </div>;
      })}</div>
      {found && !found.hits.size && <p className="du-data-quiet">{w.noMatch}</p>}
    </div>
    {current && <footer><code>{current.path}</code><CopyButton size="xs" value={current.path} label={w.copyPath} /><CopyButton size="xs" variant="ghost" value={isBranch(current.value) ? JSON.stringify(current.value, null, 2) : plain(current.value)}>{w.copyValue}</CopyButton></footer>}
  </div>;
}

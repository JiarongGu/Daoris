/** 变更文件清单：目录树或平铺，能筛，标出已看过与评论数。 */
import { useEffect, useId, useMemo, useRef, useState, type KeyboardEvent } from "react";
import { Icon } from "../../foundation/icon.tsx";
import { Button } from "../../foundation/button.tsx";
import { cx } from "../../foundation/utils.ts";
import type { FileChange } from "../core/diff.ts";
import { clamp } from "../core/text.ts";
import { changeTree, type ChangeNode } from "../core/tree.ts";
import { useWords } from "../words.ts";
import { DiffStat, StatusMark } from "./DiffStat.tsx";
import "../styles/base.css";
import { Segments } from "../../foundation/segments.tsx";
import { Empty } from "../../foundation/empty.tsx";
import "../styles/review.css";

export interface ChangeTreeProps {
  files: readonly FileChange[];
  current?: string;
  onSelect: (file: FileChange) => void;
  viewed?: ReadonlySet<string>;
  onViewedChange?: (files: readonly FileChange[], viewed: boolean) => void;
  /** 每份文件未解决的评论条数。 */
  comments?: Readonly<Record<string, number | undefined>>;
  layout?: "tree" | "list";
  onLayoutChange?: (layout: "tree" | "list") => void;
  /** 上面带筛选框，默认带。 */
  filterable?: boolean;
  label?: string;
  className?: string;
}

const NONE: ReadonlySet<string> = new Set();

export function ChangeTree({
  files, current, onSelect, viewed = NONE, onViewedChange, comments, layout: givenLayout, onLayoutChange, filterable = true, label, className,
}: ChangeTreeProps) {
  const words = useWords();
  const id = useId();
  const root = useRef<HTMLDivElement>(null);
  const [closed, setClosed] = useState<ReadonlySet<string>>(NONE);
  const [text, setText] = useState("");
  const [onlyLeft, setOnlyLeft] = useState(false);
  const [ownLayout, setOwnLayout] = useState<"tree" | "list">("tree");
  const [at, setAt] = useState<string | null>(null);
  const layout = givenLayout ?? ownLayout;

  const kept = useMemo(() => {
    const wanted = text.trim().toLowerCase().split(/\s+/).filter(Boolean);
    return files.filter((file) => (!onlyLeft || !viewed.has(file.id)) && wanted.every((part) => file.path.toLowerCase().includes(part)));
  }, [files, text, onlyLeft, viewed]);
  const nodes = useMemo<ChangeNode[]>(() => layout === "tree" ? changeTree(kept, text ? NONE : closed) : kept.map((file) => {
    const cut = file.path.lastIndexOf("/") + 1;
    return { kind: "file", key: file.id, name: file.path.slice(cut), folder: file.path.slice(0, cut), depth: 0, file };
  }), [kept, layout, closed, text]);

  const here = Math.max(0, nodes.findIndex((node) => node.key === (at ?? current)));
  useEffect(() => setAt(null), [current]);
  useEffect(() => {
    root.current?.querySelector(`[data-key="${CSS.escape(current ?? "")}"]`)?.scrollIntoView({ block: "nearest" });
  }, [current]);

  const go = (index: number) => {
    const to = clamp(index, 0, nodes.length - 1);
    setAt(nodes[to].key);
    root.current?.children[to]?.scrollIntoView({ block: "nearest" });
  };
  const toggle = (key: string) => setClosed((before) => {
    const next = new Set(before);
    if (!next.delete(key)) next.add(key);
    return next;
  });
  const allViewed = (node: ChangeNode) => node.kind === "file" ? viewed.has(node.file.id) : node.files.every((file) => viewed.has(file.id));
  const press = (event: KeyboardEvent) => {
    const node = nodes[here];
    if (!node || event.ctrlKey || event.metaKey || event.altKey) return;
    if (event.key === "ArrowDown") go(here + 1);
    else if (event.key === "ArrowUp") go(here - 1);
    else if (event.key === "Home") go(0);
    else if (event.key === "End") go(nodes.length - 1);
    else if (event.key === "ArrowRight") { if (node.kind === "folder") { if (closed.has(node.key)) toggle(node.key); else go(here + 1); } }
    else if (event.key === "ArrowLeft") {
      if (node.kind === "folder" && !closed.has(node.key)) toggle(node.key);
      else {
        const outer = nodes.findLastIndex((item, index) => index < here && item.kind === "folder" && item.depth < node.depth);
        if (outer >= 0) go(outer);
      }
    } else if (event.key === "Enter" || event.key === " ") { if (node.kind === "folder") toggle(node.key); else onSelect(node.file); }
    else if (event.key === "v" && onViewedChange) onViewedChange(node.kind === "file" ? [node.file] : node.files, !allViewed(node));
    else return;
    event.preventDefault();
    event.stopPropagation();
  };

  return (
    <div className={cx("du-developer-changes", className)}>
      {filterable && (
        <div className="du-developer-changes-bar">
          <label className="du-developer-filter-field">
            <Icon name="filter" size="sm" />
            <input
              value={text} placeholder={words.filterFiles} aria-label={words.filterFiles} onChange={(event) => setText(event.target.value)}
              onKeyDown={(event) => {
                if (event.key === "Escape" && text) { event.stopPropagation(); setText(""); }
                else if (event.key === "ArrowDown") { event.preventDefault(); root.current?.focus(); }
              }}
            />
          </label>
          <Segments size="sm"
            iconOnly label={words.listLayout} value={layout} onChange={(next) => { setOwnLayout(next); onLayoutChange?.(next); }}
            options={[{ value: "tree", label: words.asTree, icon: "tree" }, { value: "list", label: words.asList, icon: "list" }]}
          />
        </div>
      )}
      {onViewedChange && files.length > 0 && (
        <button type="button" className="du-developer-chip du-developer-changes-left" aria-pressed={onlyLeft} onClick={() => setOnlyLeft(!onlyLeft)}>{words.onlyUnviewed}</button>
      )}
      {!nodes.length ? (
        <Empty icon="filter" title={files.length ? words.nothingLeft : words.noChanges} actions={files.length > 0 && <Button size="xs" onClick={() => { setText(""); setOnlyLeft(false); }}>{words.clearFilter}</Button>} />
      ) : (
        <div
          ref={root} className="du-developer-change-rows" role="tree" tabIndex={0} aria-label={label ?? words.changedFiles}
          aria-activedescendant={`${id}-${here}`} onKeyDown={press}
        >
          {nodes.map((node, index) => {
            const done = allViewed(node);
            const count = node.kind === "file" ? comments?.[node.file.id] ?? 0 : 0;
            return (
              <div
                key={node.key} id={`${id}-${index}`} data-key={node.key} role="treeitem" aria-level={node.depth + 1} className="du-developer-change"
                aria-selected={node.key === current} aria-expanded={node.kind === "folder" ? !closed.has(node.key) || !!text : undefined}
                data-kind={node.kind} data-at={index === here || undefined} data-done={done || undefined}
                style={{ paddingInlineStart: 8 + node.depth * 16 }} title={node.kind === "file" ? node.file.path : node.key}
                onClick={() => { setAt(node.key); if (node.kind === "folder") toggle(node.key); else onSelect(node.file); }}
              >
                {node.kind === "folder" ? (
                  <><Icon name={closed.has(node.key) && !text ? "chevronRight" : "chevronDown"} size="sm" /><Icon name="folder" size="sm" /><span className="du-developer-change-name">{node.name}</span></>
                ) : (
                  <>
                    <StatusMark status={node.file.status} />
                    <span className="du-developer-change-name">{node.name}{layout === "list" && node.folder && <small>{node.folder}</small>}</span>
                    {count > 0 && <span className="du-developer-count" title={words.openComments(count)}><Icon name="chat" size="xs" />{count}</span>}
                    {done ? <span className="du-developer-change-done" role="img" aria-label={words.viewed}><Icon name="check" size="sm" /></span>
                      : <DiffStat additions={node.file.additions} deletions={node.file.deletions} />}
                  </>
                )}
              </div>
            );
          })}
        </div>
      )}
    </div>
  );
}

import { listening, MenuAt } from "../navigation/overlay/Menu.tsx";
import type { MenuAtProps } from "../navigation/overlay/Menu.tsx";
import { useEffect, useId, useMemo, useRef, useState } from "react";
import type { CSSProperties, DragEvent, KeyboardEvent, MouseEvent, ReactNode } from "react";
import { VisuallyHidden } from "../foundation/text.tsx";
import { Spinner } from "../foundation/spinner.tsx";
import { Icon } from "../foundation/icon.tsx";
import { TextButton } from "../foundation/button.tsx";
import "./base.css";
import "./navigate.css";
import { beginFileDrag, isOutsideDrag, readFileDrag, readOutsideFiles, setFileDragImage, wantsCopy } from "./drag.ts";
import type { FileDrag } from "./drag.ts";
import { FileGlyph } from "./glyph.tsx";
import { composing, cx, findByPrefix, useAnnouncer, useControlled, useTypeahead } from "./hooks.ts";
import { NameField } from "./NameField.tsx";
import type { MenuEntryList } from "../navigation/overlay/Menu.tsx";
import type { FileHue, FileMoveEvent, OutsideFiles } from "./types.ts";

export interface FolderNode {
  id: string;
  name: string;
  icon?: ReactNode;
  hue?: FileHue;
  /** 里面有几项，画在右侧。 */
  count?: number;
  children?: readonly FolderNode[];
  /** 有下一级但还没取。展开时会发 onLoad。 */
  hasChildren?: boolean;
  locked?: boolean;
  lockedReason?: string;
  searchText?: string;
}

export interface FolderTreeProps {
  nodes: readonly FolderNode[];
  label: string;
  selectedId?: string | null;
  onSelect: (node: FolderNode) => void;

  expandedIds?: readonly string[];
  defaultExpandedIds?: readonly string[];
  onExpandedChange?: (ids: readonly string[]) => void;

  /** 展开一个还没取过下一级的文件夹。 */
  onLoad?: (node: FolderNode) => void;
  loadingIds?: readonly string[];
  /** 没取到的原因，按文件夹记。 */
  errors?: Readonly<Record<string, string>>;

  onRename?: (node: FolderNode, name: string) => void;
  /** 正在哪个文件夹里新建。null 表示最上一层，undefined 表示没有在建。 */
  creatingIn?: string | null;
  onCreate?: (parentId: string | null, name: string) => void;
  onCreateCancel?: () => void;

  onMove?: (event: FileMoveEvent) => void;
  canDrop?: (drag: FileDrag, targetId: string) => boolean | string;
  onReceive?: (files: OutsideFiles, targetId: string) => void;

  menu?: (node: FolderNode) => MenuEntryList;
  onAction?: (action: string, node: FolderNode) => void;
  className?: string;
}

interface Line {
  node: FolderNode;
  depth: number;
  parent: FolderNode | null;
  position: number;
  siblings: readonly FolderNode[];
  open: boolean;
  branch: boolean;
}

function flatten(nodes: readonly FolderNode[], expanded: ReadonlySet<string>): Line[] {
  const lines: Line[] = [];
  const walk = (list: readonly FolderNode[], depth: number, parent: FolderNode | null) =>
    list.forEach((node, position) => {
      const branch = node.hasChildren ?? (node.children?.length ?? 0) > 0;
      const open = branch && expanded.has(node.id);
      lines.push({ node, depth, parent, position, siblings: list, open, branch });
      if (open && node.children) walk(node.children, depth + 1, node);
    });
  walk(nodes, 0, null);
  return lines;
}

/** 目录树。展开时才取下一级；拖到合着的文件夹上停一会儿会自己打开。 */
export function FolderTree(props: FolderTreeProps) {
  const { nodes, label, selectedId = null, onSelect, onLoad, loadingIds = [], errors = {}, onRename, creatingIn, onCreate, onCreateCancel, onMove, canDrop, onReceive, menu, onAction, className } = props;
  const [expandedIds, setExpandedIds] = useControlled<readonly string[]>(props.expandedIds, props.defaultExpandedIds ?? [], props.onExpandedChange);
  const expanded = useMemo(() => new Set(expandedIds), [expandedIds]);
  const lines = useMemo(() => flatten(nodes, expanded), [nodes, expanded]);
  const [focusId, setFocusId] = useState<string | null>(null);
  const [renamingId, setRenamingId] = useState<string | null>(null);
  const [drop, setDrop] = useState<{ id: string; refusal: string | null } | null>(null);
  const tree = useRef<HTMLDivElement>(null);
  const typed = useTypeahead();
  const [popup, setPopup] = useState<Pick<MenuAtProps, "at" | "label" | "entries">>();
  const [spoken, say] = useAnnouncer();
  const origin = useId();

  const current = [focusId, selectedId].find((id) => id !== null && lines.some((line) => line.node.id === id)) ?? lines[0]?.node.id ?? null;
  const lineOf = (target: EventTarget | null) => {
    const id = target instanceof Element ? target.closest<HTMLElement>("[data-node]")?.dataset.node : undefined;
    return id === undefined ? undefined : lines.find((line) => line.node.id === id);
  };
  const elementOf = (id: string) => Array.from(tree.current?.querySelectorAll<HTMLElement>("[data-node]") ?? []).find((element) => element.dataset.node === id);

  const setOpen = (node: FolderNode, open: boolean) => {
    if (open === expanded.has(node.id)) return;
    setExpandedIds(open ? [...expandedIds, node.id] : expandedIds.filter((id) => id !== node.id));
    if (open && node.children === undefined && node.hasChildren) onLoad?.(node);
  };

  const focusLine = (line: Line | undefined) => {
    if (!line) return;
    setFocusId(line.node.id);
    const element = elementOf(line.node.id);
    element?.focus({ preventScroll: true });
    element?.scrollIntoView({ block: "nearest" });
  };

  const startRename = (node: FolderNode) => {
    if (!onRename) return;
    if (node.locked) say(node.lockedReason ?? `“${node.name}”锁住了，不能改名`);
    else setRenamingId(node.id);
  };

  const endRename = (id: string) => {
    setRenamingId(null);
    requestAnimationFrame(() => elementOf(id)?.focus({ preventScroll: true }));
  };

  /* ----- 键盘：左右开合，上下走 ----- */

  const onKeyDown = (event: KeyboardEvent<HTMLDivElement>) => {
    if (composing(event) || (event.target as Element).closest("input, button")) return;
    const at = lines.findIndex((line) => line.node.id === current);
    const line = lines[at];
    if (!line) return;
    const { node } = line;
    const done = () => event.preventDefault();
    if (event.key === "ArrowDown") {
      done();
      focusLine(lines[at + 1]);
    } else if (event.key === "ArrowUp" && !event.altKey) {
      done();
      focusLine(lines[at - 1]);
    } else if (event.key === "ArrowRight" && !event.altKey) {
      done();
      if (line.branch && !line.open) setOpen(node, true);
      else if (line.open) focusLine(lines[at + 1]?.parent === node ? lines[at + 1] : undefined);
    } else if (event.key === "ArrowLeft" && !event.altKey) {
      done();
      if (line.open) setOpen(node, false);
      else if (line.parent) focusLine(lines.find((other) => other.node === line.parent));
    } else if (event.key === "Home") {
      done();
      focusLine(lines[0]);
    } else if (event.key === "End") {
      done();
      focusLine(lines.at(-1));
    } else if (event.key === "Enter" || event.key === " ") {
      done();
      onSelect(node);
    } else if (event.key === "F2") {
      done();
      startRename(node);
    } else if (event.key === "*") {
      done();
      const more = line.siblings.filter((other) => (other.hasChildren ?? (other.children?.length ?? 0) > 0) && !expanded.has(other.id));
      setExpandedIds([...expandedIds, ...more.map((other) => other.id)]);
      for (const other of more) if (other.children === undefined && other.hasChildren) onLoad?.(other);
    } else if (event.key.length === 1 && !event.ctrlKey && !event.metaKey && !event.altKey) {
      const found = findByPrefix(lines, at, typed(event.key), (other) => [other.node.name, other.node.searchText ?? ""]);
      if (found !== -1) {
        done();
        focusLine(lines[found]);
      }
    }
  };

  const onContextMenu = (event: MouseEvent<HTMLDivElement>) => {
    const line = lineOf(event.target);
    if (!menu || !line || (event.target as Element).closest("input")) return;
    event.preventDefault();
    const element = elementOf(line.node.id);
    element?.focus({ preventScroll: true });
    setPopup({
      at: event.clientX === 0 && element ? element : { x: event.clientX, y: event.clientY },
      label: `“${line.node.name}”的操作`,
      entries: listening(menu(line.node), (item) => (item.id === "rename" && onRename ? startRename(line.node) : onAction?.(item.id, line.node))),
    });
  };

  /* ----- 拖放 ----- */

  const hovering = useRef<{ id: string; timer: ReturnType<typeof setTimeout> } | null>(null);
  const calm = () => {
    if (hovering.current) clearTimeout(hovering.current.timer);
    hovering.current = null;
  };
  useEffect(() => calm, []);

  const judge = (event: DragEvent, line: Line): { refusal: string | null; outside: boolean } | null => {
    const outside = isOutsideDrag(event.dataTransfer);
    const held = readFileDrag();
    if (outside ? !onReceive : !held || !onMove) return null;
    if (line.node.locked) return { refusal: line.node.lockedReason ?? "这个文件夹锁住了", outside };
    if (outside || !held) return { refusal: null, outside };
    /* 自己、自己的下级都不行：顺着上级往上找。 */
    for (let up: Line | undefined = line; up; ) {
      if (held.ids.includes(up.node.id)) return { refusal: "不能放进自己里面", outside };
      const parent: FolderNode | null = up.parent;
      up = parent === null ? undefined : lines.find((other) => other.node === parent);
    }
    const answer = canDrop ? canDrop(held, line.node.id) : true;
    return { refusal: answer === true ? null : answer || "不能放在这里", outside };
  };

  const onDragOver = (event: DragEvent<HTMLDivElement>) => {
    const line = lineOf(event.target);
    const verdict = line && judge(event, line);
    if (!line || !verdict) {
      calm();
      setDrop(null);
      return;
    }
    event.preventDefault();
    event.stopPropagation();
    event.dataTransfer.dropEffect = verdict.refusal ? "none" : verdict.outside || wantsCopy(event) ? "copy" : "move";
    if (drop?.id !== line.node.id || drop.refusal !== verdict.refusal) setDrop({ id: line.node.id, refusal: verdict.refusal });
    if (hovering.current?.id === line.node.id) return;
    calm();
    if (line.branch && !line.open) hovering.current = { id: line.node.id, timer: setTimeout(() => setOpen(line.node, true), 700) };
  };

  const onDrop = (event: DragEvent<HTMLDivElement>) => {
    const line = lineOf(event.target);
    const verdict = line && judge(event, line);
    calm();
    setDrop(null);
    if (!line || !verdict) return;
    event.preventDefault();
    event.stopPropagation();
    if (verdict.refusal) return;
    const held = readFileDrag();
    if (verdict.outside) onReceive?.(readOutsideFiles(event.dataTransfer), line.node.id);
    else if (held) {
      const copy = wantsCopy(event);
      onMove?.({ ids: held.ids, entries: held.entries, targetId: line.node.id, copy });
      say(`${copy ? "复制" : "移动"}了 ${held.ids.length} 项到“${line.node.name}”`);
    }
  };

  const creator = (depth: number, parentId: string | null, taken: readonly FolderNode[]) => (
    <div key="creating" role="none" className="du-files-tree-line" style={{ "--du-files-depth": depth } as CSSProperties}>
      <span className="du-files-tree-twist" />
      <FileGlyph kind="folder" size={18} />
      <NameField value="新建文件夹" fresh folder label="新文件夹的名字" taken={taken.map((node) => node.name)} onCommit={(name) => onCreate?.(parentId, name)} onCancel={() => onCreateCancel?.()} />
    </div>
  );

  return (
    <div className={cx("du-files-root du-files-tree", className)}>
      <div
        ref={tree}
        role="tree"
        aria-label={label}
        className="du-files-tree-lines"
        onKeyDown={onKeyDown}
        onContextMenu={onContextMenu}
        onDragStart={(event) => {
          const line = lineOf(event.target);
          if (!line || !onMove || line.node.locked || renamingId === line.node.id) {
            event.preventDefault();
            return;
          }
          const entry = { id: line.node.id, name: line.node.name, kind: "folder" as const, hue: line.node.hue };
          setFileDragImage(event.dataTransfer, event.currentTarget, [entry]);
          beginFileDrag(event.dataTransfer, { ids: [entry.id], entries: [entry], origin });
        }}
        onDragOver={onDragOver}
        onDragLeave={(event) => {
          if (event.currentTarget.contains(event.relatedTarget as Node | null)) return;
          calm();
          setDrop(null);
        }}
        onDrop={onDrop}
      >
        {creatingIn === null && creator(0, null, nodes)}
        {lines.map((line) => {
          const { node, depth } = line;
          const loading = loadingIds.includes(node.id);
          const error = errors[node.id];
          const inset = { "--du-files-depth": depth } as CSSProperties;
          const inner = { "--du-files-depth": depth + 1 } as CSSProperties;
          const target = drop?.id === node.id ? drop : null;
          return (
            <div key={node.id} role="none">
              <div
                role="treeitem"
                data-node={node.id}
                data-drop={target ? (target.refusal ? "no" : "yes") : undefined}
                aria-level={depth + 1}
                aria-posinset={line.position + 1}
                aria-setsize={line.siblings.length}
                aria-expanded={line.branch ? line.open : undefined}
                aria-selected={node.id === selectedId}
                aria-busy={loading || undefined}
                tabIndex={node.id === current ? 0 : -1}
                draggable={onMove !== undefined && !node.locked && renamingId !== node.id}
                title={target?.refusal ?? undefined}
                className="du-files-tree-line"
                style={inset}
                onFocus={(event) => {
                  if (event.target === event.currentTarget) setFocusId(node.id);
                }}
                onClick={(event) => {
                  if ((event.target as Element).closest("[data-twist]")) setOpen(node, !line.open);
                  else onSelect(node);
                }}
                onDoubleClick={(event) => {
                  if (line.branch && !(event.target as Element).closest("[data-twist]")) setOpen(node, !line.open);
                }}
              >
                <span className="du-files-tree-twist" data-twist={line.branch || undefined} aria-hidden="true">
                  {loading ? <Spinner size="sm" /> : line.branch && <Icon name="chevronRight" size="xs" />}
                </span>
                {node.icon ? <span className="du-files-tree-icon">{node.icon}</span> : <FileGlyph kind="folder" size={18} hue={node.hue} open={line.open || target?.refusal === null} />}
                {renamingId === node.id ? (
                  <NameField
                    value={node.name}
                    folder
                    label={`给“${node.name}”改名`}
                    taken={line.siblings.filter((other) => other !== node).map((other) => other.name)}
                    onCommit={(name) => {
                      endRename(node.id);
                      onRename?.(node, name);
                    }}
                    onCancel={() => endRename(node.id)}
                  />
                ) : (
                  <span className="du-files-tree-name" title={node.name}>
                    {node.name}
                  </span>
                )}
                {node.locked && <Icon name="lock" size="xs" className="du-files-tree-lock" />}
                {node.count !== undefined && renamingId !== node.id && <span className="du-files-tree-count">{node.count}</span>}
              </div>
              {creatingIn === node.id && creator(depth + 1, node.id, node.children ?? [])}
              {line.open && error && (
                <div role="alert" className="du-files-tree-line du-files-tree-note" style={inner} data-tone="danger">
                  <span>{error}</span>
                  {onLoad && (
                    <TextButton onClick={() => onLoad(node)}>
                      重试
                    </TextButton>
                  )}
                </div>
              )}
              {line.open && !error && !loading && node.children?.length === 0 && (
                <div role="none" className="du-files-tree-line du-files-tree-note" style={inner}>
                  没有下一级
                </div>
              )}
            </div>
          );
        })}
      </div>
      <MenuAt at={popup?.at ?? null} label={popup?.label} entries={popup?.entries} onClose={() => setPopup(undefined)} />
      <VisuallyHidden role="status">{spoken}</VisuallyHidden>
    </div>
  );
}

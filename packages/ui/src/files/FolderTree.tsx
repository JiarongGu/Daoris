import type { RootProps } from "../foundation/utils.ts";
import { useFileWords } from "./words.ts";
import { useMemo, useState, type DragEvent } from "react";
import { announce } from "../foundation/announce.ts";
import { Icon, type IconSource } from "../foundation/Icon.tsx";
import { useControlled } from "../foundation/hooks.ts";
import { Tree, type TreeDrops, type TreeHandle } from "../navigation/collections/Tree.tsx";
import type { TreeNode } from "../navigation/collections/tree-model.ts";
import type { MenuEntryList } from "../navigation/overlay/Menu.tsx";
import { beginFileDrag, isOutsideDrag, readFileDrag, readOutsideFiles, setFileDragImage, wantsCopy, type FileDrag } from "./drag.ts";
import { checkName } from "./format.ts";
import { FileGlyph } from "./Glyph.tsx";
import type { FileHue, FileMoveEvent, OutsideFiles } from "./types.ts";

export interface FolderNode {
  id: string;
  name: string;
  icon?: IconSource;
  hue?: FileHue;
  /** 里面有几项，画在右侧。 */
  count?: number;
  children?: readonly FolderNode[];
  /** 有下一级但还没取。展开时会问 loadChildren。 */
  hasChildren?: boolean;
  locked?: boolean;
  lockedReason?: string;
}

export interface FolderTreeProps extends RootProps<TreeHandle> {
  nodes: readonly FolderNode[];
  label: string;
  selected?: string | null;
  onSelect: (node: FolderNode) => void;

  open?: readonly string[];
  defaultOpen?: readonly string[];
  onOpenChange?: (ids: string[]) => void;
  /** 取一个文件夹的下一级。没取到就抛错，那一行会说明并给重试。 */
  loadChildren?: (node: FolderNode, signal: AbortSignal) => Promise<readonly FolderNode[]>;

  onRename?: (node: FolderNode, name: string) => void;
  /** 正在哪个文件夹里新建。null 表示最上一层，undefined 表示没有在建。 */
  creatingIn?: string | null | undefined;
  onCreate?: (parentId: string | null, name: string) => void;
  onCreateCancel?: () => void;

  onMove?: (event: FileMoveEvent) => void;
  canDrop?: (drag: FileDrag, targetId: string) => boolean | string;
  onReceive?: (files: OutsideFiles, targetId: string) => void;

  /** 里面叫 rename、又没写 onSelect 的一条，就在这一行改名。 */
  menu?: (node: FolderNode) => MenuEntryList;
}

const draft = "\0draft";
const nowhere: readonly string[] = [];

/** 文件夹的目录树：导航的 Tree，加上文件夹的图标、名字规矩，和与文件格之间的拖放。 */
export function FolderTree({ nodes, label, selected = null, onSelect, open: heldExpanded, defaultOpen = nowhere, onOpenChange, loadChildren, onRename, creatingIn, onCreate, onCreateCancel, onMove, canDrop, onReceive, menu, className, style, ref }: FolderTreeProps) {
  const w = useFileWords();
  const [expanded, setExpanded] = useControlled<readonly string[]>(heldExpanded, defaultOpen, (ids) => onOpenChange?.([...ids]));
  const [renaming, setRenaming] = useState<string | null>(null);
  // 后取回来的下一级，和一开始就有的一样用。
  const [fetched, setFetched] = useState<ReadonlyMap<string, readonly FolderNode[]>>(new Map());
  const inside = (folder: FolderNode) => folder.children ?? fetched.get(folder.id);
  const parents = useMemo(() => {
    const found = new Map<string, { parent: string | null; level: readonly FolderNode[] }>();
    const walk = (level: readonly FolderNode[], parent: string | null) => level.forEach((node) => { found.set(node.id, { parent, level }); const inner = inside(node); if (inner) walk(inner, node.id); });
    walk(nodes, null);
    return found;
  }, [nodes, fetched]);
  const shown = useMemo(() => {
    const fresh: TreeNode<FolderNode> = { id: draft, label: w.newFolder, icon: <FileGlyph kind="folder" size={18} />, draft: true };
    const level = (folders: readonly FolderNode[], parent: string | null): TreeNode<FolderNode>[] => [...(creatingIn === parent ? [fresh] : []), ...folders.map(turn)];
    const turn = (folder: FolderNode): TreeNode<FolderNode> => {
      const known = inside(folder), inner = known || creatingIn === folder.id ? level(known ?? [], folder.id) : undefined;
      return {
        id: folder.id, label: folder.name, data: folder, fixed: folder.locked, branch: folder.hasChildren, children: inner?.length || folder.hasChildren ? inner : undefined,
        icon: (open) => folder.icon ?? <FileGlyph kind="folder" size={18} hue={folder.hue} open={open} />,
        meta: folder.locked || folder.count !== undefined ? <>{folder.locked && <Icon name="lock" size="xs" />}{folder.count}</> : undefined,
      };
    };
    return level(nodes, null);
  }, [nodes, creatingIn, fetched]);

  const judge = (event: DragEvent, { id, data: folder }: TreeNode<FolderNode>) => {
    const outside = isOutsideDrag(event.dataTransfer), held = readFileDrag();
    if (!folder || (outside ? !onReceive : !held || !onMove)) return null;
    const refuse = (): string | undefined => {
      if (folder.locked) return folder.lockedReason ?? w.folderLocked;
      if (outside || !held) return undefined;
      // 自己、自己的下级都不行：顺着上级往上找。
      for (let up: string | null | undefined = id; up; up = parents.get(up)?.parent) if (held.ids.includes(up)) return w.notInItself;
      const answer = canDrop?.(held, id) ?? true;
      return answer === true ? undefined : answer || w.notHere;
    };
    return { effect: outside || wantsCopy(event) ? "copy" as const : "move" as const, refusal: refuse() };
  };
  const drops: TreeDrops<FolderNode> = {
    judge,
    onDrop: (event, { id, label: name }) => {
      const held = readFileDrag(), copy = wantsCopy(event);
      if (isOutsideDrag(event.dataTransfer)) onReceive?.(readOutsideFiles(event.dataTransfer), id);
      else if (held) {
        onMove?.({ ids: held.ids, entries: held.entries, targetId: id, copy });
        announce(w.didManyTo(copy ? w.copy : w.move, held.ids.length, name));
      }
    },
    onStart: onMove && ((event, { id, label: name, data }) => {
      const entry = { id, name, kind: "folder" as const, hue: data?.hue };
      setFileDragImage(event.dataTransfer, event.currentTarget as HTMLElement, [entry]);
      beginFileDrag(event.dataTransfer, { ids: [id], entries: [entry], origin: label });
    }),
  };

  return (
    <Tree<FolderNode> style={style} ref={ref} label={label} nodes={shown} className={className} toggleOnPress={false} drops={drops}
      open={creatingIn ? [...new Set([...expanded, creatingIn])] : expanded} onOpenChange={setExpanded}
      selected={selected === null ? [] : [selected]} onSelectedChange={([id]) => { const folder = id === undefined ? undefined : parents.get(id)?.level.find((node) => node.id === id); if (folder) onSelect(folder); }}
      onOpen={() => undefined /* 回车就是选中 */}
      loadChildren={loadChildren && (async (node, signal) => { const inner = await loadChildren(node.data!, signal); setFetched((before) => new Map(before).set(node.id, inner)); return []; })}
      renaming={creatingIn === undefined ? renaming : draft} onRenamingChange={setRenaming}
      onRename={onRename || onCreate ? (node, name) => { if (node.id === draft) onCreate?.(creatingIn ?? null, name); else if (node.data) onRename?.(node.data, name); } : undefined}
      onRenameCancel={(node) => { if (node.id === draft) onCreateCancel?.(); }}
      checkName={(node, name) => checkName(w, name, (node.id === draft ? (creatingIn ? inside(parents.get(creatingIn)!.level.find((folder) => folder.id === creatingIn)!) : nodes) : parents.get(node.id)?.level)?.filter((folder) => folder.id !== node.id).map((folder) => folder.name) ?? [])}
      menu={menu && ((node) => node.data ? menu(node.data) : [])} />
  );
}

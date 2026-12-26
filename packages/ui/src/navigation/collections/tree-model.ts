import type { ReactNode } from "react";
import type { IconLike } from "../core/icon";
import { find } from "../core/search";

export interface TreeNode<T = unknown> {
  id: string;
  label: string;
  /** An icon's name or an element; a function is told whether the row stands open. */
  icon?: IconLike | ((open: boolean) => IconLike);
  /** After the name, quieter. */
  description?: ReactNode;
  /** At the end of the row. */
  meta?: ReactNode;
  children?: readonly TreeNode<T>[];
  /** It has children that are not here yet. They are asked for when it is opened. */
  branch?: boolean;
  disabled?: boolean;
  /** Its name may not be changed, or it may not be moved. */
  fixed?: boolean;
  /** Not there yet: its first name is being written, and may be kept as it stands. */
  draft?: boolean;
  data?: T;
}

/** What has come, or not come, for a branch whose children are asked for. */
export type Lazy<T = unknown> = { state: "loading" } | { state: "failed"; problem: string } | { state: "here"; children: readonly TreeNode<T>[] };

export type TreeRow<T = unknown> =
  | { kind: "node"; id: string; node: TreeNode<T>; depth: number; parent: string | null; at: number; size: number; branch: boolean; open: boolean }
  | { kind: "loading" | "failed" | "empty"; id: string; depth: number; parent: string; problem?: string };

export const isBranch = (node: TreeNode) => !!node.branch || node.children !== undefined;
export const childrenOf = <T>(node: TreeNode<T>, lazy?: ReadonlyMap<string, Lazy<T>>): readonly TreeNode<T>[] | undefined => {
  if (node.children) return node.children;
  const got = lazy?.get(node.id);
  return got?.state === "here" ? got.children : undefined;
};

/** The rows of a tree as they stand, one under another. */
export function flatten<T>(nodes: readonly TreeNode<T>[], open: ReadonlySet<string>, lazy?: ReadonlyMap<string, Lazy<T>>): TreeRow<T>[] {
  const rows: TreeRow<T>[] = [];
  const walk = (level: readonly TreeNode<T>[], depth: number, parent: string | null) => level.forEach((node, at) => {
    const branch = isBranch(node), opened = branch && open.has(node.id);
    rows.push({ kind: "node", id: node.id, node, depth, parent, at, size: level.length, branch, open: opened });
    if (!opened) return;
    const inner = childrenOf(node, lazy), got = lazy?.get(node.id);
    if (inner?.length) walk(inner, depth + 1, node.id);
    else if (inner) rows.push({ kind: "empty", id: node.id + "\0empty", depth: depth + 1, parent: node.id });
    else if (got?.state === "failed") rows.push({ kind: "failed", id: node.id + "\0failed", depth: depth + 1, parent: node.id, problem: got.problem });
    else rows.push({ kind: "loading", id: node.id + "\0loading", depth: depth + 1, parent: node.id });
  });
  walk(nodes, 0, null);
  return rows;
}

export function findNode<T>(nodes: readonly TreeNode<T>[], id: string, lazy?: ReadonlyMap<string, Lazy<T>>): TreeNode<T> | null {
  for (const node of nodes) {
    if (node.id === id) return node;
    const inner = childrenOf(node, lazy), found = inner && findNode(inner, id, lazy);
    if (found) return found;
  }
  return null;
}
/** The ids above a node, from the outside in. Null when it is not in the tree. */
export function pathTo<T>(nodes: readonly TreeNode<T>[], id: string, lazy?: ReadonlyMap<string, Lazy<T>>): string[] | null {
  for (const node of nodes) {
    if (node.id === id) return [];
    const inner = childrenOf(node, lazy), found = inner && pathTo(inner, id, lazy);
    if (found) return [node.id, ...found];
  }
  return null;
}
const contains = (node: TreeNode, id: string): boolean => node.id === id || !!node.children?.some(child => contains(child, id));

/** The nodes that match and the ones that lead to them, opened, with the letters found. */
export function filterTree<T>(nodes: readonly TreeNode<T>[], query: string): { nodes: TreeNode<T>[]; open: string[]; found: Map<string, [number, number][]> } {
  const open: string[] = [], found = new Map<string, [number, number][]>();
  const walk = (level: readonly TreeNode<T>[]): TreeNode<T>[] => level.flatMap(node => {
    const own = find(query, node.label), inner = node.children ? walk(node.children) : [];
    if (own) found.set(node.id, own.ranges);
    if (!own && !inner.length) return [];
    if (inner.length) open.push(node.id);
    // One that matches by its own name keeps everything in it, folded until it is opened.
    return [inner.length ? { ...node, children: inner } : node];
  });
  return { nodes: walk(nodes), open, found };
}

/** A place among the children of `parent`, or at the top when that is null, counted before anything has moved. */
export interface TreeTarget { parent: string | null; at: number }

/** The ones among these that do not lie inside another of them. */
export function outermost<T>(nodes: readonly TreeNode<T>[], ids: readonly string[]): string[] {
  const wanted = new Set(ids), out: string[] = [];
  const walk = (level: readonly TreeNode<T>[]) => level.forEach(node => { if (wanted.has(node.id)) out.push(node.id); else if (node.children) walk(node.children); });
  walk(nodes);
  return out;
}

/** Whether these can go there: never into themselves, and not where they already stand. */
export function canPlace<T>(nodes: readonly TreeNode<T>[], ids: readonly string[], { parent, at }: TreeTarget): boolean {
  if (!ids.length) return false;
  for (const id of ids) { const node = findNode(nodes, id); if (!node || node.fixed || parent !== null && contains(node, parent)) return false; }
  const level = parent === null ? nodes : findNode(nodes, parent)?.children ?? [];
  if (ids.length > 1) return true;
  const now = level.findIndex(node => node.id === ids[0]);
  return now < 0 || at !== now && at !== now + 1;
}

export function moveNodes<T>(nodes: readonly TreeNode<T>[], ids: readonly string[], target: TreeTarget): TreeNode<T>[] {
  const moved = outermost(nodes, ids), taken = moved.map(id => findNode(nodes, id)).filter(node => node !== null);
  if (!taken.length || taken.some(node => target.parent !== null && contains(node, target.parent))) return [...nodes];
  const level = target.parent === null ? nodes : findNode(nodes, target.parent)?.children ?? [];
  // The place is counted without the ones that leave it.
  const at = target.at - level.slice(0, target.at).filter(node => moved.includes(node.id)).length;
  const rest = removeNodes(nodes, moved), put = (into: readonly TreeNode<T>[]) => [...into.slice(0, at), ...taken, ...into.slice(at)];
  return target.parent === null ? put(rest) : changeNode(rest, target.parent, node => ({ ...node, children: put(node.children ?? []) }));
}

export const changeNode = <T>(nodes: readonly TreeNode<T>[], id: string, fn: (node: TreeNode<T>) => TreeNode<T>): TreeNode<T>[] =>
  nodes.map(node => node.id === id ? fn(node) : node.children ? { ...node, children: changeNode(node.children, id, fn) } : node);

export const removeNodes = <T>(nodes: readonly TreeNode<T>[], ids: readonly string[]): TreeNode<T>[] =>
  nodes.filter(node => !ids.includes(node.id)).map(node => node.children ? { ...node, children: removeNodes(node.children, ids) } : node);

const leaves = (node: TreeNode): string[] => node.children?.length ? node.children.filter(child => !child.disabled).flatMap(leaves) : [node.id];

/** Ticks are kept for the ends of the tree alone; a branch shows what the ones in it come to. */
export function tickOf(node: TreeNode, ticked: ReadonlySet<string>): boolean | "mixed" {
  const all = leaves(node), on = all.filter(id => ticked.has(id)).length;
  return on === 0 ? false : on === all.length ? true : "mixed";
}
export function tick(node: TreeNode, ticked: ReadonlySet<string>): string[] {
  const all = leaves(node), next = new Set(ticked), on = tickOf(node, ticked) !== true;
  for (const id of all) if (on) next.add(id); else next.delete(id);
  return [...next];
}

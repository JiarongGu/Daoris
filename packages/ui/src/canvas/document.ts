import { centerOf, containsPoint, containsRect, unionRects } from "./geometry.ts";
import type {
  AlignHow, Axis, CanvasDocument, CanvasEdge, CanvasNode, CanvasNodeKinds, NewCanvasNode, Rect, Size,
} from "./types.ts";

// Every operation returns the same document when nothing changed, so history never records an empty step.

export const emptyDocument: CanvasDocument = { nodes: [], edges: [] };

let made = 0;

// The random tail matters here: two people can add to one document in the same millisecond.
export const createId = (prefix = "n"): string => {
  made += 1;
  return `${prefix}-${Date.now().toString(36)}-${made.toString(36)}${Math.random().toString(36).slice(2, 6)}`;
};

export type RectOf = (node: CanvasNode) => Rect;

const fallbackSize: Size = { width: 160, height: 80 };

export function sizeOfNode(
  node: Pick<CanvasNode, "id" | "type" | "width" | "height">, measured: ReadonlyMap<string, Size>, kinds: CanvasNodeKinds,
): Size {
  const seen = measured.get(node.id);
  const known = kinds[node.type]?.defaultSize ?? fallbackSize;
  return { width: node.width ?? seen?.width ?? known.width, height: node.height ?? seen?.height ?? known.height };
}

export const indexNodes = (document: CanvasDocument): Map<string, CanvasNode> =>
  new Map<string, CanvasNode>(document.nodes.map((node) => [node.id, node]));

/** 选中的加上它们所含的一切。 */
export function withDescendants(document: CanvasDocument, ids: Iterable<string>): Set<string> {
  const found = new Set(ids);
  const children = new Map<string, string[]>();
  for (const node of document.nodes) {
    if (node.parent === undefined) continue;
    const list = children.get(node.parent);
    if (list) list.push(node.id);
    else children.set(node.parent, [node.id]);
  }
  const waiting = [...found];
  while (waiting.length > 0) {
    for (const child of children.get(waiting.pop()!) ?? []) {
      if (found.has(child)) continue;
      found.add(child);
      waiting.push(child);
    }
  }
  return found;
}

/** 去掉上层也被选中的，免得移动两次。 */
export function rootsOf(document: CanvasDocument, ids: Iterable<string>): string[] {
  const nodes = indexNodes(document);
  const wanted = new Set(ids);
  return [...wanted].filter((id) => {
    if (!nodes.has(id)) return false;
    const passed = new Set<string>([id]);
    let parent = nodes.get(id)?.parent;
    while (parent !== undefined && !passed.has(parent)) {
      if (wanted.has(parent)) return false;
      passed.add(parent);
      parent = nodes.get(parent)?.parent;
    }
    return true;
  });
}

export function moveNodes(document: CanvasDocument, ids: ReadonlySet<string>, dx: number, dy: number): CanvasDocument {
  if ((dx === 0 && dy === 0) || ids.size === 0) return document;
  return {
    ...document,
    nodes: document.nodes.map((node) => ids.has(node.id) ? { ...node, x: node.x + dx, y: node.y + dy } : node),
  };
}

export function updateNode(document: CanvasDocument, id: string, patch: Partial<Omit<CanvasNode, "id">>): CanvasDocument {
  return updateNodes(document, [id], () => patch);
}

export function updateNodes(
  document: CanvasDocument, ids: Iterable<string>, patch: (node: CanvasNode) => Partial<Omit<CanvasNode, "id">> | null,
): CanvasDocument {
  const wanted = new Set(ids);
  let changed = false;
  const nodes = document.nodes.map((node) => {
    if (!wanted.has(node.id)) return node;
    const next = patch(node);
    if (!next || Object.entries(next).every(([key, value]) => Object.is(node[key as keyof CanvasNode], value))) return node;
    changed = true;
    return { ...node, ...next };
  });
  return changed ? { ...document, nodes } : document;
}

export function updateNodeData<Data extends object>(document: CanvasDocument, ids: Iterable<string>, data: Partial<Data>): CanvasDocument {
  return updateNodes(document, ids, (node) => {
    const current = (node.data ?? {}) as Record<string, unknown>;
    return Object.entries(data).every(([key, value]) => Object.is(current[key], value))
      ? null
      : { data: { ...current, ...data } };
  });
}

export function updateEdges(
  document: CanvasDocument, ids: Iterable<string>, patch: Partial<Omit<CanvasEdge, "id">>,
): CanvasDocument {
  const wanted = new Set(ids);
  let changed = false;
  const edges = document.edges.map((edge) => {
    if (!wanted.has(edge.id)) return edge;
    if (Object.entries(patch).every(([key, value]) => Object.is(edge[key as keyof CanvasEdge], value))) return edge;
    changed = true;
    return { ...edge, ...patch };
  });
  return changed ? { ...document, edges } : document;
}

export const addNodes = (document: CanvasDocument, nodes: readonly CanvasNode[]): CanvasDocument =>
  nodes.length === 0 ? document : { ...document, nodes: [...document.nodes, ...nodes] };

export const addEdges = (document: CanvasDocument, edges: readonly CanvasEdge[]): CanvasDocument =>
  edges.length === 0 ? document : { ...document, edges: [...document.edges, ...edges] };

export const withId = (node: NewCanvasNode, prefix = "n"): CanvasNode => ({ ...node, id: node.id ?? createId(prefix) });

/** 删掉分区只删框，里面的内容留下；节点上的连线随节点一起走。 */
export function removeElements(document: CanvasDocument, ids: Iterable<string>): CanvasDocument {
  const gone = new Set(ids);
  const byId = indexNodes(document);
  const survivor = (parent: string | undefined): string | undefined => {
    const passed = new Set<string>();
    let at = parent;
    while (at !== undefined && gone.has(at) && !passed.has(at)) {
      passed.add(at);
      at = byId.get(at)?.parent;
    }
    return at !== undefined && gone.has(at) ? undefined : at;
  };
  const nodes = document.nodes
    .filter((node) => !gone.has(node.id))
    .map((node) => node.parent !== undefined && gone.has(node.parent) ? { ...node, parent: survivor(node.parent) } : node);
  const edges = document.edges.filter((edge) => !gone.has(edge.id) && !gone.has(edge.source) && !gone.has(edge.target));
  return nodes.length === document.nodes.length && edges.length === document.edges.length ? document : { nodes, edges };
}

/** 选中的节点（含分区里的），连同两端都在其中的连线。 */
export function extractElements(document: CanvasDocument, ids: Iterable<string>): CanvasDocument {
  const wanted = withDescendants(document, ids);
  return {
    nodes: document.nodes.filter((node) => wanted.has(node.id)),
    edges: document.edges.filter((edge) => wanted.has(edge.source) && wanted.has(edge.target)),
  };
}

export interface CopiedElements {
  document: CanvasDocument;
  ids: ReadonlyMap<string, string>;
}

/** 换上新的 id，内部的归属和连线跟着换。 */
export function copyElements(fragment: CanvasDocument, dx = 0, dy = 0): CopiedElements {
  const ids = new Map<string, string>(fragment.nodes.map((node) => [node.id, createId("n")]));
  return {
    ids,
    document: {
      nodes: fragment.nodes.map((node) => ({
        ...node,
        id: ids.get(node.id)!,
        x: node.x + dx,
        y: node.y + dy,
        locked: undefined,
        parent: node.parent === undefined ? undefined : ids.get(node.parent) ?? node.parent,
      })),
      edges: fragment.edges.map((edge) => ({
        ...edge,
        id: createId("e"),
        source: ids.get(edge.source) ?? edge.source,
        target: ids.get(edge.target) ?? edge.target,
      })),
    },
  };
}

export function insertElements(document: CanvasDocument, fragment: CanvasDocument): CanvasDocument {
  if (fragment.nodes.length === 0 && fragment.edges.length === 0) return document;
  const known = new Set([...document.nodes, ...fragment.nodes].map((node) => node.id));
  return {
    nodes: [
      ...document.nodes,
      ...fragment.nodes.map((node) => node.parent === undefined || known.has(node.parent) ? node : { ...node, parent: undefined }),
    ],
    edges: [...document.edges, ...fragment.edges.filter((edge) => known.has(edge.source) && known.has(edge.target))],
  };
}

export function orderNodes(document: CanvasDocument, ids: Iterable<string>, to: "front" | "back"): CanvasDocument {
  const wanted = withDescendants(document, ids);
  const picked = document.nodes.filter((node) => wanted.has(node.id));
  const rest = document.nodes.filter((node) => !wanted.has(node.id));
  const nodes = to === "front" ? [...rest, ...picked] : [...picked, ...rest];
  return nodes.every((node, index) => node === document.nodes[index]) ? document : { ...document, nodes };
}

/** 按落点决定归属：中心在哪个分区里就归哪个分区。 */
export function adoptNodes(document: CanvasDocument, ids: Iterable<string>, rectOf: RectOf, kinds: CanvasNodeKinds): CanvasDocument {
  const moving = new Set(ids);
  const inside = withDescendants(document, moving);
  const homes = document.nodes.filter((node) => kinds[node.type]?.container && !node.hidden && !inside.has(node.id));
  return updateNodes(document, moving, (node) => {
    const rect = rectOf(node);
    const whole = kinds[node.type]?.container === true;
    const home = homes.findLast((candidate) => whole
      ? containsRect(rectOf(candidate), rect)
      : containsPoint(rectOf(candidate), centerOf(rect)));
    return { parent: home?.id };
  });
}

const movable = (document: CanvasDocument, ids: Iterable<string>): CanvasNode[] => {
  const byId = indexNodes(document);
  return rootsOf(document, ids).map((id) => byId.get(id)!).filter((node) => !node.locked);
};

function shiftEach(document: CanvasDocument, shifts: ReadonlyMap<string, { dx: number; dy: number }>): CanvasDocument {
  let next = document;
  for (const [id, { dx, dy }] of shifts) next = moveNodes(next, withDescendants(document, [id]), dx, dy);
  return next;
}

export function alignNodes(document: CanvasDocument, ids: Iterable<string>, how: AlignHow, rectOf: RectOf): CanvasDocument {
  const picked = movable(document, ids);
  const bounds = unionRects(picked.map(rectOf));
  if (!bounds || picked.length < 2) return document;
  const shifts = new Map<string, { dx: number; dy: number }>();
  for (const node of picked) {
    const rect = rectOf(node);
    let dx = 0;
    let dy = 0;
    if (how === "left") dx = bounds.x - rect.x;
    if (how === "center") dx = bounds.x + bounds.width / 2 - rect.x - rect.width / 2;
    if (how === "right") dx = bounds.x + bounds.width - rect.x - rect.width;
    if (how === "top") dy = bounds.y - rect.y;
    if (how === "middle") dy = bounds.y + bounds.height / 2 - rect.y - rect.height / 2;
    if (how === "bottom") dy = bounds.y + bounds.height - rect.y - rect.height;
    if (dx || dy) shifts.set(node.id, { dx, dy });
  }
  return shiftEach(document, shifts);
}

/** 两头不动，中间的间隔拉匀。 */
export function distributeNodes(document: CanvasDocument, ids: Iterable<string>, axis: Axis, rectOf: RectOf): CanvasDocument {
  const start = (rect: Rect) => axis === "x" ? rect.x : rect.y;
  const length = (rect: Rect) => axis === "x" ? rect.width : rect.height;
  const picked = movable(document, ids)
    .map((node) => ({ id: node.id, rect: rectOf(node) }))
    .sort((a, b) => start(a.rect) + length(a.rect) / 2 - start(b.rect) - length(b.rect) / 2);
  if (picked.length < 3) return document;
  const first = picked[0].rect;
  const last = picked[picked.length - 1].rect;
  const taken = picked.reduce((sum, item) => sum + length(item.rect), 0);
  const gap = (start(last) + length(last) - start(first) - taken) / (picked.length - 1);
  const shifts = new Map<string, { dx: number; dy: number }>();
  let at = start(first);
  for (const { id, rect } of picked) {
    const move = at - start(rect);
    if (Math.abs(move) > 0.01) shifts.set(id, axis === "x" ? { dx: move, dy: 0 } : { dx: 0, dy: move });
    at += length(rect) + gap;
  }
  return shiftEach(document, shifts);
}

/** 把算好的新位置写回去，分区带着内容走。 */
export function placeNodes(document: CanvasDocument, positions: ReadonlyMap<string, { x: number; y: number }>): CanvasDocument {
  const shifts = new Map<string, { dx: number; dy: number }>();
  for (const node of document.nodes) {
    const to = positions.get(node.id);
    if (to && (to.x !== node.x || to.y !== node.y)) shifts.set(node.id, { dx: to.x - node.x, dy: to.y - node.y });
  }
  return shifts.size === 0 ? document : shiftEach(document, shifts);
}

/** 剪贴板里的东西先看清楚再用；形状不对就当没有。 */
export function parseElements(text: string): CanvasDocument | null {
  try {
    const read = JSON.parse(text) as { nodes?: unknown; edges?: unknown };
    if (!Array.isArray(read.nodes) || !Array.isArray(read.edges)) return null;
    const nodes = read.nodes.filter((node): node is CanvasNode => typeof node === "object" && node !== null
      && typeof node.id === "string" && typeof node.type === "string" && typeof node.data === "object" && node.data !== null
      && Number.isFinite(node.x) && Number.isFinite(node.y));
    const edges = read.edges.filter((edge): edge is CanvasEdge => typeof edge === "object" && edge !== null
      && typeof edge.id === "string" && typeof edge.source === "string" && typeof edge.target === "string");
    return nodes.length > 0 ? { nodes, edges } : null;
  } catch {
    return null;
  }
}

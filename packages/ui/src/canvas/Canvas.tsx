import {
  useCallback, useEffect, useImperativeHandle, useLayoutEffect, useMemo, useReducer, useRef, useState,
  type ClipboardEvent as ReactClipboardEvent, type CSSProperties, type DragEvent as ReactDragEvent, type FocusEvent as ReactFocusEvent,
  type KeyboardEvent as ReactKeyboardEvent, type MouseEvent as ReactMouseEvent, type PointerEvent as ReactPointerEvent, type ReactNode, type Ref,
} from "react";
import { Button } from "../foundation/button.tsx";
import { cx, Icon, isComposing, useControlled, useLatest, useStable } from "./base.ts";
import { WorldChrome } from "./chrome.tsx";
import { CanvasContext, nameOf, type CanvasActions, type CanvasHandle, type CanvasState } from "./context.ts";
import {
  addEdges, addNodes, adoptNodes, alignNodes, copyElements, createId, distributeNodes, extractElements, indexNodes, insertElements,
  moveNodes, orderNodes, parseElements, placeNodes, removeElements, rootsOf, sizeOfNode, updateEdges, updateNodeData, updateNodes,
  withDescendants, withId,
} from "./document.ts";
import {
  centerOf, clamp, distance, edgeAnchors, edgeGeometry, fitRect, intersects, nearestInDirection, panInto, sameRect, toWorld, unionRects,
  zoomAround, type Direction, type EdgeGeometry,
} from "./geometry.ts";
import { cullArea, isEditable, linkPreview, partAt, useGestures } from "./gestures.ts";
import type { HistoryControls } from "./history.ts";
import { layoutLayers } from "./layout.ts";
import { EdgeLabel, EdgeView, NodeView } from "./layers.tsx";
import { inkFromPoints, standardKinds } from "./nodes.tsx";
import { canvasText, type CanvasText } from "./text.ts";
import { selectTool, standardTools } from "./tools.tsx";
import type {
  CanvasChange, CanvasDocument, CanvasDropRule, CanvasEdge, CanvasEnd, CanvasMenuRequest, CanvasNode, CanvasNodeKinds, CanvasTool,
  EdgeShape, NewCanvasNode, Point, Rect, Size, Viewport,
} from "./types.ts";
import { useViewport } from "./viewport.ts";
import "./canvas.css";

export interface CanvasProps {
  document: CanvasDocument;
  /** 每个完整动作只来一次：拖动途中不来，松手才来。不给就只能看。 */
  onChange?: (next: CanvasDocument, change: CanvasChange) => void;
  /** 接上撤回和重做，通常就是 useCanvasHistory 的返回值。 */
  history?: HistoryControls;
  kinds?: CanvasNodeKinds;
  tools?: readonly CanvasTool[];

  tool?: string;
  defaultTool?: string;
  onToolChange?: (tool: string) => void;
  /** 节点和连线的 id。 */
  selection?: readonly string[];
  defaultSelection?: readonly string[];
  onSelectionChange?: (selection: readonly string[]) => void;
  /** 都不给时，内容第一次出现会自动放进视野。 */
  viewport?: Viewport;
  defaultViewport?: Viewport;
  onViewportChange?: (viewport: Viewport) => void;

  readOnly?: boolean;
  /** 画布的名字，读屏会念。 */
  label?: string;
  grid?: "dots" | "lines" | "none";
  gridSize?: number;
  snapToGrid?: boolean;
  /** 与旁边的对齐、等距时吸附并画出参考线。 */
  guides?: boolean;
  minZoom?: number;
  maxZoom?: number;
  /** 滚轮平移还是缩放；按住 Ctrl/⌘ 或双指捏合时总是缩放。 */
  wheel?: "pan" | "zoom";
  /** 节点超过这么多，就只画视野附近的。 */
  cullAbove?: number;

  status?: "ready" | "loading" | "error";
  statusText?: string;
  onRetry?: () => void;
  /** 一个节点也没有时显示在正中。 */
  empty?: ReactNode;

  /** 新连线的默认样子。 */
  edgeDefaults?: Partial<Omit<CanvasEdge, "id" | "source" | "target">>;
  canConnect?: (source: CanvasEnd, target: CanvasEnd, document: CanvasDocument) => boolean;
  /** 连线拉到空白处松手；返回一个新节点就建好并连上。 */
  onConnectBlank?: (from: CanvasEnd, point: Point) => NewCanvasNode | null | void;
  /** 双击或 Enter 打开。能编辑的节点先进入编辑，不触发它。 */
  onOpenNode?: (node: CanvasNode) => void;
  onOpenEdge?: (edge: CanvasEdge) => void;
  onBlankDoubleClick?: (point: Point) => void;
  /** 右键、长按或菜单键。给了它才会拦下系统菜单。 */
  onMenu?: (request: CanvasMenuRequest) => void;
  /** 从外面拖进来的文件、文字。给了它才接收。 */
  onDropData?: (data: DataTransfer, point: Point) => void;
  /** 粘贴的不是画布内容时。返回真表示已经收下。 */
  onPasteData?: (data: DataTransfer, point: Point, selection: readonly string[]) => boolean | void;
  /** 自己决定复制什么。返回真表示已经写好。 */
  onCopyData?: (selection: readonly string[], data: DataTransfer) => boolean | void;
  /** 指针在世界中的位置，离开时为空。协作时发给别人。 */
  onPointerWorld?: (point: Point | null) => void;
  /** 先于画布自己的按键处理。返回真表示已经处理。 */
  onKey?: (event: ReactKeyboardEvent<HTMLDivElement>, selection: readonly string[], actions: CanvasActions) => boolean | void;
  onEditEnd?: (id: string) => void;
  /** 量到了由内容撑开的尺寸。 */
  onMeasure?: (sizes: ReadonlyMap<string, Size>) => void;
  dropRule?: CanvasDropRule;

  text?: Partial<CanvasText>;
  className?: string;
  style?: CSSProperties;
  /** 浮层：CanvasPanel、SelectionBar、CanvasPresence……用 useCanvas 读状态。 */
  children?: ReactNode;
  ref?: Ref<CanvasHandle>;
}

const noSizes: ReadonlyMap<string, Size> = new Map();
const nothing: readonly string[] = [];
const elementsType = "application/x-du-canvas+json";
const hugeMerge = Number.POSITIVE_INFINITY;

const did = (act: () => unknown): true => {
  act();
  return true;
};

function useMeasured(report: ((sizes: ReadonlyMap<string, Size>) => void) | undefined) {
  const [sizes, setSizes] = useState(noSizes);
  const observer = useRef<ResizeObserver | null>(null);
  const record = useCallback((elements: readonly HTMLElement[]) => setSizes((old) => {
    let next: Map<string, Size> | null = null;
    for (const element of elements) {
      const id = element.dataset.node;
      const size = { width: element.offsetWidth, height: element.offsetHeight };
      if (!id || !element.isConnected || (size.width === 0 && size.height === 0)) continue;
      const seen = (next ?? old).get(id);
      if (seen && seen.width === size.width && seen.height === size.height) continue;
      next ??= new Map(old);
      next.set(id, size);
    }
    return next ?? old;
  }), []);
  const observe = useCallback((element: HTMLElement) => {
    observer.current ??= new ResizeObserver((entries) => record(entries.map((entry) => entry.target as HTMLElement)));
    observer.current.observe(element);
    record([element]);
    return () => observer.current?.unobserve(element);
  }, [record]);
  useEffect(() => () => {
    observer.current?.disconnect();
    observer.current = null;
  }, []);
  const tell = useLatest(report);
  useLayoutEffect(() => { if (sizes !== noSizes) tell(sizes); }, [sizes, tell]);
  return { sizes, observe };
}

/** 位置没变的沿用同一个对象，连线才知道自己不用重画。 */
function useRects(document: CanvasDocument, sizes: ReadonlyMap<string, Size>, kinds: CanvasNodeKinds): ReadonlyMap<string, Rect> {
  const before = useRef<ReadonlyMap<string, Rect>>(new Map());
  const rects = useMemo(() => new Map<string, Rect>(document.nodes.map((node) => {
    const rect: Rect = { x: node.x, y: node.y, ...sizeOfNode(node, sizes, kinds) };
    const old = before.current.get(node.id);
    return [node.id, old && sameRect(old, rect) ? old : rect];
  })), [document, sizes, kinds]);
  useLayoutEffect(() => { before.current = rects; }, [rects]);
  return rects;
}

interface DrawnEdge {
  edge: CanvasEdge;
  source: Rect;
  target: Rect;
  ports: readonly unknown[];
  geometry: EdgeGeometry;
}

function useEdgeGeometries(
  document: CanvasDocument, nodes: ReadonlyMap<string, CanvasNode>, rects: ReadonlyMap<string, Rect>, shape: EdgeShape,
): ReadonlyMap<string, EdgeGeometry> {
  const before = useRef<{ shape: EdgeShape; edges: ReadonlyMap<string, DrawnEdge> }>({ shape, edges: new Map() });
  const drawn = useMemo(() => {
    const kept = before.current.shape === shape ? before.current.edges : new Map<string, DrawnEdge>();
    const next = new Map<string, DrawnEdge>();
    for (const edge of document.edges) {
      const from = nodes.get(edge.source);
      const to = nodes.get(edge.target);
      const source = rects.get(edge.source);
      const target = rects.get(edge.target);
      if (!from || !to || !source || !target || from.hidden || to.hidden) continue;
      const old = kept.get(edge.id);
      if (old && old.edge === edge && old.source === source && old.target === target && old.ports[0] === from.ports && old.ports[1] === to.ports) {
        next.set(edge.id, old);
        continue;
      }
      const [start, end] = edgeAnchors(edge, from, source, to, target);
      next.set(edge.id, {
        edge, source, target, ports: [from.ports, to.ports],
        geometry: edgeGeometry(start, end, edge.shape ?? shape, edge.arrow ?? "end", edge.weight),
      });
    }
    return next;
  }, [document.edges, nodes, rects, shape]);
  useLayoutEffect(() => { before.current = { shape, edges: drawn }; }, [shape, drawn]);
  return useMemo(() => new Map<string, EdgeGeometry>([...drawn].map(([id, item]) => [id, item.geometry])), [drawn]);
}

export function Canvas({
  document: source, onChange, history, kinds = standardKinds, tools: offered = standardTools,
  tool: toolId, defaultTool, onToolChange, selection: selectionValue, defaultSelection = nothing, onSelectionChange,
  viewport: viewportValue, defaultViewport, onViewportChange,
  readOnly = false, label, grid = "dots", gridSize = 20, snapToGrid = false, guides = true, minZoom = 0.1, maxZoom = 4, wheel = "pan",
  cullAbove = 160, status = "ready", statusText, onRetry, empty,
  edgeDefaults, canConnect, onConnectBlank, onOpenNode, onOpenEdge, onBlankDoubleClick, onMenu, onDropData, onPasteData, onCopyData,
  onPointerWorld, onKey, onEditEnd, onMeasure, dropRule, text: ownText, className, style, children, ref,
}: CanvasProps) {
  const root = useRef<HTMLDivElement>(null);
  const editable = !readOnly && onChange !== undefined && status === "ready";
  const text = useMemo<CanvasText>(() => ({ ...canvasText, ...ownText }), [ownText]);
  const [size, setSize] = useState<Size>({ width: 0, height: 0 });
  const { sizes, observe } = useMeasured(onMeasure);
  const [, refresh] = useReducer((count: number) => count + 1, 0);

  // The latest document, including a change that has been reported but not yet drawn.
  const current = useRef(source);
  useLayoutEffect(() => { current.current = source; });

  const view = useViewport(viewportValue, defaultViewport, onViewportChange);
  const { viewport } = view;
  const [chosen, select] = useControlled<readonly string[]>(selectionValue, defaultSelection, onSelectionChange);
  const [wantedTool, chooseTool] = useControlled<string>(toolId, defaultTool ?? "select", onToolChange);
  const [toolStays, setToolStays] = useState(false);
  const tools = useMemo(
    () => editable ? offered : offered.filter((item) => item.behavior === "select" || item.behavior === "pan"), [offered, editable],
  );
  const tool = tools.find((item) => item.id === wantedTool) ?? tools.find((item) => item.behavior === "select") ?? selectTool;
  const [wantedEditing, setEditing] = useState<string | null>(null);
  const [link, setLink] = useState<{ from: string; order: readonly string[]; at: number } | null>(null);
  const [panHeld, setPanHeld] = useState(false);
  const [receiving, setReceiving] = useState(false);
  const [spoken, setSpoken] = useState("");
  const pointer = useRef<Point | null>(null);
  const settled = useRef(viewportValue !== undefined || defaultViewport !== undefined);
  const pendingFocus = useRef<string | null>(null);
  const pendingReveal = useRef<string | null>(null);
  const fresh = useRef<{ id: string; before: CanvasDocument; label: string } | null>(null);
  const pasted = useRef<{ raw: string; at: Point; count: number } | null>(null);

  const edgeShape = edgeDefaults?.shape ?? "curve";
  const step = snapToGrid ? gridSize : null;
  const rectOf = (node: CanvasNode): Rect => ({ x: node.x, y: node.y, ...sizeOfNode(node, sizes, kinds) });

  // ---- changes ----

  const commit = (update: (document: CanvasDocument) => CanvasDocument, change: CanvasChange) => {
    if (!editable) return;
    const next = update(current.current);
    if (next === current.current) return;
    current.current = next;
    settled.current = true;
    onChange?.(next, change);
    // If the owner declines the change, the next render puts its document back.
    refresh();
  };

  const canLink = (from: CanvasEnd, to: CanvasEnd, ignore?: string): boolean => {
    if (from.node === to.node) return false;
    const taken = current.current.edges.some((edge) => edge.id !== ignore && edge.source === from.node && edge.target === to.node
      && edge.sourcePort === from.port && edge.targetPort === to.port);
    return !taken && (canConnect?.(from, to, current.current) ?? true);
  };
  const newEdge = (from: CanvasEnd, to: CanvasEnd): CanvasEdge => ({
    ...edgeDefaults, id: createId("e"), source: from.node, sourcePort: from.port, target: to.node, targetPort: to.port,
  });
  const linkEnds = (from: CanvasEnd, to: CanvasEnd) => {
    const edge = newEdge(from, to);
    commit((document) => addEdges(document, [edge]), { kind: "connect", label: text.connected, ids: [edge.id] });
    select([edge.id]);
  };

  const backToSelect = () => {
    if (!toolStays) chooseTool(offered.find((item) => item.behavior === "select")?.id ?? "select");
  };

  const addNew = (made: NewCanvasNode, edit: boolean, from?: CanvasEnd) => {
    const node = withId(made);
    const what = text.created(kinds[node.type]?.label ?? text.node);
    const before = current.current;
    commit((document) => {
      const added = adoptNodes(addNodes(document, [node]), [node.id], rectOf, kinds);
      return from ? addEdges(added, [newEdge(from, { node: node.id })]) : added;
    }, { kind: "create", label: what, ids: [node.id], merge: `new:${node.id}` });
    select([node.id]);
    if (edit && kinds[node.type]?.editable) {
      fresh.current = { id: node.id, before, label: what };
      setEditing(node.id);
    } else {
      pendingFocus.current = node.id;
    }
  };

  const updateData = useLatest((id: string, data: object, what?: string) => {
    const isNew = fresh.current?.id === id;
    commit((document) => updateNodeData(document, [id], data), isNew
      ? { kind: "edit", label: fresh.current!.label, ids: [id], merge: `new:${id}`, within: hugeMerge }
      : { kind: "edit", label: what ?? text.edited, ids: [id] });
  });

  const updateLabel = useLatest((id: string, words: string) => commit(
    (document) => updateEdges(document, [id], { label: words.trim() || undefined }), { kind: "edit", label: text.edited, ids: [id] },
  ));

  const finishEditing = useLatest((id: string, refocus: boolean) => {
    setEditing(null);
    const node = current.current.nodes.find((item) => item.id === id);
    const isNew = fresh.current?.id === id ? fresh.current : null;
    fresh.current = null;
    if (node && kinds[node.type]?.isEmpty?.(node.data)) {
      commit((document) => {
        const without = removeElements(document, [id]);
        const back = isNew?.before;
        return back && back.edges === document.edges && back.nodes.length === without.nodes.length
          && back.nodes.every((item, index) => item === without.nodes[index]) ? back : without;
      }, isNew
        ? { kind: "remove", label: text.removed(1), ids: [id], merge: `new:${id}`, within: hugeMerge }
        : { kind: "remove", label: text.removed(1), ids: [id] });
      if (refocus) root.current?.focus({ preventScroll: true });
    } else if (refocus) {
      if (node) pendingFocus.current = id;
      else root.current?.focus({ preventScroll: true });
    }
    onEditEnd?.(id);
  });

  // ---- gestures and what is on show ----

  // Gestures read these on the next event, after the maps below exist.
  const shownNodes = useRef<ReadonlyMap<string, CanvasNode>>(new Map());
  const shownRects = useRef<ReadonlyMap<string, Rect>>(new Map());
  const selectionRef = useRef<readonly string[]>(nothing);
  const gestures = useGestures({
    root, viewport: view.read, setViewport: view.set, document: () => current.current,
    get nodes() { return shownNodes.current; },
    get rects() { return shownRects.current; },
    get selection() { return selectionRef.current; },
    rectOf, kinds, text, select, editable, tool, panHeld: () => panHeld, guides, grid: step, minZoom, maxZoom, edgeShape, dropRule,
    commit, canLink, link: (from, to) => { linkEnds(from, to); backToSelect(); },
    relink: (edge, end, to) => commit((document) => updateEdges(document, [edge.id], end === "source"
      ? { source: to.node, sourcePort: to.port } : { target: to.node, targetPort: to.port }),
    { kind: "reconnect", label: text.reconnected, ids: [edge.id] }),
    linkBlank: (from, point) => {
      const made = onConnectBlank?.(from, point);
      if (made) addNew(made, true, from);
    },
    create: (by, request) => {
      const made = by.create?.(request);
      if (made) addNew(made, by.editAfterCreate === true);
      backToSelect();
    },
    draw: (points) => {
      const made = inkFromPoints(points);
      if (made) commit((document) => addNodes(document, [withId(made)]), { kind: "create", label: text.created(kinds.ink?.label ?? text.node), ids: [] });
    },
  });
  const { overlay, draft, hovered } = gestures;

  const document = useMemo(() => draft ? draft.apply(source) : source, [draft, source]);
  const nodes = useMemo(() => indexNodes(document), [document]);
  const rects = useRects(document, sizes, kinds);
  const geometries = useEdgeGeometries(document, nodes, rects, edgeShape);
  const selection = useMemo(() => {
    const edges = new Set(document.edges.map((edge) => edge.id));
    const valid = chosen.filter((id) => nodes.has(id) || edges.has(id));
    return valid.length === chosen.length ? chosen : valid;
  }, [chosen, document, nodes]);
  const selected = useMemo(() => new Set(selection), [selection]);
  useLayoutEffect(() => {
    shownNodes.current = nodes;
    shownRects.current = rects;
    selectionRef.current = selection;
  });

  const editingNode = wantedEditing === null ? undefined : nodes.get(wantedEditing);
  const editing = editable && wantedEditing !== null
    && (editingNode ? kinds[editingNode.type]?.editable === true && !editingNode.locked : geometries.has(wantedEditing)) ? wantedEditing : null;

  const visible = useMemo(() => document.nodes.filter((node) => !node.hidden), [document.nodes]);
  const area = visible.length > cullAbove && size.width > 0 ? cullArea(viewport, size) : null;
  const drawn = area ? visible.filter((node) => selected.has(node.id) || node.id === editing || intersects(rects.get(node.id)!, area)) : visible;
  const isContainer = (node: CanvasNode) => kinds[node.type]?.container === true;
  const tabStop = selection.find((id) => nodes.has(id)) ?? drawn[0]?.id;
  const pickedNodes = selection.filter((id) => nodes.has(id));

  // ---- actions ----

  const middle = (): Point => ({ x: size.width / 2, y: size.height / 2 });
  const boundsOf = (ids?: readonly string[]): Rect | null =>
    unionRects((ids ?? visible.map((node) => node.id)).flatMap((id) => rects.get(id) ?? []));
  const show = (next: Viewport, animate = true) => {
    settled.current = true;
    if (animate) view.glide(next);
    else view.set(next);
  };
  const say = (words: string) => setSpoken((old) => old === words ? `${words}\u200b` : words);
  const nameById = (id: string): string => {
    const node = nodes.get(id);
    return node ? nameOf(node, kinds, text) : text.untitled;
  };
  const focusNode = (id: string) => {
    select([id]);
    pendingFocus.current = id;
    pendingReveal.current = id;
    refresh();
  };

  const actions = useStable<CanvasActions>({
    focus: () => root.current?.focus({ preventScroll: true }),
    getViewport: view.read,
    setViewport: (next, animate = false) => show({ ...next, zoom: clamp(next.zoom, minZoom, maxZoom) }, animate),
    panBy: (dx, dy) => {
      const now = view.read();
      show({ ...now, x: now.x + dx, y: now.y + dy }, false);
    },
    zoomTo: (zoom, around = middle(), animate = true) => show(zoomAround(view.read(), clamp(zoom, minZoom, maxZoom), around), animate),
    zoomBy: (factor, around = middle(), animate = true) =>
      show(zoomAround(view.read(), clamp(view.read().zoom * factor, minZoom, maxZoom), around), animate),
    fit: (ids, { padding, maxZoom: most = 1.25, animate = true } = {}) => {
      const bounds = boundsOf(ids);
      if (bounds && size.width > 0) show(fitRect(bounds, size, { padding, min: minZoom, max: Math.min(most, maxZoom) }), animate);
    },
    centerOn: (target, animate = true) => {
      const rect = typeof target === "string" ? rects.get(target) : undefined;
      const point = typeof target === "string" ? rect && centerOf(rect) : target;
      const { zoom } = view.read();
      if (point) show({ zoom, x: size.width / 2 - point.x * zoom, y: size.height / 2 - point.y * zoom }, animate);
    },
    reveal: (id) => {
      const rect = rects.get(id);
      const now = view.read();
      const next = rect && size.width > 0 ? panInto(rect, now, size) : now;
      if (next !== now) show(next);
    },
    toWorld: (clientX, clientY) => {
      const box = root.current?.getBoundingClientRect();
      return toWorld({ x: clientX - (box?.left ?? 0), y: clientY - (box?.top ?? 0) }, view.read());
    },
    select,
    focusNode,
    focusToward: (direction, extend = false) => {
      const from = pickedNodes.at(-1);
      const open = [...rects].filter(([id]) => id !== from && !nodes.get(id)?.hidden);
      let next: string | null = null;
      if (from) {
        next = nearestInDirection(rects.get(from)!, open, direction);
      } else {
        const here = toWorld(middle(), view.read());
        next = open.sort(([, a], [, b]) => distance(centerOf(a), here) - distance(centerOf(b), here))[0]?.[0] ?? null;
      }
      if (!next) return false;
      focusNode(next);
      if (extend) select([...selection.filter((id) => id !== next), next]);
      return true;
    },
    setTool: (id, stays = false) => {
      chooseTool(id);
      setToolStays(stays);
    },
    startEditing: (id) => {
      if (!editable) return;
      setEditing(id);
      pendingReveal.current = id;
    },
    startLinking: (id) => {
      const rect = rects.get(id);
      const node = nodes.get(id);
      if (!editable || !rect || !node || kinds[node.type]?.connectable === false) return;
      const order = visible
        .filter((other) => other.id !== id && kinds[other.type]?.connectable !== false && canLink({ node: id }, { node: other.id }))
        .sort((a, b) => distance(centerOf(rects.get(a.id)!), centerOf(rect)) - distance(centerOf(rects.get(b.id)!), centerOf(rect)))
        .map((other) => other.id);
      if (order.length === 0) {
        say(text.linkNone);
        return;
      }
      setLink({ from: id, order, at: 0 });
      pendingReveal.current = order[0];
      say(`${text.linkStart(nameById(id))}。${text.linkTo(nameById(order[0]))}`);
    },
    commit,
    remove: (ids = selection) => {
      const gone = ids.filter((id) => {
        const node = nodes.get(id);
        return node ? !node.locked && node.deletable !== false : true;
      });
      if (gone.length === 0) return;
      commit((now) => removeElements(now, gone), { kind: "remove", label: text.removed(gone.length), ids: gone });
      select(selection.filter((id) => !gone.includes(id)));
      root.current?.focus({ preventScroll: true });
      say(text.removed(gone.length));
    },
    duplicate: (ids = pickedNodes) => {
      const roots = rootsOf(current.current, ids);
      if (roots.length === 0) return;
      const copy = copyElements(extractElements(current.current, roots), 24, 24);
      const made = roots.map((id) => copy.ids.get(id)!);
      commit((now) => insertElements(now, copy.document), { kind: "duplicate", label: text.duplicated(made.length), ids: made });
      select(made);
      pendingFocus.current = made[0];
    },
    align: (how, ids = pickedNodes) =>
      commit((now) => alignNodes(now, ids, how, rectOf), { kind: "arrange", label: text.aligned, ids }),
    distribute: (axis, ids = pickedNodes) =>
      commit((now) => distributeNodes(now, ids, axis, rectOf), { kind: "arrange", label: text.distributed, ids }),
    arrange: ({ ids, ...options } = {}) => {
      const only = ids ?? (pickedNodes.length > 1 ? pickedNodes : undefined);
      commit(
        (now) => placeNodes(now, layoutLayers(now, rectOf, { ...options, ids: only, kinds })),
        { kind: "arrange", label: text.arranged, ids: only ?? visible.map((node) => node.id) },
      );
    },
    order: (to, ids = pickedNodes) =>
      commit((now) => orderNodes(now, ids, to), { kind: "order", label: text.ordered, ids }),
    lock: (locked, ids = pickedNodes) => commit(
      (now) => updateNodes(now, ids, () => ({ locked: locked || undefined })),
      { kind: "lock", label: locked ? text.locked : text.unlocked, ids },
    ),
    connect: (from, to) => { if (canLink(from, to)) linkEnds(from, to); },
    undo: () => {
      if (!editable || !history?.canUndo) return;
      history.undo();
      say(history.undoLabel ? text.undoWhat(history.undoLabel) : text.undo);
    },
    redo: () => {
      if (!editable || !history?.canRedo) return;
      history.redo();
      say(history.redoLabel ? text.redoWhat(history.redoLabel) : text.redo);
    },
    announce: say,
  });
  useImperativeHandle(ref, () => actions, [actions]);

  // ---- effects ----

  useLayoutEffect(() => {
    const element = root.current;
    if (!element) return;
    const read = () => setSize((old) => old.width === element.clientWidth && old.height === element.clientHeight
      ? old : { width: element.clientWidth, height: element.clientHeight });
    read();
    const observer = new ResizeObserver(read);
    observer.observe(element);
    return () => observer.disconnect();
  }, []);

  useLayoutEffect(() => {
    if (settled.current || size.width === 0 || size.height === 0 || visible.length === 0 || status !== "ready") return;
    // Wait for the layout pass that measures the nodes the content sizes itself.
    if (drawn.some((node) => (node.width === undefined || node.height === undefined) && !sizes.has(node.id))) return;
    settled.current = true;
    const bounds = boundsOf();
    if (bounds) view.set(fitRect(bounds, size, { min: minZoom, max: Math.min(1, maxZoom) }));
  });

  useLayoutEffect(() => {
    if (pendingReveal.current !== null && rects.has(pendingReveal.current)) {
      const id = pendingReveal.current;
      pendingReveal.current = null;
      actions.reveal(id);
    }
    if (pendingFocus.current === null || editing !== null) return;
    const element = root.current?.querySelector<HTMLElement>(`[data-canvas-part="node"][data-node="${CSS.escape(pendingFocus.current)}"]`);
    if (!element) return;
    pendingFocus.current = null;
    element.focus({ preventScroll: true });
  });

  const onWheel = useLatest((event: WheelEvent) => {
    const target = event.target as Element;
    const map = target.closest("[data-canvas-minimap]") !== null;
    if (!map && target.closest("[data-canvas-ui]")) return;
    const zooming = map || event.ctrlKey || event.metaKey || wheel === "zoom";
    if (!zooming && target.closest("[data-canvas-scroll]")) return;
    event.preventDefault();
    if (status !== "ready") return;
    settled.current = true;
    const unit = event.deltaMode === 1 ? 20 : event.deltaMode === 2 ? size.height : 1;
    const now = view.read();
    if (zooming) {
      const delta = event.deltaY * unit;
      // A pinch arrives as many small steps, a wheel as a few large ones.
      const factor = Math.exp(-clamp(delta, -160, 160) * (Math.abs(delta) < 40 ? 0.01 : 0.0022));
      const box = root.current!.getBoundingClientRect();
      const around = map ? middle() : { x: event.clientX - box.left, y: event.clientY - box.top };
      view.set(zoomAround(now, clamp(now.zoom * factor, minZoom, maxZoom), around));
      return;
    }
    const sideways = event.shiftKey && event.deltaX === 0;
    view.set({ ...now, x: now.x - (sideways ? event.deltaY : event.deltaX) * unit, y: now.y - (sideways ? 0 : event.deltaY) * unit });
  });
  useEffect(() => {
    const element = root.current;
    if (!element) return;
    // React listens for the wheel passively, which would let the page scroll too.
    element.addEventListener("wheel", onWheel, { passive: false });
    return () => element.removeEventListener("wheel", onWheel);
  }, [onWheel]);

  const count = selection.length;
  useEffect(() => { if (count > 1) setSpoken(text.selected(count)); }, [count, text]);

  useEffect(() => {
    const release = () => setPanHeld(false);
    window.addEventListener("blur", release);
    return () => window.removeEventListener("blur", release);
  }, []);

  // ---- keyboard ----

  const openElement = (id: string) => {
    const node = nodes.get(id);
    if (node) {
      if (editable && !node.locked && kinds[node.type]?.editable) actions.startEditing(id);
      else onOpenNode?.(node);
      return;
    }
    const edge = document.edges.find((item) => item.id === id);
    if (!edge) return;
    if (onOpenEdge) onOpenEdge(edge);
    else if (editable) setEditing(id);
  };

  const moveLink = (by: number) => {
    if (!link) return;
    const at = (link.at + by + link.order.length) % link.order.length;
    setLink({ ...link, at });
    pendingReveal.current = link.order[at];
    say(text.linkTo(nameById(link.order[at])));
  };

  const linkKey = (event: ReactKeyboardEvent<HTMLDivElement>): boolean => {
    if (!link) return false;
    if (event.key === "Escape") {
      setLink(null);
    } else if (event.key === "Enter") {
      const target = link.order[link.at];
      setLink(null);
      if (nodes.has(target)) linkEnds({ node: link.from }, { node: target });
    } else if (event.key === "ArrowRight" || event.key === "ArrowDown" || (event.key === "Tab" && !event.shiftKey)) {
      moveLink(1);
    } else if (event.key === "ArrowLeft" || event.key === "ArrowUp" || event.key === "Tab") {
      moveLink(-1);
    } else {
      return false;
    }
    return true;
  };

  const cycleEdges = () => {
    const edges = document.edges.filter((edge) => geometries.has(edge.id));
    const active = edges.find((edge) => edge.id === selection[0]);
    const owner = pickedNodes[0] ?? active?.source;
    if (!owner) return;
    const own = edges.filter((edge) => edge.source === owner || edge.target === owner);
    if (own.length === 0) return;
    const next = own[active ? (own.indexOf(active) + 1) % own.length : 0];
    select([next.id]);
    root.current?.focus({ preventScroll: true });
    say(text.edgeFromTo(nameById(next.source), nameById(next.target)) + (next.label ? `，${next.label}` : ""));
  };

  const arrows: Readonly<Record<string, Direction>> = { ArrowUp: "up", ArrowRight: "right", ArrowDown: "down", ArrowLeft: "left" };

  const commandKey = (event: ReactKeyboardEvent<HTMLDivElement>): boolean => {
    const key = event.key.toLowerCase();
    if (key === "z") return did(() => (event.shiftKey ? actions.redo() : actions.undo()));
    if (key === "y") return did(() => actions.redo());
    if (key === "a") {
      const all = visible.filter((node) => !node.locked).map((node) => node.id);
      select([...all, ...(dropRule ? [] : [...geometries.keys()])]);
      say(text.selected(all.length));
      return true;
    }
    if (key === "d") return did(() => (editable && actions.duplicate()));
    if (key === "=" || key === "+") return did(() => actions.zoomBy(1.25));
    if (key === "-" || key === "_") return did(() => actions.zoomBy(0.8));
    if (key === "0") return did(() => actions.zoomTo(1));
    return false;
  };

  const plainKey = (event: ReactKeyboardEvent<HTMLDivElement>): boolean => {
    const onControl = (event.target as Element).closest("button, a[href], [role='button'], summary") !== null;
    const direction = arrows[event.key];
    if (direction && event.altKey) return did(() => actions.focusToward(direction, event.shiftKey));
    if (event.altKey) return false;
    if (direction) {
      const dx = direction === "left" ? -1 : direction === "right" ? 1 : 0;
      const dy = direction === "up" ? -1 : direction === "down" ? 1 : 0;
      if (editable && pickedNodes.length > 0 && !dropRule) {
        const by = (step ?? 1) * (event.shiftKey ? 10 : 1);
        const roots = rootsOf(current.current, pickedNodes).filter((id) => !nodes.get(id)?.locked);
        commit((now) => moveNodes(now, withDescendants(now, roots), dx * by, dy * by), {
          kind: "move", label: text.moved(roots.length), ids: roots, merge: `nudge:${roots.join(",")}`,
        });
        if (roots.length > 0) pendingReveal.current = roots[0];
      } else {
        actions.panBy(-dx * 60, -dy * 60);
      }
      return true;
    }
    if (event.key === " " && !onControl) {
      setPanHeld(true);
      return true;
    }
    if ((event.key === "Enter" && !onControl) || event.key === "F2") {
      if (event.key === "Enter" && editable && tool.behavior === "create" && tool.create) {
        const made = tool.create({ point: toWorld(middle(), view.read()), rect: null });
        if (made) addNew(made, tool.editAfterCreate === true);
        backToSelect();
        return true;
      }
      if (selection.length !== 1) return false;
      openElement(selection[0]);
      return true;
    }
    if (event.shiftKey && event.code === "Digit1") return did(() => actions.fit());
    if (event.shiftKey && event.code === "Digit2") return did(() => (pickedNodes.length > 0 && actions.fit(pickedNodes)));
    if (event.shiftKey) return false;
    if (event.key === "e") return did(() => cycleEdges());
    const wanted = tools.find((item) => item.shortcut?.toLowerCase() === event.key.toLowerCase());
    if (wanted) return did(() => actions.setTool(wanted.id));
    if (!editable) return false;
    if (event.key === "Delete" || event.key === "Backspace") return did(() => actions.remove());
    if (event.key === "c" && pickedNodes.length === 1) return did(() => actions.startLinking(pickedNodes[0]));
    if (event.key === "]") return did(() => actions.order("front"));
    if (event.key === "[") return did(() => actions.order("back"));
    return false;
  };

  const escape = (): boolean => {
    if (gestures.cancel()) return true;
    if (tool.behavior !== "select") {
      setToolStays(false);
      chooseTool(offered.find((item) => item.behavior === "select")?.id ?? "select");
      return true;
    }
    if (selection.length === 0) return false;
    select(nothing);
    root.current?.focus({ preventScroll: true });
    return true;
  };

  const onKeyDown = (event: ReactKeyboardEvent<HTMLDivElement>) => {
    const target = event.target as Element;
    if (event.isDefaultPrevented() || isComposing(event) || isEditable(target) || status !== "ready") return;
    gestures.modifiers(event);
    const command = event.ctrlKey || event.metaKey;
    const inPanel = target.closest("[data-canvas-ui]") !== null;
    let done: boolean;
    if (inPanel) done = command && !event.altKey && commandKey(event);
    else if (linkKey(event)) done = true;
    else if (onKey?.(event, selection, actions)) done = true;
    else if (event.key === "Escape") done = escape();
    else done = command ? !event.altKey && commandKey(event) : plainKey(event);
    if (!done) return;
    event.preventDefault();
    event.stopPropagation();
  };
  const onKeyUp = (event: ReactKeyboardEvent<HTMLDivElement>) => {
    if (event.key === " ") setPanHeld(false);
    gestures.modifiers(event);
  };

  // ---- the other events ----

  const onFocus = (event: ReactFocusEvent<HTMLDivElement>) => {
    const { canvasPart, node } = (event.target as HTMLElement).dataset;
    if (canvasPart !== "node" || !node || gestures.isPressed()) return;
    if (!selected.has(node)) select([node]);
    actions.reveal(node);
  };

  const onDoubleClick = (event: ReactMouseEvent<HTMLDivElement>) => {
    const target = event.target as Element;
    if (status !== "ready" || tool.behavior !== "select" || target.closest("[data-canvas-ui], button, a[href]") || isEditable(target)) return;
    const hit = partAt(target);
    if (hit.part === "node" || hit.part === "edge") openElement(hit.id);
    else if (hit.part === "blank") onBlankDoubleClick?.(actions.toWorld(event.clientX, event.clientY));
  };

  const onContextMenu = (event: ReactMouseEvent<HTMLDivElement>) => {
    const target = event.target as Element;
    if (!onMenu || status !== "ready" || target.closest("[data-canvas-ui]") || isEditable(target)) return;
    event.preventDefault();
    gestures.cancel();
    const hit = partAt(target);
    const id = hit.part === "blank" ? null : hit.id;
    const picked = id === null ? nothing : selected.has(id) ? selection : [id];
    select(picked);
    onMenu({
      target: id === null ? "blank" : nodes.has(id) ? "node" : "edge", id, selection: picked,
      point: actions.toWorld(event.clientX, event.clientY), clientX: event.clientX, clientY: event.clientY,
    });
  };

  const copySelection = (event: ReactClipboardEvent<HTMLDivElement>): boolean => {
    const target = event.target as Element;
    if (isEditable(target) || target.closest("[data-canvas-ui]") || selection.length === 0) return false;
    if (onCopyData?.(selection, event.clipboardData)) {
      event.preventDefault();
      return true;
    }
    if (pickedNodes.length === 0) return false;
    const fragment = extractElements(current.current, pickedNodes);
    event.clipboardData.setData(elementsType, JSON.stringify(fragment));
    event.clipboardData.setData("text/plain", fragment.nodes.map((node) => nameOf(node, kinds, text)).join("\n"));
    event.preventDefault();
    return true;
  };

  const onPaste = (event: ReactClipboardEvent<HTMLDivElement>) => {
    const target = event.target as Element;
    if (!editable || isEditable(target) || target.closest("[data-canvas-ui]")) return;
    const at = pointer.current ?? toWorld(middle(), view.read());
    const raw = event.clipboardData.getData(elementsType);
    const fragment = raw ? parseElements(raw) : null;
    if (!fragment || fragment.nodes.some((node) => !kinds[node.type])) {
      if (onPasteData?.(event.clipboardData, at, selection)) event.preventDefault();
      return;
    }
    event.preventDefault();
    const last = pasted.current;
    const count = last && last.raw === raw && distance(last.at, at) < 1 ? last.count + 1 : 0;
    pasted.current = { raw, at, count };
    const bounds = unionRects(fragment.nodes.map(rectOf))!;
    const from = centerOf(bounds);
    const copy = copyElements(fragment, Math.round(at.x - from.x + count * 20), Math.round(at.y - from.y + count * 20));
    const roots = rootsOf(copy.document, copy.ids.values());
    commit(
      (now) => adoptNodes(insertElements(now, copy.document), roots, rectOf, kinds),
      { kind: "paste", label: text.pasted(roots.length), ids: roots },
    );
    select(roots);
  };

  const accepts = editable && onDropData !== undefined;
  const onDragOver = (event: ReactDragEvent<HTMLDivElement>) => {
    if (!accepts || (event.target as Element).closest("[data-canvas-ui]")) return;
    event.preventDefault();
    event.dataTransfer.dropEffect = "copy";
    if (!receiving) setReceiving(true);
  };
  const onDragLeave = (event: ReactDragEvent<HTMLDivElement>) => {
    if (!(event.relatedTarget instanceof Node && event.currentTarget.contains(event.relatedTarget))) setReceiving(false);
  };
  const onDrop = (event: ReactDragEvent<HTMLDivElement>) => {
    setReceiving(false);
    if (!accepts || (event.target as Element).closest("[data-canvas-ui]")) return;
    event.preventDefault();
    onDropData?.(event.dataTransfer, actions.toWorld(event.clientX, event.clientY));
  };

  const onPointerDown = (event: ReactPointerEvent<HTMLDivElement>) => {
    if (status !== "ready") return;
    if (!(event.target as Element).closest("[data-canvas-ui]")) {
      settled.current = true;
      setLink(null);
    }
    gestures.handlers.onPointerDown(event);
  };
  const onPointerMove = (event: ReactPointerEvent<HTMLDivElement>) => {
    const at = actions.toWorld(event.clientX, event.clientY);
    pointer.current = (event.target as Element).closest("[data-canvas-ui]") ? null : at;
    onPointerWorld?.(at);
    gestures.handlers.onPointerMove(event);
  };
  const onPointerLeave = () => {
    pointer.current = null;
    onPointerWorld?.(null);
    gestures.handlers.onPointerLeave();
  };

  // ---- drawing ----

  const busy = overlay.kind !== "none" || link !== null;
  const context = useMemo<CanvasState>(() => ({
    root, document, nodes, rects, geometries, selection, viewport, size, minZoom, maxZoom, tools, tool, toolStays, kinds, editable, busy, editing, history, text, actions,
  }), [document, nodes, rects, geometries, selection, viewport, size, minZoom, maxZoom, tools, tool, toolStays, kinds, editable, busy, editing, history, text, actions]);

  const linkTarget = link?.order[link.at];
  const linkLine = link && linkTarget ? linkPreview({ nodes, rects, edgeShape }, { node: link.from }, { node: linkTarget }) : null;
  const nodeView = (node: CanvasNode) => (
    <NodeView key={node.id} node={node} kind={kinds[node.type]} name={nameOf(node, kinds, text)} selected={selected.has(node.id)}
      editing={editing === node.id} editable={editable} tabbable={tabStop === node.id}
      drop={overlay.kind === "move" && overlay.over?.id === node.id ? overlay.over.placement : undefined}
      linking={linkTarget === node.id ? "target"
        : overlay.kind === "connect" && overlay.target === node.id ? (overlay.valid ? "target" : "refused") : undefined}
      text={text} actions={actions} observe={observe} update={updateData} finishEditing={finishEditing} />
  );

  let spacing = gridSize * viewport.zoom;
  while (spacing > 0 && spacing < 14) spacing *= 2;
  const worldStyle = {
    transform: `translate(${viewport.x}px, ${viewport.y}px) scale(${viewport.zoom})`, "--du-canvas-zoom": viewport.zoom,
  } as CSSProperties;
  const rootStyle = {
    ...style, "--du-canvas-grid": `${spacing}px`, "--du-canvas-grid-x": `${viewport.x}px`, "--du-canvas-grid-y": `${viewport.y}px`,
  } as CSSProperties;
  const cursor = overlay.kind === "pan" ? "grabbing" : panHeld || tool.behavior === "pan" ? "grab"
    : tool.behavior === "select" ? undefined : "cross";
  const failed = status === "error";

  return (
    <CanvasContext value={context}>
      <div ref={root} className={cx("du-canvas-root", className)} style={rootStyle} tabIndex={0} role="application"
        aria-roledescription={text.canvas} aria-label={label ?? text.canvas} aria-busy={status === "loading" || undefined}
        data-grid={grid} data-cursor={cursor} data-overlay={overlay.kind === "none" ? undefined : overlay.kind}
        data-receiving={receiving ? "" : undefined} data-far={viewport.zoom < 0.42 ? "" : undefined}
        onPointerDown={onPointerDown} onPointerMove={onPointerMove} onPointerUp={gestures.handlers.onPointerUp}
        onPointerCancel={gestures.handlers.onPointerCancel} onLostPointerCapture={gestures.handlers.onLostPointerCapture}
        onPointerLeave={onPointerLeave} onDoubleClick={onDoubleClick} onContextMenu={onContextMenu}
        onMouseDown={(event) => { if (event.button === 1) event.preventDefault(); }}
        onKeyDown={onKeyDown} onKeyUp={onKeyUp} onFocus={onFocus}
        onCopy={copySelection} onCut={(event) => { if (editable && copySelection(event)) actions.remove(); }} onPaste={onPaste}
        onDragOver={onDragOver} onDragLeave={onDragLeave} onDrop={onDrop}>
        {status === "ready" && (
          <div className="du-canvas-world" style={worldStyle}>
            {drawn.filter(isContainer).map(nodeView)}
            <svg className="du-canvas-svg" width="1" height="1" aria-hidden="true">
              {document.edges.map((edge) => {
                const geometry = geometries.get(edge.id);
                return geometry && (
                  <EdgeView key={edge.id} edge={edge} geometry={geometry} selected={selected.has(edge.id)}
                    hidden={overlay.kind === "connect" && overlay.hides === edge.id} />
                );
              })}
            </svg>
            {document.edges.map((edge) => {
              const geometry = geometries.get(edge.id);
              return geometry && (edge.label || editing === edge.id) && (
                <EdgeLabel key={edge.id} edge={edge} geometry={geometry} selected={selected.has(edge.id)} editing={editing === edge.id}
                  text={text} update={updateLabel} finishEditing={finishEditing} />
              );
            })}
            {drawn.filter((node) => !isContainer(node)).map(nodeView)}
            <WorldChrome overlay={overlay} zoom={viewport.zoom} nodes={nodes} rects={rects} kinds={kinds} geometries={geometries}
              link={linkLine}
              selection={selection} hovered={hovered} editing={editing} editable={editable}
              offersPorts={tool.behavior === "select" || tool.behavior === "connect"} />
          </div>
        )}
        {status === "ready" && visible.length === 0 && empty && <div className="du-canvas-state" data-canvas-pass="">{empty}</div>}
        {status !== "ready" && (
          <div className="du-canvas-state" role={failed ? "alert" : "status"} data-canvas-ui="">
            {failed ? <Icon name="alert" size="xl" /> : (
              <span className="du-canvas-skeleton" aria-hidden="true"><i /><i /><i /></span>
            )}
            <span>{statusText ?? (failed ? text.failed : text.loading)}</span>
            {failed && onRetry && <Button onClick={onRetry}>{text.retry}</Button>}
          </div>
        )}
        {children}
        <div className="du-foundation-hidden" role="status" aria-live="polite">{spoken}</div>
      </div>
    </CanvasContext>
  );
}

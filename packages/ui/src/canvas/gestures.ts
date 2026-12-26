import { useEffect, useLayoutEffect, useRef, useState, type PointerEvent as ReactPointerEvent, type RefObject } from "react";
import { adoptNodes, copyElements, extractElements, insertElements, moveNodes, rootsOf, updateNode, withDescendants, type RectOf } from "./document.ts";
import {
  anchorToward, clamp, containsPoint, containsRect, distance, edgeGeometry, inflate, intersects, nearestPort, oppositeSide,
  rectFromPoints, resizeRect, unionRects, visibleRect, type Anchor,
} from "./geometry.ts";
import { snapMove, snapResize, type SnapGap, type SnapGuide } from "./snapping.ts";
import type { CanvasWords } from "./words.ts";
import type {
  CanvasChange, CanvasCreateRequest, CanvasDocument, CanvasDropRule, CanvasDropTarget, CanvasEdge, CanvasEnd, CanvasNode, CanvasNodeKinds,
  CanvasTool, EdgeShape, Point, Rect, ResizeDirection, Size, Viewport,
} from "./types.ts";

export type CanvasOverlay =
  | { kind: "none" }
  | { kind: "pan" }
  | { kind: "move"; guides: readonly SnapGuide[]; gaps: readonly SnapGap[]; over: CanvasDropTarget | null }
  | { kind: "resize"; guides: readonly SnapGuide[]; rect: Rect }
  | { kind: "marquee"; rect: Rect }
  | { kind: "connect"; path: string; end: Point; target: string | null; port: string | null; valid: boolean; from: string; hides: string | null }
  | { kind: "create"; rect: Rect }
  | { kind: "draw"; points: readonly Point[] };

const idle: CanvasOverlay = { kind: "none" };

/** 拖动中途的样子由最新文档现算，这样别人同时改的内容不会被盖掉。 */
export interface CanvasDraft {
  apply: (document: CanvasDocument) => CanvasDocument;
}

export interface GestureEnv {
  root: RefObject<HTMLDivElement | null>;
  viewport: () => Viewport;
  setViewport: (viewport: Viewport) => void;
  document: () => CanvasDocument;
  nodes: ReadonlyMap<string, CanvasNode>;
  rects: ReadonlyMap<string, Rect>;
  rectOf: RectOf;
  kinds: CanvasNodeKinds;
  text: CanvasWords;
  selection: readonly string[];
  select: (ids: readonly string[]) => void;
  editable: boolean;
  tool: CanvasTool;
  panHeld: () => boolean;
  guides: boolean;
  grid: number | null;
  minZoom: number;
  maxZoom: number;
  edgeShape: EdgeShape;
  dropRule: CanvasDropRule | undefined;
  commit: (update: (document: CanvasDocument) => CanvasDocument, change: CanvasChange) => void;
  canLink: (source: CanvasEnd, target: CanvasEnd, ignore?: string) => boolean;
  link: (source: CanvasEnd, target: CanvasEnd) => void;
  relink: (edge: CanvasEdge, end: "source" | "target", to: CanvasEnd) => void;
  linkBlank: (from: CanvasEnd, point: Point) => void;
  create: (tool: CanvasTool, request: CanvasCreateRequest) => void;
  draw: (points: readonly Point[]) => void;
}

interface Press {
  pointer: number;
  start: Point;
  last: Point;
  world: Point;
  shift: boolean;
  mod: boolean;
  alt: boolean;
  touch: boolean;
  started: boolean;
  gesture: Gesture;
}

interface Gesture {
  /** 靠近边缘时带着画布走。 */
  autopan?: boolean;
  /** 不等移动超过门槛就开始。 */
  instant?: boolean;
  begin?: (press: Press) => void;
  move?: (press: Press) => void;
  end?: (press: Press) => void;
  click?: (press: Press) => void;
  cancel?: () => void;
}

type PointerLike = Pick<ReactPointerEvent, "shiftKey" | "ctrlKey" | "metaKey" | "altKey">;

const edgeZone = 36;
const edgeSpeed = 14;

export const isEditable = (target: Element): boolean =>
  target.closest("input, textarea, select, [contenteditable]:not([contenteditable='false'])") !== null;

const isInteractive = (target: Element): boolean =>
  isEditable(target) || target.closest("button, a[href], summary, audio, video, [role='button'], [data-canvas-nodrag]") !== null;

export type CanvasPart =
  | { part: "node"; id: string }
  | { part: "edge"; id: string }
  | { part: "edge-end"; id: string; end: "source" | "target" }
  | { part: "port"; id: string; port: string }
  | { part: "resize"; id: string; direction: ResizeDirection }
  | { part: "blank" };

export function partAt(target: Element): CanvasPart {
  const data = target.closest<HTMLElement>("[data-canvas-part]")?.dataset;
  switch (data?.canvasPart) {
    case "node": return { part: "node", id: data.node! };
    case "edge": return { part: "edge", id: data.edge! };
    case "edge-end": return { part: "edge-end", id: data.edge!, end: data.end === "source" ? "source" : "target" };
    case "port": return { part: "port", id: data.node!, port: data.port! };
    case "resize": return { part: "resize", id: data.node!, direction: data.direction as ResizeDirection };
    default: return { part: "blank" };
  }
}

/** 连线从哪里出发、画成什么样；键盘连线也用它。 */
export function linkPreview(
  env: Pick<GestureEnv, "nodes" | "rects" | "edgeShape">, from: CanvasEnd, to: Point | CanvasEnd, reversed = false,
): { path: string; end: Point } | null {
  const node = env.nodes.get(from.node);
  const rect = env.rects.get(from.node);
  if (!node || !rect) return null;
  let start: Anchor;
  let end: Anchor;
  if ("node" in to) {
    const target = env.nodes.get(to.node);
    const targetRect = env.rects.get(to.node);
    if (!target || !targetRect) return null;
    const middle = { x: targetRect.x + targetRect.width / 2, y: targetRect.y + targetRect.height / 2 };
    start = anchorToward(node, rect, from.port, middle);
    end = anchorToward(target, targetRect, to.port, start.point);
  } else {
    start = anchorToward(node, rect, from.port, to);
    end = { point: to, side: oppositeSide(start.side) };
  }
  const geometry = reversed
    ? edgeGeometry(end, start, env.edgeShape, "none")
    : edgeGeometry(start, end, env.edgeShape, "none");
  return { path: geometry.path, end: end.point };
}

export interface Gestures {
  overlay: CanvasOverlay;
  draft: CanvasDraft | null;
  hovered: string | null;
  /** 有东西可取消时返回真。 */
  cancel: () => boolean;
  /** 按键变了但指针没动，也要跟着变。 */
  modifiers: (keys: PointerLike) => void;
  isPressed: () => boolean;
  handlers: {
    onPointerDown: (event: ReactPointerEvent<HTMLDivElement>) => void;
    onPointerMove: (event: ReactPointerEvent<HTMLDivElement>) => void;
    onPointerUp: (event: ReactPointerEvent<HTMLDivElement>) => void;
    onPointerCancel: (event: ReactPointerEvent<HTMLDivElement>) => void;
    onLostPointerCapture: (event: ReactPointerEvent<HTMLDivElement>) => void;
    onPointerLeave: () => void;
  };
}

export function useGestures(input: GestureEnv): Gestures {
  const latest = useRef(input);
  useLayoutEffect(() => { latest.current = input; });
  const [overlay, setOverlay] = useState<CanvasOverlay>(idle);
  const [draft, setDraft] = useState<CanvasDraft | null>(null);
  const [hovered, setHovered] = useState<string | null>(null);
  const press = useRef<Press | null>(null);
  const touches = useRef(new Map<number, Point>());
  const pinch = useRef<{ apart: number; middle: Point; viewport: Viewport } | null>(null);
  const frame = useRef(0);
  useEffect(() => () => cancelAnimationFrame(frame.current), []);

  const env = () => latest.current;

  const local = (client: Point): Point => {
    const box = env().root.current?.getBoundingClientRect();
    return box ? { x: client.x - box.left, y: client.y - box.top } : client;
  };
  const worldAt = (client: Point): Point => {
    const { x, y, zoom } = env().viewport();
    const at = local(client);
    return { x: (at.x - x) / zoom, y: (at.y - y) / zoom };
  };

  /** 最上面的那个；分区总在最底下。 */
  const nodeAt = (point: Point, pad: number, accept: (node: CanvasNode) => boolean): CanvasNode | null => {
    const { nodes, rects, kinds } = env();
    let under: CanvasNode | null = null;
    let top: CanvasNode | null = null;
    for (const node of nodes.values()) {
      const rect = rects.get(node.id);
      if (!rect || node.hidden || !containsPoint(rect, point, pad) || !accept(node)) continue;
      if (kinds[node.type]?.container) under = node;
      else top = node;
    }
    return top ?? under;
  };

  const settle = () => {
    press.current = null;
    cancelAnimationFrame(frame.current);
    setOverlay(idle);
    setDraft(null);
  };

  // ---- the gestures ----

  const panning = (click?: Gesture["click"]): Gesture => {
    const origin = env().viewport();
    return {
      click,
      begin: () => setOverlay({ kind: "pan" }),
      move: ({ start, last }) => env().setViewport({ ...origin, x: origin.x + last.x - start.x, y: origin.y + last.y - start.y }),
    };
  };

  const dropAt = (rule: CanvasDropRule, ids: readonly string[], moving: ReadonlySet<string>, point: Point): CanvasDropTarget | null => {
    const over = nodeAt(point, 8, (node) => !moving.has(node.id));
    const rect = over && env().rects.get(over.id);
    if (!over || !rect) return null;
    const along = rule.horizontal ? (point.x - rect.x) / rect.width : (point.y - rect.y) / rect.height;
    const near: CanvasDropTarget = { id: over.id, placement: along < 0.3 ? "before" : along > 0.7 ? "after" : "inside" };
    if (rule.accepts(ids, near)) return near;
    const inside: CanvasDropTarget = { id: over.id, placement: "inside" };
    return near.placement !== "inside" && rule.accepts(ids, inside) ? inside : null;
  };

  const moving = (picked: readonly string[], click: Gesture["click"]): Gesture => {
    let prepare = (document: CanvasDocument) => document;
    let roots: string[] = [];
    let ids: ReadonlySet<string> = new Set();
    let bounds: Rect | null = null;
    let others: Rect[] = [];
    let copied = false;
    let over: CanvasDropTarget | null = null;
    let apply: CanvasDraft["apply"] | null = null;
    return {
      autopan: true,
      click,
      begin: (at) => {
        const e = env();
        const document = e.document();
        roots = rootsOf(document, picked).filter((id) => !e.nodes.get(id)?.locked);
        ids = withDescendants(document, roots);
        bounds = unionRects([...ids].flatMap((id) => e.rects.get(id) ?? []));
        const original = ids;
        if (at.alt && !e.dropRule && roots.length > 0) {
          const copy = copyElements(extractElements(document, roots));
          prepare = (now) => insertElements(now, copy.document);
          ids = new Set(copy.ids.values());
          roots = roots.map((id) => copy.ids.get(id)!);
          copied = true;
          e.select(roots);
        } else {
          e.select(picked);
        }
        const box = e.root.current;
        const seen = box ? visibleRect(e.viewport(), { width: box.clientWidth, height: box.clientHeight }) : null;
        others = [...e.rects].flatMap(([id, rect]) =>
          (copied || !original.has(id)) && !e.nodes.get(id)?.hidden && (!seen || intersects(rect, seen)) ? [rect] : []);
      },
      move: (at) => {
        const e = env();
        if (roots.length === 0) return;
        const world = worldAt(at.last);
        let dx = world.x - at.world.x;
        let dy = world.y - at.world.y;
        const lockY = at.shift && Math.abs(dx) >= Math.abs(dy);
        const lockX = at.shift && !lockY;
        let guides: SnapGuide[] = [];
        let gaps: SnapGap[] = [];
        if (e.dropRule) {
          over = dropAt(e.dropRule, roots, ids, world);
        } else {
          if (lockX) dx = 0;
          if (lockY) dy = 0;
          if (bounds && !at.mod && (e.guides || e.grid)) {
            const snap = snapMove(
              { ...bounds, x: bounds.x + dx, y: bounds.y + dy }, e.guides ? others : [], 6 / e.viewport().zoom, e.grid,
            );
            if (!lockX) dx += snap.dx;
            if (!lockY) dy += snap.dy;
            guides = snap.guides.filter((guide) => guide.axis === "x" ? !lockX : !lockY);
            gaps = snap.gaps.filter((gap) => gap.axis === "x" ? !lockX : !lockY);
          }
          dx = Math.round(dx * 10) / 10;
          dy = Math.round(dy * 10) / 10;
        }
        const [wanted, byX, byY] = [ids, dx, dy];
        apply = (document) => moveNodes(prepare(document), wanted, byX, byY);
        setDraft({ apply });
        setOverlay({ kind: "move", guides, gaps, over });
      },
      end: () => {
        const e = env();
        if (e.dropRule) {
          if (over) e.dropRule.onDrop(roots, over);
          return;
        }
        const move = apply;
        if (!move) return;
        e.commit((document) => adoptNodes(move(document), roots, e.rectOf, e.kinds), copied
          ? { kind: "duplicate", label: e.text.duplicated(roots.length), ids: roots }
          : { kind: "move", label: e.text.moved(roots.length), ids: roots });
      },
      cancel: () => { if (copied) env().select(picked); },
    };
  };

  const resizing = (id: string, direction: ResizeDirection): Gesture => {
    const e = env();
    const node = e.nodes.get(id);
    const start = e.rects.get(id);
    if (!node || !start) return {};
    const kind = e.kinds[node.type];
    const onlyWidth = kind?.resize === "width";
    let next = start;
    const apply: CanvasDraft["apply"] = (document) => updateNode(document, id, onlyWidth
      ? { x: next.x, width: next.width }
      : { x: next.x, y: next.y, width: next.width, height: next.height });
    return {
      autopan: true,
      move: (at) => {
        const now = env();
        const world = worldAt(at.last);
        const options = {
          min: kind?.minSize ?? { width: 24, height: 24 },
          ratio: !onlyWidth && (kind?.keepRatio ? !at.shift : at.shift),
          center: at.alt,
        };
        const dx = world.x - at.world.x;
        const dy = world.y - at.world.y;
        let rect = resizeRect(start, direction, dx, dy, options);
        let guides: SnapGuide[] = [];
        if (!at.mod && !options.ratio && !options.center && (now.guides || now.grid)) {
          const others = now.guides ? [...now.rects].flatMap(([other, box]) => other === id ? [] : [box]) : [];
          const snap = snapResize(rect, direction, others, 6 / now.viewport().zoom, now.grid);
          if (snap.dx || snap.dy) rect = resizeRect(start, direction, dx + snap.dx, dy + snap.dy, options);
          guides = snap.guides;
        }
        next = { x: Math.round(rect.x), y: Math.round(rect.y), width: Math.round(rect.width), height: Math.round(rect.height) };
        setDraft({ apply: (document) => apply(document) });
        setOverlay({ kind: "resize", guides, rect: onlyWidth ? { ...next, height: start.height } : next });
      },
      end: () => env().commit(apply, { kind: "resize", label: env().text.resized, ids: [id] }),
    };
  };

  const marquee = (adds: boolean): Gesture => {
    const base = adds ? env().selection : [];
    const before = env().selection;
    return {
      autopan: true,
      move: (at) => {
        const e = env();
        const rect = rectFromPoints(at.world, worldAt(at.last));
        const hit = new Set<string>();
        for (const node of e.nodes.values()) {
          const box = e.rects.get(node.id);
          if (!box || node.hidden) continue;
          if (e.kinds[node.type]?.container ? containsRect(rect, box) : intersects(rect, box)) hit.add(node.id);
        }
        const edges = e.document().edges.filter((edge) => hit.has(edge.source) && hit.has(edge.target)).map((edge) => edge.id);
        const picked = [...new Set([...base, ...hit, ...(e.dropRule ? [] : edges)])];
        if (picked.length !== e.selection.length || picked.some((id, index) => id !== e.selection[index])) e.select(picked);
        setOverlay({ kind: "marquee", rect });
      },
      click: () => { if (!adds) env().select([]); },
      cancel: () => env().select(before),
    };
  };

  const connecting = (from: CanvasEnd, moved?: { edge: CanvasEdge; end: "source" | "target" }): Gesture => {
    let target: CanvasEnd | null = null;
    let valid = false;
    return {
      autopan: true,
      move: (at) => {
        const e = env();
        const world = worldAt(at.last);
        const { zoom } = e.viewport();
        const hit = nodeAt(world, 14 / zoom, (node) => node.id !== from.node && e.kinds[node.type]?.connectable !== false);
        const use = moved?.end === "source" ? "out" : "in";
        const port = hit ? nearestPort(hit, e.rects.get(hit.id)!, world, 22 / zoom, use) : null;
        target = hit ? { node: hit.id, port: port?.id } : null;
        valid = target !== null && (moved?.end === "source"
          ? e.canLink(target, from, moved.edge.id)
          : e.canLink(from, target, moved?.edge.id));
        const preview = linkPreview(e, from, target ?? world, moved?.end === "source");
        if (!preview) return;
        setOverlay({
          kind: "connect", ...preview, from: from.node, target: target?.node ?? null, port: target?.port ?? null, valid, hides: moved?.edge.id ?? null,
        });
      },
      end: (at) => {
        const e = env();
        if (target && valid) {
          if (moved) e.relink(moved.edge, moved.end, target);
          else e.link(from, target);
        } else if (!target && !moved) {
          e.linkBlank(from, worldAt(at.last));
        }
      },
    };
  };

  const creating = (tool: CanvasTool): Gesture => {
    const rectNow = (at: Press): Rect => {
      const grid = env().grid;
      const snap = (point: Point): Point => grid
        ? { x: Math.round(point.x / grid) * grid, y: Math.round(point.y / grid) * grid } : point;
      const from = snap(at.world);
      let to = snap(worldAt(at.last));
      if (at.shift) {
        const side = Math.max(Math.abs(to.x - from.x), Math.abs(to.y - from.y));
        to = { x: from.x + side * (to.x < from.x ? -1 : 1), y: from.y + side * (to.y < from.y ? -1 : 1) };
      }
      return rectFromPoints(from, to);
    };
    return {
      autopan: true,
      move: (at) => setOverlay({ kind: "create", rect: rectNow(at) }),
      end: (at) => env().create(tool, { point: at.world, rect: rectNow(at) }),
      click: (at) => env().create(tool, { point: at.world, rect: null }),
    };
  };

  const drawing = (first: Point): Gesture => {
    const points: Point[] = [first];
    return {
      instant: true,
      move: (at) => {
        const point = worldAt(at.last);
        if (distance(point, points[points.length - 1]) * env().viewport().zoom < 1.5) return;
        points.push(point);
        setOverlay({ kind: "draw", points: [...points] });
      },
      end: () => env().draw(points),
    };
  };

  const onNode = (id: string, event: ReactPointerEvent<HTMLDivElement>): Gesture => {
    const e = env();
    const node = e.nodes.get(id);
    const already = e.selection.includes(id);
    const adds = event.shiftKey || event.ctrlKey || event.metaKey;
    const picked = already ? e.selection : adds ? [...e.selection, id] : [id];
    const click = () => {
      const now = env();
      if (adds) now.select(already ? now.selection.filter((other) => other !== id) : picked);
      else if (already && now.selection.length > 1) now.select([id]);
    };
    if (!e.editable || e.dropRule?.isFixed?.(id)) {
      if (!already && !adds) e.select(picked);
      return panning(click);
    }
    // A locked node answers a click but behaves like the ground when dragged.
    if (node?.locked || (adds && node && e.kinds[node.type]?.container)) {
      return { ...marquee(adds), click: () => (adds ? click() : env().select([id])) };
    }
    if (!already && !adds) e.select(picked);
    return moving(picked, click);
  };

  const choose = (event: ReactPointerEvent<HTMLDivElement>, target: Element, world: Point): Gesture | null => {
    const e = env();
    const { behavior } = e.tool;
    if (event.button === 1 || e.panHeld() || behavior === "pan") return panning();
    if (event.button !== 0) return null;
    const hit = partAt(target);
    if (isInteractive(target)) {
      if (hit.part === "node" && !isEditable(target) && !e.selection.includes(hit.id)) e.select([hit.id]);
      return null;
    }
    if (e.editable) {
      if (hit.part === "resize") return resizing(hit.id, hit.direction);
      if (hit.part === "port") return connecting({ node: hit.id, port: hit.port });
      if (hit.part === "edge-end") {
        const edge = e.document().edges.find((item) => item.id === hit.id);
        if (!edge) return null;
        const kept: CanvasEnd = hit.end === "source"
          ? { node: edge.target, port: edge.targetPort } : { node: edge.source, port: edge.sourcePort };
        return connecting(kept, { edge, end: hit.end });
      }
      if (behavior === "create") return creating(e.tool);
      if (behavior === "draw") return drawing(world);
      if (behavior === "connect") {
        const node = hit.part === "node" ? e.nodes.get(hit.id) : undefined;
        return node && e.kinds[node.type]?.connectable !== false ? connecting({ node: node.id }) : panning(() => env().select([]));
      }
    }
    if (hit.part === "edge") {
      const adds = event.shiftKey || event.ctrlKey || event.metaKey;
      return {
        ...marquee(adds),
        click: () => {
          const { selection, select } = env();
          select(!adds ? [hit.id] : selection.includes(hit.id) ? selection.filter((id) => id !== hit.id) : [...selection, hit.id]);
        },
      };
    }
    if (hit.part === "node") return onNode(hit.id, event);
    // A finger on open ground moves the canvas; a mouse draws a selection.
    if (event.pointerType === "touch") return panning(() => env().select([]));
    return marquee(event.shiftKey || event.ctrlKey || event.metaKey);
  };

  // ---- the pointer ----

  const begin = (at: Press) => {
    at.started = true;
    try { env().root.current?.setPointerCapture(at.pointer); } catch { /* 指针已经抬起，没有可捕获的 */ }
    at.gesture.begin?.(at);
    if (!at.gesture.autopan) return;
    const step = () => {
      const now = press.current;
      const box = env().root.current?.getBoundingClientRect();
      if (now !== at || !box) return;
      const speed = (value: number, low: number, high: number) => value < low + edgeZone
        ? -edgeSpeed * clamp((low + edgeZone - value) / edgeZone, 0, 1)
        : value > high - edgeZone ? edgeSpeed * clamp((value - high + edgeZone) / edgeZone, 0, 1) : 0;
      const x = speed(at.last.x, box.left, box.right);
      const y = speed(at.last.y, box.top, box.bottom);
      if (x || y) {
        const viewport = env().viewport();
        env().setViewport({ ...viewport, x: viewport.x - x, y: viewport.y - y });
        at.gesture.move?.(at);
      }
      frame.current = requestAnimationFrame(step);
    };
    frame.current = requestAnimationFrame(step);
  };

  const cancel = (): boolean => {
    const at = press.current;
    if (!at) return false;
    if (at.started) at.gesture.cancel?.();
    settle();
    return at.started;
  };

  const readKeys = (at: Press, keys: PointerLike) => {
    at.shift = keys.shiftKey;
    at.mod = keys.ctrlKey || keys.metaKey;
    at.alt = keys.altKey;
  };

  const measurePinch = () => {
    const [a, b] = [...touches.current.values()].map(local);
    return { apart: Math.max(1, distance(a, b)), middle: { x: (a.x + b.x) / 2, y: (a.y + b.y) / 2 } };
  };

  const finish = (at: Press) => {
    press.current = null;
    if (at.started) at.gesture.end?.(at);
    else at.gesture.click?.(at);
    settle();
  };

  return {
    overlay,
    draft,
    hovered,
    cancel,
    isPressed: () => press.current !== null,
    modifiers: (keys) => {
      const at = press.current;
      if (!at?.started) return;
      const before = `${at.shift}${at.mod}${at.alt}`;
      readKeys(at, keys);
      if (before !== `${at.shift}${at.mod}${at.alt}`) at.gesture.move?.(at);
    },
    handlers: {
      onPointerDown: (event) => {
        const target = event.target as Element;
        if (target.closest("[data-canvas-ui]")) return;
        const client = { x: event.clientX, y: event.clientY };
        if (event.pointerType === "touch") {
          touches.current.set(event.pointerId, client);
          if (touches.current.size === 2) {
            cancel();
            pinch.current = { ...measurePinch(), viewport: env().viewport() };
            return;
          }
          if (touches.current.size > 2) return;
        }
        if (press.current) return;
        const world = worldAt(client);
        const gesture = choose(event, target, world);
        if (!gesture) return;
        const at: Press = {
          pointer: event.pointerId, start: client, last: client, world, started: false, gesture, touch: event.pointerType === "touch",
          shift: event.shiftKey, mod: event.ctrlKey || event.metaKey, alt: event.altKey,
        };
        press.current = at;
        if (gesture.instant) begin(at);
      },
      onPointerMove: (event) => {
        const client = { x: event.clientX, y: event.clientY };
        if (touches.current.has(event.pointerId)) touches.current.set(event.pointerId, client);
        if (pinch.current) {
          if (touches.current.size < 2) return;
          const { apart, middle, viewport } = pinch.current;
          const now = measurePinch();
          const zoom = clamp(viewport.zoom * now.apart / apart, env().minZoom, env().maxZoom);
          const ratio = zoom / viewport.zoom;
          env().setViewport({ zoom, x: now.middle.x - (middle.x - viewport.x) * ratio, y: now.middle.y - (middle.y - viewport.y) * ratio });
          return;
        }
        const at = press.current;
        if (!at) {
          const hit = partAt(event.target as Element);
          const next = event.pointerType !== "touch" && "id" in hit && hit.part !== "edge" && hit.part !== "edge-end" ? hit.id : null;
          if (next !== hovered) setHovered(next);
          return;
        }
        if (at.pointer !== event.pointerId) return;
        // The button came up where no one could tell us.
        if (event.buttons === 0) {
          cancel();
          return;
        }
        at.last = client;
        readKeys(at, event);
        if (!at.started) {
          if (distance(at.start, at.last) < (at.touch ? 8 : 3)) return;
          begin(at);
        }
        at.gesture.move?.(at);
      },
      onPointerUp: (event) => {
        touches.current.delete(event.pointerId);
        if (pinch.current) {
          if (touches.current.size < 2) pinch.current = null;
          return;
        }
        const at = press.current;
        if (at && at.pointer === event.pointerId) finish(at);
      },
      onPointerCancel: (event) => {
        touches.current.delete(event.pointerId);
        if (touches.current.size < 2) pinch.current = null;
        if (press.current?.pointer === event.pointerId) cancel();
      },
      onLostPointerCapture: (event) => {
        if (press.current?.pointer === event.pointerId) cancel();
      },
      onPointerLeave: () => { if (!press.current) setHovered(null); },
    },
  };
}

/** 选中的几个角能不能拉。 */
export function resizeDirections(resize: "both" | "width" | "none" | undefined): readonly ResizeDirection[] {
  if (resize === "both") return ["nw", "n", "ne", "e", "se", "s", "sw", "w"];
  return resize === "width" ? ["e", "w"] : [];
}

export const cullArea = (viewport: Viewport, size: Size): Rect => inflate(visibleRect(viewport, size), 320 / viewport.zoom);

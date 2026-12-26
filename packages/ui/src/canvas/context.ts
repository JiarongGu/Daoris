import { createContext, use, type RefObject } from "react";
import type { Direction, EdgeGeometry } from "./geometry.ts";
import type { HistoryControls } from "./history.ts";
import { labelIn, type CanvasWords } from "./words.ts";
import type {
  AlignHow, Axis, CanvasChange, CanvasDocument, CanvasEnd, CanvasNode, CanvasNodeKinds, CanvasTool, FitOptions, Point, Rect, Size, Viewport,
} from "./types.ts";

export interface CanvasActions {
  focus: () => void;
  getViewport: () => Viewport;
  setViewport: (viewport: Viewport, animate?: boolean) => void;
  panBy: (dx: number, dy: number) => void;
  /** around 是画布内的像素位置，默认画布正中。 */
  zoomTo: (zoom: number, around?: Point, animate?: boolean) => void;
  zoomBy: (factor: number, around?: Point, animate?: boolean) => void;
  /** 把这些节点放进视野；不给就是全部。 */
  fit: (ids?: readonly string[], options?: FitOptions) => void;
  /** 把一个节点或世界坐标移到正中，不改缩放。 */
  centerOn: (target: string | Point, animate?: boolean) => void;
  /** 只在看不全时移动最少的距离。 */
  reveal: (id: string) => void;
  toWorld: (clientX: number, clientY: number) => Point;

  select: (ids: readonly string[]) => void;
  /** 选中并把键盘焦点交给它。 */
  focusNode: (id: string) => void;
  /** 从当前节点朝一个方向走到最近的节点。 */
  focusToward: (direction: Direction, extend?: boolean) => boolean;
  setTool: (id: string, stays?: boolean) => void;
  startEditing: (id: string) => void;
  startLinking: (id: string) => void;

  /** 所有改动都从这里走：算出新文档，再交给 onChange。没有变化就什么也不发生。 */
  commit: (update: (document: CanvasDocument) => CanvasDocument, change: CanvasChange) => void;
  remove: (ids?: readonly string[]) => void;
  duplicate: (ids?: readonly string[]) => void;
  align: (how: AlignHow, ids?: readonly string[]) => void;
  distribute: (axis: Axis, ids?: readonly string[]) => void;
  /** 按连线方向自动排开；不给 ids 时，选中两个以上就只排选中的。 */
  arrange: (options?: { ids?: readonly string[]; direction?: "right" | "down"; layerGap?: number; nodeGap?: number }) => void;
  order: (to: "front" | "back", ids?: readonly string[]) => void;
  lock: (locked: boolean, ids?: readonly string[]) => void;
  connect: (source: CanvasEnd, target: CanvasEnd) => void;
  undo: () => void;
  redo: () => void;
  /** 让读屏念一句。 */
  announce: (text: string) => void;
}

export type CanvasHandle = CanvasActions;

export interface CanvasState {
  root: RefObject<HTMLDivElement | null>;
  /** 正在显示的内容，拖动中途也算。 */
  document: CanvasDocument;
  nodes: ReadonlyMap<string, CanvasNode>;
  rects: ReadonlyMap<string, Rect>;
  /** 画出来的每条连线，按 id。 */
  geometries: ReadonlyMap<string, EdgeGeometry>;
  selection: readonly string[];
  viewport: Viewport;
  size: Size;
  minZoom: number;
  maxZoom: number;
  tools: readonly CanvasTool[];
  tool: CanvasTool;
  toolStays: boolean;
  kinds: CanvasNodeKinds;
  editable: boolean;
  /** 指针正忙着拖、拉、连，浮层此时让开。 */
  busy: boolean;
  editing: string | null;
  history: HistoryControls | undefined;
  text: CanvasWords;
  actions: CanvasActions;
}

export const CanvasContext = createContext<CanvasState | null>(null);

/** 放在 Canvas 里的浮层用它读状态、做动作。 */
export function useCanvas(): CanvasState {
  const canvas = use(CanvasContext);
  if (!canvas) throw new Error("useCanvas needs a <Canvas> around it");
  return canvas;
}

export const nameOf = (node: CanvasNode, kinds: CanvasNodeKinds, text: CanvasWords): string => {
  const data = (node.data ?? {}) as { title?: unknown; text?: unknown };
  const own = node.label ?? (typeof data.title === "string" ? data.title : typeof data.text === "string" ? data.text : "");
  return own.trim() || labelIn(kinds[node.type]?.label ?? text.untitled, text);
};

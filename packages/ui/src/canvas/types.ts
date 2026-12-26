import type { ComponentType } from "react";
import type { CanvasLabel } from "./words.ts";
import { type IconSource } from "../foundation/Icon.tsx";

export interface Point {
  x: number;
  y: number;
}

export interface Size {
  width: number;
  height: number;
}

export interface Rect extends Point, Size {}

/** 屏幕位置 = 世界位置 × zoom + (x, y)。 */
export interface Viewport extends Point {
  zoom: number;
}

export type Side = "top" | "right" | "bottom" | "left";

export type ResizeDirection = "n" | "ne" | "e" | "se" | "s" | "sw" | "w" | "nw";

export type Axis = "x" | "y";

export type CanvasTone = "neutral" | "accent" | "sand" | "sage" | "sky" | "plum" | "danger";

export interface CanvasPort {
  id: string;
  side: Side;
  /** 沿这条边的位置，0 到 1，默认正中。 */
  offset?: number;
  label?: string;
  /** 只进、只出或都可以，默认都可以。 */
  accepts?: "in" | "out" | "both";
}

// Data is open on purpose: one document mixes many kinds of node, and each kind types its own.
export interface CanvasNode<Data = any> {
  id: string;
  type: string;
  x: number;
  y: number;
  /** 不写就由内容撑开，画布自己量。 */
  width?: number;
  height?: number;
  data: Data;
  /** 读屏、查找和提示用的名字。 */
  label?: string;
  /** 所在分区的 id；带着分区走时一起动。坐标始终是世界坐标。 */
  parent?: string;
  ports?: readonly CanvasPort[];
  locked?: boolean;
  hidden?: boolean;
  deletable?: boolean;
}

export type NewCanvasNode<Data = any> = Omit<CanvasNode<Data>, "id"> & { id?: string };

export type EdgeShape = "curve" | "step" | "straight";

export interface CanvasEdge<Data = any> {
  id: string;
  source: string;
  target: string;
  /** 不写就按两端位置自动选最顺的一边。 */
  sourcePort?: string;
  targetPort?: string;
  shape?: EdgeShape;
  arrow?: "none" | "end" | "start" | "both";
  dashed?: boolean;
  weight?: number;
  tone?: CanvasTone;
  label?: string;
  data?: Data;
}

/** 节点和连线的 id 共用一个空间，不能重复。 */
export interface CanvasDocument {
  nodes: readonly CanvasNode[];
  edges: readonly CanvasEdge[];
}

export interface CanvasEnd {
  node: string;
  port?: string;
}

export type CanvasChangeKind =
  | "create"
  | "move"
  | "resize"
  | "connect"
  | "reconnect"
  | "edit"
  | "style"
  | "arrange"
  | "order"
  | "lock"
  | "duplicate"
  | "paste"
  | "remove";

export interface CanvasChange {
  kind: CanvasChangeKind;
  /** 给人看的说法，撤回提示直接用它。 */
  label: string;
  ids: readonly string[];
  /** 相同的键在短时间内连着发生时，历史里只算一步。 */
  merge?: string;
  /** 多久之内算连着，毫秒；默认 900。 */
  within?: number;
}

export interface CanvasNodeProps<Data = any> {
  node: CanvasNode<Data>;
  selected: boolean;
  editing: boolean;
  readOnly: boolean;
  update: (data: Partial<Data>, label?: string) => void;
  startEditing: () => void;
  /** refocus 为真时把焦点还给节点。 */
  finishEditing: (refocus: boolean) => void;
}

export interface CanvasNodeKind<Data = any> {
  component: ComponentType<CanvasNodeProps<Data>>;
  label: CanvasLabel;
  /** 分区：画在最底层，能收纳别的节点。 */
  container?: boolean;
  resize?: "both" | "width" | "none";
  keepRatio?: boolean;
  minSize?: Size;
  /** 量到真实尺寸之前先用它。 */
  defaultSize?: Size;
  /** 双击、Enter 或 F2 进入编辑。 */
  editable?: boolean;
  connectable?: boolean;
  /** data.tone 可由选择工具条更换。 */
  tones?: boolean;
  /** 写完是空的就不留下，免得画布上有看不见的东西。 */
  isEmpty?: (data: Data) => boolean;
}

export type CanvasNodeKinds = Readonly<Record<string, CanvasNodeKind>>;

export interface CanvasCreateRequest {
  point: Point;
  /** 拖出来的范围；只点一下时为空。 */
  rect: Rect | null;
}

export interface CanvasTool {
  id: string;
  label: CanvasLabel;
  icon: IconSource;
  shortcut?: string;
  behavior: "select" | "pan" | "connect" | "create" | "draw";
  /** 相邻的同组工具排在一起，不同组之间有分隔。 */
  group?: string;
  create?: (request: CanvasCreateRequest) => NewCanvasNode | null;
  editAfterCreate?: boolean;
}

export type DropPlacement = "before" | "inside" | "after";

export interface CanvasDropTarget {
  id: string;
  placement: DropPlacement;
}

/** 给了它，节点就不再自由摆放：只能落到别的节点上，落空则回到原处。 */
export interface CanvasDropRule {
  accepts: (ids: readonly string[], target: CanvasDropTarget) => boolean;
  onDrop: (ids: readonly string[], target: CanvasDropTarget) => void;
  /** 前后关系看横向；默认看纵向。 */
  horizontal?: boolean;
  /** 不能搬的节点；抓着它拖等于拖画布。 */
  isFixed?: (id: string) => boolean;
}

export interface CanvasMenuRequest {
  target: "node" | "edge" | "blank";
  id: string | null;
  selection: readonly string[];
  point: Point;
  clientX: number;
  clientY: number;
}

export interface FitOptions {
  padding?: number;
  maxZoom?: number;
  animate?: boolean;
}

export type AlignHow = "left" | "center" | "right" | "top" | "middle" | "bottom";

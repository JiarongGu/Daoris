import { Icon } from "./base.ts";
import { CanvasIcon } from "./icons.tsx";
import type { CanvasCreateRequest, CanvasTool, NewCanvasNode, Size } from "./types.ts";

/** 点一下按默认尺寸放在指针处，拖一下按拖出的范围放。height 省略时由内容撑开。 */
export function placeNew(
  { point, rect }: CanvasCreateRequest, size: { width?: number; height?: number }, node: Omit<NewCanvasNode, "x" | "y">, min: Size,
): NewCanvasNode {
  if (rect && rect.width >= min.width && rect.height >= Math.min(min.height, 24)) {
    return {
      ...node,
      x: Math.round(rect.x),
      y: Math.round(rect.y),
      width: Math.round(rect.width),
      height: size.height === undefined ? undefined : Math.max(min.height, Math.round(rect.height)),
    };
  }
  return {
    ...node, ...size,
    x: Math.round(point.x - (size.width ?? 0) / 2),
    y: Math.round(point.y - (size.height ?? 28) / 2),
  };
}

export const selectTool: CanvasTool = {
  id: "select", label: (w) => w.toolNames.select, icon: <CanvasIcon name="select" size="lg" />, shortcut: "v", behavior: "select", group: "move",
};
export const panTool: CanvasTool = {
  id: "pan", label: (w) => w.toolNames.pan, icon: <CanvasIcon name="hand" size="lg" />, shortcut: "h", behavior: "pan", group: "move",
};
export const cardTool: CanvasTool = {
  id: "card", label: (w) => w.toolNames.card, icon: <CanvasIcon name="card" size="lg" />, shortcut: "a", behavior: "create", group: "add", editAfterCreate: true,
  create: (request) => placeNew(request, { width: 220 }, { type: "card", data: { title: "" } }, { width: 140, height: 44 }),
};
export const noteTool: CanvasTool = {
  id: "note", label: (w) => w.toolNames.note, icon: <CanvasIcon name="note" size="lg" />, shortcut: "n", behavior: "create", group: "add", editAfterCreate: true,
  create: (request) => placeNew(request, request.rect ? { width: 180, height: 120 } : { width: 180 }, { type: "note", data: { text: "", tone: "sand" } }, { width: 100, height: 64 }),
};
export const textTool: CanvasTool = {
  id: "text", label: (w) => w.toolNames.text, icon: <Icon name="text" size="lg" />, shortcut: "t", behavior: "create", group: "add", editAfterCreate: true,
  create: (request) => placeNew(request, {}, { type: "text", data: { text: "" } }, { width: 48, height: 24 }),
};
export const rectangleTool: CanvasTool = {
  id: "rectangle", label: (w) => w.toolNames.rectangle, icon: <CanvasIcon name="rectangle" size="lg" />, shortcut: "r", behavior: "create", group: "shape",
  create: (request) => placeNew(request, { width: 148, height: 84 }, { type: "shape", data: { shape: "rectangle", text: "" } }, { width: 48, height: 36 }),
};
export const ellipseTool: CanvasTool = {
  id: "ellipse", label: (w) => w.toolNames.ellipse, icon: <CanvasIcon name="ellipse" size="lg" />, shortcut: "o", behavior: "create", group: "shape",
  create: (request) => placeNew(request, { width: 148, height: 84 }, { type: "shape", data: { shape: "ellipse", text: "" } }, { width: 48, height: 36 }),
};
export const diamondTool: CanvasTool = {
  id: "diamond", label: (w) => w.toolNames.diamond, icon: <CanvasIcon name="diamond" size="lg" />, shortcut: "d", behavior: "create", group: "shape",
  create: (request) => placeNew(request, { width: 148, height: 96 }, { type: "shape", data: { shape: "diamond", text: "" } }, { width: 48, height: 36 }),
};
export const frameTool: CanvasTool = {
  id: "frame", label: (w) => w.toolNames.frame, icon: <CanvasIcon name="frame" size="lg" />, shortcut: "f", behavior: "create", group: "shape", editAfterCreate: true,
  create: (request) => placeNew(request, { width: 420, height: 280 }, { type: "frame", data: { title: "" } }, { width: 160, height: 120 }),
};
export const connectTool: CanvasTool = {
  id: "connect", label: (w) => w.toolNames.connect, icon: <CanvasIcon name="connect" size="lg" />, shortcut: "l", behavior: "connect", group: "draw",
};
export const drawTool: CanvasTool = {
  id: "draw", label: (w) => w.toolNames.draw, icon: <CanvasIcon name="pen" size="lg" />, shortcut: "p", behavior: "draw", group: "draw",
};

/** 只看不改时用的一套。 */
export const viewTools: readonly CanvasTool[] = [selectTool, panTool];

export const standardTools: readonly CanvasTool[] = [
  selectTool, panTool, cardTool, noteTool, textTool, rectangleTool, ellipseTool, diamondTool, frameTool, connectTool, drawTool,
];

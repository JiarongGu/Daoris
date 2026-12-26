import { defineWords, useTable } from "../foundation/words.tsx";

const zh = {
  canvas: "画布", node: "节点", edge: "连线", loading: "正在载入画布", failed: "画布没有载入", retry: "重试", help: "快捷键", close: "关闭",
  tools: "工具", undo: "撤回", redo: "重做", undoWhat: (what: string) => `撤回“${what}”`, redoWhat: (what: string) => `重做“${what}”`, toolStays: "连续使用中，再点一次放开",
  zoom: "缩放", zoomIn: "放大", zoomOut: "缩小", zoomReset: "回到 100%", fit: "看全部", fitSelection: "看选中的", miniMap: "缩略地图，方向键移动视野",
  selectionBar: "所选内容", alignLeft: "左对齐", alignCenter: "水平居中", alignRight: "右对齐", alignTop: "顶部对齐", alignMiddle: "垂直居中", alignBottom: "底部对齐", distributeX: "横向等距", distributeY: "纵向等距",
  toFront: "移到最前", toBack: "移到最后", lock: "锁定", unlock: "解锁", duplicate: "再制一份", remove: "删除", color: "颜色",
  tone: { neutral: "灰", accent: "陶土", sand: "沙", sage: "苔绿", sky: "青蓝", plum: "藕紫", danger: "红" },
  shape: "线形", curve: "曲线", step: "折线", straight: "直线", arrow: "箭头", dashed: "虚线", editLabel: "写说明", edgeLabel: "连线说明", reverse: "对调方向",
  finder: "查找节点", finderPlaceholder: "按名字查找", finderNone: "没有叫这个的节点", finderCount: (count: number) => `找到 ${count} 个`, untitled: "未命名",
  created: (what: string) => `添加${what}`, moved: (count: number) => (count > 1 ? `移动 ${count} 项` : "移动"), resized: "调整大小", connected: "连线", reconnected: "改接连线", edited: "修改内容", styled: "更改样式",
  aligned: "对齐", distributed: "拉匀间距", arranged: "自动整理", ordered: "调整前后", locked: "锁定", unlocked: "解锁", duplicated: (count: number) => (count > 1 ? `再制 ${count} 项` : "再制"),
  pasted: (count: number) => `粘贴 ${count} 项`, removed: (count: number) => (count > 1 ? `删除 ${count} 项` : "删除"),
  topic: "主题", topicCenter: "中心主题", topicNew: "新主题", topicChild: "添加下级", topicSibling: "添加同级", topicFold: "收起", topicUnfold: (count: number) => `展开 ${count} 个`, topicAdded: "添加主题", topicMoved: "移动主题", topicPasted: (count: number) => `粘贴 ${count} 个主题`,
  selected: (count: number) => (count === 0 ? "没有选中" : `已选中 ${count} 项`), linkStart: (from: string) => `从“${from}”连线。方向键选目标，回车连上，Esc 取消`, linkTo: (to: string) => `目标：${to}`, linkNone: "没有可连的节点",
  edgeFromTo: (from: string, to: string) => `连线：${from} 到 ${to}`, lockedNote: "已锁定",
  kinds: { card: "卡片", note: "便签", text: "文字", shape: "图形", frame: "分区", image: "图片", ink: "手绘", topic: "主题" },
  toolNames: { select: "选择", pan: "拖动画布", card: "卡片", note: "便签", text: "文字", rectangle: "矩形", ellipse: "椭圆", diamond: "菱形", frame: "分区", connect: "连线", draw: "手绘" },
  title: "标题", writeTitle: "写个标题", states: { waiting: "未开始", busy: "进行中", done: "已完成", problem: "遇到问题" }, writeNote: "写点什么", shapeText: "图形文字", frameTitle: "分区名称", imageFailed: "图片没有载入",
  unknownKind: (type: string) => `没有“${type}”这种节点的画法`,
  keys: { look: "看", choose: "选", change: "改", hold: "按住拖动画布", neighbour: "走到旁边的节点", itsEdges: "轮流选中它的连线", all: "全选", cancel: "取消", open: "打开或编辑", nudge: "微移，按住 Shift 走十格", connect: "从所选节点连线", copy: "复制", paste: "粘贴" },
};

export type CanvasWords = typeof zh;

const en: CanvasWords = {
  canvas: "Canvas", node: "Node", edge: "Connection", loading: "Loading the canvas", failed: "The canvas could not be loaded", retry: "Try again", help: "Shortcuts", close: "Close",
  tools: "Tools", undo: "Undo", redo: "Redo", undoWhat: (what) => `Undo “${what}”`, redoWhat: (what) => `Redo “${what}”`, toolStays: "stays on, click again to let go",
  zoom: "Zoom", zoomIn: "Zoom in", zoomOut: "Zoom out", zoomReset: "Back to 100%", fit: "Fit everything", fitSelection: "Fit the selection", miniMap: "Overview. Arrows move the view",
  selectionBar: "Selection", alignLeft: "Align left", alignCenter: "Centre horizontally", alignRight: "Align right", alignTop: "Align top", alignMiddle: "Centre vertically", alignBottom: "Align bottom", distributeX: "Space out sideways", distributeY: "Space out up and down",
  toFront: "Bring to front", toBack: "Send to back", lock: "Lock", unlock: "Unlock", duplicate: "Duplicate", remove: "Delete", color: "Colour",
  tone: { neutral: "Grey", accent: "Clay", sand: "Sand", sage: "Sage", sky: "Sky", plum: "Plum", danger: "Red" },
  shape: "Line", curve: "Curve", step: "Step", straight: "Straight", arrow: "Arrow", dashed: "Dashed", editLabel: "Write a label", edgeLabel: "Connection label", reverse: "Turn round",
  finder: "Find a node", finderPlaceholder: "Find by name", finderNone: "No node has this name", finderCount: (count) => `${count} found`, untitled: "Untitled",
  created: (what) => `Add ${what}`, moved: (count) => (count > 1 ? `Move ${count} items` : "Move"), resized: "Resize", connected: "Connect", reconnected: "Reconnect", edited: "Edit", styled: "Change the style",
  aligned: "Align", distributed: "Space out", arranged: "Arrange", ordered: "Change the order", locked: "Lock", unlocked: "Unlock", duplicated: (count) => (count > 1 ? `Duplicate ${count} items` : "Duplicate"),
  pasted: (count) => `Paste ${count} ${count === 1 ? "item" : "items"}`, removed: (count) => (count > 1 ? `Delete ${count} items` : "Delete"),
  topic: "Topic", topicCenter: "Main topic", topicNew: "New topic", topicChild: "Add below", topicSibling: "Add beside", topicFold: "Collapse", topicUnfold: (count) => `Expand ${count}`, topicAdded: "Add a topic", topicMoved: "Move a topic", topicPasted: (count) => `Paste ${count} ${count === 1 ? "topic" : "topics"}`,
  selected: (count) => (count === 0 ? "Nothing selected" : `${count} selected`), linkStart: (from) => `Connecting from “${from}”. Arrows choose the target, Enter connects, Esc cancels`, linkTo: (to) => `Target: ${to}`, linkNone: "There is no node to connect to",
  edgeFromTo: (from, to) => `Connection: ${from} to ${to}`, lockedNote: "Locked",
  kinds: { card: "Card", note: "Note", text: "Text", shape: "Shape", frame: "Frame", image: "Picture", ink: "Drawing", topic: "Topic" },
  toolNames: { select: "Select", pan: "Move the canvas", card: "Card", note: "Note", text: "Text", rectangle: "Rectangle", ellipse: "Ellipse", diamond: "Diamond", frame: "Frame", connect: "Connect", draw: "Draw" },
  title: "Title", writeTitle: "Write a title", states: { waiting: "Not started", busy: "In progress", done: "Done", problem: "Has a problem" }, writeNote: "Write something", shapeText: "Text in the shape", frameTitle: "Name of the frame", imageFailed: "The picture could not be loaded",
  unknownKind: (type) => `Nothing draws a node of the kind “${type}”`,
  keys: { look: "Look", choose: "Select", change: "Change", hold: "Hold to move the canvas", neighbour: "Go to the next node", itsEdges: "Go through its connections", all: "Select all", cancel: "Cancel", open: "Open or edit", nudge: "Nudge. Shift moves ten steps", connect: "Connect from the selected node", copy: "Copy", paste: "Paste" },
};

export const canvasWords = defineWords<CanvasWords>("canvas", zh, en);
export const useCanvasWords = (): CanvasWords => useTable(canvasWords);

export interface CanvasShortcut { keys: string; does: string }

export const canvasShortcuts = (w: CanvasWords): readonly { title: string; items: readonly CanvasShortcut[] }[] => [
  { title: w.keys.look, items: [{ keys: "space", does: w.keys.hold }, { keys: "mod+plus", does: w.zoomIn }, { keys: "mod+-", does: w.zoomOut }, { keys: "mod+0", does: w.zoomReset }, { keys: "shift+1", does: w.fit }, { keys: "shift+2", does: w.fitSelection }] },
  { title: w.keys.choose, items: [{ keys: "alt+right", does: w.keys.neighbour }, { keys: "e", does: w.keys.itsEdges }, { keys: "mod+a", does: w.keys.all }, { keys: "esc", does: w.keys.cancel }] },
  {
    title: w.keys.change, items: [
      { keys: "enter", does: w.keys.open }, { keys: "right", does: w.keys.nudge }, { keys: "c", does: w.keys.connect }, { keys: "mod+d", does: w.duplicate }, { keys: "mod+c", does: w.keys.copy }, { keys: "mod+v", does: w.keys.paste },
      { keys: "]", does: w.toFront }, { keys: "[", does: w.toBack }, { keys: "delete", does: w.remove }, { keys: "mod+z", does: w.undo }, { keys: "mod+shift+z", does: w.redo },
    ],
  },
];

/** 一种节点或工具的叫法：现成的随语言变，自己加的写一个字符串就行。 */
export type CanvasLabel = string | ((words: CanvasWords) => string);
export const labelIn = (label: CanvasLabel, words: CanvasWords): string => (typeof label === "string" ? label : label(words));

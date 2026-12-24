/** 画布自己会说的话。默认中文，用 text 属性整套或逐句替换。 */
export const canvasText = {
  canvas: "画布",
  node: "节点",
  edge: "连线",
  loading: "正在载入画布",
  failed: "画布没有载入",
  retry: "重试",
  help: "快捷键",
  close: "关闭",

  tools: "工具",
  undo: "撤回",
  redo: "重做",
  undoWhat: (what: string): string => `撤回“${what}”`,
  redoWhat: (what: string): string => `重做“${what}”`,
  toolStays: "连续使用中，再点一次放开",

  zoom: "缩放",
  zoomIn: "放大",
  zoomOut: "缩小",
  zoomReset: "回到 100%",
  fit: "看全部",
  fitSelection: "看选中的",
  miniMap: "缩略地图，方向键移动视野",

  selectionBar: "所选内容",
  alignLeft: "左对齐",
  alignCenter: "水平居中",
  alignRight: "右对齐",
  alignTop: "顶部对齐",
  alignMiddle: "垂直居中",
  alignBottom: "底部对齐",
  distributeX: "横向等距",
  distributeY: "纵向等距",
  toFront: "移到最前",
  toBack: "移到最后",
  lock: "锁定",
  unlock: "解锁",
  duplicate: "再制一份",
  remove: "删除",
  color: "颜色",
  tone: { neutral: "灰", accent: "陶土", sand: "沙", sage: "苔绿", sky: "青蓝", plum: "藕紫", danger: "红" },
  shape: "线形",
  curve: "曲线",
  step: "折线",
  straight: "直线",
  arrow: "箭头",
  dashed: "虚线",
  editLabel: "写说明",
  edgeLabel: "连线说明",
  reverse: "对调方向",

  finder: "查找节点",
  finderPlaceholder: "按名字查找",
  finderNone: "没有叫这个的节点",
  finderCount: (count: number): string => `找到 ${count} 个`,
  untitled: "未命名",

  // 历史里的说法
  created: (what: string): string => `添加${what}`,
  moved: (count: number): string => count > 1 ? `移动 ${count} 项` : "移动",
  resized: "调整大小",
  connected: "连线",
  reconnected: "改接连线",
  edited: "修改内容",
  styled: "更改样式",
  aligned: "对齐",
  distributed: "拉匀间距",
  arranged: "自动整理",
  ordered: "调整前后",
  locked: "锁定",
  unlocked: "解锁",
  duplicated: (count: number): string => count > 1 ? `再制 ${count} 项` : "再制",
  pasted: (count: number): string => `粘贴 ${count} 项`,
  removed: (count: number): string => count > 1 ? `删除 ${count} 项` : "删除",

  // 思维导图
  topic: "主题",
  topicCenter: "中心主题",
  topicNew: "新主题",
  topicChild: "添加下级",
  topicSibling: "添加同级",
  topicFold: "收起",
  topicUnfold: (count: number): string => `展开 ${count} 个`,
  topicAdded: "添加主题",
  topicMoved: "移动主题",
  topicPasted: (count: number): string => `粘贴 ${count} 个主题`,

  // 读屏
  selected: (count: number): string => count === 0 ? "没有选中" : `已选中 ${count} 项`,
  linkStart: (from: string): string => `从“${from}”连线。方向键选目标，回车连上，Esc 取消`,
  linkTo: (to: string): string => `目标：${to}`,
  linkNone: "没有可连的节点",
  edgeFromTo: (from: string, to: string): string => `连线：${from} 到 ${to}`,
  lockedNote: "已锁定",
};

export type CanvasText = typeof canvasText;

export interface CanvasShortcut {
  keys: string;
  does: string;
}

export const canvasShortcuts: readonly { title: string; items: readonly CanvasShortcut[] }[] = [
  {
    title: "看",
    items: [
      { keys: "space", does: "按住拖动画布" },
      { keys: "mod+plus", does: "放大" },
      { keys: "mod+-", does: "缩小" },
      { keys: "mod+0", does: "回到 100%" },
      { keys: "shift+1", does: "看全部" },
      { keys: "shift+2", does: "看选中的" },
    ],
  },
  {
    title: "选",
    items: [
      { keys: "alt+right", does: "走到旁边的节点" },
      { keys: "e", does: "轮流选中它的连线" },
      { keys: "mod+a", does: "全选" },
      { keys: "esc", does: "取消" },
    ],
  },
  {
    title: "改",
    items: [
      { keys: "enter", does: "打开或编辑" },
      { keys: "right", does: "微移，按住 Shift 走十格" },
      { keys: "c", does: "从所选节点连线" },
      { keys: "mod+d", does: "再制一份" },
      { keys: "mod+c", does: "复制" },
      { keys: "mod+v", does: "粘贴" },
      { keys: "]", does: "移到最前" },
      { keys: "[", does: "移到最后" },
      { keys: "delete", does: "删除" },
      { keys: "mod+z", does: "撤回" },
      { keys: "mod+shift+z", does: "重做" },
    ],
  },
];

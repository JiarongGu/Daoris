import { createContext, useContext, useMemo, type ReactNode } from "react";
import type { Size } from "./react";

/** Every word the components say by themselves. Chinese is the one they are written in; a caller replaces any of them. */
export const zhLabels = {
  close: "关闭", cancel: "取消", confirm: "确定", retry: "重试", loading: "正在加载", empty: "这里还没有内容", failed: "没有加载出来",
  more: "更多", moreActions: "更多操作", clear: "清除", back: "后退", forward: "前进", rename: "重命名", expand: "展开", collapse: "收起",
  // layout
  skip: "跳到主要内容", sidebar: "侧栏", inspector: "详情栏", main: "主要内容", statusBar: "状态栏", titleBar: "标题栏",
  minimize: "最小化", maximize: "最大化", restore: "还原", resize: (name: string) => `调整${name}宽度`, resizeRow: (name: string) => `调整${name}高度`,
  resizeHint: "拖动调整，双击恢复默认",
  // tabs and dock
  allTabs: "全部标签", newTab: "新建标签", closeTab: (name: string) => `关闭 ${name}`, unsaved: "未保存",
  splitRight: "向右拆分", splitDown: "向下拆分", closeOthers: "关闭其他", closeRight: "关闭右侧", closeAll: "全部关闭",
  moveNext: "移到下一组", maximizeGroup: "放大这一组", restoreGroup: "还原布局", group: (at: number) => `第 ${at} 组`, emptyGroup: "把标签拖到这里",
  // collections
  noMatch: "没有匹配的内容", selected: (count: number) => `已选 ${count} 项`, dragging: (count: number) => `${count} 项`,
  dropInside: (name: string) => `移入 ${name}`, emptyBranch: "空", loadMore: "继续加载", allLoaded: "没有更多了",
  moved: (name: string, at: number, count: number) => `${name}，第 ${at} 项，共 ${count} 项`,
  // paths
  breadcrumbs: "当前位置", hiddenPath: "展开中间的层级", pagination: "分页", previous: "上一页", next: "下一页", page: (at: number) => `第 ${at} 页`,
  jump: "跳至", pageUnit: "页", total: (from: number, to: number, count: number) => count ? `第 ${from}–${to} 条，共 ${count} 条` : "共 0 条",
  stepDone: "已完成", stepCurrent: "当前", stepError: "有问题", stepNext: "未开始", outline: "本页目录", toolbar: "工具栏", history: "浏览记录",
  // dialogs
  typeToConfirm: (word: string) => `输入「${word}」以确认`, working: "正在处理",
  unsavedAsk: "刚才写的还没保存，要放弃吗？", keepEditing: "继续编辑", discard: "放弃修改",
  // commands
  palette: "命令面板", palettePlaceholder: "搜索命令、页面或内容", recent: "最近使用", commands: "命令", other: "其他",
  noResult: (query: string) => `没有找到「${query}」`, noResultHint: "换个说法，或输入拼音首字母试试", results: (count: number) => `${count} 条结果`,
  hintMove: "选择", hintRun: "执行", hintBack: "返回", hintClose: "关闭", chord: (keys: string) => `已按下 ${keys}，等待下一个键`,
  chordMissed: (keys: string) => `${keys} 没有对应的命令`,
  shortcuts: "键盘快捷键", shortcutsSearch: "搜索命令或按键", unbound: "未设置", record: "按下快捷键", recordHint: "Esc 取消，Backspace 清除",
  recordInvalid: "请加上 Ctrl、Alt 等修饰键", conflict: (name: string) => `与「${name}」重复`, takeOver: "改用在这里", resetOne: "恢复默认", resetAll: "全部恢复默认", then: "再按",
};

export type NavigationLabels = typeof zhLabels;

export const enLabels: NavigationLabels = {
  close: "Close", cancel: "Cancel", confirm: "OK", retry: "Retry", loading: "Loading", empty: "Nothing here yet", failed: "This did not load",
  more: "More", moreActions: "More actions", clear: "Clear", back: "Back", forward: "Forward", rename: "Rename", expand: "Expand", collapse: "Collapse",
  skip: "Skip to main content", sidebar: "Sidebar", inspector: "Details", main: "Main content", statusBar: "Status bar", titleBar: "Title bar",
  minimize: "Minimize", maximize: "Maximize", restore: "Restore", resize: name => `Resize ${name}`, resizeRow: name => `Resize ${name}`,
  resizeHint: "Drag to resize, double-click to reset",
  allTabs: "All tabs", newTab: "New tab", closeTab: name => `Close ${name}`, unsaved: "Unsaved",
  splitRight: "Split right", splitDown: "Split down", closeOthers: "Close others", closeRight: "Close to the right", closeAll: "Close all",
  moveNext: "Move to next group", maximizeGroup: "Maximize group", restoreGroup: "Restore layout", group: at => `Group ${at}`, emptyGroup: "Drop a tab here",
  noMatch: "No matches", selected: count => `${count} selected`, dragging: count => `${count} items`,
  dropInside: name => `Move into ${name}`, emptyBranch: "Empty", loadMore: "Load more", allLoaded: "That is everything",
  moved: (name, at, count) => `${name}, ${at} of ${count}`,
  breadcrumbs: "Breadcrumbs", hiddenPath: "Show hidden levels", pagination: "Pagination", previous: "Previous page", next: "Next page", page: at => `Page ${at}`,
  jump: "Go to", pageUnit: "", total: (from, to, count) => count ? `${from}–${to} of ${count}` : "Nothing yet",
  stepDone: "Done", stepCurrent: "Current", stepError: "Has a problem", stepNext: "Not started", outline: "On this page", toolbar: "Toolbar", history: "History",
  typeToConfirm: word => `Type "${word}" to confirm`, working: "Working",
  unsavedAsk: "What you wrote is not saved. Discard it?", keepEditing: "Keep editing", discard: "Discard",
  palette: "Command palette", palettePlaceholder: "Search commands, pages or content", recent: "Recent", commands: "Commands", other: "Other",
  noResult: query => `No results for "${query}"`, noResultHint: "Try other words", results: count => `${count} results`,
  hintMove: "Move", hintRun: "Run", hintBack: "Back", hintClose: "Close", chord: keys => `${keys} pressed, waiting for the next key`,
  chordMissed: keys => `${keys} is not a command`,
  shortcuts: "Keyboard shortcuts", shortcutsSearch: "Search commands or keys", unbound: "Not set", record: "Press keys", recordHint: "Esc cancels, Backspace clears",
  recordInvalid: "Add a modifier such as Ctrl or Alt", conflict: name => `Also used by "${name}"`, takeOver: "Use it here", resetOne: "Reset", resetAll: "Reset all", then: "then",
};

interface Settings { labels: NavigationLabels; size: Size; container: HTMLElement | null }
const Context = createContext<Settings>({ labels: zhLabels, size: "md", container: null });

export interface NavigationProviderProps {
  /** Words to replace, over the Chinese ones or over a whole other set. */
  labels?: Partial<NavigationLabels>;
  /** The size of every component below that is not given its own. */
  size?: Size;
  /** Where floating layers are placed. The page's body unless a caller says otherwise. */
  container?: HTMLElement | null;
  children: ReactNode;
}

export function NavigationProvider({ labels, size, container, children }: NavigationProviderProps) {
  const above = useContext(Context);
  const value = useMemo<Settings>(() => ({
    labels: labels ? { ...above.labels, ...labels } : above.labels, size: size ?? above.size, container: container ?? above.container,
  }), [above, labels, size, container]);
  return <Context value={value}>{children}</Context>;
}

export const useSettings = () => useContext(Context);
export const useLabels = () => useContext(Context).labels;
/** Lines here are tighter than a form's, so a button among them is one size down. */
export const controlSize = { sm: "xs", md: "sm", lg: "md" } as const satisfies Record<Size, string>;
export const useSize = (own?: Size): Size => { const { size } = useContext(Context); return own ?? size; };

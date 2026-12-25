import { createContext, use, useMemo, type ReactNode } from "react";

/** 一件工作的各种处境。 */
export type WorkState = "draft" | "queued" | "running" | "waiting" | "paused" | "done" | "failed" | "cancelled";

/** 组件自己会说的话。默认中文；换语言时整套或逐句替换。 */
export interface Words {
  close: string;
  copy: string;
  copied: string;
  copyFailed: string;
  loading: string;
  retry: string;
  remove: string;
  confirm: string;
  cancel: string;
  expand: string;
  collapse: string;
  more: string;
  less: string;
  opensOutside: string;
  holdToConfirm: string;
  theme: string;
  themeLight: string;
  themeDark: string;
  themeSystem: string;
  online: string;
  busy: string;
  away: string;
  offline: string;
  others: (count: number) => string;
  justNow: string;
  details: string;
  notices: string;
  states: Record<WorkState, string>;
  /** 读屏念按键用的名字，没写到的键照原样念。 */
  keys: Record<string, string>;
  /** Intl 用的语言标记，决定日期、数字和相对时间的写法。 */
  locale: string;
}

export const chinese: Words = {
  close: "关闭",
  copy: "复制",
  copied: "已复制",
  copyFailed: "没能复制",
  loading: "正在加载",
  retry: "重试",
  remove: "移除",
  confirm: "确认",
  cancel: "取消",
  expand: "展开",
  collapse: "收起",
  more: "展开全部",
  less: "收起",
  opensOutside: "在浏览器中打开",
  holdToConfirm: "按住以确认",
  theme: "外观",
  themeLight: "浅色",
  themeDark: "深色",
  themeSystem: "跟随系统",
  online: "在线",
  busy: "忙碌",
  away: "离开",
  offline: "离线",
  others: (count) => `另有 ${count} 位`,
  justNow: "刚刚",
  details: "查看详情",
  notices: "通知",
  states: { draft: "草稿", queued: "排队中", running: "进行中", waiting: "等你决定", paused: "已暂停", done: "已完成", failed: "失败", cancelled: "已取消" },
  keys: { enter: "回车", up: "上", down: "下", left: "左", right: "右", backspace: "退格", space: "空格", plus: "加号" },
  locale: "zh-Hans-CN",
};

export const english: Words = {
  close: "Close",
  copy: "Copy",
  copied: "Copied",
  copyFailed: "Could not copy",
  loading: "Loading",
  retry: "Try again",
  remove: "Remove",
  confirm: "Confirm",
  cancel: "Cancel",
  expand: "Expand",
  collapse: "Collapse",
  more: "Show all",
  less: "Show less",
  opensOutside: "Opens in your browser",
  holdToConfirm: "Hold to confirm",
  theme: "Appearance",
  themeLight: "Light",
  themeDark: "Dark",
  themeSystem: "System",
  online: "Online",
  busy: "Busy",
  away: "Away",
  offline: "Offline",
  others: (count) => `${count} more`,
  justNow: "just now",
  details: "Details",
  notices: "Notifications",
  states: { draft: "Draft", queued: "Queued", running: "Running", waiting: "Needs you", paused: "Paused", done: "Done", failed: "Failed", cancelled: "Cancelled" },
  keys: { enter: "Enter", up: "Up", down: "Down", left: "Left", right: "Right", backspace: "Backspace", space: "Space", plus: "Plus" },
  locale: "en",
};

const WordsContext = createContext<Words>(chinese);

export interface WordsProviderProps {
  /** 在外层的词表上覆盖这些句子。 */
  words: Partial<Words>;
  children: ReactNode;
}

export function WordsProvider({ words, children }: WordsProviderProps) {
  const outer = use(WordsContext);
  const merged = useMemo(() => ({ ...outer, ...words }), [outer, words]);
  return <WordsContext value={merged}>{children}</WordsContext>;
}

export const useWords = (): Words => use(WordsContext);

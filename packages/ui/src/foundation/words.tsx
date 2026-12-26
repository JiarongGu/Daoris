import { createContext, use, useMemo, type ReactNode } from "react";

/** 一件工作的各种处境。 */
export type WorkState = "draft" | "queued" | "running" | "waiting" | "paused" | "done" | "failed" | "cancelled";

/** 几组共用的话。各组自己的话在各组的词表里，用 defineWords 立。 */
export interface Words {
  close: string;
  copy: string;
  copied: string;
  copyFailed: string;
  loading: string;
  retry: string;
  remove: string;
  undo: string;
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
  /** 几样并列：甲、乙、丙。 */
  list: (items: readonly string[]) => string;
  justNow: string;
  /** 一段时间的单位，数字写在前面。 */
  spans: Record<"day" | "hour" | "minute" | "second" | "millisecond", string> & { /** 只有分钟、后面不跟秒的时候。 */ minutes: string };
  details: string;
  notices: string;
  /** 调整先后的把手。 */
  moveHandle: (name: string) => string;
  movedTo: (name: string, at: number, total: number) => string;
  /** 读屏念 +12 −3。 */
  linesChanged: (added: number, removed: number) => string;
  clearSelection: string;
  states: Record<WorkState, string>;
  /** 读屏念按键用的名字，没写到的键照原样念。 */
  keys: Record<string, string>;
  /** Intl 用的语言标记，决定日期、数字和相对时间的写法。 */
  locale: string;
}

const chinese: Words = {
  close: "关闭",
  copy: "复制",
  copied: "已复制",
  copyFailed: "没能复制",
  loading: "正在加载",
  retry: "重试",
  remove: "移除",
  undo: "撤销",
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
  list: (items) => items.join("、"),
  justNow: "刚刚",
  spans: { day: " 天", hour: " 小时", minute: " 分", minutes: " 分钟", second: " 秒", millisecond: " 毫秒" },
  moveHandle: (name) => `调整${name && ` ${name} `}的先后，按上下方向键`,
  movedTo: (name, at, total) => `${name} 移到第 ${at} 位，共 ${total} 位`,
  linesChanged: (added, removed) => `增加 ${added} 行，删去 ${removed} 行`,
  clearSelection: "取消选择",
  details: "查看详情",
  notices: "通知",
  states: { draft: "草稿", queued: "排队中", running: "进行中", waiting: "等你决定", paused: "已暂停", done: "已完成", failed: "失败", cancelled: "已取消" },
  keys: { enter: "回车", up: "上", down: "下", left: "左", right: "右", backspace: "退格", space: "空格", plus: "加号" },
  locale: "zh-Hans-CN",
};

const english: Words = {
  close: "Close",
  copy: "Copy",
  copied: "Copied",
  copyFailed: "Could not copy",
  loading: "Loading",
  retry: "Try again",
  remove: "Remove",
  undo: "Undo",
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
  list: (items) => items.join(", "),
  justNow: "just now",
  spans: { day: "d", hour: "h", minute: "m", minutes: "m", second: "s", millisecond: "ms" },
  moveHandle: (name) => `Reorder ${name}. Use the up and down arrows`,
  movedTo: (name, at, total) => `${name} moved to ${at} of ${total}`,
  linesChanged: (added, removed) => `${added} added, ${removed} removed`,
  clearSelection: "Clear selection",
  details: "Details",
  notices: "Notifications",
  states: { draft: "Draft", queued: "Queued", running: "Running", waiting: "Needs you", paused: "Paused", done: "Done", failed: "Failed", cancelled: "Cancelled" },
  keys: { enter: "Enter", up: "Up", down: "Down", left: "Left", right: "Right", backspace: "Backspace", space: "Space", plus: "Plus" },
  locale: "en",
};

/** 一组组件自己会说的话，中英文各一份，键一一对应。 */
export interface WordTable<T extends object> { readonly name: string; readonly zh: T; readonly en: T }
export const defineWords = <T extends object>(name: string, zh: T, en: NoInfer<T>): WordTable<T> => ({ name, zh, en });

/** 只写要换掉的句子。表里再分了组的，组里也只写要换的。 */
export type WordChange<T> = { [K in keyof T]?: T[K] extends (...args: never[]) => unknown ? T[K] : T[K] extends object ? Partial<T[K]> : T[K] };
export interface ChangedWords { readonly name: string; readonly change: object }
/** 换掉一张表里的几句，交给 WordsProvider 的 changes。 */
export const changeWords = <T extends object>(table: WordTable<T>, change: WordChange<T>): ChangedWords => ({ name: table.name, change });

function blend<T extends object>(base: T, change: object | undefined): T {
  if (!change) return base;
  const next = { ...base } as Record<string, unknown>;
  for (const [key, value] of Object.entries(change)) {
    const from = next[key];
    if (value !== undefined) next[key] = typeof value === "object" && value !== null && typeof from === "object" && from !== null ? { ...from, ...value } : value;
  }
  return next as T;
}

interface Language { locale: string; changes: Readonly<Record<string, object>> }
const LanguageContext = createContext<Language>({ locale: chinese.locale, changes: {} });

export interface WordsProviderProps {
  /** zh 开头用中文，其余用英文。日期、数字和相对时间也照它写。不给就沿用外层，最外层是中文。 */
  locale?: string | undefined;
  /** 换掉几句，写成 changeWords(formsWords, { clear: "清掉" })。 */
  changes?: readonly ChangedWords[] | undefined;
  children: ReactNode;
}

/** 整个库的语言。每一组的话都从这里来，不再各放一个。 */
export function WordsProvider({ locale, changes, children }: WordsProviderProps) {
  const outer = use(LanguageContext);
  const value = useMemo<Language>(() => {
    const merged: Record<string, object> = { ...outer.changes };
    for (const { name, change } of changes ?? []) merged[name] = blend(merged[name] ?? {}, change);
    return { locale: locale ?? outer.locale, changes: merged };
  }, [outer, locale, changes]);
  return <LanguageContext value={value}>{children}</LanguageContext>;
}

const speaksChinese = (locale: string) => locale.toLowerCase().startsWith("zh");

/** 这一组的话，语言和换掉的句子都算好了。表里有 locale 的，跟着外面给的语言走。 */
export function useTable<T extends object>(table: WordTable<T>): T {
  const { locale, changes } = use(LanguageContext), change = changes[table.name];
  return useMemo(() => {
    const words = blend(speaksChinese(locale) ? table.zh : table.en, change);
    return "locale" in words && words.locale !== locale ? { ...words, locale } : words;
  }, [table, locale, change]);
}

/** 几组共用的那几句。 */
export const commonWords = defineWords("common", chinese, english);

export const useWords = (): Words => useTable(commonWords);

/** 不在组件里时，按语言取共用的那几句。 */
export const wordsIn = (locale: string): Words => (speaksChinese(locale) ? chinese : english);

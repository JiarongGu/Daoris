import { createContext, use, useMemo, type ReactNode } from "react";
import type { LinkFault } from "./core/link.ts";
import type { AppLink, CompanionStatus, DesktopNotice, DropKind, MaterialKind, RegionMode, ReturnDelivery, SourceState } from "./types.ts";

/** 桌面伴随组件自己会说的话。默认中文；换语言时整套或逐组替换。 */
export const companionChinese = {
  locale: "zh-Hans-CN",
  failed: "没有办成，再试一次",
  close: "关闭",
  cancel: "取消",
  retry: "重试",
  remove: "移除",
  copy: "复制",
  more: "更多",
  letters: (count: number) => `${count} 字`,
  files: (count: number) => `${count} 个文件`,
  status: {
    idle: "随时可以开始", listening: "正在听", working: "正在做", "needs-you": "等你决定", paused: "已全部暂停", offline: "没有连上", trouble: "有事没做成",
  } satisfies Record<CompanionStatus, string>,
  window: {
    pin: "钉在最前", unpin: "不再钉住", expand: "在主窗口打开", hide: "收起", drag: "拖动这里移动小窗", about: (source: string) => `正在看 ${source}`,
    session: "放进哪个会话", fresh: "新会话", freshDetail: "不带之前的内容", recent: "最近的会话",
  },
  handle: { open: "打开小窗", move: "按住拖到屏幕边上，方向键也能移动", waiting: (count: number) => `${count} 件等你` },
  gather: {
    title: "取材", permission: "去允许", needsPermission: "需要系统许可", list: "取来的内容", refresh: "重新取", follow: "跟着来源更新", followed: "每次发送前重新读",
    stale: "来源已经变化", reading: "正在读取", failed: "没有读到", locate: "回到来源", more: (count: number) => `还有 ${count} 样`, less: "收起",
    kinds: { selection: "选中的内容", screenshot: "截图", window: "窗口", app: "应用", files: "文件", clipboard: "剪贴板", link: "网页" } satisfies Record<MaterialKind, string>,
    sources: { ready: "", changed: "内容已变化", readonly: "只能读取", gone: "已经关闭" } satisfies Record<SourceState, string>,
  },
  region: {
    stage: "选择要截取的范围", modes: { region: "框选", window: "窗口", screen: "整个屏幕" } satisfies Record<RegionMode, string>, mode: "截取方式",
    keys: "方向键移动，按住 Alt 改大小，按住 Shift 走得更快。回车使用，Esc 重选或退出。",
    tip: { region: "拖出一块，或者点一个窗口", window: "点一个窗口", screen: "点一块屏幕" } satisfies Record<RegionMode, string>,
    pickKeys: "左右方向键换一个，回车使用，Esc 退出。",
    use: "使用这块", again: "重选", size: (width: number, height: number) => `${width} × ${height}`, from: (name: string) => `在 ${name} 里`, whole: "整个桌面",
  },
  windows: {
    search: "找窗口或应用", list: "可以取的窗口", screens: "屏幕", windows: "窗口", active: "正在用", minimized: "已最小化", none: "没有打开的窗口", noneDetail: "打开要看的窗口，再刷新一次。",
    noMatch: (query: string) => `没有找到“${query}”`, clear: "清空搜索", refresh: "刷新", scope: "取多大范围", follow: "跟着窗口更新", followDetail: "关掉就只取现在这一次",
    use: "加入", useMany: (count: number) => `加入 ${count} 个`, chosen: (count: number) => (count ? `选了 ${count} 个` : "还没有选"), loading: "正在找打开的窗口", failed: "没能列出窗口",
    permission: "要先允许查看屏幕", grant: "去允许",
  },
  drop: {
    title: "拖到这里", hint: "应用窗口、文件、图片、文字和网页都可以", over: (what: string) => `松手就加入${what}`, refused: "这个放不进来",
    what: { app: "这个应用", window: "这个窗口", files: "这些文件", text: "这段文字", link: "这个网页" } satisfies Record<DropKind, string>, count: (count: number) => `${count} 个文件`,
    apps: "打开着的应用", appKeys: "拖到小窗，或者按下直接连上", linked: "已连上",
  },
  links: {
    list: "连着的应用", states: { connecting: "正在连接", live: "正在看", paused: "已暂停", failed: "没有连上", ended: "已断开" } satisfies Record<AppLink["state"], string>,
    pause: "暂停", resume: "继续", detach: "断开", write: "允许写回", writeDetail: "关掉时只能读，结果要自己粘贴", readAt: "读于",
    sharing: (count: number) => `正在看 ${count} 个应用`, stopAll: "全部断开", none: "没有连着的应用",
  },
  selection: { toolbar: "对选中内容做什么", ask: "问一句", askHint: "想怎么处理这段文字", send: "发送", more: "更多做法", dismiss: "收起", mute: (app: string) => `在 ${app} 里不再出现` },
  rewrite: {
    title: "改写选中的文字", original: "原文", result: "结果", versions: "几个版本", version: (at: number) => `第 ${at} 版`, another: "再来一版", stop: "停下", view: "怎么比较",
    views: { changes: "看改动", side: "并排", result: "只看结果" }, running: "正在写", stopped: "停在这里了", empty: "还没有结果",
    edit: "自己改", editDone: "改好了", editReset: "还原", edited: "你改过字", editing: "改动结果",
    acceptAll: "全部采纳", keepAll: "全部留原文", accepted: (used: number, total: number) => `采纳 ${used} / ${total} 处`, same: "和原文一样",
    hunk: (at: number, before: string, after: string, on: boolean) =>
      `第 ${at} 处，${before && after ? `把“${before}”改成“${after}”` : after ? `加上“${after}”` : `删掉“${before}”`}，${on ? "已采纳" : "留原文"}`,
    hunkKeys: "方向键在改动之间走，空格切换采纳或留原文。", options: "选项",
  },
  deliver: {
    group: "放回来源", to: (source: string) => `放回 ${source}`, ways: "其他放法", locate: "去看看", undo: "撤回", sending: "正在放回", sent: (name: string) => `已放回 ${name}`, undone: "已撤回，来源是原来的样子",
    failed: "没有放回去", conflict: "取走之后，原文又改过", conflictDetail: "直接替换会盖掉新改的内容。", current: "来源里现在是", force: "仍然替换", forceSure: "确认盖掉",
    gone: "来源已经关闭，可以复制结果", readonly: "来源只能读，可以复制结果", unavailable: "现在放不回去，可以复制结果", noSource: "来源",
    states: { ready: "", sending: "正在放回", sent: "已放回", undone: "已撤回", conflict: "原文改过", failed: "没有放回去", unavailable: "放不回去" } satisfies Record<ReturnDelivery["state"], string>,
  },
  link: {
    back: "回到会话", open: "打开", here: "在小窗里打开", main: "在主窗口打开", copy: "复制链接", copied: "已复制链接", unread: (count: number) => `${count} 条未读`,
    asking: "要打开这个会话吗", from: (name: string) => `链接自称来自 ${name}`, outside: "链接来自别的应用", checking: "正在找这个会话", opening: "正在打开",
    draft: "链接带来的文字", draftNote: "只会放进输入框，由你决定发不发。", withDraft: "带上这段文字",
    missing: "这里没有这个会话", missingDetail: "它可能被删除，或者在另一台设备上。", elsewhere: "这个会话在别的地方", newInstead: "用这段文字新开一个", find: "找别的会话",
    faults: {
      empty: "链接是空的", malformed: "这个地址看不懂", scheme: "这不是能在这里打开的链接", target: "链接没有写明是哪个会话", long: "链接太长，没有读取",
    } satisfies Record<LinkFault, string>,
  },
  notice: {
    list: "桌面通知", more: (count: number) => `还有 ${count} 条`, fold: "叠起来", dismiss: "知道了", dismissAll: "全部收起", snooze: "稍后提醒", open: "打开", reply: "回复", send: "发送",
    replyTo: (title: string) => `回复“${title}”`, placeholder: "回一句", sent: "已回复", rest: (count: number) => `另有 ${count} 叠`, all: "查看全部", arrived: (title: string) => `新通知：${title}`,
    keys: "上下键换一条，R 回复，Delete 收起。",
    kinds: { "needs-you": "等你决定", failed: "没做成", done: "做完了", limit: "额度", handoff: "交接", schedule: "定时工作", note: "消息" } satisfies Record<DesktopNotice["kind"], string>,
  },
  tray: {
    panel: "托盘", waiting: "等你处理", going: "正在做", past: "最近做完", none: "现在没有在做的事", noneDetail: "按下快捷键或打开小窗就能开始。",
    pause: "全部暂停", resume: "继续", shortcuts: "快捷键", shortcutTaken: "被别的应用占用", shortcutOff: "没有启用", summary: (waiting: number, going: number) =>
      [waiting ? `${waiting} 件等你` : "", going ? `${going} 件在做` : ""].filter(Boolean).join("，"),
    icon: (status: string, count: number) => (count ? `${status}，${count} 件等你` : status),
  },
};

export type CompanionWords = typeof companionChinese;

export const companionEnglish: CompanionWords = {
  locale: "en",
  failed: "That did not work. Try again.",
  close: "Close",
  cancel: "Cancel",
  retry: "Try again",
  remove: "Remove",
  copy: "Copy",
  more: "More",
  letters: (count) => `${count} characters`,
  files: (count) => (count === 1 ? "1 file" : `${count} files`),
  status: { idle: "Ready", listening: "Listening", working: "Working", "needs-you": "Needs you", paused: "All paused", offline: "Not connected", trouble: "Something failed" },
  window: {
    pin: "Keep on top", unpin: "Stop keeping on top", expand: "Open in main window", hide: "Hide", drag: "Drag here to move", about: (source) => `Looking at ${source}`,
    session: "Which conversation", fresh: "New conversation", freshDetail: "Starts without earlier context", recent: "Recent",
  },
  handle: { open: "Open companion", move: "Drag to a screen edge, or use the arrow keys", waiting: (count) => `${count} waiting for you` },
  gather: {
    title: "Add from desktop", permission: "Allow", needsPermission: "Needs system permission", list: "Added from desktop", refresh: "Read again", follow: "Follow the source", followed: "Read again before each send",
    stale: "The source has changed", reading: "Reading", failed: "Could not read", locate: "Go to source", more: (count) => `${count} more`, less: "Show less",
    kinds: { selection: "Selection", screenshot: "Screenshot", window: "Window", app: "App", files: "Files", clipboard: "Clipboard", link: "Page" },
    sources: { ready: "", changed: "Changed", readonly: "Read only", gone: "Closed" },
  },
  region: {
    stage: "Choose what to capture", modes: { region: "Area", window: "Window", screen: "Whole screen" }, mode: "Capture mode",
    keys: "Arrow keys move, Alt resizes, Shift goes faster. Enter uses it, Esc clears or leaves.",
    tip: { region: "Drag an area, or click a window", window: "Click a window", screen: "Click a screen" },
    pickKeys: "Left and right change the choice, Enter uses it, Esc leaves.",
    use: "Use this", again: "Start over", size: (width, height) => `${width} × ${height}`, from: (name) => `in ${name}`, whole: "Whole desktop",
  },
  windows: {
    search: "Find a window or app", list: "Windows you can add", screens: "Screens", windows: "Windows", active: "In use", minimized: "Minimized", none: "No open windows", noneDetail: "Open the window you want, then refresh.",
    noMatch: (query) => `Nothing matches “${query}”`, clear: "Clear search", refresh: "Refresh", scope: "How much of it", follow: "Follow the window", followDetail: "Off takes it once, as it is now",
    use: "Add", useMany: (count) => `Add ${count}`, chosen: (count) => (count ? `${count} selected` : "None selected"), loading: "Looking for open windows", failed: "Could not list windows",
    permission: "Allow screen viewing first", grant: "Allow",
  },
  drop: {
    title: "Drop it here", hint: "App windows, files, pictures, text and pages", over: (what) => `Release to add ${what}`, refused: "This cannot be added",
    what: { app: "this app", window: "this window", files: "these files", text: "this text", link: "this page" }, count: (count) => (count === 1 ? "1 file" : `${count} files`),
    apps: "Open apps", appKeys: "Drag to the companion, or press to connect", linked: "Connected",
  },
  links: {
    list: "Connected apps", states: { connecting: "Connecting", live: "Looking", paused: "Paused", failed: "Not connected", ended: "Disconnected" },
    pause: "Pause", resume: "Resume", detach: "Disconnect", write: "Allow writing back", writeDetail: "Off means reading only; paste results yourself", readAt: "Read",
    sharing: (count) => (count === 1 ? "Looking at 1 app" : `Looking at ${count} apps`), stopAll: "Disconnect all", none: "No connected apps",
  },
  selection: { toolbar: "Act on the selection", ask: "Ask", askHint: "What should happen to this text", send: "Send", more: "More actions", dismiss: "Hide", mute: (app) => `Do not show in ${app}` },
  rewrite: {
    title: "Rewrite the selection", original: "Original", result: "Result", versions: "Versions", version: (at) => `Version ${at}`, another: "Another version", stop: "Stop", view: "Compare as",
    views: { changes: "Changes", side: "Side by side", result: "Result only" }, running: "Writing", stopped: "Stopped here", empty: "No result yet",
    edit: "Edit", editDone: "Done", editReset: "Reset", edited: "Edited by you", editing: "Edit the result",
    acceptAll: "Accept all", keepAll: "Keep all original", accepted: (used, total) => `${used} of ${total} accepted`, same: "Same as the original",
    hunk: (at, before, after, on) => `Change ${at}, ${before && after ? `“${before}” to “${after}”` : after ? `add “${after}”` : `remove “${before}”`}, ${on ? "accepted" : "original kept"}`,
    hunkKeys: "Arrow keys move between changes, Space switches between new and original.", options: "Options",
  },
  deliver: {
    group: "Send back", to: (source) => `Back to ${source}`, ways: "Other ways", locate: "Show me", undo: "Undo", sending: "Sending back", sent: (name) => `Placed in ${name}`, undone: "Undone. The source is as it was",
    failed: "Not placed", conflict: "The original changed after it was read", conflictDetail: "Replacing it would overwrite the newer text.", current: "The source now says", force: "Replace anyway", forceSure: "Confirm overwrite",
    gone: "The source is closed. You can copy the result", readonly: "The source is read only. You can copy the result", unavailable: "It cannot go back now. You can copy the result", noSource: "the source",
    states: { ready: "", sending: "Sending back", sent: "Placed", undone: "Undone", conflict: "Original changed", failed: "Not placed", unavailable: "Unavailable" },
  },
  link: {
    back: "Back to conversation", open: "Open", here: "Open here", main: "Open in main window", copy: "Copy link", copied: "Link copied", unread: (count) => `${count} unread`,
    asking: "Open this conversation?", from: (name) => `The link says it is from ${name}`, outside: "The link came from another app", checking: "Looking for this conversation", opening: "Opening",
    draft: "Text in the link", draftNote: "It only goes into the input box. You decide whether to send it.", withDraft: "Bring this text",
    missing: "This conversation is not here", missingDetail: "It may be deleted, or on another device.", elsewhere: "This conversation is somewhere else", newInstead: "Start a new one with this text", find: "Find another",
    faults: { empty: "The link is empty", malformed: "This address cannot be read", scheme: "This link does not open here", target: "The link does not name a conversation", long: "The link is too long to read" },
  },
  notice: {
    list: "Desktop notifications", more: (count) => `${count} more`, fold: "Stack", dismiss: "Dismiss", dismissAll: "Dismiss all", snooze: "Remind me later", open: "Open", reply: "Reply", send: "Send",
    replyTo: (title) => `Reply to “${title}”`, placeholder: "Write a reply", sent: "Replied", rest: (count) => `${count} more stacks`, all: "See all", arrived: (title) => `New: ${title}`,
    keys: "Up and down change the notification, R replies, Delete dismisses.",
    kinds: { "needs-you": "Yours to decide", failed: "Failed", done: "Done", limit: "Limit", handoff: "Handoff", schedule: "Schedule", note: "Note" },
  },
  tray: {
    panel: "Tray", waiting: "Needs you", going: "In progress", past: "Recently done", none: "Nothing is running", noneDetail: "Use the shortcut or open the companion to begin.",
    pause: "Pause all", resume: "Resume", shortcuts: "Shortcuts", shortcutTaken: "Used by another app", shortcutOff: "Off",
    summary: (waiting, going) => [waiting ? `${waiting} waiting for you` : "", going ? `${going} in progress` : ""].filter(Boolean).join(", "),
    icon: (status, count) => (count ? `${status}, ${count} waiting for you` : status),
  },
};

const WordsContext = createContext<CompanionWords>(companionChinese);

export interface CompanionWordsProviderProps {
  /** 在外层的词表上按组覆盖。 */
  words: { [Group in keyof CompanionWords]?: CompanionWords[Group] extends object ? Partial<CompanionWords[Group]> : CompanionWords[Group] };
  children: ReactNode;
}

export function CompanionWordsProvider({ words, children }: CompanionWordsProviderProps) {
  const outer = use(WordsContext);
  const merged = useMemo(() => {
    const next: Record<string, unknown> = { ...outer };
    for (const [group, value] of Object.entries(words)) {
      const base = outer[group as keyof CompanionWords];
      next[group] = typeof base === "object" && typeof value === "object" ? { ...base, ...value } : value;
    }
    return next as CompanionWords;
  }, [outer, words]);
  return <WordsContext value={merged}>{children}</WordsContext>;
}

export const useCompanionWords = (): CompanionWords => use(WordsContext);

/** 这个目录里的部件说的每一句话。先写中文，英文一一对应；应用可以逐句替换。 */
import { createContext, use, useMemo } from "react";
import { useWords as useSharedWords } from "../foundation/words.tsx";
import type { OutputExtent, OutputKind, OutputSection, OutputState } from "./types.ts";

type Unit = OutputExtent["unit"];

const n = (value: number) => value.toLocaleString("en-US");
const units: Record<Unit, string> = { line: "行", row: "行", page: "页", item: "项", byte: "字节" };
const count = (value: number, unit: Unit) => `${n(value)} ${units[unit]}`;
const names: Record<Unit, string> = { line: "line", row: "row", page: "page", item: "item", byte: "byte" };
const counted = (value: number, unit: Unit) => `${n(value)} ${names[unit]}${value === 1 ? "" : "s"}`;
const many = (value: number, one: string, more = `${one}s`) => `${n(value)} ${value === 1 ? one : more}`;

export const outputsChinese = {
  /* 总称 */
  outputs: "产出", outputsCount: (total: number, unseen: number) => [total ? `产出，交付 ${total} 项` : "产出", unseen && `${unseen} 项没看过`].filter(Boolean).join("，"),
  kinds: {
    command: "命令", task: "后台任务", tool: "工具", change: "改动", document: "文档", report: "报告", sheet: "表格", slides: "演示文稿", image: "图片", page: "网页", artifact: "产物", file: "文件",
  } as Record<OutputKind, string>,
  states: { queued: "排队中", running: "进行中", waiting: "等你决定", done: "完成", failed: "没成", stopped: "已停下", gone: "取不到了" } as Record<OutputState, string>,
  version: (at: number) => `第 ${at} 版`, exit: (code: number) => `退出码 ${code}`, files: (total: number) => `${total} 个文件`,
  unseen: "还没看过", failed: "没有完成，请再试一次",

  /* 清单 */
  sections: { background: "后台", delivery: "交付", process: "过程" } as Record<OutputSection, string>, moreRows: (total: number) => `展开另外 ${total} 项`, someRows: (next: number, rest: number) => `再展开 ${next} 项，还有 ${rest} 项没列出`, outermost: "最外层", fewer: "收起",
  search: "找产出", searchHint: "名字、命令、路径，或当时说的话", found: (total: number) => `找到 ${total} 项`, notFound: (query: string) => `没有找到“${query}”`,
  notFoundHint: "换个词试试。命令、文件路径和你说过的话都能找。", clearSearch: "清空",
  unknownTurn: "没有对应的消息", onlyTurn: (ask: string) => `只看「${ask}」的产出`, anyTurn: "看全部回复", shelfFind: "按名字找", shelfFindSaid: "名字、来源，或里面的话",
  steps: (total: number) => `过程 ${total} 项`, trouble: (total: number) => `${total} 项没成`,
  earlier: (total: number) => `先前 ${total} 份`, outdated: "后来又改过", none: "这个会话还没有产出", noneHint: "交出来的文件、改动和做过的事会排在这里。",

  /* 看一项 */
  back: "回到清单", previous: "上一项", next: "下一项", choose: "从左边选一项来看", position: (at: number, total: number) => `${at} / ${total}`,
  reveal: "回到对话里的位置", revealed: (ask: string) => `来自「${ask}」`, notLoaded: "那条消息还没载入，往上翻一翻再试", save: "取回", quote: "带回对话", more: "更多操作",
  copyPlace: "复制位置", copyCommand: "复制命令", openPlace: "打开所在位置", stop: "停下", retry: "再试一次", redo: "重新做一份", open: "在旁边看", openAddress: "打开地址", versions: "换一版看",
  follow: "跟着最新的看", following: "正跟着最新的一项。你一动手就会停在当前这一项", ahead: (total: number) => `后面又有 ${total} 项`, elsewhere: "另一项正在进行",

  /* 内容的处境 */
  loading: "正在取内容", loadFailed: "内容没有取到", queuedTitle: "还没轮到它", queuedHint: "前面的做完就开始。", waitingOutput: "已经开始，还没有输出", waitingHint: "有内容就会出现在这里，不用守着。",
  waitsTitle: "停下来等你决定", noOutput: "做完了，没有输出", noOutputHint: "这类命令没有消息就是好消息。", goneTitle: "这一份已经取不到了", goneHint: "可能被清理或移走了。记录还在，可以重新做一份。",
  failedTitle: "这一步没有做成", stoppedTitle: "中途停下了，没有留下内容", stoppedNote: "停下之前的内容都在上面", noContent: "没有可以显示的内容", noContentHint: "可以取回到本机打开。", broken: "这份内容没能显示出来",

  /* 截短 */
  shownHead: (shown: number, unit: Unit) => `前 ${count(shown, unit)}`, shownTail: (shown: number, unit: Unit) => `末尾 ${count(shown, unit)}`,
  ofTotal: (total: number, unit: Unit) => `共 ${count(total, unit)}`, unknownTotal: "总数还不知道", all: (total: number, unit: Unit) => `全部 ${count(total, unit)}`, growing: (shown: number, unit: Unit) => `已有 ${count(shown, unit)}，还在增加`,
  whole: "载入全部", wholeBusy: "正在载入", wholeAt: "完整结果", dropped: "前面的没有保留", droppedTail: "后面的没有保留", wholeAfter: "结束后可以载入全部",

  /* 改动 */
  review: "审阅", reviewFile: (path: string) => `审阅 ${path}`, changes: (added: number, removed: number) => `增加 ${n(added)} 行，删除 ${n(removed)} 行`, moreFiles: (total: number) => `另外 ${total} 个文件`,

  /* 摆放 */
  panel: "产出面板", arrange: "面板选项", scrim: "回到对话", float: "浮在对话上", dock: "放到旁边", tuck: "收成一小条", restore: "展开", close: "关闭产出", resize: "调整产出面板的宽度", move: "移动浮窗，方向键也可以",

  /* 对话里 */
  replyOutputs: "这次回复交出的东西", allOfReply: "查看这轮执行过程", allBeside: (total: number) => `在旁边看全部 ${total} 项`, tasks: "后台任务", moreTasks: (total: number) => `另外 ${total} 项在后台`,
  made: (title: string) => `做好了：${title}`, broke: (title: string) => `没有做成：${title}`,
};

export type OutputsWords = typeof outputsChinese;

export const outputsEnglish: OutputsWords = {
  outputs: "Outputs", outputsCount: (total, unseen) => ["Outputs", total && many(total, "result"), unseen && `${unseen} not seen yet`].filter(Boolean).join(", "),
  kinds: {
    command: "Command", task: "Background task", tool: "Tool", change: "Changes", document: "Document", report: "Report", sheet: "Sheet", slides: "Slides", image: "Image", page: "Page", artifact: "Artifact", file: "File",
  },
  states: { queued: "Queued", running: "Running", waiting: "Needs you", done: "Done", failed: "Failed", stopped: "Stopped", gone: "Unavailable" },
  version: (at) => `Version ${at}`, exit: (code) => `Exit code ${code}`, files: (total) => many(total, "file"),
  unseen: "Not seen yet", failed: "That did not work. Please try again",

  sections: { background: "Background", delivery: "Results", process: "Steps" }, moreRows: (total) => `Show ${total} more`, someRows: (next, rest) => `Show ${next} of ${rest} more`, outermost: "Top folder", fewer: "Show fewer",
  search: "Find an output", searchHint: "Name, command, path, or what you asked", found: (total) => `${total} found`, notFound: (query) => `Nothing matches “${query}”`,
  notFoundHint: "Try another word. Commands, file paths and your own messages are searched too.", clearSearch: "Clear",
  unknownTurn: "No matching message", onlyTurn: (ask) => `Only outputs of “${ask}”`, anyTurn: "Show every reply", shelfFind: "Find by name", shelfFindSaid: "Name, where it is from, or its words",
  steps: (total) => many(total, "step"), trouble: (total) => `${total} failed`,
  earlier: (total) => `${total} earlier`, outdated: "Changed later", none: "No outputs in this conversation yet", noneHint: "Finished files, changes and the steps taken will be listed here.",

  back: "Back to the list", previous: "Previous", next: "Next", choose: "Choose something on the left", position: (at, total) => `${at} / ${total}`,
  reveal: "Show in the conversation", revealed: (ask) => `From “${ask}”`, notLoaded: "That message is not loaded yet. Scroll up and try again", save: "Save a copy", quote: "Bring into the conversation", more: "More actions",
  copyPlace: "Copy location", copyCommand: "Copy command", openPlace: "Open location", stop: "Stop", retry: "Try again", redo: "Make it again", open: "Open beside", openAddress: "Open address", versions: "Other versions",
  follow: "Follow the newest", following: "Following the newest output. It stays put as soon as you interact", ahead: (total) => `${total} more since`, elsewhere: "Another one is running",

  loading: "Getting the content", loadFailed: "The content could not be loaded", queuedTitle: "Not started yet", queuedHint: "It starts when the ones before it are done.", waitingOutput: "Started, no output yet", waitingHint: "Output will appear here. No need to wait around.",
  waitsTitle: "Stopped for your decision", noOutput: "Done, with no output", noOutputHint: "For commands like this, silence is good news.", goneTitle: "This is no longer available", goneHint: "It may have been cleaned up or moved. The record is still here, and it can be made again.",
  failedTitle: "This step failed", stoppedTitle: "Stopped before it left any content", stoppedNote: "Everything up to that point is above", noContent: "Nothing to show here", noContentHint: "Save a copy to open it on this computer.", broken: "This content could not be drawn",

  shownHead: (shown, unit) => `First ${counted(shown, unit)}`, shownTail: (shown, unit) => `Last ${counted(shown, unit)}`,
  ofTotal: (total) => `of ${n(total)}`, unknownTotal: "total not known yet", all: (total, unit) => `All ${counted(total, unit)}`, growing: (shown, unit) => `${counted(shown, unit)} so far`,
  whole: "Load everything", wholeBusy: "Loading", wholeAt: "Full result", dropped: "Earlier output was not kept", droppedTail: "The rest was not kept", wholeAfter: "Everything can be loaded once it ends",

  review: "Review", reviewFile: (path) => `Review ${path}`, changes: (added, removed) => `${n(added)} added, ${n(removed)} removed`, moreFiles: (total) => many(total, "more file"),

  panel: "Outputs panel", arrange: "Panel options", scrim: "Back to the conversation", float: "Float over the conversation", dock: "Move beside", tuck: "Fold to a strip", restore: "Unfold", close: "Close outputs", resize: "Resize the outputs panel", move: "Move the floating panel. Arrow keys work too",

  replyOutputs: "What this reply handed over", allOfReply: "Show steps for this reply", allBeside: (total) => `See all ${total} beside`, tasks: "Background tasks", moreTasks: (total) => `${total} more in the background`,
  made: (title) => `Ready: ${title}`, broke: (title) => `Failed: ${title}`,
};

export const WordChanges = createContext<Partial<OutputsWords> | null>(null);

export function useWords(): OutputsWords {
  const { locale } = useSharedWords();
  const changes = use(WordChanges);
  const base = locale.toLowerCase().startsWith("zh") ? outputsChinese : outputsEnglish;
  return useMemo(() => changes ? { ...base, ...changes } : base, [base, changes]);
}

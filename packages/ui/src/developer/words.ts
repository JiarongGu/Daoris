/** 这个目录里的部件说的每一句话。先写中文，英文一一对应；应用可以逐句替换。 */
import { createContext, createElement, use, useMemo, type ReactNode } from "react";
import { useWords as useSharedWords } from "../foundation/words.tsx";
import type { ChangeStatus } from "./core/diff.ts";
import type { Severity } from "./core/paths.ts";
import type { ReviewVerdict } from "./core/review.ts";
import type { CommandState } from "./terminal/CommandCard.tsx";
import type { TerminalState } from "./terminal/TerminalView.tsx";

const number = (value: number) => value.toLocaleString("en-US");

export const developerChinese = {
  /* 共用 */
  failed: "没有完成，请再试一次",
  close: "关闭", cancel: "取消", save: "保存", edit: "编辑", remove: "删除", retry: "重试", more: "更多", collapse: "收起", loading: "正在载入",
  loadMore: "继续载入", copyText: "复制文字", copyPath: "复制路径", copySelected: "复制所选", copyAll: "复制全部", clearFilter: "清除筛选", nothingLeft: "没有符合的内容",
  viewOptions: "显示方式", shortcuts: "快捷键", openFile: "打开文件", send: "发送",

  /* 查找与定位 */
  find: "查找", closeFind: "关闭查找", matchCase: "区分大小写", wholeWord: "整词匹配", wholeWordMark: "词", regex: "正则表达式", badPattern: "表达式有误", noMatches: "没有结果",
  previousMatch: "上一处", nextMatch: "下一处", matchOf: (at: number, count: number, capped: boolean) => `${at} / ${number(count)}${capped ? "+" : ""}`,
  gotoLine: "转到行", gotoRange: (count: number) => `行号，1 到 ${number(count)}`,

  /* 代码 */
  code: "代码", plainText: "纯文本", codeOf: (name: string) => `${name} 的代码`, codeFailed: "这份代码没能载入", emptyFile: "这个文件是空的", wrap: "自动换行",
  lineCount: (count: number, more = false) => `${number(count)}${more ? "+" : ""} 行`, lineRange: (start: number, end: number) => start === end ? `第 ${start} 行` : `第 ${start}–${end} 行`,
  selectedLines: (start: number, end: number) => start === end ? `已选第 ${start} 行` : `已选第 ${start}–${end} 行，共 ${number(end - start + 1)} 行`,
  partial: (shown: number, total?: number) => total === undefined ? `已载入前 ${number(shown)} 行，后面还有` : `已载入前 ${number(shown)} 行，共 ${number(total)} 行`,
  moreCharacters: (count: number) => `还有 ${number(count)} 个字符`,
  pickedActions: "所选的行", pickedCount: (count: number) => `已选 ${number(count)} 行`, clearPicked: "取消选择",
  pickedMissed: (count?: number) => count === undefined ? "中间没显示的行没有带上" : `中间 ${number(count)} 行没有载入，没有带上`,
  lineActions: "这一行的操作", actionsOfLine: (line: number) => `第 ${line} 行的操作`, copyLine: "复制这一行", copyLines: (count: number) => `复制这 ${number(count)} 行`, copyPlace: "复制位置",
  fold: "折叠", unfold: "展开", foldAll: "全部折叠", unfoldAll: "全部展开", foldLine: (line: number) => `折叠第 ${line} 行起的一段`, unfoldLine: (line: number) => `展开第 ${line} 行起的一段`,
  hiddenLines: (count: number) => `隐藏了 ${number(count)} 行`, andMore: (count: number) => `另有 ${count} 条`,
  writing: "正在写", openBeside: "在旁边打开", showRest: (count: number) => `展开其余 ${number(count)} 行`, versions: "几种写法",

  /* 问题与调用栈 */
  problems: "问题", showOnly: "显示哪些", severity: { error: "错误", warning: "警告", info: "提示" } as Record<Severity, string>, filterProblems: "筛选问题", checking: "正在检查", noProblems: "没有发现问题",
  at: (line: number, column?: number) => column === undefined ? `${line} 行` : `${line}:${column}`,
  stack: "调用栈", rawText: "看原文", outsideFrames: (count: number) => `依赖与运行时 ${count} 层`,

  /* 变更 */
  changesOf: (path: string) => `${path} 的变更`, changedFiles: "变更的文件", noChanges: "没有变更", diffFailed: "这份变更没能载入", diffMode: "对比方式", unified: "合在一起", split: "左右对照",
  stat: (added: number, deleted: number) => `新增 ${number(added)} 行，删除 ${number(deleted)} 行`,
  changeStatus: { added: "新增", deleted: "删除", modified: "修改", renamed: "改名", copied: "复制", mode: "权限变更" } as Record<ChangeStatus, string>, latinMarks: false,
  addedLine: "新增：", deletedLine: "删除：", noNewline: "文件末尾没有换行",
  showNext: (count: number) => `往下展开 ${count} 行`, showPrevious: (count: number) => `往上展开 ${count} 行`, showAllHidden: (count: number) => `展开这 ${number(count)} 行`, loadContext: (count: number) => `载入这 ${number(count)} 行`,
  hunkActions: "这一块的操作", copyHunk: "复制这一块", copyPatch: "复制为补丁", accept: "采用", reject: "退回", accepted: "已采用", rejected: "已退回", decisionCleared: "已撤回取舍",
  binaryFile: "二进制文件，不能逐行对比", onlyMoved: "只改了位置，内容没有变", onlyMode: (from: string, to: string) => `只改了权限：${from} → ${to}`, noTextChange: "没有文字上的变更",
  heavyChange: (count: number) => `改动较大，共 ${number(count)} 行`, showAnyway: "仍然显示", collapseFile: "收起这份文件", expandFile: "展开这份文件", fileActions: (name: string) => `${name} 的操作`, viewed: "已看过",
  filterFiles: "筛选文件", listLayout: "清单排法", asTree: "目录树", asList: "平铺", onlyUnviewed: "只看没看过的",

  /* 审阅 */
  review: "变更审阅", reviewFailed: "这批变更没能载入", fileCount: (count: number) => `${number(count)} 个文件`, viewedOf: (seen: number, count: number) => `已看 ${seen} / ${count}`,
  previousFile: "上一份", nextFile: "下一份", firstFile: "已经是第一份", lastFile: "已经是最后一份", previousChange: "上一处改动", nextChange: "下一处改动", firstChange: "前面没有改动了", lastChange: "后面没有改动了", backToFirst: "回到第一处改动", backToLast: "回到最后一处改动",
  previousComment: "上一条评论", nextComment: "下一条评论", openComments: (count: number) => `${count} 条未解决`, commentAt: (at: number, count: number) => `评论 ${at} / ${count}`, commentCount: (count: number) => `${count} 条评论`,
  findInChanges: "在变更里查找", oneAtATime: "一次看一份", expandAll: "全部展开", collapseAll: "全部收起", markViewed: "标为看过", toggleMode: "切换对比方式", resizeList: "调整清单宽度",
  comment: "评论", commentLine: "评论这一行", commentLines: (count: number) => `评论这 ${count} 行`, commentOn: (line: number) => `评论第 ${line} 行`, commentNow: "立即评论", addToReview: "加入审阅",
  commentPlace: (old: boolean, start: number, end: number) => `${old ? "改动前" : ""}第 ${start === end ? start : `${start}–${end}`} 行`, commentPlaceholder: "写下你的看法", composerView: "编辑或预览", write: "编辑", preview: "预览",
  insertSuggestion: "插入修改建议", suggestion: "建议改成", applySuggestion: "采用建议", suggestDelete: "删去这几行", notSent: "没有发出去", discardQuestion: "放弃已写的内容？", discard: "放弃", keepWriting: "继续写",
  reply: "回复", replyTo: "写回复…", resolve: "标为已解决", reopen: "重新打开", resolvedBy: (name?: string) => name ? `${name} 标为已解决` : "已解决", draftComment: "待提交", outdated: "代码已变", outdatedHint: "这条评论说的代码后来又改过",
  threadBy: (name: string) => `${name} 发起的讨论`, commentActions: (name: string) => `${name} 的评论，更多操作`, sending: "正在发送", edited: "改过", resend: "重新发送", strayComments: "说的代码已经不在这里",
  submitReview: "提交审阅", submitWith: (count: number) => `提交审阅（${count}）`, verdict: "结论", summary: "总评", summaryPlaceholder: "总的看法，可以不写",
  verdicts: { approve: "通过", "request-changes": "需要修改", comment: "只留评论" } as Record<ReviewVerdict, string>,
  verdictHints: { approve: "可以合入", "request-changes": "改好后再看一次", comment: "不下结论" } as Record<ReviewVerdict, string>,
  draftsGoToo: (count: number) => `${count} 条待提交的评论会一起发出`, unviewedLeft: (count: number) => `还有 ${count} 个文件没有看过`, openLeft: (count: number) => `还有 ${count} 条评论没有解决`, sayWhy: "说一句要改什么",

  /* 冲突 */
  conflicts: "冲突", result: "结果", conflictView: "看冲突或结果", conflictsOf: (path: string) => `${path} 的合并冲突`, noConflicts: "没有冲突", conflictsLeft: (left: number, count: number) => `还剩 ${left} 处，共 ${count} 处`, allChosen: "都选好了",
  conflictAt: (at: number, count: number) => `冲突 ${at} / ${count}`, lineAt: (line: number) => `第 ${line} 行`, ours: "当前", theirs: "传入", base: "共同的原稿", keepOurs: "留当前", keepTheirs: "留传入", keepBoth: "两边都留", bothReversed: "都留，传入在前",
  writeOwn: "自己写", ownVersion: "自己写的", willKeep: "将保留", takeBack: "撤回", showBase: "看原稿", useThis: "用这份", sideRemoved: "这一边删去了", nothingKept: "这里什么都不留", allOurs: "全部留当前", allTheirs: "全部留传入", startOver: "重新选", finish: "完成",

  /* 终端 */
  terminal: "终端", output: "输出", findInOutput: "在输出里查找", findSame: "查找相同内容", onlyMatches: "只看匹配的行", showInContext: "在全文里看", timestamps: "显示时间", onlyProblems: "只看错误与警告", onlyErrorStream: "只看标准错误", showEverything: "显示全部",
  exportOutput: "导出", clearOutput: "清空", stop: "停止", standardError: "标准错误：", unnamedGroup: "未命名的一段", noOutput: "没有输出", waitingOutput: "等待输出", loadEarlier: (count?: number) => count === undefined ? "载入更早的输出" : `载入更早的 ${number(count)} 行`,
  droppedLines: (count?: number) => count === undefined ? "更早的输出已不再保留" : `更早的 ${number(count)} 行已不再保留`, lostHere: "此处有一段输出未保留", expandOutput: "展开", pickedLines: (count: number) => `已选 ${number(count)} 行`, newLines: (count: number) => `${number(count)} 行新输出`, toEnd: "回到底部",
  previousProblem: "上一处错误", nextProblem: "下一处错误", problemCount: (count: number) => `${number(count)} 处错误`, problemAt: (at: number, count: number) => `错误 ${at} / ${count}`,
  terminalStates: { idle: "空闲", running: "正在运行", done: "已完成", failed: "失败", stopped: "已停止" } as Record<TerminalState, string>,
  command: "命令", commandOf: (command: string) => `命令 ${command}`, outputOf: (command: string) => `${command} 的输出`, copyCommand: "复制命令", fullOutput: "看完整输出", rerun: "再跑一次", exitCode: (code: number) => `退出码 ${code}`,
  commandStates: { queued: "排队中", running: "正在运行", done: "已完成", failed: "失败", stopped: "已停止", timeout: "超时", refused: "未获准" } as Record<CommandState, string>,
  commandCount: (count: number) => `${number(count)} 条命令`, runningNow: "有命令在跑", noCommands: "还没有跑过命令", noCommandsHint: "在下面输入，回车运行", commandPlaceholder: "输入命令", runCommand: "运行", completion: (text: string) => `按右键补全为 ${text}`,
};

export type DeveloperWords = typeof developerChinese;

const some = (count: number, one: string, many = `${one}s`) => `${number(count)} ${count === 1 ? one : many}`;

export const developerEnglish: DeveloperWords = {
  failed: "That did not work. Try again",
  close: "Close", cancel: "Cancel", save: "Save", edit: "Edit", remove: "Delete", retry: "Try again", more: "More", collapse: "Collapse", loading: "Loading",
  loadMore: "Load more", copyText: "Copy text", copyPath: "Copy path", copySelected: "Copy selection", copyAll: "Copy all", clearFilter: "Clear filter", nothingLeft: "Nothing matches",
  viewOptions: "View options", shortcuts: "Keyboard shortcuts", openFile: "Open file", send: "Send",

  find: "Find", closeFind: "Close find", matchCase: "Match case", wholeWord: "Whole word", wholeWordMark: "ab", regex: "Regular expression", badPattern: "Invalid expression", noMatches: "No results",
  previousMatch: "Previous match", nextMatch: "Next match", matchOf: (at, count, capped) => `${at} of ${number(count)}${capped ? "+" : ""}`,
  gotoLine: "Go to line", gotoRange: (count) => `Line, 1 to ${number(count)}`,

  code: "Code", plainText: "Plain text", codeOf: (name) => `Code in ${name}`, codeFailed: "This code did not load", emptyFile: "This file is empty", wrap: "Wrap lines",
  lineCount: (count, more) => more ? `${number(count)}+ lines` : some(count, "line"), lineRange: (start, end) => start === end ? `Line ${start}` : `Lines ${start}–${end}`,
  selectedLines: (start, end) => start === end ? `Line ${start} selected` : `Lines ${start}–${end} selected, ${number(end - start + 1)} in all`,
  partial: (shown, total) => total === undefined ? `First ${some(shown, "line")} loaded, with more to come` : `First ${number(shown)} of ${number(total)} lines loaded`,
  pickedActions: "Selected lines", pickedCount: (count) => `${some(count, "line")} selected`, clearPicked: "Clear selection",
  pickedMissed: (count) => count === undefined ? "Lines not shown between are not included" : `${some(count, "line")} between ${count === 1 ? "is" : "are"} not loaded and not included`,
  moreCharacters: (count) => `${number(count)} more characters`,
  lineActions: "Line actions", actionsOfLine: (line) => `Actions for line ${line}`, copyLine: "Copy line", copyLines: (count) => `Copy ${number(count)} lines`, copyPlace: "Copy location",
  fold: "Fold", unfold: "Unfold", foldAll: "Fold all", unfoldAll: "Unfold all", foldLine: (line) => `Fold from line ${line}`, unfoldLine: (line) => `Unfold from line ${line}`,
  hiddenLines: (count) => `${some(count, "line")} hidden`, andMore: (count) => `${count} more`,
  writing: "Writing", openBeside: "Open beside", showRest: (count) => `Show ${some(count, "more line", "more lines")}`, versions: "Versions",

  problems: "Problems", showOnly: "Show", severity: { error: "Errors", warning: "Warnings", info: "Notes" }, filterProblems: "Filter problems", checking: "Checking", noProblems: "No problems found",
  at: (line, column) => column === undefined ? `line ${line}` : `${line}:${column}`,
  stack: "Stack trace", rawText: "Show as text", outsideFrames: (count) => `${some(count, "frame")} in dependencies and runtime`,

  changesOf: (path) => `Changes in ${path}`, changedFiles: "Changed files", noChanges: "No changes", diffFailed: "These changes did not load", diffMode: "Comparison", unified: "Unified", split: "Side by side",
  stat: (added, deleted) => `${some(added, "line")} added, ${number(deleted)} deleted`,
  changeStatus: { added: "Added", deleted: "Deleted", modified: "Modified", renamed: "Renamed", copied: "Copied", mode: "Mode changed" }, latinMarks: true,
  addedLine: "Added: ", deletedLine: "Deleted: ", noNewline: "No newline at end of file",
  showNext: (count) => `Show ${count} lines below`, showPrevious: (count) => `Show ${count} lines above`, showAllHidden: (count) => `Show ${some(count, "hidden line")}`, loadContext: (count) => `Load ${some(count, "line")}`,
  hunkActions: "Actions for this part", copyHunk: "Copy this part", copyPatch: "Copy as patch", accept: "Accept", reject: "Reject", accepted: "Accepted", rejected: "Rejected", decisionCleared: "Decision taken back",
  binaryFile: "A binary file cannot be compared by line", onlyMoved: "Moved without changes", onlyMode: (from, to) => `Only the mode changed: ${from} → ${to}`, noTextChange: "No changes to the text",
  heavyChange: (count) => `A large change of ${some(count, "line")}`, showAnyway: "Show anyway", collapseFile: "Collapse file", expandFile: "Expand file", fileActions: (name) => `Actions for ${name}`, viewed: "Viewed",
  filterFiles: "Filter files", listLayout: "List layout", asTree: "Tree", asList: "List", onlyUnviewed: "Only not viewed",

  review: "Review changes", reviewFailed: "These changes did not load", fileCount: (count) => some(count, "file"), viewedOf: (seen, count) => `${seen} of ${count} viewed`,
  previousFile: "Previous file", nextFile: "Next file", firstFile: "This is the first file", lastFile: "This is the last file", previousChange: "Previous change", nextChange: "Next change", firstChange: "No earlier changes", lastChange: "No later changes", backToFirst: "Back at the first change", backToLast: "Back at the last change",
  previousComment: "Previous comment", nextComment: "Next comment", openComments: (count) => `${count} unresolved`, commentAt: (at, count) => `Comment ${at} of ${count}`, commentCount: (count) => some(count, "comment"),
  findInChanges: "Find in changes", oneAtATime: "One file at a time", expandAll: "Expand all", collapseAll: "Collapse all", markViewed: "Mark as viewed", toggleMode: "Switch comparison", resizeList: "Resize the file list",
  comment: "Comment", commentLine: "Comment on this line", commentLines: (count) => `Comment on ${count} lines`, commentOn: (line) => `Comment on line ${line}`, commentNow: "Comment now", addToReview: "Add to review",
  commentPlace: (old, start, end) => `${start === end ? `Line ${start}` : `Lines ${start}–${end}`}${old ? " before the change" : ""}`, commentPlaceholder: "What do you think?", composerView: "Write or preview", write: "Write", preview: "Preview",
  insertSuggestion: "Insert a suggestion", suggestion: "Suggested change", applySuggestion: "Apply", suggestDelete: "Delete these lines", notSent: "Not sent", discardQuestion: "Discard what you wrote?", discard: "Discard", keepWriting: "Keep writing",
  reply: "Reply", replyTo: "Write a reply…", resolve: "Resolve", reopen: "Reopen", resolvedBy: (name) => name ? `Resolved by ${name}` : "Resolved", draftComment: "Pending", outdated: "Outdated", outdatedHint: "The code this is about has changed since",
  threadBy: (name) => `Thread started by ${name}`, commentActions: (name) => `More actions for the comment by ${name}`, sending: "Sending", edited: "edited", resend: "Send again", strayComments: "About code that is no longer here",
  submitReview: "Submit review", submitWith: (count) => `Submit review (${count})`, verdict: "Verdict", summary: "Summary", summaryPlaceholder: "Overall thoughts, optional",
  verdicts: { approve: "Approve", "request-changes": "Request changes", comment: "Comment only" },
  verdictHints: { approve: "Ready to merge", "request-changes": "Look again once fixed", comment: "No verdict" },
  draftsGoToo: (count) => `${some(count, "pending comment")} will be sent too`, unviewedLeft: (count) => `${some(count, "file")} not viewed yet`, openLeft: (count) => `${some(count, "comment")} not resolved`, sayWhy: "Say what needs to change",

  conflicts: "Conflicts", result: "Result", conflictView: "Conflicts or result", conflictsOf: (path) => `Merge conflicts in ${path}`, noConflicts: "No conflicts", conflictsLeft: (left, count) => `${left} of ${count} left`, allChosen: "All decided",
  conflictAt: (at, count) => `Conflict ${at} of ${count}`, lineAt: (line) => `line ${line}`, ours: "Current", theirs: "Incoming", base: "Common base", keepOurs: "Keep current", keepTheirs: "Keep incoming", keepBoth: "Keep both", bothReversed: "Both, incoming first",
  writeOwn: "Write your own", ownVersion: "Your version", willKeep: "Will keep", takeBack: "Take back", showBase: "Show base", useThis: "Use this", sideRemoved: "Removed on this side", nothingKept: "Nothing is kept here", allOurs: "Keep all current", allTheirs: "Keep all incoming", startOver: "Start over", finish: "Finish",

  terminal: "Terminal", output: "Output", findInOutput: "Find in output", findSame: "Find the same text", onlyMatches: "Only matching lines", showInContext: "Show in full output", timestamps: "Show times", onlyProblems: "Only errors and warnings", onlyErrorStream: "Only standard error", showEverything: "Show everything",
  exportOutput: "Export", clearOutput: "Clear", stop: "Stop", standardError: "Standard error: ", unnamedGroup: "Unnamed section", noOutput: "No output", waitingOutput: "Waiting for output", loadEarlier: (count) => count === undefined ? "Load earlier output" : `Load ${some(count, "earlier line")}`,
  droppedLines: (count) => count === undefined ? "Earlier output is no longer kept" : `${some(count, "earlier line")} no longer kept`, lostHere: "Some output here was not kept", expandOutput: "Expand", pickedLines: (count) => `${some(count, "line")} selected`, newLines: (count) => some(count, "new line"), toEnd: "Back to the end",
  previousProblem: "Previous error", nextProblem: "Next error", problemCount: (count) => some(count, "error"), problemAt: (at, count) => `Error ${at} of ${count}`,
  terminalStates: { idle: "Idle", running: "Running", done: "Finished", failed: "Failed", stopped: "Stopped" },
  command: "Command", commandOf: (command) => `Command ${command}`, outputOf: (command) => `Output of ${command}`, copyCommand: "Copy command", fullOutput: "Full output", rerun: "Run again", exitCode: (code) => `exit code ${code}`,
  commandStates: { queued: "Queued", running: "Running", done: "Finished", failed: "Failed", stopped: "Stopped", timeout: "Timed out", refused: "Not allowed" },
  commandCount: (count) => some(count, "command"), runningNow: "A command is running", noCommands: "No commands yet", noCommandsHint: "Type below and press Enter", commandPlaceholder: "Type a command", runCommand: "Run", completion: (text) => `Press Right to complete ${text}`,
};

const Changes = createContext<Partial<DeveloperWords> | null>(null);

/** 逐句替换；没写到的照 foundation 的语言来。 */
export function DeveloperWordsProvider({ words, children }: { words: Partial<DeveloperWords>; children: ReactNode }) {
  const outer = use(Changes);
  const value = useMemo(() => ({ ...outer, ...words }), [outer, words]);
  return createElement(Changes, { value }, children);
}

export function useWords(): DeveloperWords {
  const { locale } = useSharedWords();
  const changes = use(Changes);
  const base = locale.toLowerCase().startsWith("zh") ? developerChinese : developerEnglish;
  return useMemo(() => changes ? { ...base, ...changes } : base, [base, changes]);
}

import { createContext, use, useMemo, type ReactNode } from "react";
import type { CalloutTone } from "@daoris/documents";
import type { HighlightTone } from "./core/people.ts";
import type { RevisionKind } from "./core/revise.ts";

/** 文档组件自己会说的话。通用的“复制”“关闭”等取自基础组件的词表。 */
export interface DocumentWords {
  /* 正文 */
  callout: Record<CalloutTone, string>;
  code: string;
  codeLines: (count: number) => string;
  showAllLines: (count: number) => string;
  showLess: string;
  wrapLines: string;
  copyCode: string;
  writing: string;
  table: string;
  tableScroll: string;
  formula: string;
  image: string;
  imageFailed: string;
  imageRetry: string;
  openImage: (name: string) => string;
  linkHeading: (name: string) => string;
  unsupportedBlock: (name: string) => string;
  task: (name: string) => string;
  /* 注释与引用 */
  footnotes: string;
  footnote: (number: number) => string;
  footnoteMissing: string;
  toFootnotes: string;
  backToText: string;
  sources: string;
  sourceCount: (count: number) => string;
  citation: (names: string) => string;
  sourceMissing: string;
  openSource: string;
  previousSource: string;
  nextSource: string;
  position: (at: number, total: number) => string;
  /* 目录与定位 */
  outline: string;
  outlineEmpty: string;
  filterOutline: string;
  noHeadings: string;
  expandSection: (name: string) => string;
  collapseSection: (name: string) => string;
  expandAll: string;
  collapseAll: string;
  progress: string;
  backToTop: string;
  /* 查找 */
  find: string;
  findPlaceholder: string;
  findNone: string;
  findNext: string;
  findPrevious: string;
  findExact: string;
  findWord: string;
  findResults: string;
  findCount: (at: number, total: number) => string;
  beginning: string;
  /* 选区与标注 */
  selection: string;
  highlight: string;
  highlightIn: (tone: string) => string;
  tones: Record<HighlightTone, string>;
  comment: string;
  quote: string;
  suggest: string;
  removeHighlight: string;
  markHint: string;
  /* 批注 */
  comments: string;
  commentBy: (name: string) => string;
  addComment: string;
  commentPlaceholder: string;
  reply: string;
  replyPlaceholder: string;
  send: string;
  save: string;
  edit: string;
  edited: string;
  sending: string;
  sendFailed: string;
  deleteComment: string;
  deleteConfirm: string;
  resolve: string;
  reopen: string;
  resolvedBy: (name: string) => string;
  open: string;
  resolved: string;
  all: string;
  noComments: string;
  noCommentsHint: string;
  noResolved: string;
  lostAnchor: string;
  showInText: string;
  moreReplies: (count: number) => string;
  agent: string;
  /* 校阅 */
  revisions: string;
  revisionKind: Record<RevisionKind, string>;
  accept: string;
  reject: string;
  acceptAll: string;
  rejectAll: string;
  accepted: string;
  rejected: string;
  undo: string;
  revisionView: string;
  viewMarks: string;
  viewOriginal: string;
  viewFinal: string;
  noRevisions: string;
  revisionsLeft: (count: number) => string;
  revisionPosition: (at: number, total: number) => string;
  previousChange: string;
  nextChange: string;
  suggestPlaceholder: string;
  suggestReason: string;
  submitSuggestion: string;
  /* 对比 */
  compare: string;
  before: string;
  after: string;
  sideBySide: string;
  inline: string;
  onlyChanges: string;
  unchanged: (count: number) => string;
  noChanges: string;
  changesSummary: (added: number, removed: number, changed: number) => string;
  blockAdded: string;
  blockRemoved: string;
  blockChanged: string;
  /* 翻页与缩放 */
  pages: string;
  page: (number: number) => string;
  pageOf: (total: number) => string;
  pageInput: string;
  previousPage: string;
  nextPage: string;
  zoom: string;
  zoomIn: string;
  zoomOut: string;
  fitWidth: string;
  fitPage: string;
  actualSize: string;
  rotate: string;
  layout: string;
  layoutContinuous: string;
  layoutSingle: string;
  layoutSpread: string;
  thumbnails: string;
  pan: string;
  pageFailed: string;
  /* 阅读设置 */
  reading: string;
  textSize: string;
  typeface: string;
  sans: string;
  serif: string;
  measure: string;
  narrow: string;
  normal: string;
  wide: string;
  full: string;
  leading: string;
  tight: string;
  loose: string;
  mode: string;
  modeScroll: string;
  modePaged: string;
  indent: string;
  justify: string;
  restore: string;
  smaller: string;
  larger: string;
  /* 篇首与状态 */
  minutes: (count: number) => string;
  wordCount: (count: string) => string;
  updated: (when: string) => string;
  loadingDocument: string;
  emptyTitle: string;
  emptyText: string;
  failedTitle: string;
  failedText: string;
  missingTitle: string;
  missingText: string;
  deniedTitle: string;
  deniedText: string;
  unsupportedTitle: string;
  unsupportedText: string;
  newVersion: string;
  loadNewVersion: string;
  more: string;
}

export const documentChinese: DocumentWords = {
  callout: { note: "说明", tip: "提示", important: "重要", warning: "注意", caution: "当心" },
  code: "代码",
  codeLines: (count) => `${count} 行`,
  showAllLines: (count) => `展开全部 ${count} 行`,
  showLess: "收起",
  wrapLines: "自动换行",
  copyCode: "复制代码",
  writing: "正在写",
  table: "表格",
  tableScroll: "表格，可左右滚动",
  formula: "公式",
  image: "图片",
  imageFailed: "图片没能载入",
  imageRetry: "重新载入",
  openImage: (name) => (name ? `查看大图：${name}` : "查看大图"),
  linkHeading: (name) => `复制“${name}”的链接`,
  unsupportedBlock: (name) => `这里有一块“${name}”，当前应用还不能显示`,
  task: (name) => name || "待办",
  footnotes: "脚注",
  footnote: (number) => `脚注 ${number}`,
  footnoteMissing: "这条脚注没有内容",
  toFootnotes: "看全部脚注",
  backToText: "回到正文",
  sources: "参考资料",
  sourceCount: (count) => `${count} 份资料`,
  citation: (names) => `引用：${names}`,
  sourceMissing: "没有找到这份资料",
  openSource: "打开原文",
  previousSource: "上一份资料",
  nextSource: "下一份资料",
  position: (at, total) => `${at} / ${total}`,
  outline: "目录",
  outlineEmpty: "没有匹配的标题",
  filterOutline: "筛选标题",
  noHeadings: "这篇没有标题",
  expandSection: (name) => `展开“${name}”`,
  collapseSection: (name) => `收起“${name}”`,
  expandAll: "全部展开",
  collapseAll: "全部收起",
  progress: "阅读进度",
  backToTop: "回到开头",
  find: "查找",
  findPlaceholder: "在文中查找",
  findNone: "没有找到",
  findNext: "下一处",
  findPrevious: "上一处",
  findExact: "区分大小写与全角半角",
  findWord: "只找完整的词",
  findResults: "查找结果",
  findCount: (at, total) => `第 ${at} 处，共 ${total} 处`,
  beginning: "开头",
  selection: "选中的文字",
  highlight: "划线",
  highlightIn: (tone) => `用${tone}划线`,
  tones: { yellow: "黄色", green: "绿色", blue: "蓝色", pink: "粉色", purple: "紫色" },
  comment: "批注",
  quote: "引用",
  suggest: "建议修改",
  removeHighlight: "去掉划线",
  markHint: "按回车查看标注",
  comments: "批注",
  commentBy: (name) => `${name}的批注`,
  addComment: "写批注",
  commentPlaceholder: "写下你的看法",
  reply: "回复",
  replyPlaceholder: "回复",
  send: "发送",
  save: "保存",
  edit: "编辑",
  edited: "已编辑",
  sending: "正在发送",
  sendFailed: "没有发出去",
  deleteComment: "删除",
  deleteConfirm: "确定删除",
  resolve: "标为已解决",
  reopen: "重新打开",
  resolvedBy: (name) => `${name}已解决`,
  open: "未解决",
  resolved: "已解决",
  all: "全部",
  noComments: "还没有批注",
  noCommentsHint: "选中一段文字，就能在旁边写批注",
  noResolved: "还没有解决过的批注",
  lostAnchor: "原文已改动，找不到这一段",
  showInText: "在文中查看",
  moreReplies: (count) => `展开 ${count} 条回复`,
  agent: "智能体",
  revisions: "修改建议",
  revisionKind: { insert: "插入", delete: "删除", replace: "替换" },
  accept: "接受",
  reject: "不接受",
  acceptAll: "全部接受",
  rejectAll: "全部不接受",
  accepted: "已接受",
  rejected: "未接受",
  undo: "撤销",
  revisionView: "显示方式",
  viewMarks: "修订",
  viewOriginal: "原文",
  viewFinal: "改后",
  noRevisions: "没有待处理的建议",
  revisionsLeft: (count) => `还有 ${count} 条建议`,
  revisionPosition: (at, total) => `第 ${at} 条，共 ${total} 条`,
  previousChange: "上一处改动",
  nextChange: "下一处改动",
  suggestPlaceholder: "改成什么？留空就是删除",
  suggestReason: "为什么这样改（可不写）",
  submitSuggestion: "提出建议",
  compare: "版本对比",
  before: "旧版",
  after: "新版",
  sideBySide: "左右对照",
  inline: "合并显示",
  onlyChanges: "只看改动",
  unchanged: (count) => `${count} 段没有改动`,
  noChanges: "两个版本的文字完全相同",
  changesSummary: (added, removed, changed) =>
    [added && `新增 ${added} 段`, removed && `删除 ${removed} 段`, changed && `修改 ${changed} 段`].filter(Boolean).join("，"),
  blockAdded: "新增",
  blockRemoved: "删除",
  blockChanged: "修改",
  pages: "页面",
  page: (number) => `第 ${number} 页`,
  pageOf: (total) => `共 ${total} 页`,
  pageInput: "跳到第几页",
  previousPage: "上一页",
  nextPage: "下一页",
  zoom: "缩放",
  zoomIn: "放大",
  zoomOut: "缩小",
  fitWidth: "适合宽度",
  fitPage: "适合整页",
  actualSize: "实际大小",
  rotate: "顺时针旋转",
  layout: "排列方式",
  layoutContinuous: "连续",
  layoutSingle: "单页",
  layoutSpread: "双页",
  thumbnails: "缩略图",
  pan: "拖动查看",
  pageFailed: "这一页没能显示",
  reading: "阅读设置",
  textSize: "字号",
  typeface: "字体",
  sans: "黑体",
  serif: "宋体",
  measure: "行宽",
  narrow: "窄",
  normal: "适中",
  wide: "宽",
  full: "铺满",
  leading: "行距",
  tight: "紧",
  loose: "松",
  mode: "翻阅方式",
  modeScroll: "滚动",
  modePaged: "翻页",
  indent: "段首空两格",
  justify: "两端对齐",
  restore: "恢复默认",
  smaller: "缩小文字",
  larger: "放大文字",
  minutes: (count) => `约 ${count} 分钟`,
  wordCount: (count) => `${count} 字`,
  updated: (when) => `${when}更新`,
  loadingDocument: "正在打开文档",
  emptyTitle: "这篇还没有内容",
  emptyText: "写下第一段之后，会显示在这里。",
  failedTitle: "文档没能打开",
  failedText: "可能是连接中断，也可能是文件正在被占用。",
  missingTitle: "找不到这篇文档",
  missingText: "它可能被移走、改名或删除了。",
  deniedTitle: "没有查看权限",
  deniedText: "向文档的所有者要一份权限，就能打开。",
  unsupportedTitle: "这种格式还不能在这里看",
  unsupportedText: "可以用电脑上的其他应用打开。",
  newVersion: "这篇文档有新版本",
  loadNewVersion: "载入新版本",
  more: "更多",
};

const several = (count: number, one: string, many = one + "s"): string => `${count} ${count === 1 ? one : many}`;

export const documentEnglish: DocumentWords = {
  callout: { note: "Note", tip: "Tip", important: "Important", warning: "Warning", caution: "Caution" },
  code: "Code",
  codeLines: (count) => several(count, "line"),
  showAllLines: (count) => `Show all ${count} lines`,
  showLess: "Show less",
  wrapLines: "Wrap lines",
  copyCode: "Copy code",
  writing: "Writing",
  table: "Table",
  tableScroll: "Table, scrolls sideways",
  formula: "Formula",
  image: "Picture",
  imageFailed: "The picture could not be loaded",
  imageRetry: "Load again",
  openImage: (name) => (name ? `Open picture: ${name}` : "Open picture"),
  linkHeading: (name) => `Copy a link to “${name}”`,
  unsupportedBlock: (name) => `This app cannot show “${name}” yet`,
  task: (name) => name || "To do",
  footnotes: "Notes",
  footnote: (number) => `Note ${number}`,
  footnoteMissing: "This note says nothing",
  toFootnotes: "See all notes",
  backToText: "Back to the text",
  sources: "Sources",
  sourceCount: (count) => several(count, "source"),
  citation: (names) => `Source: ${names}`,
  sourceMissing: "This source was not found",
  openSource: "Open the source",
  previousSource: "Previous source",
  nextSource: "Next source",
  position: (at, total) => `${at} / ${total}`,
  outline: "Contents",
  outlineEmpty: "No heading matches",
  filterOutline: "Filter headings",
  noHeadings: "This document has no headings",
  expandSection: (name) => `Open “${name}”`,
  collapseSection: (name) => `Close “${name}”`,
  expandAll: "Open all",
  collapseAll: "Close all",
  progress: "Reading progress",
  backToTop: "Back to the top",
  find: "Find",
  findPlaceholder: "Find in this document",
  findNone: "Not found",
  findNext: "Next",
  findPrevious: "Previous",
  findExact: "Match case and width",
  findWord: "Whole words only",
  findResults: "Results",
  findCount: (at, total) => `${at} of ${total}`,
  beginning: "Beginning",
  selection: "Selected words",
  highlight: "Highlight",
  highlightIn: (tone) => `Highlight in ${tone}`,
  tones: { yellow: "yellow", green: "green", blue: "blue", pink: "pink", purple: "purple" },
  comment: "Comment",
  quote: "Quote",
  suggest: "Suggest a change",
  removeHighlight: "Remove highlight",
  markHint: "Press Enter to see the annotation",
  comments: "Comments",
  commentBy: (name) => `Comment by ${name}`,
  addComment: "Add a comment",
  commentPlaceholder: "What do you think?",
  reply: "Reply",
  replyPlaceholder: "Reply",
  send: "Send",
  save: "Save",
  edit: "Edit",
  edited: "Edited",
  sending: "Sending",
  sendFailed: "Not sent",
  deleteComment: "Delete",
  deleteConfirm: "Delete it",
  resolve: "Mark as resolved",
  reopen: "Reopen",
  resolvedBy: (name) => `Resolved by ${name}`,
  open: "Open",
  resolved: "Resolved",
  all: "All",
  noComments: "No comments yet",
  noCommentsHint: "Select some words to comment on them",
  noResolved: "No resolved comments yet",
  lostAnchor: "The text has changed and this passage is gone",
  showInText: "Show in the text",
  moreReplies: (count) => `Show ${several(count, "reply", "replies")}`,
  agent: "Agent",
  revisions: "Suggested changes",
  revisionKind: { insert: "Insert", delete: "Delete", replace: "Replace" },
  accept: "Accept",
  reject: "Reject",
  acceptAll: "Accept all",
  rejectAll: "Reject all",
  accepted: "Accepted",
  rejected: "Rejected",
  undo: "Undo",
  revisionView: "View",
  viewMarks: "Changes",
  viewOriginal: "Original",
  viewFinal: "Final",
  noRevisions: "No open suggestions",
  revisionsLeft: (count) => `${several(count, "suggestion")} left`,
  revisionPosition: (at, total) => `${at} of ${total}`,
  previousChange: "Previous change",
  nextChange: "Next change",
  suggestPlaceholder: "Change it to what? Leave empty to delete it",
  suggestReason: "Why (optional)",
  submitSuggestion: "Suggest",
  compare: "Compare versions",
  before: "Before",
  after: "After",
  sideBySide: "Side by side",
  inline: "Together",
  onlyChanges: "Only changes",
  unchanged: (count) => `${several(count, "passage")} unchanged`,
  noChanges: "Both versions say the same",
  changesSummary: (added, removed, changed) =>
    [added && `${added} added`, removed && `${removed} removed`, changed && `${changed} changed`].filter(Boolean).join(", "),
  blockAdded: "Added",
  blockRemoved: "Removed",
  blockChanged: "Changed",
  pages: "Pages",
  page: (number) => `Page ${number}`,
  pageOf: (total) => `of ${total}`,
  pageInput: "Go to page",
  previousPage: "Previous page",
  nextPage: "Next page",
  zoom: "Zoom",
  zoomIn: "Zoom in",
  zoomOut: "Zoom out",
  fitWidth: "Fit width",
  fitPage: "Fit page",
  actualSize: "Actual size",
  rotate: "Rotate clockwise",
  layout: "Layout",
  layoutContinuous: "Continuous",
  layoutSingle: "Single page",
  layoutSpread: "Two pages",
  thumbnails: "Thumbnails",
  pan: "Drag to look around",
  pageFailed: "This page could not be shown",
  reading: "Reading settings",
  textSize: "Text size",
  typeface: "Typeface",
  sans: "Sans",
  serif: "Serif",
  measure: "Line width",
  narrow: "Narrow",
  normal: "Normal",
  wide: "Wide",
  full: "Full",
  leading: "Line spacing",
  tight: "Tight",
  loose: "Loose",
  mode: "Reading mode",
  modeScroll: "Scroll",
  modePaged: "Pages",
  indent: "Indent paragraphs",
  justify: "Justify",
  restore: "Restore defaults",
  smaller: "Smaller text",
  larger: "Larger text",
  minutes: (count) => `About ${count} min`,
  wordCount: (count) => `${count} words`,
  updated: (when) => `Updated ${when}`,
  loadingDocument: "Opening the document",
  emptyTitle: "Nothing here yet",
  emptyText: "The first paragraph will appear here.",
  failedTitle: "The document could not be opened",
  failedText: "The connection may have dropped, or the file is in use.",
  missingTitle: "This document was not found",
  missingText: "It may have been moved, renamed or deleted.",
  deniedTitle: "You cannot view this",
  deniedText: "Ask the owner of the document for access.",
  unsupportedTitle: "This kind of file cannot be read here yet",
  unsupportedText: "Open it with another app on this computer.",
  newVersion: "This document has a new version",
  loadNewVersion: "Load the new version",
  more: "More",
};

const DocumentWordsContext = createContext<DocumentWords>(documentChinese);

export interface DocumentWordsProviderProps {
  /** 在外层的词表上覆盖这些句子。 */
  words: Partial<DocumentWords>;
  children: ReactNode;
}

export function DocumentWordsProvider({ words, children }: DocumentWordsProviderProps) {
  const outer = use(DocumentWordsContext);
  const merged = useMemo(() => ({ ...outer, ...words }), [outer, words]);
  return <DocumentWordsContext value={merged}>{children}</DocumentWordsContext>;
}

export const useDocumentWords = (): DocumentWords => use(DocumentWordsContext);

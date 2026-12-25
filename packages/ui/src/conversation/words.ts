// Every word the components say. Chinese is the one written first; English has the same keys. An application replaces any of them through the provider.
import { documentChinese, documentEnglish } from "../documents/words.tsx";
import type { FindingAct, HitSource, ToolCallData, ToolKind } from "./types";

type Verb = Record<ToolCallData["state"], string>;
const verb = (waiting: string, running: string, done: string, failed: string, stopped: string): Verb =>
  ({ queued: waiting, running, "needs-you": waiting, done, failed, stopped, refused: waiting });

const verbs: Record<ToolKind, Verb> = {
  read: verb("要读", "正在读", "读了", "没读成", "读到一半停了"),
  edit: verb("要改", "正在改", "改了", "没改成", "改到一半停了"),
  create: verb("要写入", "正在写入", "写入了", "写入失败", "写到一半停了"),
  delete: verb("要删", "正在删", "删了", "没删成", "删到一半停了"),
  command: verb("要运行", "正在运行", "运行了", "运行出错", "运行中停了"),
  search: verb("要搜", "正在搜", "搜了", "没搜成", "搜到一半停了"),
  web: verb("要打开", "正在打开", "看了", "没打开", "打开时停了"),
  agent: verb("要请", "正在请", "请过", "没请到", "请到一半停了"),
  tool: verb("要用", "正在用", "用了", "没用成", "用到一半停了"),
};

const counted: Record<ToolKind, (n: number) => string> = {
  read: n => `读了 ${n} 个文件`, edit: n => `改了 ${n} 个文件`, create: n => `写入了 ${n} 个文件`, delete: n => `删了 ${n} 个文件`,
  command: n => `运行了 ${n} 条命令`, search: n => `搜了 ${n} 次`, web: n => `看了 ${n} 个网页`, agent: n => `请了 ${n} 次帮手`, tool: n => `用了 ${n} 次工具`,
};

const acts: Record<FindingAct, string> = { show: "去看", fix: "让他改", dismiss: "不用改", reopen: "重新打开" };

export const zh = {
  // Shared
  you: "你", copy: "复制", copied: "已复制", copyFailed: "没复制成", more: "更多", close: "关闭", cancel: "取消", save: "保存", send: "发送", retry: "重试", undo: "撤销",
  open: "打开", stop: "停下", stopping: "正在停下", expand: "展开", collapse: "收起", back: "返回", failed: "没办成，再试一次", optional: "可以不写",
  expandAll: "展开全文", showMore: (n: number) => `再显示 ${n} 个`, omitted: (n: number) => `前面 ${n} 行没有保留`,
  picture: (name: string) => name ? `显示图片：${name}` : "显示图片", pictureFailed: "图片没载入，再试一次",
  list: (parts: string[]) => parts.join("，"), of: (n: number, all: number) => `${n}/${all}`,

  // Time
  now: "刚刚", minutesAgo: (n: number) => `${n} 分钟前`, today: "今天", yesterday: "昨天", underSecond: "不到 1 秒",
  duration: (h: number, m: number, s: number) => h ? m ? `${h} 小时 ${m} 分` : `${h} 小时` : m ? s ? `${m} 分 ${s} 秒` : `${m} 分钟` : `${s} 秒`,
  left: (time: string) => `还剩 ${time}`,

  // States
  states: { queued: "排队中", running: "进行中", waiting: "在等", "needs-you": "等你决定", done: "完成", failed: "失败", stopped: "已停下", idle: "空闲" },

  // Messages
  message: {
    label: (name: string) => `${name}的消息`, sending: "正在发送", queued: "排队中，这一轮结束后送达", notSent: "没有送达", interrupted: "没有写完", stopped: "已停在这里",
    edited: "改过", quote: "引用", edit: "编辑", again: "重新回答", branch: "从这里另开对话", editLabel: "编辑消息", editHint: "保存后会从这里重新回答，原来的版本还在",
    version: (n: number, all: number) => `第 ${n} 版，共 ${all} 版`, previous: "上一版", next: "下一版", to: (name: string) => `对${name}说`, writing: "正在写", actions: "消息操作",
    toQuoted: "看引用的原文", keys: "Enter 保存，Shift+Enter 换行，Esc 取消",
  },
  attachment: { revision: (n: number) => `版本 ${n}`, loading: "正在读取", failed: "没读成", label: "带上的文件", total: (n: number, size: string) => [`共 ${n} 个`, size].filter(Boolean).join(" · ") },
  code: { plain: "文本" },
  // Said by the document a message is drawn as
  prose: documentChinese,

  // Reasoning
  reasoning: { running: "正在思考", done: (time: string) => `思考了 ${time}`, doneUntimed: "思考过程", stopped: "思考到一半停了", withheld: "这家服务不提供思考内容" },

  // Tools
  tools: {
    verbs, counted, trouble: (n: number) => `${n} 处没成`, retried: (n: number) => `重试了 ${n} 处`, input: "输入", output: "输出", noOutput: "没有输出", exit: (code: number) => `退出码 ${code}`, refused: "你没有允许",
    matches: (n: number) => `${n} 处`, moreMatches: (n: number) => `还有 ${n} 处没有列出`, file: "打开文件", lines: "行", working: "正在干活",
  },

  // Permission
  permission: {
    waiting: "要你同意", once: "允许这一次", onceDetail: "下次还会问", session: "这次对话里都允许", sessionDetail: "同样的操作不再问", refuse: "不允许",
    refuseWhy: "不允许，说明原因", why: "告诉它为什么，或者该怎么做", pending: "等待确认", ended: "请求已结束", allowed: "已允许", refused: "没有允许", expired: "过了时间，没有执行", expires: "过时就不执行",
    show: "看看具体内容", choose: "怎么答复", answered: (who: string, label: string) => `${who}选了「${label}」`,
  },

  // Questions
  question: {
    waiting: "问你一件事", recommended: "建议", own: "我自己说", ownHint: "写下你的想法", delegate: "你来定", submit: "就这样", answered: "你的回答", delegated: "你让它自己定",
    withdrawn: "这个问题已经不用答了", need: "先选一个，或者写一句", many: "可以选多个",
  },

  // Handoff
  handoff: {
    line: (from: string, to: string) => `${from} 交给 ${to}`, states: { offered: "等对方接手", accepted: "已接手", working: "对方正在做", waiting: "对方在等", "needs-you": "等你处理", returned: "已交回", declined: "没有接", failed: "没交成" },
    asked: { line: (from: string, to: string) => `${from} 问 ${to}`, returned: "已答复", failed: "没有答复", outcome: "答复" },
    relay: { line: (from: string, to: string) => `${from} → ${to}`, offered: (to: string) => `等 ${to} 接手`, failed: "没接成" },
    kinds: { file: "材料", context: "来龙去脉", decision: "定下的事", open: "没解决的问题", branch: "代码分支" },
    carries: (parts: string[]) => `带上了 ${parts.join("、")}`, count: { file: (n: number) => `${n} 份材料`, context: (n: number) => `${n} 段来龙去脉`, decision: (n: number) => `${n} 件定下的事`,
      open: (n: number) => `${n} 个没解决的问题`, branch: (n: number) => `${n} 个分支` },
    acts: { accept: "接手", decline: "不接", recall: "收回", reassign: "换人", retry: "再交一次", open: "看对方的对话" }, note: "交代", outcome: "交回的结果", why: "原因",
    title: "交给谁", search: "找人", none: "没有符合的人", chooseItems: "带上什么", noteLabel: "交代几句", noteHint: "做到哪一步了，接下来要什么，有什么要小心", submit: "交出去",
    needOne: "先选一个人", availability: { free: "有空", busy: "在忙", full: "额度用完了", off: "没启用" }, all: "全选", nothing: "全不选", trail: "经手的人",
  },

  // Activity
  activity: {
    details: "看进度", reconnecting: "正在重新连接", queued: (n: number) => `${n} 条消息等它看`, plan: "计划", steps: "过程", earlier: (n: number) => `前面 ${n} 步已经完成`,
    progress: (n: number, all: number) => `完成 ${n} 项，共 ${all} 项`, stopHint: "停下当前这一轮", took: (time: string) => `用了 ${time}`,
  },
  turn: { done: "这一轮完成", failed: "这一轮没做完", stopped: "这一轮停下了", changed: (n: number) => `改动 ${n} 个文件`, changes: "改动", facts: "记录", ran: "实际运行", ranOn: (name: string) => `实际运行：${name}`, wanted: (name: string) => `选的是 ${name}` },

  // Team
  team: {
    title: "谁在做", needs: "等你", busy: "正在做", held: "卡住了", finished: "做完了", idle: "空闲", none: "还没有人接手", say: (name: string) => `跟${name}说一句`, sayHint: "只有他会收到",
    counts: (busy: number, needs: number) => needs ? `${busy} 个在做，${needs} 个等你` : `${busy} 个在做`, people: (n: number) => `${n} 位参与者`, unread: (n: number) => `${n} 条没看`,
  },
  exchange: { lines: (n: number) => `${n} 条往来`, settled: "谈定了", open: "还在谈", kinds: { ask: "问", answer: "答", finding: "指出", note: "说明" }, to: (name: string) => `对 ${name}` },
  review: {
    states: { running: "正在检查", passed: "通过", changes: "要改", failed: "没查成", stopped: "没查完", superseded: "要求有变" }, weights: { must: "必须改", should: "建议改", note: "提一句" },
    findingStates: { open: "待处理", fixing: "正在改", fixed: "改好了", dismissed: "不用改" }, acts, why: "为什么不用改", none: "没有发现问题", covered: "查了这些", settled: (n: number) => `${n} 处已处理`,
    open: (n: number) => `${n} 处待处理`,
  },
  compare: { title: "几份回答", pick: "用这份", picked: "用了这份", asked: "问的是", answers: "切换回答" },

  // The flow
  flow: {
    label: "对话内容", latest: "回到最新", unseen: (n: number) => `${n} 条新内容`, unread: "以下是新内容", earlier: "载入更早的内容", loadingEarlier: "正在载入更早的内容", earlierFailed: "更早的内容没载入成",
    loading: "正在打开对话", failed: "对话没打开", empty: "从一句话开始", emptyDetail: "想到哪说到哪，缺什么它会来问你。", replied: (name: string) => `${name}回复完了`,
    asks: (name: string) => `${name}在等你决定`, outline: "你问过的", start: "对话从这里开始",
  },
  header: { rename: "改名", renameLabel: "对话的名字", untitled: "没有名字的对话" },
  find: {
    label: "在对话里找", placeholder: "找一找", none: "没找到", previous: "上一处", next: "下一处", count: (n: number, all: number) => `第 ${n} 处，共 ${all} 处`,
    further: (n: number) => `更早的内容里有 ${n} 处，还没载入`, go: "去看", total: (n: number) => `${n} 处`, list: "列出每一处", results: "找到的地方", nearby: (n: number) => `只列出离得最近的 ${n} 处`, noneYet: "载入的内容里没有", more: "更早的内容还没载入", loadMore: "载入更早的", loadingMore: "正在载入更早的内容",
    beyond: "更早的，还没有载入", searching: "正在找更早的", reaching: "正在载入那一处", reached: "没能载入那一处", widen: "在所有对话里找",
    within: (where: string) => where ? `这几个字在「${where}」里` : "这几个字不在对话里直接显示", open: "打开看",
    sources: { said: "", thought: "思考", act: "操作", result: "结果", attachment: "附件", made: "交付", permission: "询问", question: "提问", handoff: "交接", exchange: "往来", review: "审阅", compare: "比较", turn: "这一轮", step: "阶段" } satisfies Record<HitSource, string> as Record<HitSource, string>,
  },

  // The list
  conversations: {
    label: "对话", create: "新对话", search: "搜索对话", clear: "清空搜索", pinned: "置顶", needs: "等你", running: "进行中", today: "今天", yesterday: "昨天", week: "最近七天", month: "最近三十天",
    archived: "归档", noProject: "没有归到项目", results: (n: number) => `找到 ${n} 个`, noResults: (query: string) => `没有找到「${query}」`, noResultsDetail: "换个说法，或者少写几个字。",
    empty: "还没有对话", failed: "对话列表没载入成", loading: "正在载入对话", rename: "改名", pin: "置顶", unpin: "取消置顶", archive: "归档", unarchive: "移出归档",
    remove: "删除", confirmRemove: (n: number) => n > 1 ? `删掉这 ${n} 个对话？找不回来` : "删掉这个对话？找不回来", archivedOne: (title: string) => `已归档「${title}」`, archivedMany: (n: number) => `已归档 ${n} 个对话`,
    selected: (n: number) => `选了 ${n} 个`, draft: "草稿", unread: (n: number) => `${n} 条没看`, actions: (title: string) => `「${title}」的操作`, loadMore: "载入更多", untitled: "没有名字的对话",
  },
};

export type ConversationWords = typeof zh;

const enVerb = (waiting: string, running: string, done: string, failed: string, stopped: string): Verb => verb(waiting, running, done, failed, stopped);
const plural = (n: number, one: string, many = one + "s") => `${n} ${n === 1 ? one : many}`;

export const en: ConversationWords = {
  you: "You", copy: "Copy", copied: "Copied", copyFailed: "Could not copy", more: "More", close: "Close", cancel: "Cancel", save: "Save", send: "Send", retry: "Try again", undo: "Undo",
  open: "Open", stop: "Stop", stopping: "Stopping", expand: "Expand", collapse: "Collapse", back: "Back", failed: "That did not work. Try again.", optional: "Optional",
  expandAll: "Show all", showMore: n => `Show ${n} more`, omitted: n => `The first ${plural(n, "line")} were not kept`,
  picture: name => name ? `Show picture: ${name}` : "Show picture", pictureFailed: "The picture did not load. Try again.",
  list: parts => parts.join(", "), of: (n, all) => `${n}/${all}`,

  now: "Just now", minutesAgo: n => `${n} min ago`, today: "Today", yesterday: "Yesterday", underSecond: "under a second",
  duration: (h, m, s) => h ? m ? `${h} h ${m} min` : `${h} h` : m ? s ? `${m} min ${s} s` : `${m} min` : `${s} s`,
  left: time => `${time} left`,

  states: { queued: "Queued", running: "Working", waiting: "Waiting", "needs-you": "Needs you", done: "Done", failed: "Failed", stopped: "Stopped", idle: "Idle" },

  message: {
    label: name => `Message from ${name}`, sending: "Sending", queued: "Queued until this turn ends", notSent: "Not delivered", interrupted: "Not finished", stopped: "Stopped here",
    edited: "Edited", quote: "Quote", edit: "Edit", again: "Answer again", branch: "Branch from here", editLabel: "Edit message", editHint: "Saving answers again from here. The earlier version is kept.",
    version: (n, all) => `Version ${n} of ${all}`, previous: "Previous version", next: "Next version", to: name => `To ${name}`, writing: "Writing", actions: "Message actions",
    toQuoted: "Go to the quoted message", keys: "Enter saves, Shift+Enter adds a line, Esc cancels",
  },
  attachment: { revision: n => `Version ${n}`, loading: "Reading", failed: "Could not read", label: "Files that came with it", total: (n, size) => [plural(n, "file"), size].filter(Boolean).join(" · ") },
  code: { plain: "Text" },
  prose: documentEnglish,

  reasoning: { running: "Thinking", done: time => `Thought for ${time}`, doneUntimed: "Reasoning", stopped: "Stopped while thinking", withheld: "This maker does not share its reasoning" },

  tools: {
    verbs: {
      read: enVerb("Read", "Reading", "Read", "Could not read", "Stopped reading"), edit: enVerb("Edit", "Editing", "Edited", "Could not edit", "Stopped editing"),
      create: enVerb("Write", "Writing", "Wrote", "Could not write", "Stopped writing"), delete: enVerb("Delete", "Deleting", "Deleted", "Could not delete", "Stopped deleting"),
      command: enVerb("Run", "Running", "Ran", "Failed running", "Stopped running"), search: enVerb("Search", "Searching", "Searched", "Could not search", "Stopped searching"),
      web: enVerb("Open", "Opening", "Opened", "Could not open", "Stopped opening"), agent: enVerb("Ask", "Asking", "Asked", "Could not ask", "Stopped asking"),
      tool: enVerb("Use", "Using", "Used", "Could not use", "Stopped using"),
    },
    counted: {
      read: n => `read ${plural(n, "file")}`, edit: n => `edited ${plural(n, "file")}`, create: n => `wrote ${plural(n, "file")}`, delete: n => `deleted ${plural(n, "file")}`,
      command: n => `ran ${plural(n, "command")}`, search: n => `searched ${plural(n, "time")}`, web: n => `opened ${plural(n, "page")}`, agent: n => `asked for help ${plural(n, "time")}`,
      tool: n => `used tools ${plural(n, "time")}`,
    },
    trouble: n => `${n} failed`, retried: n => `retried ${n}`, input: "Input", output: "Output", noOutput: "No output", exit: code => `Exit code ${code}`, refused: "You did not allow this",
    matches: n => plural(n, "match", "matches"), moreMatches: n => `${n} more not listed`, file: "Open file", lines: "lines", working: "Working",
  },

  permission: {
    waiting: "Needs your permission", once: "Allow once", onceDetail: "Asks again next time", session: "Allow in this conversation", sessionDetail: "Does not ask again for the same act", refuse: "Do not allow",
    refuseWhy: "Do not allow, and say why", why: "Say why, or what to do instead", pending: "Pending", ended: "Request ended", allowed: "Allowed", refused: "Not allowed", expired: "Timed out, so it did not run", expires: "It will not run after that",
    show: "Show the details", choose: "Your answer", answered: (who, label) => `${who} chose “${label}”`,
  },

  question: {
    waiting: "A question for you", recommended: "Suggested", own: "My own answer", ownHint: "Write what you think", delegate: "You decide", submit: "Answer", answered: "Your answer", delegated: "You left it to the agent",
    withdrawn: "This no longer needs an answer", need: "Choose one, or write a line", many: "Choose any number",
  },

  handoff: {
    line: (from, to) => `${from} to ${to}`, states: { offered: "Waiting to be taken", accepted: "Taken", working: "Under way", waiting: "Held up", "needs-you": "Needs you", returned: "Handed back", declined: "Declined", failed: "Not handed over" },
    asked: { line: (from, to) => `${from} asked ${to}`, returned: "Answered", failed: "No answer", outcome: "Answer" },
    relay: { line: (from, to) => `${from} → ${to}`, offered: to => `Waiting for ${to} to take over`, failed: "Did not take it" },
    kinds: { file: "Material", context: "Background", decision: "Decision", open: "Open question", branch: "Branch" },
    carries: parts => `With ${parts.join(", ")}`, count: { file: n => plural(n, "file"), context: n => `${n} of background`, decision: n => plural(n, "decision"), open: n => plural(n, "open question"), branch: n => plural(n, "branch", "branches") },
    acts: { accept: "Take it", decline: "Decline", recall: "Take back", reassign: "Choose someone else", retry: "Hand over again", open: "Open their conversation" }, note: "Note", outcome: "What came back", why: "Reason",
    title: "Hand over to", search: "Find someone", none: "Nobody matches", chooseItems: "What goes along", noteLabel: "A few words", noteHint: "Where it stands, what comes next, what to watch for", submit: "Hand over",
    needOne: "Choose someone first", availability: { free: "Free", busy: "Busy", full: "Out of quota", off: "Not enabled" }, all: "All", nothing: "None", trail: "Who has had it",
  },

  activity: {
    details: "Show progress", reconnecting: "Reconnecting", queued: n => `${plural(n, "message")} not read yet`, plan: "Plan", steps: "Steps", earlier: n => `${plural(n, "earlier step")} done`,
    progress: (n, all) => `${n} of ${all} done`, stopHint: "Stop this turn", took: time => `Took ${time}`,
  },
  turn: { done: "Turn finished", failed: "Turn did not finish", stopped: "Turn stopped", changed: n => `${plural(n, "file")} changed`, changes: "Changes", facts: "Record", ran: "Ran on", ranOn: name => `Ran on: ${name}`, wanted: name => `${name} was chosen` },

  team: {
    title: "Who is on it", needs: "Needs you", busy: "Working", held: "Held up", finished: "Finished", idle: "Idle", none: "Nobody has taken this yet", say: name => `Write to ${name}`, sayHint: "Only they get it",
    counts: (busy, needs) => needs ? `${busy} working, ${needs} need you` : `${busy} working`, people: n => plural(n, "participant"), unread: n => `${n} unread`,
  },
  exchange: { lines: n => plural(n, "message"), settled: "Settled", open: "Still talking", kinds: { ask: "Asks", answer: "Answers", finding: "Points out", note: "Notes" }, to: name => `to ${name}` },
  review: {
    states: { running: "Checking", passed: "Passed", changes: "Needs changes", failed: "Could not check", stopped: "Not finished", superseded: "Request changed" }, weights: { must: "Must fix", should: "Should fix", note: "Note" },
    findingStates: { open: "Open", fixing: "Being fixed", fixed: "Fixed", dismissed: "Let go" }, acts: { show: "Show", fix: "Have it fixed", dismiss: "Let it go", reopen: "Open again" }, why: "Why it can stay",
    none: "Nothing found", covered: "What was checked", settled: n => `${n} settled`, open: n => `${n} open`,
  },
  compare: { title: "Several answers", pick: "Use this one", picked: "In use", asked: "Asked", answers: "Switch answers" },

  flow: {
    label: "Conversation", latest: "Go to latest", unseen: n => `${n} new`, unread: "New", earlier: "Load earlier messages", loadingEarlier: "Loading earlier messages", earlierFailed: "Earlier messages did not load",
    loading: "Opening the conversation", failed: "The conversation did not open", empty: "Start with a sentence", emptyDetail: "Say it as it comes. It will ask for what is missing.", replied: name => `${name} has replied`,
    asks: name => `${name} is waiting for you`, outline: "What you asked", start: "The conversation starts here",
  },
  header: { rename: "Rename", renameLabel: "Name of the conversation", untitled: "Untitled conversation" },
  find: {
    label: "Find in conversation", placeholder: "Find", none: "Nothing found", previous: "Previous", next: "Next", count: (n, all) => `${n} of ${all}`,
    further: n => `${n} in earlier parts, not loaded yet`, go: "Go", total: n => `${n} found`, list: "List every place", results: "Places found", nearby: n => `Only the nearest ${n} are listed`, noneYet: "Not in what is loaded", more: "Earlier parts are not loaded", loadMore: "Load earlier", loadingMore: "Loading earlier parts",
    beyond: "Earlier, not loaded yet", searching: "Looking further back", reaching: "Loading that place", reached: "Could not load that place", widen: "Search all conversations",
    within: where => where ? `These words are inside “${where}”` : "These words are not shown in the conversation itself", open: "Open",
    sources: { said: "", thought: "Thinking", act: "Action", result: "Result", attachment: "Attachment", made: "Delivery", permission: "Permission", question: "Question", handoff: "Handoff", exchange: "Exchange", review: "Review", compare: "Comparison", turn: "Turn", step: "Stage" },
  },

  conversations: {
    label: "Conversations", create: "New conversation", search: "Search conversations", clear: "Clear search", pinned: "Pinned", needs: "Needs you", running: "In progress", today: "Today", yesterday: "Yesterday",
    week: "Last seven days", month: "Last thirty days", archived: "Archive", noProject: "No project", results: n => `${n} found`, noResults: query => `Nothing matches “${query}”`, noResultsDetail: "Try other words, or fewer.",
    empty: "No conversations yet", failed: "The conversations did not load", loading: "Loading conversations", rename: "Rename", pin: "Pin", unpin: "Unpin", archive: "Archive",
    unarchive: "Take out of archive", remove: "Delete", confirmRemove: n => n > 1 ? `Delete these ${n}? This cannot be undone` : "Delete this? This cannot be undone", archivedOne: title => `Archived “${title}”`,
    archivedMany: n => `Archived ${n} conversations`, selected: n => `${n} selected`, draft: "Draft", unread: n => `${n} unread`, actions: title => `Actions for “${title}”`, loadMore: "Load more", untitled: "Untitled conversation",
  },
};

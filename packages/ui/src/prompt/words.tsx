/*
  组件自己会说的话。中文先写，英文同一套键。应用用 PromptProvider 整套换掉，或只换其中几句。
  模型名、账号名、权限名这些由应用给，这里只有组件的提示、状态与读屏用语。
*/
import { createContext, use, useMemo, type ReactNode } from "react";
import { formatShare } from "../foundation/format.ts";
import type { AccountState, AttachmentForm, DeliveryStage, SendHow, VoicePhase, VoiceProblem } from "./types.ts";

const two = (n: number) => String(n).padStart(2, "0");
const short = (n: number) => n < 1000 ? String(Math.round(n)) : n < 999_500 ? `${trim(n / 1000)}k` : `${trim(n / 1_000_000)}M`;
/** 中文后面接西文的名字时空一格。 */
const gap = (name: string) => /^[!-~]/.test(name) ? ` ${name}` : name;
const trim = (n: number) => n >= 100 ? String(Math.round(n)) : n.toFixed(1).replace(/\.0$/, "");

export const zh = {
  locale: "zh-CN",
  /* 通用 */
  close: "关闭", cancel: "取消", back: "返回", remove: "移除", retry: "重试", edit: "编辑", search: "搜索", more: "更多", undo: "撤销", save: "保存",
  open: "打开", loading: "正在找", none: "没有匹配的结果", failed: "没能取到", expand: "展开", collapse: "收起", done: "完成", unset: "不限", auto: "自动",
  selected: "已选", list: (parts: readonly string[]) => parts.join("、"), restore: "恢复默认", preview: "预览",
  tokens: (n: number) => `${short(n)} 令牌`, amount: short, percent: (n: number) => formatShare(n),
  clock: (h: number, m: number, s: number) => h ? `${h}:${two(m)}:${two(s)}` : `${m}:${two(s)}`,
  minutesLeft: (d: number, h: number, m: number) => d ? h ? `${d} 天 ${h} 小时后` : `${d} 天后` : h ? m ? `${h} 小时 ${m} 分后` : `${h} 小时后` : m ? `${m} 分钟后` : "马上",
  resets: (when: string) => `${when}重置`, today: "今天", yesterday: "昨天", tomorrow: "明天", justNow: "刚刚", ago: (m: number) => m < 60 ? `${m} 分钟前` : `${Math.floor(m / 60)} 小时前`,

  editor: {
    label: "输入内容", placeholder: "想做什么？输入 @ 引用内容，输入 / 使用命令", hint: "按 Tab 采用",
    pastedAs: "长文字已收成一张卡片", undoPaste: "改为直接插入", tooLong: (n: number) => `超出 ${n} 字`, enlarge: "放大输入框", shrink: "还原输入框",
    token: (label: string) => `${label}，标记`, missing: "已找不到",
  },
  suggest: {
    label: (title: string) => `${title}建议`, count: (n: number) => n ? `${n} 个结果，用上下键选择` : "没有结果", rest: (n: number) => `还有 ${n} 个，继续输入以缩小范围`,
    pick: "选择", enter: "进入", up: "返回上一层", dismiss: "关闭", failed: (title: string) => `${title}没有取到`,
  },
  attach: {
    add: "添加内容", pick: "添加文件或图片", tray: "已添加的内容", remove: (name: string) => `移除 ${name}`, retry: (name: string) => `重新添加 ${name}`, loading: "正在添加", failed: "没有添加成功",
    more: (n: number) => `另外 ${n} 项`, less: "收起", clear: "全部移除", total: (n: number) => `共 ${n} 项`, progress: (done: number, all: number) => `正在添加，${done}/${all}`, failures: (n: number) => `${n} 项没有添加成功`, kept: "每一轮都带着", lines: (n: number) => `${n} 行`,
    drop: "松开以添加", dropDetail: "文件、图片、文件夹和文字都可以", refused: "这里收不了这种内容", open: (name: string) => `查看 ${name}`,
    forms: { file: "文件", image: "图片", text: "文字", link: "网页", folder: "文件夹", paste: "粘贴的内容", selection: "选中的片段", screenshot: "截图", document: "文档", conversation: "对话", branch: "分支" } satisfies Record<AttachmentForm, string>,
  },
  quote: { from: (name: string) => `引用自${name}`, plain: "引用", remove: "移除引用", go: "查看原文", note: "对这段说点什么", addNote: "添加说明" },
  send: {
    how: {
      send: ["发送", ""], queue: ["排在后面", "这一轮做完后送达"], steer: ["中途告诉", "不打断，在下一个空隙送达"], interrupt: ["打断并发送", "停下正在做的，马上处理这句"],
    } satisfies Record<SendHow, readonly [string, string]>,
    choose: "选择发送方式", stop: "停下", stopping: "正在停下", sending: "正在发送", empty: "先写点什么", offline: "连接断开，恢复后可以发送", attaching: "还有内容正在添加", attachFailed: "有内容没有添加成功，先重试或移除",
    tooLong: "内容太长了，先删减一些", failed: "没有送出去，内容还在这里", later: "稍后发送", keyEnter: "回车发送", keyMod: "Ctrl + 回车发送", working: "正在做事",
  },
  mode: { leave: (name: string) => `退出${name}` },
  model: {
    title: "模型", search: "搜索模型", more: "更多模型", context: (n: number) => `可用上下文 ${n.toLocaleString("zh-CN")}`, contextFrom: (n: number) => `可用上下文至少 ${n.toLocaleString("zh-CN")}`, ceiling: (n: number) => `模型上限 ${n.toLocaleString("zh-CN")}`, accepts: { image: "看图", audio: "听声音", video: "看视频", file: "读文件" },
    textOnly: "只收文字", contextUnknown: "未报告上下文", silent: "没有报告上下文和能力", perAccount: "各账号的说法不同，选定账号后显示它自己的",
    none: "还没有可用的模型", current: (name: string) => `模型：${name}`, next: (name: string) => `之后换成${gap(name)}`, choose: "选择模型", missing: "所选模型已不可用",
    makers: "厂商", all: "全部", recent: "最近用过", inUse: "正在用", id: "编号", settings: "调整", use: "使用", useOne: (name: string) => `使用 ${name}`, clear: "不指定模型",
    count: (n: number) => `${n} 个模型`, found: (n: number) => `找到 ${n} 个`, nowhere: (text: string) => `没有找到“${text}”`, elsewhere: (n: number) => `在全部厂商里有 ${n} 个`,
    own: "照着写的名字", ownDetail: "没有核对过这个名字", unlisted: "还没有报告有哪些模型", nameIt: "在上面写下模型的名字就能用",
  },
  effort: { title: "推理强度", current: (name: string) => `推理强度：${name}`, unspecified: "不指定", inherit: "沿用程序设置，不指定档位", reset: "设为默认", usual: "默认", usualWith: (name: string) => `默认 · ${name}`, usualIs: (name: string) => `默认是${gap(name)}`, usualUnknown: "用模型自己的默认，没有报告是哪一档",
    fixed: "这个模型不能调节推理强度", none: "不能调节", unknown: "没有报告档位，可以照着写", reading: "正在读取有哪几档", stray: (name: string) => `没有报告“${name}”这一档`,
    shared: "各账号能调的不同，这里只列都有的", apart: "各账号能调的不同，先选定账号", then: "。",
    lowered: (name: string) => `这个模型最高支持${gap(name)}`, swapped: (from: string, to: string) => `没有“${from}”这一档，改用${gap(to)}` },
  tier: { title: "速度" },
  account: {
    title: "账号", auto: "自动选择", autoDetail: "按你排好的顺序，用第一个可用的", current: (name: string) => `账号：${name}`, signIn: "登录", manage: "管理账号", refresh: "重新读取额度", unreported: "没有报告额度",
    states: { unchecked: "未检查", "signed-out": "未登录", "signing-in": "正在登录", ready: "可用", expired: "登录已过期", limited: "已达限额", off: "已停用" } satisfies Record<AccountState, string>,
    read: (when: string) => `${when}读取`,
  },
  budget: { title: "本次上限", none: "不设上限", custom: "自定", current: (text: string) => `上限：${text}`, used: (used: string, all: string) => `已用 ${used}，上限 ${all}`, reached: "已到上限", detail: "到上限就停下来问你，不会丢掉已做的", between: (low: string, high: string) => `填 ${low} 到 ${high} 之间的数` },
  run: { title: "运行设置", wanted: "你选的", ran: "实际用的", unreported: "未报告", differs: "与所选不同", same: "与所选一致", field: { model: "模型", effort: "推理强度", account: "账号", tier: "速度" } },
  permission: { title: "权限", current: (name: string) => `权限：${name}`, cycle: "切换权限", confirm: "确认切换", also: "另外允许", manage: "权限规则" },
  place: { title: "工作位置", folder: "文件夹", branch: "分支", where: "运行在", search: "搜索分支或输入新名字", searchFolder: "搜索文件夹", typeFolder: "搜索，或输入文件夹路径", useFolder: (path: string) => `使用 ${path}`, create: (name: string) => `新建分支“${name}”`, other: "选择文件夹…", none: "不关联文件夹" },
  to: { title: "发给", all: "所有人", add: "添加收件人", remove: (name: string) => `不发给${name}`, search: "搜索成员", people: (n: number) => `${n} 位`,
    also: (name: string) => `也请${name}一起`, leave: (name: string) => `${name}先不参加`, clear: "都不选", how: "点名字是只和这一位，点 ＋ 是几位一起", partOf: (name: string) => `${name}的角色`, parts: "各自的角色", noPart: "选择角色", noParts: "还没有可选的角色", searchPart: "搜索，或输入新的角色" },
  tools: { title: "添加内容与工具", on: "已开启", off: "已关闭", active: (n: number) => `已开启 ${n} 项` },
  queue: {
    title: (n: number) => `${n} 条在排队`, paused: "已暂停，不会自动发送", pause: "暂停队列", resume: "继续发送", next: "下一条", edit: "拿回来修改", remove: "删除", now: "现在发送", steer: "中途告诉", move: "拖动或按 Alt 加上下键调整顺序",
    moved: (at: number, all: number) => `移到第 ${at} 位，共 ${all} 位`, more: (n: number) => `再看 ${n} 条`, states: { waiting: "等待中", steering: "已递过去，还没读到", sending: "正在送达", held: "暂停中", failed: "没有送达" },
    files: (n: number) => `${n} 个附件`, due: (when: string) => `${when}发送`, menu: "更多操作",
  },
  delivery: {
    stages: { sent: "已发出", delivered: "已送达", read: "已读到", accepted: "已收下" } satisfies Record<DeliveryStage, string>, none: "还没发出", stuck: "停在这里",
    summary: (stage: string, n: number, all: number) => all > 1 ? `${n}/${all} ${stage}` : stage, trail: "送达情况", retry: "再送一次", withdraw: "撤回", nudge: "提醒一下", trouble: (n: number) => `${n} 位没有送到`,
  },
  context: { title: "上下文", used: (used: string, all: string) => `${used} / ${all}`, unknown: "还没有读数", left: (n: string) => `还剩 ${n}`, compact: "现在压缩", compacting: "正在压缩", compactsAt: (p: string) => `到 ${p} 会自动压缩`, near: "快满了", full: "已满", free: "空余" },
  limit: { near: (label: string, p: string) => `${label}已用 ${p}`, reached: (label: string) => `${label}已达限额`, wait: "重置后自动继续", waiting: (when: string) => `${when}自动继续`, dismiss: "知道了" },
  starters: { title: "可以这样开始", all: "全部", another: "换一批" },
  follow: { title: "接着问", dismiss: "收起建议" },
  history: { title: "说过的话", search: "搜索说过的话", empty: "还没有记录", pin: "固定", unpin: "取消固定", remove: "删除这条", reuse: "填入输入框", pinned: "已固定", nothing: "没有找到" },
  library: { title: "提示词", search: "搜索提示词", use: "填入输入框", fill: "补全空格", blank: "填写", manage: "管理提示词", missing: (n: number) => `还有 ${n} 处没填`, result: "填好后的内容" },
  voice: {
    dictate: "语音输入", hold: "按住说话", stop: "停止听写", accept: "采用", discard: "放弃", pause: "暂停", resume: "继续", call: "语音通话", hangUp: "挂断", mute: "静音", unmute: "取消静音", captions: "字幕", device: "麦克风", voice: "声音", retry: "再试一次", again: "重新开始", release: "松开结束", listening: "在听，请说", muted: "已静音", type: "改用打字",
    phases: { off: "未开始", asking: "正在请求使用麦克风", connecting: "正在连接", listening: "正在听", paused: "已暂停", finishing: "正在整理文字", thinking: "正在想", speaking: "正在说", reconnecting: "连接不稳，正在恢复", ended: "通话已结束", failed: "没能继续" } satisfies Record<VoicePhase, string>,
    problems: { denied: "没有麦克风权限。在系统设置里允许后再试", "no-device": "没有找到麦克风", "busy-device": "麦克风正被其他程序使用", network: "网络断开了，已识别的文字还在", unsupported: "这里不支持语音", silent: "一直没有听到声音，检查麦克风是否静音", other: "语音出了问题" } satisfies Record<VoiceProblem, string>,
    lasted: (time: string) => `时长 ${time}`, you: "你", level: "音量",
  },
  request: {
    waiting: (n: number) => `还有 ${n} 项等你决定`, note: "告诉它该怎么做", addNote: "附上说明", once: "允许一次", always: "这次对话都允许", refuse: "不允许", expires: (time: string) => `${time}${/\d$/.test(time) ? " " : ""}后失效`, risk: "高风险", from: (name: string) => `${name}请你决定`,
    submit: "提交", next: "下一题", previous: "上一题", own: "自己写", ownPlaceholder: "写下你的答案", decide: "你来定", recommended: "推荐", many: "可多选", step: (n: number, all: number) => `${n}/${all}`, keys: "按数字键选择", details: "查看内容", draftKept: "草稿还在，决定后接着写",
    list: "等你决定", turn: "按 Alt 加上下键换一件",
  },
  editing: { title: "修改这条消息", save: "保存并重新回答", hint: "会从这里重新开始，原来的版本留着" },
  shortcuts: { title: "快捷键", send: "发送", newline: "换行", mention: "引用文件、成员与对话", command: "使用命令", recall: "翻出说过的话", history: "搜索说过的话", mode: "切换权限", stop: "停下", alternate: "中途告诉", undo: "撤销" },
};

export type PromptWords = { [K in keyof typeof zh]: Loose<(typeof zh)[K]> };
type Loose<T> = T extends string ? string : T extends (...args: infer A) => string ? (...args: A) => string : T extends readonly [string, string] ? readonly [string, string] : T extends object ? { [K in keyof T]: Loose<T[K]> } : T;

export const en: PromptWords = {
  locale: "en",
  close: "Close", cancel: "Cancel", back: "Back", remove: "Remove", retry: "Try again", edit: "Edit", search: "Search", more: "More", undo: "Undo", save: "Save",
  open: "Open", loading: "Looking", none: "No matches", failed: "Could not load", expand: "Expand", collapse: "Collapse", done: "Done", unset: "No limit", auto: "Automatic",
  selected: "Selected", list: parts => parts.join(", "), restore: "Restore default", preview: "Preview",
  tokens: n => `${short(n)} tokens`, amount: short, percent: n => formatShare(n, "en"),
  clock: zh.clock,
  minutesLeft: (d, h, m) => d ? h ? `in ${d}d ${h}h` : `in ${d}d` : h ? m ? `in ${h}h ${m}m` : `in ${h}h` : m ? `in ${m}m` : "now",
  resets: when => `Resets ${when}`, today: "Today", yesterday: "Yesterday", tomorrow: "Tomorrow", justNow: "just now", ago: m => m < 60 ? `${m}m ago` : `${Math.floor(m / 60)}h ago`,
  editor: {
    label: "Message", placeholder: "What would you like to do? Type @ to add context, / for commands", hint: "Tab to accept",
    pastedAs: "Long text was added as a card", undoPaste: "Insert as text instead", tooLong: n => `${n} over the limit`, enlarge: "Enlarge input", shrink: "Restore input",
    token: label => `${label}, reference`, missing: "No longer available",
  },
  suggest: {
    label: title => `${title} suggestions`, count: n => n ? `${n} results, use the arrow keys` : "No results", rest: n => `${n} more, keep typing to narrow down`,
    pick: "Select", enter: "Open", up: "Go up", dismiss: "Close", failed: title => `Could not load ${title}`,
  },
  attach: {
    add: "Add content", pick: "Add files or images", tray: "Added content", remove: name => `Remove ${name}`, retry: name => `Add ${name} again`, loading: "Adding", failed: "Could not add",
    more: n => `${n} more`, less: "Show less", clear: "Remove all", total: n => `${n} items`, progress: (done, all) => `Adding, ${done}/${all}`, failures: n => `${n} not added`, kept: "Included every turn", lines: n => n === 1 ? "1 line" : `${n} lines`,
    drop: "Drop to add", dropDetail: "Files, images, folders and text", refused: "This cannot be added here", open: name => `View ${name}`,
    forms: { file: "File", image: "Image", text: "Text", link: "Web page", folder: "Folder", paste: "Pasted text", selection: "Selection", screenshot: "Screenshot", document: "Document", conversation: "Conversation", branch: "Branch" },
  },
  quote: { from: name => `Quoted from ${name}`, plain: "Quote", remove: "Remove quote", go: "Go to original", note: "Say something about this", addNote: "Add a note" },
  send: {
    how: { send: ["Send", ""], queue: ["Queue", "Delivered when this turn ends"], steer: ["Steer", "Delivered at the next pause, without stopping"], interrupt: ["Interrupt and send", "Stops the current work and handles this now"] },
    choose: "Choose how to send", stop: "Stop", stopping: "Stopping", sending: "Sending", empty: "Write something first", offline: "Disconnected. You can send once reconnected", attaching: "Still adding content", attachFailed: "Some content was not added. Retry or remove it first",
    tooLong: "Too long. Shorten it first", failed: "Not sent. Your text is still here", later: "Send later", keyEnter: "Enter to send", keyMod: "Ctrl + Enter to send", working: "Working",
  },
  mode: { leave: name => `Leave ${name}` },
  model: {
    title: "Model", search: "Search models", more: "More models", context: n => `Usable context ${n.toLocaleString("en")}`, contextFrom: n => `At least ${n.toLocaleString("en")} usable`, ceiling: n => `Model limit ${n.toLocaleString("en")}`, accepts: { image: "Images", audio: "Audio", video: "Video", file: "Files" },
    textOnly: "Text only", contextUnknown: "Context not reported", silent: "Context and abilities not reported", perAccount: "Accounts report this differently. Choose one to see its own",
    none: "No models available yet", current: name => `Model: ${name}`, next: name => `then ${name}`, choose: "Choose a model", missing: "The selected model is no longer available",
    makers: "Makers", all: "All", recent: "Recently used", inUse: "In use", id: "ID", settings: "Adjust", use: "Use", useOne: name => `Use ${name}`, clear: "No model",
    count: n => n === 1 ? "1 model" : `${n} models`, found: n => `${n} found`, nowhere: text => `Nothing found for “${text}”`, elsewhere: n => `${n} across all makers`,
    own: "A name of your own", ownDetail: "This name has not been checked", unlisted: "No models reported yet", nameIt: "Type a model’s name above to use it",
  },
  effort: { title: "Effort", current: name => `Effort: ${name}`, unspecified: "Unspecified", inherit: "Keep the program’s settings without sending a level", reset: "Set default", usual: "Default", usualWith: name => `Default · ${name}`, usualIs: name => `The default is ${name}`, usualUnknown: "The model’s own default. Which level that is was not reported",
    fixed: "Effort is fixed for this model", none: "Fixed", unknown: "Levels not reported. You can write one", reading: "Reading which levels there are", stray: name => `“${name}” is not among the reported levels`,
    shared: "Accounts differ, so only the levels they share are listed", apart: "Accounts differ. Choose one to see its levels", then: ". ",
    lowered: name => `This model supports up to ${name}`, swapped: (from, to) => `No “${from}” here. Uses ${to}` },
  tier: { title: "Speed" },
  account: {
    title: "Account", auto: "Automatic", autoDetail: "Uses the first available account in your order", current: name => `Account: ${name}`, signIn: "Sign in", manage: "Manage accounts", refresh: "Refresh usage", unreported: "Usage not reported",
    states: { unchecked: "Not checked", "signed-out": "Signed out", "signing-in": "Signing in", ready: "Ready", expired: "Sign-in expired", limited: "Limit reached", off: "Off" },
    read: when => `Read ${when}`,
  },
  budget: { title: "Limit for this run", none: "No limit", custom: "Custom", current: text => `Limit: ${text}`, used: (used, all) => `${used} of ${all} used`, reached: "Limit reached", detail: "Stops and asks you at the limit. Finished work is kept", between: (low, high) => `Enter a number from ${low} to ${high}` },
  run: { title: "Run settings", wanted: "Requested", ran: "Actually used", unreported: "Not reported", differs: "Differs from your choice", same: "Same as your choice", field: { model: "Model", effort: "Effort", account: "Account", tier: "Speed" } },
  permission: { title: "Permissions", current: name => `Permissions: ${name}`, cycle: "Switch permissions", confirm: "Confirm switch", also: "Also allow", manage: "Permission rules" },
  place: { title: "Workspace", folder: "Folder", branch: "Branch", where: "Runs on", search: "Search or name a branch", searchFolder: "Search folders", typeFolder: "Search or enter a folder path", useFolder: path => `Use ${path}`, create: name => `Create branch “${name}”`, other: "Choose a folder…", none: "No folder" },
  to: { title: "To", all: "Everyone", add: "Add recipient", remove: name => `Remove ${name}`, search: "Search members", people: n => `${n} people` ,
    also: name => `Ask ${name} too`, leave: name => `Leave ${name} out`, clear: "Clear", how: "Choose a name to talk to them alone, or + to ask several", partOf: name => `${name}’s role`, parts: "Their roles", noPart: "Choose a role", noParts: "No roles to choose from yet", searchPart: "Search, or write a new role" },
  tools: { title: "Add content and tools", on: "On", off: "Off", active: n => `${n} on` },
  queue: {
    title: n => `${n} queued`, paused: "Paused. Nothing is sent automatically", pause: "Pause queue", resume: "Resume", next: "Next", edit: "Take back to edit", remove: "Delete", now: "Send now", steer: "Steer", move: "Drag, or press Alt with the arrow keys, to reorder",
    moved: (at, all) => `Moved to ${at} of ${all}`, more: n => `Show ${n} more`, states: { waiting: "Waiting", steering: "Handed over, not read yet", sending: "Delivering", held: "On hold", failed: "Not delivered" },
    files: n => n === 1 ? "1 attachment" : `${n} attachments`, due: when => `Sends ${when}`, menu: "More actions",
  },
  delivery: {
    stages: { sent: "Sent", delivered: "Delivered", read: "Read", accepted: "Accepted" }, none: "Not sent yet", stuck: "Stopped here",
    summary: (stage, n, all) => all > 1 ? `${stage} ${n}/${all}` : stage, trail: "Delivery", retry: "Deliver again", withdraw: "Withdraw", nudge: "Nudge", trouble: n => `${n} not delivered`,
  },
  context: { title: "Context", used: (used, all) => `${used} / ${all}`, unknown: "No reading yet", left: n => `${n} left`, compact: "Compact now", compacting: "Compacting", compactsAt: p => `Compacts automatically at ${p}`, near: "Almost full", full: "Full", free: "Free" },
  limit: { near: (label, p) => `${label}: ${p} used`, reached: label => `${label} used up`, wait: "Continue when it resets", waiting: when => `Continues ${when}`, dismiss: "Dismiss" },
  starters: { title: "Ways to start", all: "All", another: "Show others" },
  follow: { title: "Follow up", dismiss: "Hide suggestions" },
  history: { title: "Your messages", search: "Search your messages", empty: "Nothing here yet", pin: "Pin", unpin: "Unpin", remove: "Delete", reuse: "Put in the input", pinned: "Pinned", nothing: "Nothing found" },
  library: { title: "Prompts", search: "Search prompts", use: "Put in the input", fill: "Fill in the blanks", blank: "Fill in", manage: "Manage prompts", missing: n => `${n} left to fill in`, result: "Result" },
  voice: {
    dictate: "Dictate", hold: "Hold to talk", stop: "Stop dictation", accept: "Use text", discard: "Discard", pause: "Pause", resume: "Resume", call: "Voice call", hangUp: "End call", mute: "Mute", unmute: "Unmute", captions: "Captions", device: "Microphone", voice: "Voice", retry: "Try again", again: "Start again", release: "Release to finish", listening: "Listening. Go ahead", muted: "Muted", type: "Type instead",
    phases: { off: "Not started", asking: "Asking to use the microphone", connecting: "Connecting", listening: "Listening", paused: "Paused", finishing: "Finishing the text", thinking: "Thinking", speaking: "Speaking", reconnecting: "Unstable connection, recovering", ended: "Call ended", failed: "Could not continue" },
    problems: { denied: "No access to the microphone. Allow it in system settings and try again", "no-device": "No microphone found", "busy-device": "Another program is using the microphone", network: "Disconnected. The recognised text is still here", unsupported: "Voice is not supported here", silent: "Nothing heard so far. Check that the microphone is not muted", other: "Something went wrong with voice" },
    lasted: time => `Lasted ${time}`, you: "You", level: "Level",
  },
  request: {
    waiting: n => `${n} more waiting for you`, note: "Tell it what to do instead", addNote: "Add a note", once: "Allow once", always: "Allow for this conversation", refuse: "Do not allow", expires: time => `Expires ${time}`, risk: "High risk", from: name => `${name} needs your decision`,
    submit: "Submit", next: "Next", previous: "Previous", own: "Write my own", ownPlaceholder: "Write your answer", decide: "You decide", recommended: "Recommended", many: "Choose any", step: (n, all) => `${n}/${all}`, keys: "Press a number to choose", details: "Show details", draftKept: "Your draft is kept",
    list: "Waiting for you", turn: "Alt with an arrow moves between them",
  },
  editing: { title: "Edit this message", save: "Save and answer again", hint: "Starts again from here. The earlier version is kept" },
  shortcuts: { title: "Shortcuts", send: "Send", newline: "New line", mention: "Add files, people and conversations", command: "Use a command", recall: "Recall what you said", history: "Search what you said", mode: "Switch permissions", stop: "Stop", alternate: "Steer", undo: "Undo" },
};

export type PromptWordChanges = { [K in keyof PromptWords]?: PromptWords[K] extends (...args: never[]) => unknown ? PromptWords[K] : PromptWords[K] extends object ? Partial<PromptWords[K]> : PromptWords[K] };

const Words = createContext<PromptWords>(zh);
export const usePromptWords = (): PromptWords => use(Words);

export interface PromptProviderProps {
  /** zh 开头用中文，其余用英文。不写就沿用外层，最外层是中文。 */
  locale?: string;
  /** 只写要换的句子。 */
  words?: PromptWordChanges;
  children: ReactNode;
}

export function PromptProvider({ locale, words, children }: PromptProviderProps) {
  const outer = use(Words);
  const value = useMemo(() => {
    const base = locale === undefined ? outer : { ...(locale.toLowerCase().startsWith("zh") ? zh : en), locale };
    if (!words) return base as PromptWords;
    const next: Record<string, unknown> = { ...base };
    for (const [key, change] of Object.entries(words)) {
      const own = next[key];
      if (change === undefined) continue;
      next[key] = typeof change === "object" && typeof own === "object" ? { ...own, ...change } : change;
    }
    return next as unknown as PromptWords;
  }, [outer, locale, words]);
  return <Words value={value}>{children}</Words>;
}

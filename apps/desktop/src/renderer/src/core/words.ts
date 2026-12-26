// What the window itself says. What a component says is in the component library.
import { defineWords, useTable } from "@daoris/ui/foundation";

const zh = {
  name: "道衍", me: "你",
  nav: { start: "新对话", home: "首页", inbox: "待办", members: "成员", settings: "设置", search: "搜索", accounts: "账号", hideList: "收起侧栏", showList: "展开侧栏", unread: (n: number) => `${n} 项有更新`, needs: (n: number) => `${n} 件事等你` },
  menu: { all: "菜单", file: "文件", edit: "编辑", view: "视图", help: "帮助", folder: "打开项目文件夹…", undo: "撤销", redo: "重做", cut: "剪切", copy: "复制", paste: "粘贴", selectAll: "全选", back: "后退", forward: "前进", list: "显示侧栏", beside: "显示概览", keys: "快捷键", intro: "怎么用道衍" },
  intro: ["登录一个账号，然后用自己的话说想做什么。没有指定交给谁时，由团队里的一位做，另一位检查。", "做的过程里可以随时插话或者停下。只有你能决定的事会放进待办，答一次就够。", "做出来的文件和改动，在对话旁边的“产物与文件”里。"],
  host: { starting: "正在打开…", gone: "后台停了，正在做的事都停在原处。", again: "重新打开" },
  start: {
    ask: "今天想一起做什么？", askIn: (project: string) => `在 ${project} 里做什么？`, withWho: (who: string) => `想和${who}聊什么？`, withWhoIn: (who: string, project: string) => `想和${who}在 ${project} 里做什么？`,
    placeholder: "想聊点什么，或交代一件事…", people: "伙伴与角色", place: "选择项目或文件夹", nowhere: "不归项目", nowhereNote: "文件放在道衍自己的目录里", newProject: (name: string) => `新建项目“${name}”`, projectName: "搜索，或者写一个新项目的名字",
    connect: "登录一个账号就可以开始", manage: "管理账号", needAccount: "先登录一个账号", active: "进行中", results: "结果", all: (n: number) => `全部 ${n} 个`, less: "收起",
    tries: ["帮我把周末要做的事排一下", "写一份给邻居的停水通知", "看看这个项目现在做到哪一步了"], another: "换一个",
  },
  people: { title: "伙伴与角色", search: "搜索名字、职责、厂家或模型", all: "全部", companions: "伙伴", roles: "角色", team: "交给团队", done: "完成", manage: "管理", none: "没有找到。", companion: "伙伴", addCompanion: "添加伙伴", addRole: "新建角色" },
  talk: {
    search: "在对话里查找", results: "产出", overview: "概览", files: "产物与文件", beside: "概览", closeBeside: "关上", placeholder: "输入消息", bring: "请一位进来", everyone: "所有人", writing: "正在写", thinking: "正在想", remembered: (what: string) => `记下了：${what}`, waits: (until: string) => `额度用完了，${until}接着做`, waitsAny: "额度用完了，有别的账号可用时接着做",
    unheard: (n: number) => `停下之前说的 ${n} 句它还没听到，下次说话时一起告诉它。`, ended: (what: string[]) => what.length ? `换了以后，原来留着的也停了：${what.join("、")}` : "换了以后，原来正做着的也停了。", leftToYou: "留给你决定。", empty: "从这里开始", archive: "归档", unarchive: "取消归档", unread: "标为未读", folder: "打开文件夹", open: "用它自己的程序打开",
  },
  leave: {
    may: { command: "可以运行这条命令吗？", edit: "可以改这个文件吗？", read: "可以读这个文件吗？", tool: "可以用这个工具吗？" },
    line: { command: (what: string) => `运行 ${what}`, edit: (what: string) => `改 ${what}`, read: (what: string) => `读 ${what}`, tool: (what: string) => `用 ${what}` },
    /** What the makers' programs call the ways to answer. What is not here is shown as it came. */
    answers: { Allow: "允许", "Allow for this session": "这段对话里都允许", Deny: "拒绝", Reject: "拒绝", Stop: "停下", "Approve plan": "照这份计划做", Accept: "同意", Decline: "不同意", Yes: "是", No: "不" } as Record<string, string>,
  },
  run: {
    label: (who: string) => `${who}用的模型和力度`, title: (who: string) => `${who}用哪个模型`, usual: "默认模型", reading: "正在问有哪些模型，头一次要等一会儿", next: "手上这一轮做完再换，之后都用它。",
    efforts: { minimal: "最低", low: "低", medium: "中", high: "高", xhigh: "很高", max: "最高", none: "不想" } as Record<string, string>,
    /** What the makers call the parts of what a model holds. What is not here is shown as it came. */
    parts: { messages: "对话", "system prompt": "系统提示", "system tools": "自带工具", "mcp tools": "外接工具", "memory files": "说明文件", "custom agents": "下手", skills: "技能", "mcp tools (deferred)": "外接工具", "system tools (deferred)": "自带工具" } as Record<string, string>,
    blind: "这一家不看图，会告诉它文件在哪", tooLarge: "超过 20 MB，放不进来", full: { title: "完全放行？", description: "它做什么都不再问你，也没有什么拦着它。只管这段对话。", action: "完全放行" },
  },
  waiting: { title: "等你决定", none: "没有等你决定的事。", said: (who: string) => `${who} 的意见`, unsure: "说不准是哪一步，可能是下面这几件：", all: "内容", cut: (bytes: number) => `太长了，那一家只交来开头这一段，全的有 ${bytes} 字节。`,
    /** What the makers' programs call what they give a step. What is not here is shown as it came. */
    given: { tool: "工具", description: "说明", timeout: "时限（毫秒）", run_in_background: "放到后台", replace_all: "全部替换", dangerouslyDisableSandbox: "不进沙箱" } as Record<string, string>,
  },
  overview: { title: "概览", steps: "步骤", tasks: "后台", silent: "它没有说输出写在哪里，这里看不到内容。", place: "文件夹", people: "谁在做", asked: "问过谁", ownFolder: "会话文件", made: "产出", bring: "请一位进来", noFolder: "它自己的目录" },
  members: { title: "成员", companions: "伙伴", roles: "角色", resting: "没有在做的事", none: "还没有伙伴。伙伴有自己的名字和性子，记得自己的经历，在哪个项目里都是同一位。" },
  settings: {
    title: "设置", back: "返回",
    general: "常规", generalNote: "语言、外观和提醒，只管你自己的窗口。", look: "语言与外观", language: "语言", theme: "外观", system: "跟随系统", light: "浅色", dark: "深色", density: "疏密", comfortable: "宽松", compact: "紧凑", textSize: "字号", small: "小", medium: "中", large: "大", alerts: "提醒", remind: "有事等你、而窗口不在眼前时提醒",
    accounts: "账号", accountsNote: "用你自己的订阅。登录只存在这台电脑上。一个用完了，照这里的先后换下一个，同一段对话接着做。",
    companions: "伙伴", companionsNote: "伙伴在哪个角色、哪个项目里都是同一位，记得自己的经历。", roles: "角色", rolesNote: "角色写明做什么、由哪一家来做、能做什么。", projects: "项目", projectsNote: "项目有自己的规矩和文件夹。学到的惯例大家都用得上。",
  },
  accounts: {
    add: "登录", more: "再登录一个", signingIn: "请在打开的窗口里完成登录", cancel: "不登录了", use: "现在就用", using: "正在用", needsSignIn: "需要重新登录", usedUp: "已用完", usedUpUntil: (at: string) => `已用完，${at}恢复`, session: "5 小时", weekly: "一周", refresh: "重读额度", unread: "还没有读到额度", left: (n: number) => `用了 ${n}%`,
  },
  cast: {
    name: "名字", nature: "性子", natureHelp: "说话和做事的样子。写给它自己看。", work: "做什么", workHelp: "写清它负责什么、做到什么样算好。", maker: "由谁来做", model: "模型", modelDefault: "用那一家默认的", permission: "能做什么", askFirst: "要许可时先问", askFirstHelp: "先由这一位决定，只批这一次。它拿不准的才来问你。", nobody: "直接问你", rules: "规矩", rulesHelp: "在这个项目里干活都要遵守的。", folder: "文件夹", pick: "选择…", noFolder: "没有文件夹", memory: "学到的惯例存在哪", usual: "常来的伙伴", usualNone: "没有", learned: "记住的", learnedNone: "还没有记住什么。", heardFrom: (who: string, by: string) => `听${who}说的，${by}记的`, replaced: "已经换掉", always: "每次都用",
    permissions: { ask: ["每次都问", "改动东西之前都先问"], "accept-edits": ["可以改文件", "改文件不问，别的照问"], auto: ["自己判断", "由那一家的程序判断哪些要问"], "full-access": ["完全放行", "什么都不问，也什么都不拦"] } as Record<string, [string, string]>, never: "这一家做事之前从来不问",
    memories: { daoris: "这台电脑上", none: "不存", documents: "项目自己的文档里" }, documentsHelp: "写在项目文件夹的 AGENTS.md 和 docs 里，跟着仓库走。",
  },
  team: {
    lead: "主笔", leadWork: "把这个人交代的事做完，直接给出结果。能自己定的就自己定，只有这个人才能定的才问，一次问清。\n\n做完以后，用 ask_colleague 请审阅检查：写明这个人原来怎么说的、你做了什么、结果的全文或者文件在哪里。它指出的问题改好以后再请它看一遍。通过了才算做完，最后告诉这个人结果是什么，审阅查过了什么。",
    check: "审阅", checkWork: "检查同事交来的活。对照这个人原来的话和项目的规矩，看结果对不对、全不全，有没有没根据的说法。自己去看文件和依据，不只听转述，也不替人改。第一句说通过还是不通过，再逐条写要改什么。\n\n同事为某一步要许可时：和交代的事有关、改得回来的就同意；拿不准的、改不回来的、会发到外面去的，留给这个人决定。",
  },
  find: { placeholder: "搜索对话、项目、成员和设置", talks: "对话", projects: "项目", members: "成员", places: "去往" },
};

const en: typeof zh = {
  name: "Daoris", me: "You",
  nav: { start: "New chat", home: "Home", inbox: "Inbox", members: "Members", settings: "Settings", search: "Search", accounts: "Accounts", hideList: "Hide the sidebar", showList: "Show the sidebar", unread: n => n === 1 ? "1 update" : `${n} updates`, needs: n => `${n} waiting for you` },
  menu: { all: "Menu", file: "File", edit: "Edit", view: "View", help: "Help", folder: "Open a project folder…", undo: "Undo", redo: "Redo", cut: "Cut", copy: "Copy", paste: "Paste", selectAll: "Select all", back: "Back", forward: "Forward", list: "Show the sidebar", beside: "Show the overview", keys: "Keyboard shortcuts", intro: "How Daoris works" },
  intro: ["Sign in to an account, then say in your own words what you would like done. When you name nobody, one of the team does it and another checks it.", "You can speak or stop them at any time. What only you can decide goes to the inbox, and one answer is enough.", "The files and changes they make are in Results & files, beside the conversation."],
  host: { starting: "Opening…", gone: "The background process has stopped. Everything stands where it was.", again: "Start it again" },
  start: {
    ask: "What would you like done?", askIn: project => `What would you like done in ${project}?`, withWho: who => `What would you like to say to ${who}?`, withWhoIn: (who, project) => `What would you like done with ${who} in ${project}?`,
    placeholder: "Ask a question or describe a task…", people: "Companions and roles", place: "Choose a project or folder", nowhere: "No project", nowhereNote: "Files go to a folder of Daoris's own", newProject: name => `New project “${name}”`, projectName: "Search, or name a new project",
    connect: "Sign in to an account to begin", manage: "Manage accounts", needAccount: "Sign in to an account first", active: "Under way", results: "Results", all: n => `All ${n}`, less: "Show less",
    tries: ["Help me plan the weekend", "Write the neighbours a notice about the water being off", "Tell me how far this project has got"], another: "Another one",
  },
  people: { title: "Companions and roles", search: "Search names, duties, makers or models", all: "All", companions: "Companions", roles: "Roles", team: "Give it to the team", done: "Done", manage: "Manage", none: "Nobody found.", companion: "Companion", addCompanion: "Add a companion", addRole: "New role" },
  talk: {
    search: "Find in this conversation", results: "Results", overview: "Overview", files: "Results & files", beside: "Overview", closeBeside: "Close", placeholder: "Write a message", bring: "Ask someone in", everyone: "Everyone", writing: "Writing", thinking: "Thinking", remembered: what => `Noted: ${what}`, waits: until => `Used up. Goes on at ${until}`, waitsAny: "Used up. Goes on when another account has room",
    unheard: n => `It had not heard ${n === 1 ? "the last thing" : `the last ${n} things`} you said before it was stopped. It will with your next words.`, ended: what => what.length ? `Stopped with the one before: ${what.join(", ")}` : "What the one before was at has been stopped.", leftToYou: "Left to you.", empty: "Begin here", archive: "Archive", unarchive: "Take out of the archive", unread: "Mark as unread", folder: "Open the folder", open: "Open in its own program",
  },
  leave: {
    may: { command: "May this command be run?", edit: "May this file be changed?", read: "May this file be read?", tool: "May this tool be used?" },
    line: { command: what => `Run ${what}`, edit: what => `Change ${what}`, read: what => `Read ${what}`, tool: what => `Use ${what}` },
    answers: {},
  },
  run: {
    label: who => `The model and effort of ${who}`, title: who => `A model for ${who}`, usual: "Default model", reading: "Asking for its models. The first time takes a moment", next: "The turn under way ends first. From then on this holds.",
    efforts: {}, parts: {}, blind: "This maker's agent is shown no pictures. It is told where the file is", tooLarge: "Over 20 MB, too large to add", full: { title: "Full access?", description: "It asks you nothing any more, and nothing is held back. For this conversation only.", action: "Full access" },
  },
  waiting: { title: "Waiting for you", none: "Nothing is waiting for you.", said: who => `What ${who} thinks`, unsure: "Which step this is about is not certain. It may be one of these:", all: "What it was given", cut: bytes => `Too long: only this beginning was handed over, of ${bytes} bytes.`, given: {} },
  overview: { title: "Overview", steps: "Steps", tasks: "In the background", silent: "It has not said where its output goes, so there is nothing to see here.", place: "Folder", people: "Who is on it", asked: "Asked", ownFolder: "Conversation files", made: "Results", bring: "Ask someone in", noFolder: "A folder of its own" },
  members: { title: "Members", companions: "Companions", roles: "Roles", resting: "At rest", none: "There are no companions yet. A companion has a name and a nature, keeps its own experience and is the same one in every project." },
  settings: {
    title: "Settings", back: "Back",
    general: "General", generalNote: "Language, appearance and alerts, for your own window.", look: "Language and appearance", language: "Language", theme: "Appearance", system: "System", light: "Light", dark: "Dark", density: "Spacing", comfortable: "Comfortable", compact: "Compact", textSize: "Text size", small: "Small", medium: "Medium", large: "Large", alerts: "Alerts", remind: "A reminder when something waits for you and the window is not in front",
    accounts: "Accounts", accountsNote: "Your own subscriptions. The sign-in stays on this computer. When one is used up the next in this order goes on with the same conversation.",
    companions: "Companions", companionsNote: "A companion stays the same one in every role and project, and keeps its own experience.", roles: "Roles", rolesNote: "A role says what the work is, whose agent does it and what it may do.", projects: "Projects", projectsNote: "A project has rules and a folder of its own. What is learned there serves everyone in it.",
  },
  accounts: {
    add: "Sign in", more: "Sign in to another", signingIn: "Finish signing in in the window that opened", cancel: "Stop signing in", use: "Use it now", using: "In use", needsSignIn: "Sign in again", usedUp: "Used up", usedUpUntil: at => `Used up until ${at}`, session: "5 hours", weekly: "A week", refresh: "Read the limits again", unread: "Limits not read yet", left: n => `${n}% used`,
  },
  cast: {
    name: "Name", nature: "Nature", natureHelp: "How they speak and go about things. They read this themselves.", work: "What it does", workHelp: "Say what it is responsible for and what good work looks like.", maker: "Whose agent", model: "Model", modelDefault: "The maker's default", permission: "What it may do", askFirst: "Whom it asks first", askFirstHelp: "They decide first, for this once. What they are not sure of comes to you.", nobody: "You, right away", rules: "Rules", rulesHelp: "What everybody who works in this project keeps to.", folder: "Folder", pick: "Choose…", noFolder: "No folder", memory: "Where what is learned is kept", usual: "Usual companions", usualNone: "None", learned: "What is remembered", learnedNone: "Nothing yet.", heardFrom: (who, by) => `From ${who}, noted by ${by}`, replaced: "No longer holds", always: "Every time",
    permissions: { ask: ["Asks every time", "Before anything is changed"], "accept-edits": ["May edit files", "Edits files without asking, asks for the rest"], auto: ["Judges for itself", "The maker's program judges what to ask"], "full-access": ["Full access", "Asks nothing, and nothing is held back"] }, never: "This maker's agent never asks before it acts",
    memories: { daoris: "On this computer", none: "Nowhere", documents: "In the project's own documents" }, documentsHelp: "In AGENTS.md and docs of the project folder, and it travels with the repository.",
  },
  team: {
    lead: "Writer", leadWork: "Do what the person asked and give them the result. Decide what you can by yourself. Ask only what they alone can decide, and ask it once.\n\nWhen it is done, ask the reviewer with ask_colleague to check it: say what the person asked in their words, what you did, and the whole result or where its files are. Put right what the reviewer finds and have it checked again. It is done once it passes. Then tell the person the result and what was checked.",
    check: "Reviewer", checkWork: "Check a colleague's work. Hold it against what the person asked and the rules of the project: whether it is right, whether it is whole, whether anything is said without grounds. Look at the files and the grounds yourself, and change nothing for them. Say first whether it passes, then what has to change, one by one.\n\nWhen a colleague asks leave for a step: agree to what belongs to the work and can be undone. Leave to the person what you are not sure of, what cannot be undone and what would be sent out.",
  },
  find: { placeholder: "Search conversations, projects, members and settings", talks: "Conversations", projects: "Projects", members: "Members", places: "Go to" },
};

const table = defineWords("window", zh, en);
export type Say = typeof zh;
export const useSay = (): Say => useTable(table);

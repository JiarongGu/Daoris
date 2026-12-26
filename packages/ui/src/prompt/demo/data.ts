import type { ContextUsage } from "../../context/window/types.ts";
/* 示例用的假数据。名字都是编的，不对应任何真实的服务、账号或人。 */
import type {
  AccountOption, BudgetUnit, EffortOption, ModelMaker, ModelOption, Participant, PermissionData, PermissionMode, PlaceOption, PromptAttachment, PromptRecord, PromptSource, PromptTemplate, QuestionData, StarterPrompt, SuggestItem, TierOption,
} from "../types.ts";

export const minute = 60_000, hour = 60 * minute;
const start = Date.now();

const picture = (a: string, b: string) => `data:image/svg+xml,${encodeURIComponent(`<svg xmlns="http://www.w3.org/2000/svg" width="240" height="180"><defs><linearGradient id="g" x2="1" y2="1"><stop stop-color="${a}"/><stop offset="1" stop-color="${b}"/></linearGradient></defs><rect width="240" height="180" fill="url(#g)"/><circle cx="178" cy="54" r="22" fill="#fff" opacity=".75"/><path d="M0 180 78 84l52 58 34-34 76 72z" fill="#2b2925" opacity=".5"/></svg>`)}`;
export const scenery = [picture("#e9b18f", "#a7634a"), picture("#a9c4b0", "#4d7566"), picture("#b9bfe0", "#5a5fa8")];

export const people: Participant[] = [
  { id: "moyan", name: "墨言", role: "主笔" }, { id: "qingshan", name: "青山", role: "审阅" }, { id: "luming", name: "鹿鸣", role: "测试" }, { id: "lin", name: "小林", kind: "person", role: "设计" },
];

export const models: ModelOption[] = [
  { id: "yuan-l", name: "远山 大", maker: "山海", description: "最会处理复杂、耗时的工作", tags: ["推荐"], context: 400_000, accepts: ["image", "file"], efforts: ["low", "medium", "high", "xhigh", "max"], defaultEffort: "high", byAccount: { a2: { context: 200_000, accepts: ["image", "file"], efforts: ["low", "medium", "high"], defaultEffort: "medium" } } },
  { id: "yuan-m", name: "远山 中", maker: "山海", description: "日常工作，快而稳", context: 200_000, accepts: ["image", "file"], efforts: ["low", "medium", "high"] },
  { id: "yuan-s", name: "远山 小", maker: "山海", description: "简短的问答与整理", context: 200_000, efforts: [] },
  { id: "tai-9", name: "云台 九", maker: "云台", description: "擅长读长文档", context: 1_000_000, accepts: ["image", "audio", "file"], features: ["web-search", "fast"], efforts: ["low", "medium", "high", "xhigh"], defaultEffort: "medium", tags: ["新"] },
  { id: "tai-9-lite", name: "云台 九 轻", maker: "云台", description: "便宜的批量处理", context: 128_000, efforts: ["low", "medium"] },
  { id: "tai-8", name: "云台 八", maker: "云台", description: "上一代", context: 128_000, minor: true },
  { id: "yuan-3", name: "远山 三", maker: "山海", description: "上一代", context: 200_000, minor: true },
  { id: "local", name: "本机小模型", maker: "这台电脑", description: "不联网也能用", context: 32_000, unavailable: "还没有下载，约 4.2 GB" },
];

/** 编出来的三百多个，用来看名单很长时找不找得到。 */
export const manyModels: ModelOption[] = [...models, ...["山海", "云台", "松风", "竹里", "南屏", "听雨", "白石", "长亭"].flatMap((maker, m) => Array.from({ length: 40 }, (_, i): ModelOption => ({
  id: `${m + 1}-${i + 1}`, name: `${maker} ${9 - Math.floor(i / 8)}.${i % 8 + 1}${["", " 轻", " 长文"][i % 3]}`, maker, description: ["日常问答", "便宜的批量处理", "读长文档"][i % 3]!, context: [200_000, 128_000, 1_000_000][i % 3]!, minor: i > 23,
  ...(i % 4 === 3 ? { efforts: [] } : i % 4 === 2 ? {} : { efforts: ["low", "medium", "high"] }), ...(maker === "长亭" ? { unavailable: "没有登录" } : {}),
})))];
export const manyMakers: ModelMaker[] = [{ name: "山海", named: true }, { name: "云台" }];

export const efforts: EffortOption[] = [
  { id: "low", name: "轻", description: "直接回答，几乎不停顿" }, { id: "medium", name: "中", description: "适合大多数问题" }, { id: "high", name: "高", description: "多想几步，会慢一些" }, { id: "xhigh", name: "很高", description: "适合棘手的问题" }, { id: "max", name: "最高", description: "不计时间，想到底" },
];

export const tiers: TierOption[] = [
  { id: "standard", name: "标准" }, { id: "fast", name: "加快", icon: "bolt", description: "同一个模型，出字更快，额度用得也更快" }, { id: "batch", name: "不着急", unavailable: "对话里不能用，只用于批量任务" },
];

export const accounts: AccountOption[] = [
  { id: "a1", name: "工作", maker: "山海", plan: "团队", state: "ready", windows: [{ id: "5h", label: "五小时", used: 0.62, resets: start + 2.3 * hour, readAt: start - 3 * minute }, { id: "7d", label: "一周", used: 0.31, resets: start + 88 * hour, readAt: start - 3 * minute }] },
  { id: "a2", name: "个人", maker: "山海", plan: "专业", state: "limited", windows: [{ id: "5h", label: "五小时", used: 1, resets: start + 47 * minute, readAt: start - minute }] },
  { id: "a3", name: "旧账号", maker: "山海", state: "expired" },
  { id: "b1", name: "工作", maker: "云台", state: "ready" },
  { id: "b2", name: "备用", maker: "云台", state: "signed-out" },
];

export const budgetUnits: BudgetUnit[] = [
  { id: "turns", name: "轮", presets: [5, 20, 50], max: 500, format: n => `${n} 轮` },
  { id: "minutes", name: "分钟", presets: [15, 60, 240], max: 1440, format: n => n < 60 ? `${n} 分钟` : `${Number((n / 60).toFixed(1))} 小时` },
  { id: "tokens", name: "万令牌", presets: [10, 50, 200], max: 5000, format: n => `${n} 万令牌` },
];

export const permissionModes: PermissionMode[] = [
  { id: "ask", name: "每次都问", description: "改文件、运行命令之前先问你", icon: "shieldCheck" },
  { id: "edit", name: "可以改文件", description: "工作区里的文件直接改，命令仍会问", icon: "edit", tone: "accent" },
  { id: "plan", name: "只做计划", description: "只读，不改任何东西，先给你看方案", icon: "checklist" },
  { id: "auto", name: "自动判断", description: "低风险的直接做，拿不准的再问", icon: "sparkle", tone: "accent" },
  { id: "free", name: "全部放开", description: "不再询问，包括联网和删除", icon: "unlock", tone: "danger", confirm: { title: "真的要全部放开吗？", description: "它可以在没有询问的情况下删除文件、运行任何命令和访问网络。只在可以随时丢掉的环境里这样做。", action: "全部放开" } },
];

export const folders: PlaceOption[] = [
  { id: "book", name: "读书会网站", description: "D:\\作品\\读书会网站" }, { id: "tide", name: "潮汐日历", description: "D:\\作品\\潮汐日历" }, { id: "gone", name: "旧相册", description: "E:\\旧相册", unavailable: "文件夹已不在原处" },
];
export const branches: PlaceOption[] = [{ id: "main", name: "main", description: "默认分支" }, { id: "spring", name: "春季改版", description: "两小时前" }, { id: "fix", name: "修报名表", description: "昨天" }];
export const wheres: PlaceOption[] = [
  { id: "here", name: "当前文件夹", description: "直接在现有文件上改", icon: "folderOpen" }, { id: "copy", name: "独立副本", description: "另开一份，互不影响", icon: "layers" }, { id: "cloud", name: "云端", description: "关掉电脑也继续", icon: "cloud", unavailable: "这个文件夹还没有连接远端" },
];

const tree: Record<string, SuggestItem[]> = {
  "": [
    { id: "src", label: "src", icon: "folder", more: true, description: "12 个文件" }, { id: "docs", label: "文档", icon: "folder", more: true, description: "4 个文件" },
    { id: "readme", label: "说明.md", icon: "fileText", description: "说明.md", token: { text: "@说明.md" } }, { id: "signup", label: "报名表.tsx", icon: "fileCode", description: "src/页面/报名表.tsx", keywords: ["signup", "form"], token: { text: "@src/页面/报名表.tsx" } }, { id: "style", label: "主题.css", icon: "fileCode", description: "src/样式/主题.css", keywords: ["theme"], token: { text: "@src/样式/主题.css" } },
  ],
  src: [
    { id: "pages", label: "页面", icon: "folder", more: true }, { id: "main", label: "入口.tsx", icon: "fileCode", description: "src/入口.tsx", token: { text: "@src/入口.tsx" } }, { id: "style2", label: "主题.css", icon: "fileCode", description: "src/样式/主题.css", token: { text: "@src/样式/主题.css" } },
  ],
  pages: [{ id: "signup2", label: "报名表.tsx", icon: "fileCode", description: "src/页面/报名表.tsx", token: { text: "@src/页面/报名表.tsx" } }, { id: "books", label: "书单.tsx", icon: "fileCode", description: "src/页面/书单.tsx", token: { text: "@src/页面/书单.tsx" } }],
  docs: [{ id: "plan", label: "春季计划.md", icon: "fileText", description: "文档/春季计划.md", token: { text: "@文档/春季计划.md" } }, { id: "notes", label: "访谈记录.md", icon: "fileText", description: "文档/访谈记录.md", token: { text: "@文档/访谈记录.md" } }],
};

let cloudTried = false;
const wait = (ms: number, signal: AbortSignal) => new Promise<void>((done, stop) => { const timer = setTimeout(done, ms); signal.addEventListener("abort", () => { clearTimeout(timer); stop(new Error("已取消")); }); });

export const sourcesWith = (acts: { onClear: () => void; onCompact: () => void; onLibrary?: () => void }): PromptSource[] => [
  {
    id: "file", title: "文件", trigger: "@", limit: 6,
    items: async ({ text, path, signal }) => {
      await wait(180, signal);
      const here = tree[path.at(-1)?.id ?? ""] ?? [];
      const low = text.toLowerCase();
      return low ? here.filter(item => [item.label, item.description ?? "", ...item.keywords ?? []].join(" ").toLowerCase().includes(low)) : here;
    },
  },
  { id: "agent", title: "成员", trigger: "@", items: people.map(person => ({ id: person.id, label: person.name, description: person.role, icon: person.kind === "person" ? "person" as const : "agent" as const, token: { kind: person.kind === "person" ? "person" : "agent" } })) },
  { id: "conversation", title: "对话", trigger: "@", items: [{ id: "c1", label: "报名表为什么会丢数据", icon: "chat", hint: "昨天" }, { id: "c2", label: "春季活动的海报方向", icon: "chat", hint: "周一" }] },
  {
    id: "document", title: "云端文档", trigger: "@",
    items: async ({ text, signal }) => {
      if (!text.includes("云")) return [];
      await wait(500, signal);
      if (!cloudTried) { cloudTried = true; throw new Error("连接超时"); }
      return [{ id: "d1", label: "云端：活动预算", icon: "cloud", description: "由小林共享", token: { label: "活动预算" } }];
    },
  },
  {
    id: "command", title: "命令", trigger: "/",
    items: [
      { id: "review", label: "审阅", description: "检查当前的改动", icon: "checklist", args: "[分支或文件]", keywords: ["review"], token: { text: "/审阅" } }, { id: "plan", label: "先做计划", description: "列出步骤，等你同意再动手", icon: "list", args: "[目标]", keywords: ["plan"], token: { text: "/先做计划" } },
      { id: "compact", label: "压缩上下文", description: "把前面的内容整理成摘要", icon: "shrink", keywords: ["compact"], run: acts.onCompact }, { id: "clear", label: "清空", description: "从头开始一段新对话", icon: "refresh", keywords: ["clear", "new"], run: acts.onClear },
      { id: "deploy", label: "发布", description: "发布到线上", icon: "upload", keywords: ["deploy"], unavailable: "这个项目还没有设置发布地址" },
    ],
  },
  { id: "skill", title: "技能", trigger: "/", items: [{ id: "slides", label: "做一份演示", description: "由“演示文稿”提供", icon: "sparkle", token: { text: "/做一份演示" } }, { id: "table", label: "整理成表格", description: "由“表格助手”提供", icon: "sparkle", token: { text: "/整理成表格" } }] },
];

export const paste = `错误：保存报名信息失败
    在 提交 (报名表.tsx:84:19)
    在 异步 点击 (报名表.tsx:112:7)
原因：连接在写入前关闭`;

export const attachments: PromptAttachment[] = [
  { id: "p1", name: "春季海报.png", kind: "image", preview: scenery[0]!, size: 842_000 },
  { id: "p2", name: "报错记录", kind: "paste", excerpt: paste, lines: 128 },
  { id: "p3", name: "春季计划.pdf", kind: "file", size: 2_310_000, description: "18 页" },
];

export const attachmentStates: PromptAttachment[] = [
  ...attachments,
  { id: "s1", name: "正在上传的录音.m4a", state: "loading", progress: 0.42, size: 18_200_000 }, { id: "s2", name: "读取中的网页", kind: "link", state: "loading" },
  { id: "s3", name: "三个月的日志.zip", state: "failed", error: "超过 100 MB" }, { id: "s4", name: "现场.jpg", kind: "image", preview: scenery[1]!, caution: "当前模型不看图，会只交出文件名" },
  { id: "s5", name: "正在上传.png", kind: "image", preview: scenery[2]!, state: "loading", progress: 0.7 },
  { id: "s6", name: "src", kind: "folder", description: "12 个文件", kept: true }, { id: "s7", name: "报名表.tsx", kind: "selection", excerpt: "async function 提交(信息) {\n  await 保存(信息);\n  关闭连接();\n}", lines: 14, description: "第 80–93 行" },
  { id: "s8", name: "活动场地介绍", kind: "link", description: "example.com" }, { id: "s9", name: "春季改版", kind: "branch", description: "领先 6 次提交" }, { id: "s10", name: "海报方向的讨论", kind: "conversation" },
];

export const records: PromptRecord[] = [
  { id: "h1", draft: ["看看 ", { id: "signup", kind: "file", label: "报名表.tsx", text: "@src/页面/报名表.tsx" }, " 为什么保存以后会丢掉备注"], at: start - 26 * minute, where: "读书会网站" },
  { id: "h2", draft: "把春季计划整理成一页，给没来开会的人看", at: start - 3 * hour, where: "读书会网站", pinned: true },
  { id: "h3", draft: "海报的主色换成更暖一点的\n留出右下角放二维码", at: start - 27 * hour, where: "潮汐日历" }, { id: "h4", draft: "列出下周要联系的嘉宾，按优先次序", at: start - 74 * hour },
];

export const templates: PromptTemplate[] = [
  { id: "t1", title: "写一封邀请", category: "写作", icon: "mail", body: "给{{收件人}}写一封{{语气:正式|亲切|简短}}的邀请，活动是{{活动=春季读书会}}，结尾请对方在{{期限}}之前回复。" },
  { id: "t2", title: "整理会议记录", category: "写作", icon: "fileText", body: "把下面的会议记录整理成：结论、待办（写明谁和何时）、还没定的事。不要补充记录里没有的内容。" },
  { id: "t3", title: "审阅一处改动", category: "代码", icon: "checklist", body: "审阅{{文件或分支}}的改动，重点看{{重点:正确性|性能|可读性}}。先说必须改的，再说建议。" },
];

export const starters: StarterPrompt[] = [
  { id: "g1", title: "看看这个项目是做什么的", description: "读一遍主要文件，写成半页说明", icon: "folderOpen", category: "了解" }, { id: "g2", title: "修一个小问题", description: "描述现象，它会先找到原因再改", icon: "tool", category: "动手", draft: "帮我找出并修好这个问题：" },
  { id: "g3", title: "写一份活动邀请", description: "告诉它时间、地点和语气", icon: "mail", category: "写作" }, { id: "g4", title: "把资料整理成表格", description: "拖进文件，说明要哪些列", icon: "table", category: "写作" },
  { id: "g5", title: "比较两种做法", description: "列出取舍，给一个建议", icon: "diff", category: "了解" }, { id: "g6", title: "给改动写测试", description: "先补上最容易出错的几处", icon: "checklist", category: "动手" },
];

export const contextUse: ContextUsage = {
  limit: 200_000, compactAt: 170_000, measured: "provider",
  shares: [{ id: "talk", label: "对话", tokens: 61_000 }, { id: "files", label: "文件", tokens: 34_000 }, { id: "tools", label: "工具说明", tokens: 18_000 }, { id: "rules", label: "项目指令与记忆", tokens: 9_000 }, { id: "base", label: "系统", tokens: 6_000 }],
};

export const permissionAsk: PermissionData = {
  id: "ask-1", from: people[0]!, title: "删除旧的报名数据？", reason: "新表已经建好，旧文件不再使用，留着会被误读。", risk: "high", warning: "删除后不能从回收站找回。", state: "waiting", deadline: start + 9 * minute,
  call: { kind: "command", target: "Remove-Item -Recurse .\\数据\\报名-旧" },
};
export const questionAsk: QuestionData[] = [
  { id: "q1", from: people[0]!, title: "报名人数满了以后怎么办？", options: [{ id: "wait", label: "进入候补名单", description: "有人取消时按先后递补", recommended: true }, { id: "close", label: "直接关闭报名" }, { id: "over", label: "照常接收，人工处理" }], delegable: true, state: "waiting" },
  { id: "q2", from: people[0]!, title: "提醒用哪几种方式？", options: [{ id: "mail", label: "邮件" }, { id: "sms", label: "短信", disabled: "还没有配置短信服务" }, { id: "cal", label: "日历邀请" }], multiple: true, open: true, state: "waiting" },
];

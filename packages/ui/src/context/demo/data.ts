import type { Actor, Origin, Scope } from "../core/types.ts";
import type { InstructionLayer } from "../instructions/InstructionStack.tsx";
import type { KnowledgeItem } from "../knowledge/types.ts";
import type { Memory } from "../memory/types.ts";
import type { Project, ProjectConversation, Repository } from "../projects/types.ts";
import type { ContextEntry, ContextPart, ContextUsage } from "../window/types.ts";

const start = Date.now();
const minute = 60_000;
export const day = 1440;
/** 多少分钟以前。 */
export const ago = (minutes: number) => start - minutes * minute;

export const me: Actor = { id: "me", name: "林知远", role: "策展", hue: 2 };
export const su: Actor = { id: "su", name: "苏苇", role: "教育专员", hue: 4 };
export const he: Actor = { id: "he", name: "何以宁", role: "网站", hue: 5 };
export const writer: Actor = { id: "writer", name: "松萝", kind: "agent", role: "文案", hue: 3 };
export const checker: Actor = { id: "checker", name: "白桦", kind: "agent", role: "校对", hue: 6 };
export const builder: Actor = { id: "builder", name: "石青", kind: "agent", role: "网站", hue: 5 };

export const scopes: Scope[] = [
  { kind: "everywhere" }, { kind: "project", id: "guide", label: "春季导览手册" }, { kind: "role", id: "writer", label: "文案" },
];

export const projects: Project[] = [
  { id: "guide", name: "春季导览手册", description: "给第一次来的家庭看的纸质手册，三月中旬付印。句子短，图多，孩子也能自己读。", hue: 3, pinned: true, shared: true, updatedAt: ago(8), createdAt: ago(96 * day), running: 2, members: [me, su, he, writer, checker], counts: { conversations: 34, knowledge: 18, memories: 23 } },
  { id: "site", name: "自然馆网站与小程序", description: "票务、展览预告和线上标本库。四个仓库，改动要一起验证。", hue: 5, pinned: true, updatedAt: ago(75), createdAt: ago(210 * day), running: 1, members: [me, he], counts: { conversations: 88, knowledge: 41, memories: 37, repositories: 4 } },
  { id: "light", name: "标本展柜照明研究", description: "弄清楚多亮、什么颜色的光不会让羽毛和蝶翅褪色，给新展柜定标准。", hue: 2, updatedAt: ago(1.2 * day), createdAt: ago(40 * day), counts: { conversations: 9, knowledge: 27, memories: 6 } },
  { id: "volunteer", name: "志愿者排班与培训", description: "每月排班、培训材料和常见问答。", hue: 7, shared: true, updatedAt: ago(4 * day), createdAt: ago(150 * day), members: [me, su], counts: { conversations: 21, knowledge: 8, memories: 14 }, role: "editor" },
  { id: "birds", name: "城市观鸟记录", description: "", hue: 4, updatedAt: ago(12 * day), createdAt: ago(300 * day), counts: { conversations: 5, memories: 3 } },
  { id: "long", name: "一个名字特别长的项目用来看看标题在卡片和列表里会怎样换行与省略 Specimen Digitisation Programme 2026", description: "说明也很长。这里反复写一些内容，确认两行之后会省略，不会把卡片撑高，也不会盖住下面的数字。标本数字化、编目、拍摄、校色、入库，每一步都要留记录。", hue: 8, updatedAt: ago(20 * day), createdAt: ago(60 * day), role: "viewer", members: [he, me], counts: { conversations: 1204, knowledge: 356 } },
  { id: "old", name: "去年秋季特展", description: "已经闭展，资料留作参考。", hue: 1, archived: true, updatedAt: ago(130 * day), createdAt: ago(400 * day), counts: { conversations: 62, knowledge: 33, memories: 18 } },
];

export const conversations: ProjectConversation[] = [
  { id: "c1", title: "第二章开头怎么写才不像说明书", preview: "我按“先看见、再知道”改了三稿，第二稿最短。", updatedAt: ago(8), state: "working", by: writer, pinned: true },
  { id: "c2", title: "封底要不要放地图", preview: "两种印法差 0.4 元一本，需要你定。", updatedAt: ago(46), state: "waiting", by: checker, unread: true },
  { id: "c3", title: "核对开放时间与票价", preview: "已和公告逐条对过，周一闭馆写漏了，补上了。", updatedAt: ago(5 * 60), state: "done", by: checker },
  { id: "c4", title: "蝴蝶那一页的插图说明", preview: "图注从 48 字减到 22 字。", updatedAt: ago(2 * day), by: writer },
  { id: "c5", title: "给印厂的交付清单", preview: "对方要的色彩配置文件打不开，停在这里。", updatedAt: ago(3 * day), state: "failed", by: builder },
  { id: "c6", title: "孩子会问的二十个问题", preview: "从去年留言簿里挑的，按年龄分了组。", updatedAt: ago(16 * day), by: writer },
];

export const repositories: Repository[] = [
  { id: "data", name: "specimen-data", description: "标本编目和图片索引", branch: "main", state: "clean", included: true },
  { id: "style", name: "shared-style", description: "共用的字体、颜色和部件", branch: "main", state: "ahead", included: true },
  { id: "api", name: "museum-api", description: "票务与内容接口", branch: "tickets-2", state: "changed", uses: ["data"], included: true },
  { id: "web", name: "museum-web", description: "网站", branch: "spring", state: "changed", uses: ["api", "style"], included: true },
  { id: "mini", name: "mini-app", description: "小程序", branch: "main", state: "behind", uses: ["api", "style"], included: false },
];

export const instructionText = `读者是第一次来的家庭，孩子大约六到十岁。

句子短一点，一句只说一件事。先写能看见的，再写为什么。
不用“我们”，直接对读者说话。物种第一次出现时写中文名，括号里写学名。

开放时间、票价和电话一律以官网公告为准，不要凭记忆写。`;

export const layers: InstructionLayer[] = [
  { id: "org", kind: "managed", title: "自然馆对外文字规定", text: "涉及未成年人的照片需要监护人同意。不评价其他场馆。引用资料注明出处。", locked: "由馆办公室统一规定，项目里不能修改", updatedAt: ago(200 * day), tokens: 46 },
  { id: "mine", kind: "person", title: "我的习惯", text: "回答先说结论。物种只写中文名就好。给我看改动时标出改了哪里。", tokens: 34, updatedAt: ago(33 * day), by: me, replaced: [{ quote: "物种只写中文名就好。", byLayerId: "project" }] },
  { id: "project", kind: "project", title: "春季导览手册", text: instructionText, tokens: 210, updatedAt: ago(6 * day), by: me },
  { id: "voice", kind: "imported", title: "语气参考.md", path: "docs/语气参考.md", parentId: "project", text: "像一位耐心的讲解员，不卖弄知识。可以留一个问题让孩子自己找答案。", tokens: 38, updatedAt: ago(41 * day), by: su },
  { id: "captions", kind: "path", title: "图注规则", applies: "pages/captions/**", text: "图注不超过二十五字。句子短一点，一句只说一件事。", tokens: 29, updatedAt: ago(12 * day), by: writer },
  { id: "local", kind: "local", title: "只在这台电脑", text: "预览用左右对开的版式。", tokens: 14, enabled: false, updatedAt: ago(3 * day), by: me },
];

export const knowledge: KnowledgeItem[] = [
  { id: "k1", kind: "file", title: "春季展览策划案.docx", source: "从电脑上传", status: "ready", use: "always", tokens: 9400, cited: 12, updatedAt: ago(5 * day), by: me },
  { id: "k2", kind: "link", title: "开放时间与票价公告", source: "nature-museum.example/notice", status: "stale", error: "官网在 2 小时前更新了票价，这里还是旧的", use: "always", tokens: 1200, cited: 7, updatedAt: ago(9 * day) },
  { id: "k3", kind: "folder", title: "馆藏图片说明", source: "共享盘 / 馆藏 / 图片", status: "syncing", progress: 0.62, use: "search", children: 214, tokens: 88_000, cited: 23, updatedAt: ago(20) },
  { id: "k4", kind: "file", title: "2019 年留言簿扫描.pdf", source: "从电脑上传", status: "failed", error: "这份是图片扫描，没有认出文字。可以换成带文字层的版本再试。", use: "search", bytes: 48_300_000, updatedAt: ago(2 * day), by: su },
  { id: "k5", kind: "file", title: "鸟类图鉴（内部校订）.pdf", source: "从电脑上传", status: "reading", progress: 0.28, use: "search", bytes: 126_000_000, updatedAt: ago(3), by: me },
  { id: "k6", kind: "note", title: "插画师交代的几件事", status: "ready", use: "always", tokens: 380, cited: 2, updatedAt: ago(8 * day), by: me },
  { id: "k7", kind: "conversation", title: "和印厂确认纸张", source: "对话", status: "ready", use: "search", tokens: 3100, cited: 1, updatedAt: ago(11 * day) },
  { id: "k8", kind: "file", title: "旧版手册（2024）.pdf", source: "从电脑上传", status: "ready", use: "off", tokens: 21_000, cited: 0, updatedAt: ago(90 * day), by: su },
  { id: "k9", kind: "file", title: "对外联系名单", source: "馆办公室", status: "ready", use: "search", tokens: 640, cited: 3, locked: true, updatedAt: ago(60 * day) },
];

export const usage: ContextUsage = {
  limit: 200_000, reserved: 16_000, compactAt: 160_000, measured: "provider",
  deferred: [{ id: "later", label: "共享盘的其余 16 个操作", tokens: 48_000 }],
  shares: [
    { id: "system", label: "固定说明", tokens: 6200, hue: 6, description: "身份、日期和工作方式" },
    { id: "tools", label: "工具", tokens: 14_800, hue: 5, description: "读写文件、查资料和连接器", parts: [{ id: "t1", label: "读写文件", tokens: 5100 }, { id: "t2", label: "共享盘连接器", tokens: 6900, description: "18 个操作，这次只用过 2 个" }, { id: "t3", label: "搜索", tokens: 2800 }] },
    { id: "rules", label: "指令", tokens: 2300, hue: 2, description: "四层合成", parts: [{ id: "r1", label: "春季导览手册", tokens: 1500 }, { id: "r2", label: "图注规则", tokens: 420 }, { id: "r3", label: "我的习惯", tokens: 380 }] },
    { id: "memory", label: "记忆", tokens: 1900, hue: 1, description: "每次都带的 9 条" },
    { id: "knowledge", label: "知识", tokens: 24_600, hue: 3, description: "全文带上的 3 份，加上取用的 11 段", parts: [{ id: "k1", label: "春季展览策划案.docx", tokens: 9400 }, { id: "k3", label: "馆藏图片说明，11 段", tokens: 13_600 }, { id: "k2", label: "开放时间与票价公告", tokens: 1600 }] },
    { id: "messages", label: "对话", tokens: 71_400, hue: 7, description: "38 轮", parts: [{ id: "m1", label: "你说的", tokens: 6200 }, { id: "m2", label: "松萝的回答", tokens: 27_800 }, { id: "m3", label: "工具返回的内容", tokens: 37_400, description: "其中三次读整份图片说明占了 29k" }] },
  ],
};

export const contextParts: ContextPart[] = [
  { id: "request", label: "要做的事" }, { id: "role", label: "怎么做" }, { id: "learned", label: "从以前学到的" }, { id: "said", label: "过程里说的" }, { id: "work", label: "做到哪里" },
];

const task: Origin = { id: "o-task", kind: "task", title: "写完第二章" };
export const entries: ContextEntry[] = [
  { id: "e1", part: "request", title: "写完手册第二章“湿地的早晨”，六页，配图位置留好", text: "写完手册第二章“湿地的早晨”，六页，配图位置留好。\n语气接着第一章。周五前给我看第一稿。", tokens: 180, why: "任务的原话", by: me, at: ago(2 * day), origin: task, pinned: true, locked: "这是任务本身，不能移出" },
  { id: "e2", part: "request", title: "后来补充：把翠鸟那段放到最后一页", tokens: 60, why: "任务改过一次", by: me, at: ago(1.1 * day), origin: task },
  { id: "e3", part: "role", title: "项目指令“春季导览手册”", text: instructionText, tokens: 1500, why: "这个项目的指令", origin: { id: "o-set", kind: "setting", title: "项目指令" }, locked: "在项目指令里修改" },
  { id: "e4", part: "role", title: "开放时间与票价公告", tokens: 1600, why: "设成了总是带上", stale: "官网 2 小时前改了票价：成人 40 元改为 45 元", origin: { id: "o-k2", kind: "file", title: "项目知识" } },
  { id: "e5", part: "learned", title: "每章最后一行写“风过白桦”", tokens: 40, why: "项目记忆，每次都带", origin: { id: "o-m1", kind: "memory", title: "记忆" }, pinned: true },
  { id: "e6", part: "learned", title: "图注先写动作，再写名字", tokens: 52, why: "和这次的内容相关", origin: { id: "o-m4", kind: "memory", title: "记忆" } },
  { id: "e7", part: "said", title: "“湿地”第一次出现时要解释一下", tokens: 48, by: me, at: ago(190), why: "你说的", state: "in" },
  { id: "e8", part: "said", title: "学名我来核，你先往下写", tokens: 36, by: checker, at: ago(12), why: "同事说的", state: "queued" },
  { id: "e9", part: "work", title: "第一稿到第三稿的讨论", text: "定下来的：开头用雾，不用太阳；翠鸟放最后；每页一个问题。\n放弃的：用时间线串起来，孩子试读时跳着看。", tokens: 620, why: "原文 18k，压缩后留下要点", state: "summarized", at: ago(300) },
  { id: "e10", part: "work", title: "整份馆藏图片说明", tokens: 13_600, why: "读过一次，后面没再用到", state: "dropped", at: ago(420) },
  { id: "e11", part: "work", title: "第二章现在的稿子", tokens: 4100, why: "最近改过的文件", at: ago(9), by: writer },
];

const said: Origin = { id: "s1", kind: "conversation", title: "确定栏目格式", quote: "以后每一章的最后一行都固定写“风过白桦”，这是栏目的落款。", locator: "第 6 条消息", at: ago(80 * day), by: me };
export const memories: Memory[] = [
  {
    id: "m1", text: "每章最后一行写“风过白桦”", kind: "rule", scope: scopes[1]!, trust: "stated", pinned: true, origin: said, by: writer, createdAt: ago(80 * day), updatedAt: ago(20 * day), usedAt: ago(8), used: 31, reason: "栏目的固定落款",
    trail: [said, { id: "s2", kind: "agent", title: "松萝提炼成一条规矩", note: "由此提炼", at: ago(80 * day), by: writer }, { id: "s3", kind: "person", title: "林知远改正了用字", note: "改正", at: ago(20 * day), by: me }, { id: "s4", kind: "task", title: "写完第二章", note: "最近一次用到", at: ago(8) }],
    revisions: [
      { id: "v3", text: "每章最后一行写“风过白桦”", action: "corrected", at: ago(20 * day), by: me, reason: "落款换回最早的那个，不带日期", used: 9 },
      { id: "v2", text: "每章最后一行写“风过松枝”和日期", action: "corrected", at: ago(52 * day), by: writer, reason: "以为冬季改了落款", used: 14, origin: { id: "s5", kind: "conversation", title: "冬季号排版", at: ago(52 * day) } },
      { id: "v1", text: "每章最后一行写“风过白桦”", action: "created", at: ago(80 * day), by: writer, used: 8, origin: said },
    ],
  },
  { id: "m2", text: "先说结论，再说理由", kind: "preference", scope: scopes[0]!, trust: "stated", origin: { id: "s6", kind: "person", title: "你说的", quote: "先告诉我行不行，再讲为什么。", at: ago(140 * day) }, by: checker, updatedAt: ago(140 * day), usedAt: ago(46), used: 212, revisions: [{ id: "v", text: "先说结论，再说理由", action: "created", at: ago(140 * day), by: checker }] },
  { id: "m3", text: "手册的成人票价写 40 元", kind: "fact", scope: scopes[1]!, status: "questioned", trust: "observed", origin: { id: "s7", kind: "web", title: "开放时间与票价公告", at: ago(9 * day) }, by: checker, updatedAt: ago(9 * day), used: 3, conflicts: ["m3b"] },
  { id: "m4", text: "图注先写动作，再写名字，例如“正在捕鱼的翠鸟”", kind: "lesson", scope: scopes[2]!, trust: "observed", origin: { id: "s8", kind: "task", title: "蝴蝶那一页的插图说明", at: ago(2 * day) }, reason: "试读时孩子更快找到图里的东西", by: writer, updatedAt: ago(2 * day), usedAt: ago(190), used: 4, revisions: [{ id: "v", text: "图注先写动作，再写名字，例如“正在捕鱼的翠鸟”", action: "created", at: ago(2 * day), by: writer }] },
  { id: "m5", text: "付印前三天不再改文字，只修错", kind: "method", scope: scopes[1]!, trust: "inferred", status: "questioned", origin: { id: "s9", kind: "review", title: "去年秋季特展复盘", missing: true, at: ago(120 * day) }, reason: "这是从去年的安排推断的，今年的印期还没确认，可能不适用。", by: checker, updatedAt: ago(30 * day), used: 0 },
  { id: "m6", text: "照片里有孩子正脸的要先问家长", kind: "rule", scope: scopes[0]!, trust: "stated", locked: true, origin: { id: "s10", kind: "setting", title: "自然馆对外文字规定" }, updatedAt: ago(200 * day), used: 18 },
  { id: "m7", text: "插画用水彩，不用矢量", kind: "preference", scope: scopes[1]!, status: "withdrawn", trust: "stated", origin: { id: "s11", kind: "conversation", title: "挑插画师", at: ago(75 * day) }, updatedAt: ago(25 * day), used: 6, revisions: [{ id: "w", text: "", action: "withdrawn", at: ago(25 * day), by: me, reason: "插画师换了，两种都可以" }, { id: "v", text: "插画用水彩，不用矢量", action: "created", at: ago(75 * day), by: writer }] },
];

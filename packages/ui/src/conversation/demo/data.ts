// 示例里的人、材料和话都是为展示写的。没有智能体运行，也没有连接任何服务。
import type { CarryItem, SwitchTarget } from "../../operations/index.ts";
import type { ConversationEntry, ConversationSummary, HandoffData, HandoffItem, Participant, PermissionData, QuestionData, ReviewData, TeamMember, ToolCallData } from "../types";

export const me: Participant = { id: "me", name: "你", kind: "person" };
export const lead: Participant = { id: "lead", name: "青禾", role: "统筹", maker: "Orchard", model: "Spring", tone: 1 };
export const site: Participant = { id: "site", name: "石桥", role: "场地", maker: "Brook", model: "Willow", tone: 3 };
export const money: Participant = { id: "money", name: "算盘", role: "预算", maker: "Meadow", model: "Summer", tone: 2 };
export const critic: Participant = { id: "critic", name: "望舒", role: "复核", maker: "Grove", model: "Autumn", tone: 6 };
export const writer: Participant = { id: "writer", name: "晚樱", role: "文字", maker: "Orchard", model: "Dew", tone: 5 };

const minute = 60_000, hour = 60 * minute, day = 24 * hour;
/** 示例打开的那一刻。所有时间都从这里往回数，所以看上去总是刚刚发生。 */
export const opened = Date.now();
export const ago = (minutes: number) => opened - minutes * minute;

const call = (id: string, kind: ToolCallData["kind"], target: string, more: Partial<ToolCallData> = {}): ToolCallData => ({ id, kind, target, state: "done", startedAt: ago(1500), endedAt: ago(1500) + 1400, ...more });

export const calls: ToolCallData[] = [
  call("c1", "read", "摊主报名.csv", { output: { type: "text", path: "摊主报名.csv", text: "摊主,卖什么,要用电,想要的位置\n林阿姨豆花,热豆花和姜茶,是,靠近门口\n阿灿鱼丸,现煮鱼丸,否,通风的地方\n木作小陈,木勺和砧板,否,安静一些\n海边书摊,旧书和明信片,否,室内\n小满花房,年花和多肉,否,靠近门口\n晚风乐队,现场演奏,是,最里侧" } }),
  call("c2", "read", "场地约定.txt", { output: { type: "text", text: "老码头仓库，10:00 至 17:00\n8:30 之后才能进场，18:00 前清场\n室内最多 8 个摊位，主过道至少留 2 米\n两路独立供电，每路不超过 3000 瓦\n室内不能用明火" } }),
  call("c3", "search", "明火", { input: { 关键词: "明火", 范围: "全部附件", 区分大小写: false }, output: { type: "matches", total: 9, matches: [{ path: "场地约定.txt", line: 5, text: "室内不能用明火" }, { path: "摊主报名.csv", line: 3, text: "阿灿鱼丸,现煮鱼丸,否,通风的地方,自带明火炉" }, { path: "去年复盘.md", line: 12, text: "明火炉放在屋檐下，下午三点以后没法用" }] } }),
  call("c4", "web", "码头仓库冬季用电须知", { output: { type: "links", links: [{ title: "临时用电安全指引", url: "https://example.com/power", text: "一路电同时接两件发热设备时，要给启动电流留出余量。" }, { title: "室内集市布置参考", url: "https://example.org/market", text: "主过道两侧错开放摊，排队不会堵住出口。" }] } }),
  call("c5", "command", "node 用电核算.mjs", { endedAt: ago(1500) + 8200, output: { type: "terminal", text: "\u001b[2m读入 6 个摊位\u001b[0m\n一路  林阿姨豆花 1000 瓦                 \u001b[32m1000 / 3000\u001b[0m\n二路  阿灿鱼丸 2200 瓦，晚风乐队 600 瓦   \u001b[33m2800 / 3000\u001b[0m\n\u001b[1m两路都在上限以内\u001b[0m\n" } }),
  call("c6", "edit", "摊位安排.md", { delta: { added: 4, removed: 3 }, output: { type: "diff", path: "摊位安排.md", before: "# 摊位\n\n1. 林阿姨豆花：门口左侧，一路电\n2. 小满花房：门口右侧\n3. 阿灿鱼丸：门外屋檐下，明火炉\n4. 木作小陈：中段靠墙\n\n主过道留 2 米。", after: "# 摊位\n\n1. 林阿姨豆花：门口左侧，一路电\n2. 小满花房：门口右侧，挨着水龙头\n3. 阿灿鱼丸：通风窗旁，电磁炉，二路电\n4. 木作小陈：中段靠墙\n5. 海边书摊：中段靠墙，离窗最远\n\n主过道留 2.4 米。" } }),
];
export const failedCall = call("c7", "command", "node 生成通知.mjs --排版 单页", { state: "failed", exitCode: 1, error: "找不到字体文件「思源宋体」，没有生成通知。", endedAt: ago(1500) + 3100, output: { type: "terminal", text: "读入模板\n\u001b[31m错误\u001b[0m  找不到字体文件「思源宋体」\n        at 载入字体 (排版.mjs:41)\n" } });

export const question: QuestionData = {
  id: "q1", from: lead, title: "阿灿的鱼丸报的是明火炉，仓库里不允许。怎么安排？", description: "其他摊位都已经排好，只差这一处。", state: "waiting", open: true, delegable: true,
  options: [{ id: "in", label: "留在室内，改用电磁炉", description: "要添一台，大约 260 元，下雨不受影响", recommended: true }, { id: "out", label: "放到门外屋檐下", description: "可以用明火，但去年下午三点下过雨" }, { id: "drop", label: "这次不请他", description: "" , disabled: "报名时已经答应过他" }],
};
export const permission: PermissionData = {
  id: "p1", from: writer, title: "把通知发给六位摊主", reason: "通知已经复核过，摊主需要在今天之内知道进场时间。", risk: "low", state: "waiting", deadline: opened + 9 * minute,
  call: { kind: "tool", name: "群发消息", target: "南湾冬集摊主群", input: { 收件人: ["林阿姨", "阿灿", "小陈", "海边书摊", "小满", "晚风乐队"], 标题: "南湾冬集进场通知", 附件: "通知.pdf" } },
};
export const risky: PermissionData = {
  id: "p2", from: site, title: "清空旧的摊位图文件夹", reason: "新图已经导出，旧图容易拿错。", risk: "high", warning: "文件夹里有 3 个文件没有备份，删掉就找不回来。", state: "waiting",
  call: { kind: "command", target: "rm -r 摊位图/旧版", input: "rm -r 摊位图/旧版" }, choices: [{ id: "once", label: "允许删除", description: "只这一次", effect: "allow" }, { id: "refuse", label: "不允许", effect: "refuse" }],
};

export const handoffItems: HandoffItem[] = [
  { id: "i1", kind: "file", label: "摊位安排.md", description: "第 3 版" }, { id: "i2", kind: "file", label: "场地约定.txt" }, { id: "i3", kind: "decision", label: "鱼丸留在室内，用电磁炉", description: "你定的" },
  { id: "i4", kind: "context", label: "去年堵过道和跳闸的经过" }, { id: "i5", kind: "open", label: "清场后押金多久退回" },
];
export const handoff: HandoffData = {
  id: "h1", from: lead, to: money, title: "把摊位安排算成一份预算", reason: "他算得细，去年的账也是他理的。", note: "只算这一天的花费。押金单独列，**不要**算进合计。", items: handoffItems, state: "returned", at: ago(1482), endedAt: ago(1466),
  outcome: "合计 **1,940 元**，另付押金 800 元。摊位都在室内，不用租雨棚，比去年少花 1,520 元。",
};
export const targets: SwitchTarget[] = [
  { who: money, description: "上次的预算是他做的", recommended: true }, { who: critic, description: "没有参与过，适合复核", misses: [{ id: "aside", label: "你和算筹单独说的话", description: "不在这段对话里" }] }, { who: site, description: "约 6 分钟后有空" }, { who: writer },
  { who: { id: "far", name: "远山", role: "资料", maker: "Meadow", model: "Mist", tone: 4 }, blocked: "额度用完了，14:00 恢复" }, { who: { id: "echo", name: "回声", role: "语音", maker: "Brook", model: "Spring", tone: 5 }, blocked: "这台电脑上没有装" },
  { who: { id: "snow", name: "初雪", role: "翻译", maker: "Grove", model: "Frost", tone: 6 } },
];
const carryKinds = { file: "file", context: "talk", decision: "decision", open: "rule", branch: "file" } as const;
export const carry: CarryItem[] = handoffItems.map(({ kind, ...item }) => ({ ...item, kind: carryKinds[kind] }));
export const review: ReviewData = {
  id: "r1", from: critic, subject: "给摊主的通知", state: "changes", at: ago(38), covered: ["六个摊位的位置和用电", "预算合计与押金", "进场和清场时间", "发给摊主的称呼"],
  summary: "内容齐全，有一处时间和场地约定对不上。",
  findings: [
    { id: "f1", weight: "must", title: "进场时间写早了半小时", description: "通知写的是早上 `8:00` 进场，场地约定是 `8:30` 之后。去年就有三位摊主在门口白等。", where: "通知.md 第 5 行", state: "open" },
    { id: "f2", weight: "should", title: "没有说明停车位置", description: "仓库门口只能临时停 10 分钟，搬完东西要挪走。", where: "通知.md 第 8 行", state: "open" },
    { id: "f3", weight: "note", title: "「敬请」用了两次", state: "fixed", reply: "已经去掉一处。" },
  ],
};

export const team: TeamMember[] = [
  { id: "lead", who: lead, state: "needs-you", part: "摊位安排", latest: "鱼丸摊放哪里，等你定", since: ago(6), progress: { done: 3, total: 5 } },
  { id: "site", who: site, state: "running", part: "画摊位图", latest: "正在标出两路电的插座", since: ago(4), unread: 2 },
  { id: "writer", who: writer, state: "waiting", part: "发通知", held: "要等复核意见改完", since: ago(12) },
  { id: "money", who: money, state: "done", part: "预算", latest: "合计 1,940 元，另付押金 800 元" },
  { id: "critic", who: critic, state: "done", part: "复核通知", latest: "有一处时间要改" },
];

const message = (id: string, from: Participant, text: string, minutes: number, more: Partial<Extract<ConversationEntry, { kind: "message" }>["message"]> = {}): ConversationEntry => ({ id, kind: "message", at: ago(minutes), message: { id, from, text, ...more } });

export const story: ConversationEntry[] = [
  message("m1", me, "定下南湾冬集的方案。地点是老码头仓库，摊主报名、去年的复盘和场地约定都附上了。\n\n我要两样东西：摊位和预算怎么安排，还有一页可以直接发给摊主的通知。", 1510, { attachments: [{ id: "a1", name: "摊主报名.csv", size: 1840, kind: "text" }, { id: "a2", name: "去年复盘.md", size: 5210, kind: "text" }, { id: "a3", name: "场地约定.txt", size: 620, kind: "text" }] }),
  { id: "t1", kind: "reasoning", at: ago(1509), reasoning: { id: "t1", from: lead, state: "done", startedAt: ago(1509), endedAt: ago(1509) + 11_000, text: "先看清三份材料里互相对不上的地方，再排摊位。\n\n- 用电：两路，每路 3,000 瓦。发热的两家不能放在同一路。\n- 明火：约定里写了室内不行，可是有一家报的是明火炉。\n- 去年堵过道，是因为下雨以后门外的摊位都挪进来。今年一开始就全放室内。" } },
  { id: "w1", kind: "work", at: ago(1508), work: { id: "w1", from: lead, calls } },
  message("m2", lead, "三份材料看完了，摊位可以这样排，从门口往里走：\n\n| 摊位 | 位置 | 用电 |\n| --- | --- | ---: |\n| 林阿姨豆花 | 门口左侧 | 一路 1,000 瓦 |\n| 小满花房 | 门口右侧，挨着水龙头 | 不用 |\n| 阿灿鱼丸 | 通风窗旁 | 二路 2,200 瓦 |\n| 木作小陈 | 中段靠墙 | 不用 |\n| 海边书摊 | 中段靠墙，离窗最远 | 不用 |\n| 晚风乐队 | 最里侧 | 二路 600 瓦 |\n\n主过道留 **2.4 米**，比约定的多一些，排队时不会堵住出口。\n\n去年的三个问题这样避开：\n\n1. 摊位全部放在室内，下雨不用临时挪。\n2. 两件发热的设备分在两路电上。\n3. 通知第一行就写进场时间。", 1506),
  { id: "u1", kind: "turn", at: ago(1505), turn: { id: "u1", from: lead, state: "done", startedAt: ago(1510), endedAt: ago(1505), ran: "Orchard Spring", changes: [{ path: "摊位安排.md", added: 4, removed: 3 }, { path: "用电核算.mjs", added: 31, removed: 0 }], facts: [{ label: "请求的档位", value: "Spring · 高" }, { label: "实际运行", value: "Spring · 高" }, { label: "读入", value: "18,420 字" }, { label: "写出", value: "2,106 字" }] } },
  message("m3", me, "过道再宽一点行不行？去年推婴儿车的人过不去。", 1500, { quote: { text: "主过道留 2.4 米，比约定的多一些", from: "青禾", message: "m2" } }),
  message("m4", lead, "可以留到 2.8 米。木作和书摊各往墙边收 20 厘米，桌子换成 60 厘米深的那种就够放。\n\n> 婴儿车加一个人并排走，大约要 1.4 米，两边对着走正好 2.8 米。", 1498, { version: { current: 2, count: 2 } }),
  { id: "h1", kind: "handoff", at: ago(1482), handoff },
  { id: "s1", kind: "step", at: ago(44), title: "方案写完，交给复核", state: "done" },
  { id: "r1", kind: "review", at: ago(38), review },
  { id: "x1", kind: "exchange", at: ago(35), exchange: { id: "x1", topic: "进场时间以哪份为准", state: "settled", outcome: "以场地约定的 8:30 为准，通知改掉。", lines: [
    { id: "x1a", from: critic, to: writer, kind: "finding", text: "通知写 8:00，约定写 8:30。你是从哪里看到 8:00 的？", at: ago(37) }, { id: "x1b", from: writer, to: critic, kind: "answer", text: "去年复盘里写的，当时场地方通融过一次。", at: ago(36) },
    { id: "x1c", from: critic, kind: "note", text: "那是去年的例外，今年的约定没有写。按 `8:30` 改吧。", at: ago(35) }, { id: "x1d", from: writer, text: "好，这就改。", at: ago(35) }] } },
  message("m5", lead, "通知按约定改成了 8:30。还剩一件事只有你能定，定完就能把通知发出去。", 8),
  { id: "q1", kind: "question", at: ago(6), question },
];
export const unread = "m5";

/** 更早的内容，分两次载入，第一次会失败，好看见失败的样子。 */
export const past: ConversationEntry[] = Array.from({ length: 8 }, (_, n) => {
  const minutes = 4400 - n * 30;
  return n % 2 ? message(`old${n}`, lead, ["老码头仓库能放下八个摊位，场地费 1,200 元，比会展中心少一半。", "19 号是周六，天气预报要到前五天才准，先按下雨准备。", "六位都回了，只有乐队问能不能早一点进场试音。", "记下了。材料齐了以后你一起发给我。"][(n - 1) / 2]!, minutes)
    : message(`old${n}`, me, ["今年冬集想换个室内的地方，帮我看看老码头仓库合不合适。", "日子定在 19 号行吗？", "摊主那边都问过了吗？", "先这样，报名表晚点给你。"][n / 2]!, minutes);
});

const at = (hours: number) => opened - hours * hour;
export const conversations: ConversationSummary[] = [
  { id: "market", title: "南湾冬集的摊位和通知", preview: "还剩一件事只有你能定，定完就能把通知发出去。", at: ago(6), state: "needs-you", unread: 2, project: "南湾", participants: [lead, site, money, critic] },
  { id: "poster", title: "冬集海报改成竖版", preview: "正在把乐队的演出时间排进去", at: ago(2), state: "running", project: "南湾", participants: [writer] },
  { id: "recipe", title: "姜茶的配比", preview: "一升水放 40 克老姜，红糖最后再加。", at: ago(150), pinned: true, project: "厨房" },
  { id: "lease", title: "看一遍新房子的租约", preview: "第七条的违约金比常见的高，建议先谈。", at: at(5), state: "done", unread: 1, project: "搬家", participants: [critic, money] },
  { id: "photo", title: "把旅行照片按地点分好", preview: "有 14 张没有地点信息，先单独放着。", at: at(7), state: "failed", project: "相册" },
  { id: "letter", title: "给物业写一封关于漏水的信", preview: "语气平和，但把时间和照片都列上。", at: at(26), draft: true, project: "搬家" },
  { id: "bike", title: "通勤路线", preview: "沿河那条慢 4 分钟，但是全程有树荫。", at: at(75) },
  { id: "long", title: "一个特别长的标题，用来看清楚在很窄的列表里它会怎么收起来，又怎么在需要时读到全文", preview: "标题会在一行里收住，停在上面能看到全文。", at: at(98), project: "厨房" },
  { id: "books", title: "冬天读什么", preview: "先从那本讲盐的历史的书开始。", at: at(24 * 12) },
  { id: "plants", title: "多肉为什么掉叶子", preview: "多半是浇水太勤，盆底也没有孔。", at: at(24 * 19), project: "阳台" },
  { id: "tea", title: "茶叶怎么存", preview: "离开光、热和冰箱里的味道。", at: at(24 * 47) }, { id: "sofa", title: "二手沙发值不值得买", preview: "弹簧还好，布套要重做。", at: at(24 * 80), project: "搬家" },
  { id: "old1", title: "去年冬集的复盘", preview: "下午三点下雨，门外五个摊位临时挪进仓库。", at: at(24 * 340), archived: true, project: "南湾" }, { id: "old2", title: "旧手机里的联系人", preview: "合并了 37 个重复的号码。", at: at(24 * 210), archived: true },
];
export const days = day;

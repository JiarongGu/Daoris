// 长问答的示例稿：一份整理报名的往来，有长提问、连着发的几句、多步过程、交接、没做成的一轮。全是写好的，不连任何服务。
import type { ConversationEntry, MessageData, Participant, ToolCallData } from "../types";
import { ago, critic, lead, me, money } from "./data";

type Said = Partial<MessageData>;
const say = (id: string, from: Participant, text: string, minutes: number, more: Said = {}): ConversationEntry => ({ id, kind: "message", at: ago(minutes), message: { id, from, text, ...more } });
const act = (id: string, kind: ToolCallData["kind"], target: string, minutes: number, more: Partial<ToolCallData> = {}): ToolCallData => ({ id, kind, target, state: "done", startedAt: ago(minutes), endedAt: ago(minutes) + 1300, ...more });
const lines = (n: number, one: string) => Array.from({ length: n }, (_, at) => `${at + 1}. ${one}`).join("\n");

const pasted = `下面是报名表里大家写的备注，原样贴过来，别漏：

周宁：带一位朋友，两个人想坐一起，离投影近一点。
陈默：腿刚拆石膏，要靠过道，最好不用上台阶。
林一：对花粉过敏，窗边那排摆了花的话请避开。
许言：要早走，八点半之前离场，坐门边不打扰别人。
苏禾：第一次来，想和爱讨论的人坐一桌。
顾南：带电脑记笔记，需要插座。
沈青：和顾南一起记，要挨着。
唐果：嗓子哑了，只听不说，分享环节别点到。
何川：可以帮忙签到，提前半小时到。
宋词：想坐前面，看不清投影上的小字。
江宁：没有要求，哪里都行。
叶舟：带了一把折叠椅，不够坐可以用。

另外场地说桌子是四人一张，一共六张，第一排两张离投影最近，插座只有靠墙那边的三张桌子有。`;

const plan = `座位排好了：十二个人坐五张桌，空出的一张放签到和茶水。**每条备注都有着落**，下面按桌说。

### 怎么坐

| 桌 | 位置 | 坐谁 | 为什么 |
| --- | --- | --- | --- |
| 一 | 第一排左 | 周宁、周宁的朋友、宋词 | 两位要坐一起，宋词要看清小字 |
| 二 | 第一排右，靠过道 | 陈默、江宁 | 不用上台阶，旁边留了放腿的地方 |
| 三 | 靠墙中 | 顾南、沈青、苏禾 | 有插座，苏禾和爱讨论的两位同桌 |
| 四 | 靠墙后 | 林一、唐果 | 离窗最远，也不容易被点到 |
| 五 | 门边 | 许言、何川、叶舟 | 早走和签到都方便 |

### 三处要当天留意

1. 窗台上的花搬到走廊。林一虽然坐得远，风一吹还是会过来。
2. 许言八点半走，分享的顺序里把他排在前两个。
3. 叶舟的折叠椅先放门后，第一桌多来人时再打开。

> 场地给的是六张四人桌，最多能坐二十四人。临时再来十个人也坐得下，不用另外借椅子。

### 签到表

座位写进了 \`座位.json\`。何川签到时用下面这段生成当天的名单，改了座位以后重新运行就行：

\`\`\`ts
// 按桌号排，同一桌里按姓名排，早走的人在名字后面标出来
import seats from "./座位.json" with { type: "json" };

const byTable = [...seats].sort((one, other) => one.table - other.table || one.name.localeCompare(other.name, "zh"));

for (const { table, name, leaves } of byTable) {
  console.log(\`第 \${table} 桌\\t\${name}\${leaves ? \`（\${leaves} 离场）\` : ""}\`);
}
\`\`\`

### 我替你定的一件事

苏禾写的是“想和爱讨论的人坐”，没有说是谁。我看了前两次的发言记录，顾南和沈青说得最多，所以放在一桌。要换人的话，江宁哪里都行，和她对调不影响别的桌。

还差一样：备注里没有写饮食忌口。茶点要是还没有订，最好在群里问一句。`;

const count = `账我核过了，茶点和材料一共 **372 元**，比上次多 46 元，多出来的是无糖那一份。

- 茶点十二人份：216 元
- 无糖点心两份：46 元
- 打印讲义和名牌：38 元
- 茶包和一次性杯：72 元

按每人 30 元收，正好收 360 元，还差 12 元。有两种补法：

1. 名牌改成手写，省 14 元，账就平了。
2. 每人收 31 元，不好找零，不建议。

场地费不在里面，上次说过由书店出。`;

export const reading: ConversationEntry[] = [
  say("q1", me, "周六的读书会要排座位。", 190),
  say("q2", me, pasted, 189, { attachments: [{ id: "a1", name: "报名表.csv", size: 2210, kind: "text", text: "姓名,人数,备注\n周宁,2,离投影近一点\n陈默,1,靠过道，不上台阶\n林一,1,对花粉过敏\n顾南,1,需要插座\n叶舟,1,自带折叠椅" }] }),
  say("q3", me, "排好以后给我一段能打印签到表的代码。", 189),
  { id: "t1", kind: "reasoning", at: ago(188), reasoning: { id: "t1", from: lead, state: "done", startedAt: ago(188), endedAt: ago(188) + 9000, text: "先把硬条件挑出来：插座、过道、花粉、早走。剩下的是愿望，能满足就满足。\n\n插座只有三张桌子有，所以先定记笔记的两位。" } },
  { id: "w1", kind: "work", at: ago(187), work: { id: "w1", from: lead, calls: [
    act("c1", "read", "报名/报名表.csv", 187, { output: { type: "text", text: lines(13, "姓名,人数,备注"), path: "报名表.csv" } }), act("c2", "read", "场地/平面图.md", 187, { output: { type: "text", text: lines(24, "桌子和插座的位置") } }),
    act("c3", "read", "记录/第七次.md", 187, { output: { type: "text", text: lines(62, "谁说了什么") } }), act("c4", "read", "记录/第八次.md", 187, { output: { type: "text", text: lines(58, "谁说了什么") } }), act("c5", "read", "记录/座位旧表.csv", 187, { output: { type: "text", text: lines(12, "上次坐在哪里") } }),
    act("c6", "search", "过敏", 186, { output: { type: "matches", total: 3, matches: [{ path: "报名/报名表.csv", line: 4, text: "林一,1,对花粉过敏" }, { path: "记录/第七次.md", line: 40, text: "窗边的百合让林一打了一晚上喷嚏" }] } }),
  ] } },
  say("n1", lead, "硬条件有四处，先排这四位，再填其余的人。", 186),
  { id: "w2", kind: "work", at: ago(185), work: { id: "w2", from: lead, calls: [
    act("c7", "command", "node 排座.mjs", 185, { state: "failed", exitCode: 1, problem: "第三桌坐了五个人，超过四个。", output: { type: "terminal", text: "读入 12 位\n\u001b[31m错误\u001b[0m  第三桌坐了五个人，超过四个\n" } }),
    act("c8", "edit", "排座.mjs", 185, { delta: { added: 6, removed: 2 }, output: { type: "diff", path: "排座.mjs", before: "const most = 5;\nplace(people);", after: "const most = 4;\nconst fixed = people.filter(needs);\nplace(fixed);\nplace(people.filter(one => !fixed.includes(one)));" } }),
    act("c9", "command", "node 排座.mjs", 184, { endedAt: ago(184) + 3400, output: { type: "terminal", text: "读入 12 位\n五张桌，每桌不超过四人\n\u001b[32m四处硬条件都满足\u001b[0m\n" } }), act("c10", "create", "座位.json", 184, { delta: { added: 14, removed: 0 } }),
  ] } },
  { id: "p1", kind: "permission", at: ago(184), permission: { id: "p1", from: lead, title: "把座位.json 放进共享文件夹", state: "allowed", answer: { label: "允许这一次" } } },
  say("a1", lead, plan, 183),
  { id: "u1", kind: "turn", at: ago(183), turn: { id: "u1", from: lead, state: "done", startedAt: ago(188), endedAt: ago(183), ran: "Orchard Spring", changes: [{ path: "排座.mjs", added: 6, removed: 2 }, { path: "座位.json", added: 14, removed: 0 }] } },

  say("q4", me, "茶点就让算盘去算吧，无糖的要两份。预算每人三十。", 150, { quote: { text: "备注里没有写饮食忌口。茶点要是还没有订，最好在群里问一句。", from: "青禾", message: "a1" } }),
  say("n2", lead, "好，把人数和忌口交给他，算完由望舒看一遍。", 149),
  { id: "h1", kind: "handoff", at: ago(149), handoff: { id: "h1", from: lead, to: money, title: "算一份读书会的茶点和材料", note: "十二人份，其中**两份无糖**。每人收 30 元，看够不够。", items: [{ id: "i1", kind: "file", label: "座位.json" }, { id: "i2", kind: "context", label: "上次的花费" }], state: "returned", at: ago(149), endedAt: ago(141), outcome: "一共 372 元，按每人 30 元收还差 12 元。" } },
  { id: "w3", kind: "work", at: ago(146), work: { id: "w3", from: money, calls: [act("d1", "read", "账本/第八次.csv", 146, { output: { type: "text", text: lines(9, "上次花了多少") } }), act("d2", "web", "茶点铺的价目", 145, { output: { type: "links", links: [{ title: "四时点心价目", url: "https://example.com/tea" }, { title: "无糖点心", url: "https://example.org/plain" }] } }), act("d3", "command", "node 合计.mjs", 144, { output: { type: "terminal", text: "合计 372\n" } })] } },
  { id: "t2", kind: "reasoning", at: ago(143), reasoning: { id: "t2", from: money, state: "done", startedAt: ago(143), endedAt: ago(143) + 6000, text: "差 12 元。要么省一点，要么多收一点，多收一元不好找零。" } },
  say("a2", money, count, 141),
  say("a3", critic, "数字对得上。提醒一处：名牌改成手写，何川要早到四十分钟才写得完，不是半小时。", 139),
  { id: "u2", kind: "turn", at: ago(139), turn: { id: "u2", from: lead, state: "done", startedAt: ago(150), endedAt: ago(139), ran: "Orchard Spring、Meadow Summer、Grove Autumn" } },

  say("q5", me, "名牌手写。顺便把讲义排成一页纸，双面打印。", 60),
  { id: "t3", kind: "reasoning", at: ago(60), reasoning: { id: "t3", from: lead, state: "done", startedAt: ago(60), endedAt: ago(60) + 4000, text: "原来的讲义有三页，要压到一页双面，字号不能小于十号。" } },
  { id: "w4", kind: "work", at: ago(59), work: { id: "w4", from: lead, calls: [act("e1", "read", "讲义.md", 59, { output: { type: "text", text: lines(88, "讲义正文") } }), act("e2", "command", "node 排版.mjs 讲义.md --双面", 58, { state: "failed", exitCode: 2, problem: "第二面多出七行，放不下。", output: { type: "terminal", text: "第一面 46 行\n第二面 53 行，最多 46 行\n" } })] } },
  { id: "u3", kind: "turn", at: ago(57), turn: { id: "u3", from: lead, state: "failed", startedAt: ago(60), endedAt: ago(57), problem: "第二面放不下。删七行，或者把字号调小一号。" } },
  say("q6", me, "删掉最后那段推荐书单，群里发就行。", 40),
  { id: "w5", kind: "work", at: ago(39), work: { id: "w5", from: lead, calls: [act("f1", "edit", "讲义.md", 39, { delta: { added: 0, removed: 9 } }), act("f2", "command", "node 排版.mjs 讲义.md --双面", 38, { output: { type: "terminal", text: "第一面 46 行\n第二面 44 行\n" } })] } },
  say("a4", lead, "放得下了，正好一张纸。书单另存成了 `推荐书单.md`，复制到群里就能用。", 38),
  { id: "u4", kind: "turn", at: ago(38), turn: { id: "u4", from: lead, state: "done", startedAt: ago(40), endedAt: ago(38), ran: "Orchard Spring", changes: [{ path: "讲义.md", added: 0, removed: 9 }] } },
];

/** 发一句话以后演的那一轮。 */
export const script = {
  thought: "他要的是当天照着做的东西，不是说明。按时间写，每一步说清是谁。\n\n先把已经定下的几件事找齐。",
  first: [{ kind: "read", target: "座位.json" }, { kind: "read", target: "讲义.md" }, { kind: "read", target: "账本/本次.csv" }, { kind: "read", target: "场地/约定.md" }, { kind: "search", target: "负责" }] as Partial<ToolCallData>[],
  aside: "人和东西都齐了，现在按时间排开。",
  second: [{ kind: "create", target: "当天流程.md", delta: { added: 32, removed: 0 } }] as Partial<ToolCallData>[],
  answer: `当天按下面走，每一步都写了是谁。你只需要在开场说两句话。

### 开始之前

- **14:20** 何川到场，写名牌。十二张大约要二十分钟。
- **14:30** 叶舟搬花，把窗台上的两盆放到走廊。
- **14:40** 茶点送到，无糖的两份放在第四桌。
- **14:50** 打开投影，字号调到最后一排也看得清。

### 读书会

- **15:00** 你开场：今天读哪一章，几点结束。
- **15:10** 许言和周宁先分享，因为许言要早走。
- **15:40** 分桌讨论，每桌推一位来说。唐果这次只听，不点名。
- **16:20** 休息十分钟，补茶水。
- **16:30** 各桌说一说，每桌五分钟。

### 结束以后

1. 顾南和沈青把笔记合成一份，晚上发到群里。
2. 何川收名牌，下次还能用。
3. 你把推荐书单发出去，内容已经写好了。

\`\`\`text
14:20  何川   名牌
14:30  叶舟   搬花
14:40  茶点   第四桌放无糖
15:00  你     开场
15:10  许言   第一个分享
\`\`\`

上面这一段可以直接贴进群里。时间都留了几分钟的余地，晚十分钟开始也来得及在五点前结束。`,
};

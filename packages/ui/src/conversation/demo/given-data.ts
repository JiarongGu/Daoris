// 交来的工作的示例稿：没有人坐在对面。任务说明开头，另一处对话中途来了一句话，做到一半换人接手，最后压缩了会话。全是写好的，不连任何服务。
import type { ConversationEntry, Participant, ToolCallData } from "../types";
import { ago, critic, lead, site, writer } from "./data";

const say = (id: string, from: Participant, text: string, minutes: number): ConversationEntry => ({ id, kind: "message", at: ago(minutes), message: { id, from, text } });
/** 没有名字可写的，名字就是它是什么。 */
const give = (id: string, as: string, asks: boolean, text: string, minutes: number, from: Participant = { id: as, name: as }): ConversationEntry =>
  ({ id, kind: "message", at: ago(minutes), message: { id, from, text, given: { as, asks } } });
const act = (id: string, kind: ToolCallData["kind"], target: string, minutes: number, more: Partial<ToolCallData> = {}): ToolCallData => ({ id, kind, target, state: "done", startedAt: ago(minutes), endedAt: ago(minutes) + 1600, ...more });
const over = (id: string, from: Participant, minutes: number, took: number, ran: string): ConversationEntry => ({ id, kind: "turn", at: ago(minutes), turn: { id, from, state: "done", startedAt: ago(minutes + took), endedAt: ago(minutes), ran } });

const brief = `把南湾冬集的进场安排写成一张摊主当天能照着做的单子。

**已经定下的**

- 早上 8:30 以后进场，10:00 开门，18:00 前清场
- 六个摊位全部在室内，两路电各不超过 3,000 瓦
- 停车只能停北门，南门留给行人

**要交回来的**

1. \`通知/进场安排.md\`，一页纸，按时间排
2. 每个摊位几点到、停在哪里、插哪一路电
3. 写不准的地方单独列出来，不要猜

摊主多数在手机上看，表格不要超过三列。去年的通知在 \`通知/去年.md\`，语气可以照着来，内容不要照抄。`;

const answer = `写好了，按时间排，一页能看完。**六个摊位都有到场时间、停车位置和插座**，电没有超。

### 几点到

| 时间 | 谁 | 停在哪里 |
| --- | --- | --- |
| 8:30 | 姜茶、烤红薯 | 北门 1、2 号 |
| 8:50 | 鱼丸、灯串 | 北门 1、2 号 |
| 9:10 | 手作、旧书 | 北门 3 号 |

分成三批，是因为北门一次只能停三辆。前一批卸完货把车开走，后一批再进来。

### 插哪一路电

- 一路：姜茶、烤红薯，合计 2,800 瓦
- 二路：鱼丸、灯串，合计 2,300 瓦

### 还有两处写不准

1. 旧书摊没有报车牌，北门的保安要提前登记。
2. 场地方没有说几点开暖气。手作摊的胶水低于 10 度干不了。`;

export const givenTalk: ConversationEntry[] = [
  give("g1", "任务说明", true, brief, 96),
  { id: "gt1", kind: "reasoning", at: ago(95), reasoning: { id: "gt1", from: writer, state: "done", startedAt: ago(95), endedAt: ago(95) + 8000, text: "先看停车位有几个。一次停不下六辆，就要分批。" } },
  { id: "gw1", kind: "work", at: ago(94), work: { id: "gw1", from: writer, calls: [act("ga1", "read", "南湾冬集/场地/北门停车说明.md", 94), act("ga2", "read", "南湾冬集/报名/摊主报名.csv", 94), act("ga3", "command", "node 排进场.mjs --每批 3", 93), act("ga4", "create", "南湾冬集/通知/进场安排.md", 92, { delta: { added: 41, removed: 0 } })] } },
  say("gs1", writer, answer, 91),
  over("gu1", writer, 91, 5, "Harbor Autumn"),
  give("g2", "来自另一处对话", true, "暖气问到了，场地方说 **8:00 开**，手作摊不用担心。另外旧书摊的车牌是南 B·3172，请补进去。", 64, site),
  { id: "gw2", kind: "work", at: ago(63), work: { id: "gw2", from: writer, calls: [act("gb1", "edit", "南湾冬集/通知/进场安排.md", 63, { delta: { added: 3, removed: 4 } })] } },
  say("gs2", writer, "补好了。写不准的两处都有了答案，那一节已经去掉。", 62),
  over("gu2", writer, 62, 2, "Harbor Autumn"),
  { id: "gh1", kind: "handoff", at: ago(40), handoff: { id: "gh1", from: writer, to: critic, title: "接着把通知核一遍", reason: "写和核最好不是同一位。", state: "accepted", at: ago(40) } },
  give("g3", "接手时的交代", false, "通知已经写完，还差核对。请对照场地约定和报名表，看时间、停车位和用电有没有写错。\n\n去年写错过一次进场时间，这里请多看一眼。", 40),
  { id: "gw3", kind: "work", at: ago(39), work: { id: "gw3", from: critic, calls: [act("gc1", "read", "南湾冬集/通知/进场安排.md", 39), act("gc2", "read", "南湾冬集/场地/场地约定.md", 39), act("gc3", "search", "进场", 38)] } },
  say("gs3", critic, "对过了，没有写错的地方。约定里写的是 8:30 **之后**，通知写的“8:30”容易被看成 8:30 整，我改成了“8:30 以后”。", 37),
  over("gu3", critic, 37, 3, "Grove Autumn"),
  { id: "gx1", kind: "step", at: ago(20), state: "done", title: "已压缩会话 · 用量从 61% 降到 9%" },
  give("g4", "回答", false, "摊主群里都收到了，没有人改时间。", 8, lead),
  say("gs4", critic, "好，这份单子就算定稿了。", 7),
  over("gu4", critic, 7, 1, "Grove Autumn"),
];

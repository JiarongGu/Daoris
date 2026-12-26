// 回信晚到的示例稿：前一问派出去的事，等人又问了两句才有回音。中间还有一条说不准回的是哪件事的回信。全是写好的，不连任何服务。
import type { ConversationEntry, Participant, Quote } from "../types";
import { ago, critic, lead, me, site, writer } from "./data";

const say = (id: string, from: Participant, text: string, minutes: number, quote?: Quote): ConversationEntry => ({ id, kind: "message", at: ago(minutes), message: { id, from, text, quote } });
const hand = (id: string, to: Participant, title: string, outcome: string, minutes: number, took: number): ConversationEntry =>
  ({ id, kind: "handoff", at: ago(minutes), handoff: { id, from: lead, to, title, state: "returned", outcome, at: ago(minutes), endedAt: ago(minutes - took), actions: ["open"] } });
/** `answers` 写它回的是哪张卡片；`null` 是知道它是回信，却说不准回的是哪一件。 */
const back = (id: string, from: Participant, answers: string | null, about: string | undefined, text: string, minutes: number): ConversationEntry =>
  ({ id, kind: "message", at: ago(minutes), message: { id, from, text, given: { as: "交回结果", answers, about } } });
const over = (id: string, minutes: number, took: number): ConversationEntry => ({ id, kind: "turn", at: ago(minutes), turn: { id, from: lead, state: "done", startedAt: ago(minutes + took), endedAt: ago(minutes), ran: "Orchard Spring" } });

const gate = "北门 8:00 开，一次停三辆。\n\n卸货不超过二十分钟，超过的要把车先开到对面。";
const answer = `问到了：**北门 8:00 开，一次停三辆**。

### 怎么排

六个摊位分两批，第一批 8:00 到 8:20，第二批 8:20 到 8:40。重的先进，姜茶和烤红薯排在第一批。

### 谁来带

第一批由场地方的人在门口指位置，第二批由我们自己带。门口只认名单，所以名单要在前一天晚上发过去。

### 还差一样

旧书摊没有报车牌。门口要提前登记，今天下班前得问到。`;

export const lateTalk: ConversationEntry[] = [
  say("lq1", me, "北门几点开，一次能停几辆？问一下场地方，回来把进场顺序排好。", 58),
  hand("lh1", site, "北门几点开、停几辆", gate, 57, 22),
  say("ls1", lead, "已经去问了，回信来了我再排。", 57), over("lt1", 57, 1),
  say("lq2", me, "海报上的字是不是太小了？", 50),
  hand("lh2", writer, "海报的字放大一档", "标题 96，正文 40，三米外看得清。", 49, 26),
  say("ls2", lead, "是小了，三米外看不清正文。我让主笔放大一档，改好再给你看。", 49), over("lt2", 49, 1),
  say("lq3", me, "姜茶的预算还剩多少？", 41),
  say("ls3", lead, "还剩 180 元，够再买一箱姜。杯子已经付过钱了，不在这里面。", 40), over("lt3", 40, 1),
  back("lb1", site, "lh1", "北门几点开、停几辆", gate, 35), say("ls4", lead, answer, 34), over("lt4", 34, 1),
  back("lb2", writer, "lh2", "海报的字放大一档", "标题 96，正文 40，三米外看得清。", 23), say("ls5", lead, "海报改好了，标题和正文都放大了一档，三米外看得清。", 22), over("lt5", 22, 1),
  say("lq4", me, "二十分钟是从开门算，还是从停好车算？", 14, { from: site.name, text: "卸货不超过二十分钟，超过的要把车先开到对面。", message: "lb1" }),
  say("ls6", lead, "从停好车算，门口的人会记时间。", 13), over("lt6", 13, 1),
  back("lb3", critic, null, undefined, "对过了，没有写错的地方。", 6), say("ls7", lead, "审阅说没有写错的地方。它没写明对的是哪一份，我去问清楚。", 5), over("lt7", 5, 1),
];

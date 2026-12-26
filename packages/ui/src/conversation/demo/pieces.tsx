// 每个组件单独的样子，和它们在各种状态下的样子。
import { useState, type ReactNode } from "react";
import { Button } from "../../foundation/button.tsx";
import { ActivityBar, ActivityTimeline, AttachmentChip, CompareAnswers, ConversationFlow, ConversationList, ConversationSkeleton, ConversationStateMark, ExchangeCard, HandoffCard, HandoffTrail, Message, ParticipantMark, ParticipantStack, PermissionCard, PlanList, Prose, QuestionCard, Reasoning, ReviewCard, TeamPanel, ToolCard, ToolGroup, TurnSummary,
  type ActivityData, type CompareData, type ConversationEntry, type HandoffData, type PermissionData, type QuestionData, type RunState } from "../index";
import { SwitchForm } from "../../operations/index.ts";
import { ago, calls, carry, conversations, critic, failedCall, handoff, lead, me, money, opened, permission, question, review, risky, site, targets, team, writer } from "./data";

const pause = (ms: number) => new Promise(resolve => setTimeout(resolve, ms));
type Say = (words: string) => void;

function Piece({ title, note, wide, children }: { title: string; note?: string; wide?: boolean; children: ReactNode }) {
  return <section className="du-conversation-demo-piece" data-wide={wide || undefined}><header><h3>{title}</h3>{note && <p>{note}</p>}</header><div>{children}</div></section>;
}
const Board = ({ children }: { children: ReactNode }) => <div className="du-conversation-demo-board">{children}</div>;

const rich = `排好了，有三处和去年不同。

### 摊位

1. 全部放在室内
   - 下雨不用临时挪
   - 门口留出 **2.8 米** 过道
2. 两件发热的设备分在两路电上

- [x] 核对用电
- [ ] 问场地方押金多久退

> 约定里写的是「不超过」，所以 3,000 瓦正好也可以。

| 哪一路 | 摊位 | 合计 |
| --- | --- | ---: |
| 一路 | 姜茶、烤红薯 | 2,800 瓦 |
| 二路 | 鱼丸、灯串 | 2,300 瓦 |

![南门入口](https://pictures.invalid/gate.jpg)

用电按下面这样算，结果写在 \`用电.json\`，说明见 [摊位安排](摊位安排.md)：

\`\`\`ts
// 每一路加起来不能超过上限
const limit = 3000;
export function check(stalls: Stall[]) {
  const total = stalls.reduce((sum, one) => sum + one.watts, 0);
  return { total, ok: total <= limit };
}
\`\`\``;

export function MessagesPage({ onSay }: { onSay: Say }) {
  const [version, setVersion] = useState(2), [text, setText] = useState("过道再宽一点行不行？去年推婴儿车的人过不去。"), [thinking, setThinking] = useState(true);
  return <Board>
    <Piece title="你说的话" note="把鼠标移上去能复制、编辑。编辑时 Enter 保存，Esc 取消，写上「失败」能看到没存成的样子。">
      <Message message={{ id: "a", from: me, text, at: ago(8), edited: text.includes("！"), version: { current: version, count: 3 } }} onVersion={(_, next) => setVersion(next)} onQuote={() => onSay("已引用")} onBranch={() => onSay("另开对话")} onEdit={async (_, next) => { await pause(600); if (next.includes("失败")) throw new Error("没存成，网络断开了"); setText(next); }} />
      <Message message={{ id: "b", from: me, text: "这两份也看一下。", at: ago(7), quote: { from: "青禾", text: "主过道留 2.4 米，比约定的多一些" }, attachments: [{ id: "1", name: "去年复盘.md", size: 5210, kind: "text" }, { id: "2", name: "场地照片.jpg", size: 3_420_000, kind: "image" }] }} onOpenAttachment={({ name }) => onSay(`打开 ${name}`)} />
    </Piece>
    <Piece title="还没到，和没送到" note="正在发送、排队、失败。重试时按钮原地转圈，不会按出两次。">
      <Message message={{ id: "c", from: me, text: "先别发通知。", state: "sending" }} /><Message message={{ id: "d", from: me, text: "发之前把停车也写上。", state: "queued" }} onCancel={() => pause(600)} />
      <Message message={{ id: "e", from: me, text: "名单以报名表为准。", state: "failed", problem: "网络断开了，你写的还在", at: ago(1) }} onRetry={async () => { await pause(900); throw new Error("还是没连上，稍后再试"); }} />
    </Piece>
    <Piece title="智能体说的话" note="标题、列表、任务、引用、表格、图片、代码和链接。外面的图片点一下才载入，这一张会载入失败。" wide><Message latest message={{ id: "f", from: lead, text: rich, at: ago(5) }} onRetry={() => pause(1200)} onQuote={() => onSay("已引用")} onBranch={() => onSay("另开对话")} onLink={href => onSay(`打开 ${href}`)} /></Piece>
    <Piece title="从别处交来的话" note="不是这里的人说的，也不是回答。上面写着它是什么；知道是谁交来的，就写上名字。">
      <Message message={{ id: "g1", from: { id: "brief", name: "任务说明" }, given: { as: "任务说明", asks: true }, at: ago(40), text: "把进场安排写成一张单子，摊主当天照着做。\n\n- 早上 8:30 以后进场\n- 停车只能停北门\n\n写不准的地方单独列出来。" }} onQuote={() => onSay("已引用")} />
      <Message message={{ id: "g2", from: site, given: { as: "来自另一处对话", asks: true }, at: ago(20), text: "暖气问到了，场地方说 **8:00 开**。" }} onQuote={() => onSay("已引用")} />
      <Message message={{ id: "g3", from: money, given: { as: "回答" }, state: "failed", problem: "它已经停下了", at: ago(3), text: "场地费不含暖气，另外算。" }} />
    </Piece>
    <Piece title="正在写、停下和中断"><Message message={{ id: "g", from: site, text: "插座在每根柱子的背面，离地 30 厘米，所以", state: "streaming" }} /><Message message={{ id: "h", from: writer, text: "南湾冬集，12 月 19 日周六，早上十点", state: "stopped" }} onRetry={() => pause(800)} /><Message message={{ id: "i", from: money, text: "场地费和押金要分开写，因为", state: "failed", problem: "服务断开了" }} onRetry={() => pause(800)} /></Piece>
    <Piece title="推理" note="思考时露出最后两行，说完收成一行。">
      <Button size="sm" onClick={() => setThinking(!thinking)}>{thinking ? "想完了" : "再想一遍"}</Button>
      <Reasoning reasoning={{ id: "r1", state: thinking ? "running" : "done", startedAt: opened, endedAt: thinking ? undefined : opened + 12_000, text: "先看清三份材料里互相对不上的地方。约定写着室内不能用明火，可是阿灿报的是明火炉。放到门外能用，但是去年下午三点下过雨，所以更稳的是换成电磁炉，再确认第二路电够不够。" }} />
      <Reasoning reasoning={{ id: "r2", state: "running", startedAt: opened }} /><Reasoning reasoning={{ id: "r3", state: "stopped", text: "想到一半，你按了停下。" }} /><Reasoning reasoning={{ id: "r4", state: "withheld" }} />
    </Piece>
    <Piece title="附件和身份"><div className="du-conversation du-conversation-demo-line"><AttachmentChip attachment={{ id: "1", name: "摊主报名.csv", size: 1840, kind: "text" }} onRemove={() => onSay("移除")} /><AttachmentChip attachment={{ id: "2", name: "录音.m4a", state: "loading" }} /><AttachmentChip attachment={{ id: "3", name: "名单.numbers", state: "failed", problem: "这种格式读不了" }} onRemove={() => onSay("移除")} /></div>
      <div className="du-conversation du-conversation-demo-line">{[me, lead, site, money, critic, writer].map(who => <ParticipantMark key={who.id} who={who} size="md" label />)}<ParticipantMark who={site} size="md" state="running" label /><ParticipantMark who={lead} size="md" state="needs-you" label /><ParticipantStack people={[lead, site, money, critic, writer, me]} /></div>
      <div className="du-conversation du-conversation-demo-line">{(["queued", "running", "waiting", "needs-you", "done", "failed", "stopped", "idle"] as RunState[]).map(state => <ConversationStateMark key={state} state={state} label size="lg" />)}</div></Piece>
  </Board>;
}

export function ToolsPage({ onSay }: { onSay: Say }) {
  const [asked, setAsked] = useState<PermissionData>(permission), [danger, setDanger] = useState<PermissionData>(risky), [question1, setQuestion] = useState<QuestionData>(question), [many, setMany] = useState<QuestionData>({ id: "q2", from: writer, title: "通知用哪几种方式发？", multiple: true, state: "waiting", options: [{ id: "chat", label: "群消息" }, { id: "sms", label: "短信", detail: "六条大约 0.6 元" }, { id: "paper", label: "打印贴在门口" }] });
  const permit = (set: (change: (now: PermissionData) => PermissionData) => void) => async ({ effect, choice, note }: { effect: "allow" | "refuse"; choice: string; note?: string }) => { await pause(700); set(now => ({ ...now, state: effect === "allow" ? "allowed" : "refused", answer: { label: effect === "refuse" ? "不允许" : choice === "session" ? "这次对话里都允许" : "允许这一次", note } })); };
  return <Board>
    <Piece title="一件事一张卡" note="点开看输入和结果。文件、命令、搜索、网页和改动各有各的样子。" wide>
      {[calls[0]!, calls[2]!, calls[4]!, calls[5]!].map(call => <ToolCard key={call.id} call={call} defaultOpen={call.kind === "edit"} onOpenTarget={target => onSay(`打开 ${target}`)} />)}
    </Piece>
    <Piece title="正在做、失败、不允许、停下">
      <ToolCard call={{ id: "s1", kind: "command", target: "node 导出摊位图.mjs", state: "running", startedAt: opened - 14_000, output: { type: "terminal", text: "读入底图\n画出 6 个摊位\n标注两路插座" } }} onStopCall={() => pause(900)} defaultOpen />
      <ToolCard call={failedCall} onRetryCall={async () => { await pause(900); throw new Error("字体还是没找到"); }} /><ToolCard call={{ id: "s2", kind: "delete", target: "摊位图/旧版", state: "refused" }} /><ToolCard call={{ id: "s3", kind: "web", target: "南湾天气", state: "stopped" }} onRetryCall={() => pause(700)} /><ToolCard call={{ id: "s4", kind: "tool", name: "日历", target: "19 日的安排", state: "queued" }} />
    </Piece>
    <Piece title="回复还没写完，文件已经改了" note="点文件名就地看改动，右边的按钮到旁边审阅。回复末尾列出文件以后，这几行让位。"><ToolGroup files going work={{ id: "w4", calls: [
      ...[...calls.slice(0, 3), calls.find(({ kind }) => kind === "edit")!].map((call, at) => ({ ...call, startedAt: opened - 14000 + at * 2000, endedAt: opened - 12400 + at * 2000 })),
      { id: "w4a", kind: "edit", target: "通知/进场通知.md", files: 3, state: "done", delta: { added: 12, removed: 2 }, output: { type: "diff", path: "通知/进场通知.md", before: "早上 8:00 进场", after: "早上 8:30 之后进场\n18:00 前清场" } },
      { id: "w4b", kind: "command", target: "node 用电核算.mjs", state: "running", startedAt: opened - 4000, output: { type: "terminal", text: "读入 6 个摊位\n" } }] }} onOpenChange={path => onSay(`审阅 ${path}`)} onOpenTarget={target => onSay(`打开 ${target}`)} /></Piece>
    <Piece title="一段工作收成一行" note="失败的那一条，收起来也看得见。"><ToolGroup work={{ id: "w1", calls }} /><ToolGroup work={{ id: "w2", calls: [...calls.slice(0, 3), failedCall] }} onRetryCall={() => pause(700)} /><ToolGroup work={{ id: "w3", calls: [...calls.slice(0, 2).map(call => ({ ...call, startedAt: opened - 9000, endedAt: opened - 7000 })), { id: "z", kind: "edit", target: "摊位安排.md", state: "running", startedAt: opened }] }} /></Piece>
    <Piece title="要你同意" note="焦点在卡片里时，按 1、2、3 也能选。"><PermissionCard permission={asked} onAnswer={permit(setAsked)} />{asked.state !== "waiting" && <Button size="sm" onClick={() => setAsked({ ...permission, state: "waiting" })}>再问一次</Button>}</Piece>
    <Piece title="有风险的操作" note="直接展开内容，不给突出的「允许」。"><PermissionCard permission={danger} onAnswer={permit(setDanger)} />{danger.state !== "waiting" && <Button size="sm" onClick={() => setDanger(risky)}>再问一次</Button>}<PermissionCard permission={{ ...permission, id: "p9", state: "expired" }} /></Piece>
    <Piece title="问你一件事" note="选一个，或者写一句，也可以让它定。"><QuestionCard question={question1} onAnswer={async answer => { await pause(600); setQuestion({ ...question, state: "answered", answer }); }} />{question1.state !== "waiting" && <Button size="sm" onClick={() => setQuestion(question)}>再问一次</Button>}</Piece>
    <Piece title="可以选多个"><QuestionCard question={many} onAnswer={async answer => { await pause(600); setMany({ ...many, state: "answered", answer }); }} /><QuestionCard question={{ ...question, id: "q3", state: "withdrawn" }} /></Piece>
  </Board>;
}

const states: Partial<HandoffData>[] = [{ state: "offered", outcome: undefined, endedAt: undefined, at: ago(1) }, { state: "working", outcome: undefined, endedAt: undefined, at: ago(4), progress: { done: 2, total: 5 } }, { state: "waiting", reason: "额度用完了 · 直到 14:00", outcome: undefined, endedAt: undefined, at: ago(9) }, { state: "returned" }, { state: "declined", outcome: "手上的账要到明天才能结，换个人更快。", items: [] , note: undefined },
  { state: "failed", outcome: "算到押金时停了，合计还没有出来。" }];
const compare: CompareData = { id: "c1", question: "鱼丸摊放室内还是门外？", answers: [
  { id: "a", from: lead, gist: "放室内，换电磁炉", duration: 14_000, text: "放室内。\n\n去年下午三点下雨，门外五个摊位临时往里挪，过道堵了二十分钟。添一台电磁炉 260 元，比再来一次便宜。" },
  { id: "b", from: money, gist: "放门外，省 260 元", duration: 9000, text: "放门外。\n\n屋檐有 1.8 米深，小雨淋不到。省下的 260 元可以多印一批通知。\n\n要是预报有大雨，就改到室内。" },
  { id: "c", from: critic, gist: "放室内，先核对用电", duration: 21_000, text: "放室内，但先确认一件事：第二路电已经有音箱 600 瓦，再加 2,200 瓦是 2,800 瓦，离上限只差 200 瓦。\n\n别再往这一路上接东西。" }] };

export function TeamworkPage({ onSay }: { onSay: Say }) {
  const [act, setAct] = useState<ActivityData>({ id: "act", who: site, state: "running", now: "正在标出两路电的插座", startedAt: opened - 74_000, queued: 1, plan: [{ id: "1", title: "量出柱子的位置", state: "done" }, { id: "2", title: "画六个摊位", state: "done" }, { id: "3", title: "标出插座", state: "running", now: "第二路还差两个" }, { id: "4", title: "导出图片", state: "queued" }],
    steps: [{ id: "a", title: "读场地约定", state: "done", startedAt: opened - 74_000, endedAt: opened - 70_000 }, { id: "b", title: "画底图", state: "done", startedAt: opened - 70_000, endedAt: opened - 32_000 }, { id: "c", title: "标插座", state: "running", startedAt: opened - 32_000, children: [{ id: "d", title: "一路", state: "done" }, { id: "e", title: "二路", state: "running", who: site }] }] });
  const [picked, setPicked] = useState<string>(), [reviewed, setReviewed] = useState(review), [member, setMember] = useState<string>();
  return <Board>
    <Piece title="运行活动" note="一行说清正在做什么。点开看计划和过程，停下时先告诉你正在停。" wide>
      <ActivityBar activity={act} defaultOpen onStop={async () => { await pause(1100); setAct({ ...act, state: "stopped", now: "停在标插座这一步", endedAt: Date.now() }); }} />{act.state === "stopped" && <Button size="sm" onClick={() => setAct({ ...act, state: "running", now: "正在标出两路电的插座", endedAt: undefined })}>接着做</Button>}
      <ActivityBar activity={{ id: "x", who: lead, state: "needs-you", now: "鱼丸摊放哪里，等你定", startedAt: ago(6) }} onAnswer={() => onSay("跳到那个问题")} onStop={() => pause(500)} /><ActivityBar activity={{ id: "y", who: money, state: "reconnecting", now: "", startedAt: ago(1) }} /><ActivityBar activity={{ id: "z", who: writer, state: "failed", now: "通知没有生成", problem: "找不到字体文件", startedAt: ago(3), endedAt: ago(2) }} onRetry={() => pause(900)} />
    </Piece>
    <Piece title="过程"><ActivityTimeline steps={[...["读三份材料", "核对用电", "排摊位", "算预算", "写通知"].map((title, n) => ({ id: `s${n}`, title, state: "done" as const, who: [lead, lead, site, money, writer][n]!, startedAt: ago(60 - n * 8), endedAt: ago(54 - n * 8) })), { id: "s5", title: "复核通知", detail: "进场时间写早了半小时", state: "failed", who: critic, startedAt: ago(12), endedAt: ago(10) }, { id: "s6", title: "改通知", state: "running", who: writer, startedAt: ago(4) }, { id: "s7", title: "发给摊主", state: "queued" }]} /></Piece>
    <Piece title="一轮结束"><TurnSummary turn={{ id: "1", state: "done", startedAt: ago(5), endedAt: ago(1), ran: "Orchard Spring", changes: [{ path: "摊位安排.md", added: 4, removed: 3 }, { path: "通知.md", added: 12, removed: 0 }], facts: [{ label: "请求的档位", value: "Spring · 高" }, { label: "实际运行", value: "Spring · 中" }] }} defaultOpen onOpenChange={path => onSay(`查看 ${path}`)} /><TurnSummary turn={{ id: "2", state: "stopped", startedAt: ago(3), endedAt: ago(2) }} onRetry={() => pause(700)} /><TurnSummary turn={{ id: "3", state: "failed", problem: "今天的额度用完了，14:00 恢复" }} onRetry={() => pause(700)} />
      <PlanList plan={[{ id: "1", title: "排摊位", state: "done" }, { id: "2", title: "写通知", state: "running", now: "正在写停车提醒" }, { id: "3", title: "发出去", state: "queued" }]} /></Piece>
    <Piece title="交接" note="等接手、正在做、停着等、交回、没有接、没做成。每一步都是同样高的一行。" wide>{states.map((state, n) => <HandoffCard key={n} handoff={{ ...handoff, ...state, id: `h${n}` }} onAct={async one => { await pause(600); onSay(`按了 ${one}`); }} onOpenItem={({ label }) => onSay(`打开 ${label}`)} />)}</Piece>
    <Piece title="交给别人" note="方向键选人，Ctrl+Enter 交出去。"><SwitchForm from={lead} targets={targets} items={carry} onSwitch={async ({ to, plan }) => { await pause(800); if (to === "critic") throw new Error("望舒刚刚接了别的活，换个人试试"); onSay(`交给 ${targets.find(({ who }) => who.id === to)?.who.name}，带上 ${Object.values(plan).filter(way => way !== "leave").length} 样`); }} /></Piece>
    <Piece title="经手的人和成员"><HandoffTrail current="3" onOpen={({ who }) => onSay(`打开${who.name}那一段`)} stops={[{ id: "1", who: lead, title: "排摊位", state: "done", startedAt: ago(90), endedAt: ago(62) }, { id: "2", who: money, title: "算预算", state: "done", startedAt: ago(62), endedAt: ago(48) }, { id: "3", who: writer, title: "写通知", state: "running", startedAt: ago(12) }, { id: "4", who: critic, title: "复核", state: "queued" }]} />
      <TeamPanel members={team} current={member} onOpen={({ id }) => setMember(id)} onSay={async (_, text) => { await pause(500); onSay(`已送到：${text}`); }} onStop={() => pause(700)} menu={({ who }) => [{ id: "handoff", label: "交给别人", icon: "swap", onSelect: () => onSay(`换掉${who.name}`) }]} /><TeamPanel members={[]} /></Piece>
    <Piece title="复核意见" note="去看、让他改、不用改。改完会自己移到已处理里。"><ReviewCard review={reviewed} onFinding={async (id, one, note) => { if (one === "show") return onSay("跳到通知第 5 行"); await pause(500); const set = (state: "fixing" | "fixed" | "dismissed" | "open", reply?: string) => setReviewed(now => ({ ...now, findings: now.findings.map(find => find.id === id ? { ...find, state, reply } : find) })); if (one === "dismiss") set("dismissed", note); else if (one === "reopen") set("open"); else { set("fixing"); setTimeout(() => set("fixed", "已经改好。"), 2200); } }} />
      <ReviewCard review={{ id: "ok", from: critic, subject: "预算", state: "passed", findings: [], covered: ["每一项的单价", "合计", "押金没有算进去"] }} /></Piece>
    <Piece title="智能体之间的往来"><ExchangeCard exchange={{ id: "e", topic: "第二路电还能不能再接", state: "open", lines: [{ id: "1", from: site, to: money, kind: "ask", text: "音箱换成 800 瓦的话，第二路就正好 3,000 瓦，行不行？", at: ago(4) }, { id: "2", from: money, to: site, kind: "answer", text: "账上没差别。但启动那一下会超，换不换要问**青禾**。", at: ago(3) }] }} defaultOpen /></Piece>
    <Piece title="同一个问题，几份回答" note="宽的时候并排，窄的时候切换。" wide><CompareAnswers compare={{ ...compare, picked }} onPick={async id => { await pause(500); setPicked(id); }} /></Piece>
  </Board>;
}

const hundreds: ConversationEntry[] = Array.from({ length: 600 }, (_, n) => n % 2 ? { id: `n${n}`, kind: "message", at: ago(2400 - n * 4), message: { id: `n${n}`, from: n % 6 === 1 ? site : lead, text: `第 ${(n + 1) / 2} 个回答。\n\n${"摊位之间留出半米，桌布垂到地面，下面放纸箱。".repeat(1 + n % 4)}` } } : { id: `n${n}`, kind: "message", at: ago(2400 - n * 4), message: { id: `n${n}`, from: me, text: `第 ${n / 2 + 1} 个问题：${["先摆哪一家？", "电够不够？", "雨棚还要不要？"][n / 2 % 3]}` } });
const awkward = `一个没有空格的地址：https://example.com/${"很长的路径".repeat(14)}/index\n\n\`${"longidentifier_".repeat(12)}\`\n\n${"没有标点的一长串".repeat(20)}\n\n<script>alert("这行只会显示成文字")</script>\n\n[这个链接不会执行](javascript:alert(1))，表格也能横着滚：\n\n| ${Array.from({ length: 9 }, (_, n) => `第 ${n + 1} 列`).join(" | ")} |\n|${" --- |".repeat(9)}\n| ${Array.from({ length: 9 }, () => "一格里的内容").join(" | ")} |`;

export function EdgesPage({ onSay }: { onSay: Say }) {
  const frame = (children: ReactNode) => <div className="du-conversation-demo-frame">{children}</div>;
  return <Board>
    <Piece title="正在打开">{frame(<ConversationSkeleton />)}</Piece>
    <Piece title="没打开">{frame(<ConversationFlow entries={[]} status="failed" problem="保存对话的文件夹现在读不到。" onReload={() => onSay("重新打开")} />)}</Piece>
    <Piece title="还没有内容">{frame(<ConversationFlow entries={[]} />)}</Piece>
    <Piece title="600 条消息" note="离开底部后出现回到最新的按钮，看不见的部分不排版。">{frame(<ConversationFlow entries={hundreds} />)}</Piece>
    <Piece title="列表：载入、失败、空" wide><div className="du-conversation-demo-three">{frame(<ConversationList items={[]} status="loading" onOpen={() => {}} />)}{frame(<ConversationList items={[]} status="failed" problem="读不到保存的位置。" onReload={() => onSay("重新载入")} onOpen={() => {}} />)}{frame(<ConversationList items={[]} onOpen={() => {}} onCreate={() => onSay("新对话")} />)}</div></Piece>
    <Piece title="列表：两行、按项目、没找到" wide><div className="du-conversation-demo-three">{frame(<ConversationList items={conversations} preview onOpen={() => {}} current="lease" />)}{frame(<ConversationList items={conversations} groupBy="project" size="small" onOpen={() => {}} most={2} />)}{frame(<ConversationList items={conversations} query="不存在的词" onQueryChange={() => onSay("由外面决定搜什么")} onOpen={() => {}} />)}</div></Piece>
    <Piece title="难缠的内容" note="长地址、长标识、不停顿的句子、像代码的 HTML。" wide><Prose text={awkward} onLink={href => onSay(`链接指向 ${href.slice(0, 40)}`)} /></Piece>
    <Piece title="很长的一句话"><Message message={{ id: "long", from: me, at: ago(1), text: Array.from({ length: 34 }, (_, n) => `${n + 1}. 摊位要往里收一点，桌布垂到地面。`).join("\n") }} /></Piece>
    <Piece title="很窄的地方"><div className="du-conversation-demo-narrow"><PermissionCard permission={{ ...permission, id: "n" }} onAnswer={() => pause(400)} size="small" /><HandoffCard handoff={handoff} size="small" onAct={() => pause(400)} /><ToolCard call={calls[5]!} size="small" /></div></Piece>
  </Board>;
}

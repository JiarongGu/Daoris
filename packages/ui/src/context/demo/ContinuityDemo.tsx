import { useState } from "react";
import { Button } from "../../foundation/Button.tsx";
import { StatementConflict, RepeatQuestion, StandingAnswers } from "../continuity/Answers.tsx";
import { DecisionLog, DecisionNotice } from "../continuity/Decisions.tsx";
import { ContinuityBrief, ContinuityTimeline, RecallSearch } from "../continuity/Recall.tsx";
import type { Decision, RecallHit, StandingAnswer } from "../continuity/types.ts";
import { matches } from "../core/text.ts";
import { ago, checker, day, he, me, scopes, su, writer } from "./data.ts";
import { Callout } from "../../foundation/Feedback.tsx";
import { Piece, useStand } from "./Kit.tsx";

const first: Decision[] = [
  { id: "d1", topic: "纸张", statement: "内页用 120 克胶版纸，封面用 250 克", reason: "孩子要在上面画画，涂布纸不吃铅笔。", by: me, at: ago(18 * day), scope: scopes[1], replaces: "d0", origin: { id: "o", kind: "conversation", title: "和印厂确认纸张" }, rejected: [{ text: "157 克涂布纸", reason: "颜色好，但不能写字" }, { text: "全部用再生纸", reason: "蓝色会发灰" }], affects: [{ id: "a", kind: "task", title: "第二章插图" }, { id: "b", kind: "task", title: "印厂交付清单" }] },
  { id: "d0", topic: "纸张", statement: "内页用 157 克涂布纸", reason: "颜色还原最好。", status: "superseded", by: su, at: ago(48 * day) },
  { id: "d2", topic: "读者", statement: "只写给六到十岁的孩子，大人的说明另起一栏", by: me, at: ago(62 * day), scope: scopes[1], reason: "一段话同时照顾两种人，两边都读不顺。" },
  { id: "d3", topic: "票价", statement: "手册里不印票价，只印二维码", status: "questioned", question: "二维码在试印时太小，三成手机扫不出来。要不要改成直接印价格？", by: he, at: ago(33 * day), scope: scopes[1] },
  { id: "d4", topic: "封底", statement: "封底放园区地图", status: "proposed", by: writer, at: ago(1 * day), reason: "两种印法差 0.4 元一本。" },
  { id: "d5", topic: "落款", statement: "冬季号换用“风过松枝”", status: "withdrawn", by: writer, at: ago(52 * day) },
];

const hits: RecallHit[] = [
  { id: "h1", kind: "conversation", title: "花房通风改造", text: "天窗开到三十度的时候风最顺，再大雨会飘进来。那就定三十度，冬天减半。", locator: "第 31 条消息", at: ago(70 * day), by: me, place: "自然馆网站与小程序" },
  { id: "h2", kind: "decision", title: "花房天窗", text: "天窗开三十度，冬季十五度。", at: ago(70 * day), place: "自然馆网站与小程序" },
  { id: "h3", kind: "work", title: "花房通风说明牌", text: "天窗的角度会随季节变化：夏天三十度，冬天十五度。", at: ago(61 * day), by: writer, used: true },
  { id: "h4", kind: "memory", title: "记忆", text: "翠鸟那一页放在第二章最后", at: ago(1.1 * day), place: "春季导览手册" },
  { id: "h5", kind: "knowledge", title: "馆藏图片说明", text: "翠鸟悬停在水面上方约一米，头朝下，正准备入水。", locator: "NH-0412", at: ago(20) },
];

export function ContinuityDemo() {
  const { act, say, status, stage, retry } = useStand();
  const [decisions, setDecisions] = useState(first);
  const [answers, setAnswers] = useState<StandingAnswer[]>([
    { id: "q1", question: "错别字和标点要不要先问？", answer: "直接改，最后告诉我改了几处", used: 41, usedAt: ago(5 * 60), scope: scopes[0] },
    { id: "q2", question: "图片超过 10 MB 怎么办？", answer: "自动压到 3 MB，原图留在共享盘", used: 12, usedAt: ago(3 * day), scope: scopes[1] },
  ]);
  const [settled, setSettled] = useState<string>();
  const [asked, setAsked] = useState<string>();
  const [warned, setWarned] = useState<string>();
  const [used, setUsed] = useState<string[]>([]);
  const change = (id: string, next: Partial<Decision>) => setDecisions((old) => old.map((each) => (each.id === id ? { ...each, ...next } : each)));
  const empty = stage === "empty";
  return (
    <>
      <Piece wide name="ContinuityBrief" note="隔几天回来先看这个">
        <ContinuityBrief away={4.2 * day * 60_000} onOpen={(item) => say(`onOpen(${item.title})`)} onResume={() => act("onResume()")} onSeen={() => say("onSeen()")} {...(empty ? {} : {
          text: "第二章写到第五页，周五能给你第一稿。印厂催封底，这件事只有你能定。",
          needs: [{ id: "1", title: "封底要不要放园区地图", note: "每本多 0.4 元", at: ago(46), by: checker }, { id: "2", title: "票价改印数字还是保留二维码", at: ago(day) }],
          done: [{ id: "3", title: "核对开放时间与票价", by: checker, at: ago(5 * 60) }, { id: "4", title: "蝴蝶那一页的插图说明", by: writer, at: ago(2 * day) }, { id: "5", title: "孩子会问的二十个问题", at: ago(2.5 * day) }, { id: "6", title: "第一章终稿", at: ago(3 * day) }, { id: "7", title: "封面三个方案", at: ago(3.5 * day) }],
          changed: [{ id: "8", title: "成人票价", from: "40 元", to: "45 元", note: "官网公告", at: ago(120) }, { id: "9", title: "付印日期", from: "三月十五日", to: "三月十八日", by: su, at: ago(day) }],
          moving: [{ id: "10", title: "第二章“湿地的早晨”", note: "第五页", by: writer }],
        })} />
      </Piece>
      <Piece wide name="DecisionNotice" note="目的 11：动手之前发现和以前定的不一样">
        {warned ? <Callout size="sm" tone="success" actions={<Button size="sm" onClick={() => setWarned(undefined)}>重来</Button>}>{warned}</Callout>
          : <DecisionNotice decision={first[0]!} proposal="给印厂的清单里，内页写成了 157 克涂布纸" onOpen={() => say("onOpen()")} onFollow={async () => { await act("onFollow()"); setWarned("照原来的办：120 克胶版纸。"); }} onChange={async () => { await act("onChange()"); setWarned("决定已改成 157 克涂布纸，影响到两件工作。"); }} onOnce={async () => { await act("onOnce()"); setWarned("只这一次例外，原来的决定不变。"); }} />}
      </Piece>
      <Piece name="RepeatQuestion" note="目的 6：同一个问题不再问第三遍">
        {asked ? <Callout size="sm" tone="success" actions={<Button size="sm" onClick={() => setAsked(undefined)}>重来</Button>}>{asked}</Callout> : (
          <RepeatQuestion question="图注里要不要写学名？" by={writer} why="这一页有两种长得很像的蝴蝶" answers={[{ id: "1", text: "不写，正文里已经有了", at: ago(9 * day), origin: { id: "o", kind: "conversation", title: "蝴蝶那一页的插图说明" } }, { id: "2", text: "写，用小一号的字", at: ago(44 * day) }]} onOpenOrigin={(origin) => say(`onOpenOrigin(${origin.title})`)}
            onReuse={async (answer, always) => { await act(`onReuse(${always ? "以后都这样" : "这一次"})`); setAsked(always ? "以后都不写学名，不再来问。" : "这次不写学名。"); if (always) setAnswers((old) => [{ id: crypto.randomUUID(), question: "图注里要不要写学名？", answer: answer.text, used: 0, scope: scopes[1] }, ...old]); }}
            onAnswer={async (text, always) => { await act(`onAnswer(${text})`); setAsked(`已回答：${text}`); if (always) setAnswers((old) => [{ id: crypto.randomUUID(), question: "图注里要不要写学名？", answer: text, used: 0 }, ...old]); }} />
        )}
      </Piece>
      <Piece name="StandingAnswers" note="替你答过多少次，随时收回">
        <StandingAnswers answers={empty ? [] : answers} onEdit={async (each, answer) => { await act("onEdit()", 300); setAnswers((old) => old.map((one) => (one.id === each.id ? { ...one, answer } : one))); }} onStop={async (each) => { await act("onStop()", 300); setAnswers((old) => old.filter((one) => one.id !== each.id)); }} />
      </Piece>
      <Piece wide name="ConflictResolver" note="数字键直接选；也可以写清各自什么时候适用">
        {settled ? <Callout size="sm" tone="success" actions={<Button size="sm" onClick={() => setSettled(undefined)}>重来</Button>}>{settled}</Callout> : (
          <StatementConflict affected={5} suggestion={{ id: "b", reason: "B 来自今天更新的官方公告，A 是九天前读到的旧版本。" }} onLater={() => say("onLater()")} onOpenOrigin={(origin) => say(`onOpenOrigin(${origin.title})`)} onSettle={async (answer) => { await act(`onSettle(${answer.kind})`); setSettled(answer.kind === "pick" ? "已经定下，另一条标成被取代。" : answer.kind === "both" ? "两条都留着，各自写明了场合。" : `以后按“${answer.text}”来。`); }}
            claims={[{ id: "a", text: "手册的成人票价写 40 元", by: checker, at: ago(9 * day), used: 5, scope: scopes[1], origin: { id: "1", kind: "web", title: "开放时间与票价公告（旧）", missing: true } }, { id: "b", text: "成人票价写 45 元", by: checker, at: ago(120), used: 0, scope: scopes[1], origin: { id: "2", kind: "web", title: "开放时间与票价公告", quote: "自三月一日起，成人票调整为 45 元。" } }]} />
        )}
      </Piece>
      <Piece wide name="DecisionLog" note="同一议题的旧决定收在新的下面；“需要你看”只留待定和有疑问的">
        <DecisionLog decisions={stage === "ready" ? decisions : []} loading={status === "loading"} error={status === "error" ? "决定簿暂时读不到。" : undefined} onRetry={retry} onAdd={() => say("onAdd()")} onChange={(each) => say(`onChange(${each.topic})`)} onQuestion={(each) => change(each.id, { status: "questioned", question: "想再确认一下" })} onConfirm={async (each) => { await act("onConfirm()", 300); change(each.id, { status: "standing", question: undefined }); }} onWithdraw={async (each) => { await act("onWithdraw()"); change(each.id, { status: "withdrawn" }); }} onOpenOrigin={(origin) => say(`onOpenOrigin(${origin.title})`)} />
      </Piece>
      <Piece wide name="RecallSearch" note="试试“三十度”“翠鸟”，或者一个找不到的词；Ctrl+回车带进对话">
        <RecallSearch acrossProjects defaultQuery="三十度" onOpen={(hit) => say(`onOpen(${hit.title})`)} onUse={async (hit) => { await act(`onUse(${hit.title})`, 300); setUsed((old) => [...old, hit.id]); }}
          onSearch={async (query, { everywhere }) => { await act(`onSearch(${query})`, 350); return hits.filter((hit) => (everywhere || hit.place !== "春季导览手册") && matches(query, hit.title, hit.text)).map((hit) => ({ ...hit, used: hit.used || used.includes(hit.id) })); }} />
      </Piece>
      <Piece wide name="ContinuityTimeline" note="停了很久的地方会标出来">
        <ContinuityTimeline onOpen={(each) => say(`onOpen(${each.title})`)} milestones={empty ? [] : [
          { id: "1", kind: "started", title: "手册立项", at: ago(96 * day), by: me }, { id: "2", kind: "decision", title: "只写给六到十岁的孩子", at: ago(62 * day), by: me }, { id: "3", kind: "milestone", title: "目录和分页定稿", at: ago(60 * day) },
          { id: "4", kind: "learned", title: "先让孩子试读，再定稿", note: "第一章试读之后", at: ago(36 * day), by: writer }, { id: "5", kind: "correction", title: "落款改回“风过白桦”", note: "冬季号用错了两次", at: ago(20 * day), by: me }, { id: "6", kind: "decision", title: "内页改用 120 克胶版纸", at: ago(18 * day), by: me }, { id: "7", kind: "handover", title: "第二章由松萝接手", at: ago(2 * day), by: writer },
        ]} />
      </Piece>
    </>
  );
}

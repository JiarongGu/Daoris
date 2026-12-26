// 各种处境：正常之外的样子都摆出来。空的、正在读的、坏了的、写得特别长的、不能按的，各自该说什么。
import { useState, type ReactNode } from "react";
import {
  AlertCenter, BackgroundList, BatonTrack, CheckpointList, CrewBoard, CrewLine, LimitMeter, LinkBanner, LoopNotice, PairingCard, PhaseTag, PlaceList, RecoveryPanel, RemotePanel, RepairRounds, ResourcePanel, ReviewGate, RuleField, RunControls, RunList, RunNotice,
  ScheduleList, SetupProgress, StageTrack, TakeoverBar, AccountCard, RelayDialog, RelayPanel, UpcomingRuns, type Attempt, type Phase, type RunData, type ScheduleRule,
} from "../index.ts";
import { CarryList } from "../switching/Switch.tsx";
import { phaseActs } from "./host.ts";
import { Button } from "../parts/shared.ts";
import { carryItems, carryPlans, crewAgents, critic, lead, money, placeOf, places, seedFailure, seedRoles, seedSchedules, setupSteps, site, writer } from "./data.ts";

const wait = (ms: number) => new Promise<void>((resolve) => setTimeout(resolve, ms));
const fail = (text: string) => () => wait(900).then(() => { throw new Error(text); });
const minute = 60_000, hour = 60 * minute, day = 24 * hour;

const phases: Phase[] = ["queued", "starting", "running", "waiting", "needs-you", "pausing", "paused", "limited", "manual", "moving", "recovering", "stopping", "done", "failed", "stopped"];
const noop = () => {};
const every = { onStart: noop, onPause: noop, onResume: noop, onStop: noop, onTakeOver: noop, onGiveBack: noop, onMove: noop, onSwitch: noop, onRetry: noop, onArchive: noop };

function Chapter({ id, title, children }: { id: string; title: string; children: ReactNode }) {
  return <section id={`operations-${id}`} className="du-operations-demo-chapter" aria-label={title}><h2>{title}</h2><div>{children}</div></section>;
}

function Sample({ title, note, wide, children }: { title: string; note?: string; wide?: boolean; children: ReactNode }) {
  return <figure className="du-operations-demo-sample" data-wide={wide || undefined}><figcaption><b>{title}</b>{note && <span>{note}</span>}</figcaption><div>{children}</div></figure>;
}

function Relaying() {
  const [open, setOpen] = useState(false);
  return <><Button onClick={() => setOpen(true)}>换一个接着做</Button><RelayDialog open={open} onOpenChange={setOpen} onRelay={() => wait(600).then(() => setOpen(false))} first={{ label: "先让它停一下", run: () => wait(400) }}
    panel={{ who: lead, now: "Orchard · Summer", next: [{ id: "3", name: "Brook · Autumn", state: "ready" }], keeps: [{ id: "talk", icon: "chat", label: "这段对话" }], leaves: [{ id: "thought", icon: "circleDashed", label: "没有写出来的想法" }] }} /></>;
}

const chapters = [["runs", "运行"], ["background", "后台与地点"], ["people", "接手与编队"], ["time", "定时"], ["remote", "遥控"], ["limits", "额度"], ["quality", "质量"], ["alerts", "通知与恢复"]] as const;

export function StateGallery() {
  // 打开这一页的那一刻。样例里的“三分钟前”都从这里算。
  const [now] = useState(() => Date.now()), [rule, setRule] = useState<ScheduleRule>({ kind: "monthly", days: [31, -1], times: ["09:00", "18:00"] }), [room, setRoom] = useState(60_000);
  const long: RunData = { id: "long", title: "把三年里所有摊主发来的消息按人、按年份、按说的是什么事分开，合并重复的，再把还没有回的单独列一张表出来给我", phase: "running", who: { ...lead, name: "名字特别特别长的一位帮手", model: "A-very-long-model-name-that-never-breaks-2026-12" }, now: "正在读 https://example.invalid/a/very/long/address/without/any/space/that/has/to/break/somewhere.html", project: "一个名字也很长的项目，长到一行放不下", place: placeOf("copy"), startedAt: now - 27 * hour, progress: { done: 18_204, total: 1_204_551 }, changes: { files: 1_284, added: 120_481, removed: 98_112 }, background: 12 };
  const loops: Attempt[][] = [
    [0, 1, 2, 3].map((own) => ({ id: `s${own}`, at: now - (20 - own * 4) * minute, text: own % 2 ? "把按钮放回右边" : "把按钮挪到左边", result: "unclear" })),
    [5, 5, 6, 5].map((open, own) => ({ id: `o${own}`, at: now - (20 - own * 4) * minute, text: `第 ${own + 1} 轮修补`, result: "failed", open })),
  ];
  return (
    <div className="du-operations-demo-states">
      <nav aria-label="本页内容">{chapters.map(([id, name]) => <button key={id} type="button" onClick={() => document.getElementById(`operations-${id}`)?.scrollIntoView({ behavior: "smooth", block: "start" })}>{name}</button>)}</nav>

      <Chapter id="runs" title="运行">
        <Sample wide title="十五种处境" note="每种能做什么写在一张表里，按钮跟着表走；宿主没给回调的也不画">
          <ul className="du-operations-demo-phases">{phases.map((phase) => <li key={phase}><PhaseTag phase={phase} /><RunControls run={{ id: phase, title: phase, phase, who: lead, actions: phaseActs[phase] }} variant="compact" {...every} /></li>)}</ul>
        </Sample>
        <Sample title="还在读" note="先画出形状，不闪"><RunList runs={[]} loading /></Sample>
        <Sample title="一件都没有"><RunList runs={[]} /></Sample>
        <Sample title="写得特别长" note="收在一行里，悬停看全文；数目太大就改说百分比"><RunList runs={[{ ...long, actions: phaseActs.running }]} {...every} /></Sample>
        <Sample title="按了没成" note="原因写在按下的地方，不弹走"><RunList runs={[{ id: "bad", title: "按一下暂停试试", phase: "running", who: lead, startedAt: now - 3 * minute }]} onPause={fail("那台电脑没有回应，仍在继续")} onStop={fail("那台电脑没有回应，仍在继续")} /></Sample>
        <Sample wide title="被拦住时说清楚等什么">
          <div className="du-operations-demo-stack">
            <RunNotice run={{ phase: "limited", hold: { reason: "limit", text: "5 小时额度用完了", until: now + 38 * minute } }} actions={<Button size="sm">换人做</Button>} />
            <RunNotice run={{ phase: "needs-you", hold: { reason: "approval", text: "要不要把通知发给 43 位摊主？" } }} actions={<><Button size="sm">先不发</Button><Button size="sm" variant="solid">发</Button></>} />
            <RunNotice run={{ phase: "waiting", hold: { reason: "dependency", text: "等“场地图”画完，才能写摊位号" } }} />
            <RunNotice run={{ phase: "failed", error: "文件被别的程序占着，写不进去：报名表.xlsx" }} actions={<Button size="sm" icon="refresh">再试一次</Button>} />
          </div>
        </Sample>
        <Sample title="阶段各有各的结局"><StageTrack stages={[{ id: "1", title: "量场地", state: "done", startedAt: now - 20 * minute, endedAt: now - 14 * minute }, { id: "2", title: "问场馆要图纸", state: "skipped", description: "他们没有电子版" }, { id: "3", title: "画出来", state: "failed", description: "存的时候磁盘满了" }, { id: "4", title: "标电源", state: "blocked", description: "要先画出来" }, { id: "5", title: "印", state: "todo" }]} /></Sample>
        <Sample title="有的地方退不回去"><CheckpointList current="b" onRewind={fail("有一个文件正被打开，先关上它")} checkpoints={[{ id: "a", title: "开始之前", at: now - 2 * hour, locked: "超过一小时的只留记录，文件已经清掉" }, { id: "b", title: "定下颜色", at: now - 20 * minute, changes: { files: 3, added: 40, removed: 12 } }, { id: "c", title: "换成深色", at: now - 4 * minute, changes: { files: 1, added: 6, removed: 6 } }]} /></Sample>
      </Chapter>

      <Chapter id="background" title="后台与地点">
        <Sample title="没有后台"><BackgroundList items={[]} /></Sample>
        <Sample title="反复重开" note="重开过几次写出来，不装作没事"><BackgroundList open={["loop"]} onRestart={fail("这个地址被别的程序占着")} onStop={noop} items={[{ id: "loop", kind: "program", title: "一直起不来的程序", command: "npm run dev -- --port 5178 --host 127.0.0.1 --strictPort --open false", phase: "recovering", startedAt: now - 40_000, restarts: 4, error: "地址被占着：127.0.0.1:5178", tail: ["Error: listen EADDRINUSE", "5 秒后再开一次"], load: {} }]} /></Sample>
        <Sample title="选不了的地方写明原因"><PlaceList places={places.map((one) => (one.id === "studio" ? { ...one, state: "failed", error: "磁盘满了，还差 2 GB" } : one))} value="copy" onChange={noop} /></Sample>
        <Sample title="整组不能选" note="正在搬的时候"><PlaceList places={places.slice(0, 3)} value="here" onChange={noop} disabled /></Sample>
        <Sample title="准备到一半断了"><SetupProgress title="准备云端环境" onRetry={fail("还是取不到，网络可能断着")} onSkip={noop} onCancel={noop} steps={setupSteps(2).map((one, at) => (at === 2 ? { ...one, state: "failed", description: "取第 2 个程序时断开", output: ["正在取 3 个程序", "第 2 个：连接断开", "已重试 2 次"] } : one))} /></Sample>
        <Sample title="都准备好了"><SetupProgress steps={setupSteps(4)} /></Sample>
      </Chapter>

      <Chapter id="people" title="接手与编队">
        <Sample wide title="谁拿着这件活，只有一种说法">
          <div className="du-operations-demo-stack">
            <TakeoverBar state="asked" agent={site} task="滑块验证它过不去，帮它点一下" until={now + 4 * minute} onTake={fail("别的设备已经接手了")} onDecline={noop} />
            <TakeoverBar state="mine" agent={site} task="在场馆网站登录" since={now - 72_000} onGiveBack={noop} />
            <TakeoverBar state="elsewhere" agent={site} holder="我的手机" since={now - 3 * minute} onTake={noop} />
            <TakeoverBar state="returning" agent={site} />
          </div>
        </Sample>
        <Sample wide title="同一位换个模型，上一次没接成" note="接替的次序是宿主定的，只说已经知道的，不替谁打包票">
          <RelayPanel who={lead} now="Orchard · Summer" said="已回复" next={[{ id: "1", name: "Meadow · Spring", state: "off", description: "没有登录" }, { id: "2", name: "Orchard · Summer", state: "same" }, { id: "3", name: "Brook · Autumn", state: "ready" }, { id: "4", name: "Harbor", state: "unknown" }]}
            keeps={[{ id: "who", icon: "person", label: "记得的事和说话的习惯" }, { id: "talk", icon: "chat", label: "这段对话", description: "说过的、做过的、查到的都在" }, { id: "files", icon: "folder", label: "春季市集", description: "同一个文件夹，改到一半的也在", onOpen: noop }]}
            leaves={[{ id: "thought", icon: "circleDashed", label: "没有写出来的想法" }, { id: "tools", icon: "puzzle", label: "原来那家程序自带的技能和工具", onOpen: noop }]}
            steps={[{ id: "1", from: "Brook · Autumn", to: "Orchard · Summer", state: "done", description: "额度用完了", at: now - 3 * hour, onOpen: noop }, { id: "2", from: "Orchard · Summer", to: "Meadow · Spring", state: "failed", description: "没有登录", at: now - 4 * minute, onOpen: noop }]}
            ways={[{ id: "split", icon: "share", label: "交给别人", description: "分一件事给另一位，它自己还在这里", onSelect: noop }]} />
        </Sample>
        <Sample title="请下一个来接"><Relaying /></Sample>
          <Sample title="还没读到，也没换过"><RelayPanel who={writer} now="Meadow · Spring" keeps={[{ id: "talk", icon: "chat", label: "这段对话" }]} leaves={[]} /></Sample>
        <Sample wide title="编队里有不妥，只看不能改" note="没有给 onChange"><CrewBoard roles={[{ ...seedRoles[0]!, holders: [], now: ["critic"] }, { ...seedRoles[1]!, holders: ["money"], backups: [], now: [] }, { ...seedRoles[4]!, holders: ["writer"], backups: [] }, seedRoles[2]!]} agents={crewAgents}
          issues={[{ role: "build", kind: "spent", weight: "must", who: "money" }, { role: "check", kind: "same-maker", weight: "should", who: "writer", other: "words" }]} /></Sample>
        <Sample wide title="接力里有一棒掉了"><BatonTrack legs={[{ id: "1", who: lead, role: "动手", state: "done", startedAt: now - hour, endedAt: now - 40 * minute }, { id: "2", who: money, role: "核对数目", state: "failed", text: "额度用完，没有接住", startedAt: now - 40 * minute, endedAt: now - 38 * minute }, { id: "3", who: writer, role: "文字", state: "next" }]} /></Sample>
        <Sample title="几位成员，各有几件"><CrewLine who={lead} turn="busy" load={{ you: 1, busy: 2, waiting: 3 }} open={false} onClick={noop} /><CrewLine who={writer} turn="held" tag="复核" said="在等场地的回信" at={now - hour} lines={["春游通知"]} onClick={noop} /><CrewLine who={money} turn="off" lines={["额度用完，没有人能顶替"]} /></Sample>
        <Sample title="窄栏里的接力"><BatonTrack column legs={[{ id: "1", who: writer, role: "文字", state: "done" }, { id: "2", who: critic, role: "复核", state: "returned", said: "需要修改" }, { id: "3", who: writer, role: "文字", state: "now", startedAt: now - 5 * minute }]} /></Sample>
      </Chapter>

      <Chapter id="time" title="定时">
        <Sample title="还没有定时工作"><ScheduleList schedules={[]} onCreate={noop} /></Sample>
        <Sample title="一天里什么都没有"><UpcomingRuns schedules={[]} /></Sample>
        <Sample title="哪天都没选、那一刻已经过去" note="不会假装下次还会跑"><ScheduleList onToggle={fail("没存上，开关还是原来的样子")} schedules={[{ ...seedSchedules(now)[0]!, id: "never", title: "忘了选日子的月报", rule: { kind: "monthly", days: [], times: ["09:00"] }, next: undefined, error: "至少选一天", outcomes: [] }, { ...seedSchedules(now)[0]!, id: "past", title: "只跑一次，已经跑过", rule: { kind: "once", at: "2025-01-06T09:00" }, next: undefined }]} /></Sample>
        <Sample title="换一种方式，刚才填的还在"><RuleField value={rule} onChange={setRule} zone="Asia/Shanghai" events={[{ id: "a", label: "报名表多了一行" }]} /></Sample>
        <Sample title="不能改"><RuleField value={{ kind: "interval", minutes: 30, from: "09:00", until: "18:00", weekdays: [1, 2, 3, 4, 5] }} onChange={noop} zone="Asia/Shanghai" disabled /></Sample>
      </Chapter>

      <Chapter id="remote" title="遥控">
        <Sample wide title="断开的三个样子" note="连着的时候什么都不画">
          <div className="du-operations-demo-stack">
            <LinkBanner link={{ state: "connecting" }} />
            <LinkBanner link={{ state: "retrying", attempt: 2, nextAt: now + 90_000, queued: 3, since: now - 50_000 }} onRetry={fail("还是没有回应")} />
            <LinkBanner link={{ state: "offline", queued: 3, since: now - 12 * minute, error: "那台电脑没有回应，可能睡着了" }} onRetry={fail("还是没有回应")} onLocal={noop} />
          </div>
        </Sample>
        <Sample title="配对码过期了" note="不会自己换，免得念到一半变了"><PairingCard pairing={{ code: "K7MX3P", expiresAt: now - 1000 }} onRenew={fail("没有网络，换不了")} /></Sample>
        <Sample title="关着"><RemotePanel on={false} onToggle={() => wait(600)} devices={[]} /></Sample>
      </Chapter>

      <Chapter id="limits" title="额度">
        <Sample title="从宽裕到读不到" note="读不到就说读不到，不写成零">
          <div className="du-operations-demo-stack">
            <LimitMeter window={{ id: "a", label: "5 小时", used: 0.2, level: "clear", resetsAt: now + 3 * hour, elapsed: 0.4 }} />
            <LimitMeter window={{ id: "b", label: "照这样用，撑不到重置", used: 0.72, level: "clear", resetsAt: now + 3 * hour, elapsed: 0.4, runsOutAt: now + 47 * minute }} />
            <LimitMeter window={{ id: "c", label: "每周", used: 0.93, level: "close", resetsAt: now + 2 * day, elapsed: 0.71, runsOutAt: now + 9 * hour }} />
            <LimitMeter window={{ id: "d", label: "每周", scope: "Spring", used: 1, level: "spent", resetsAt: now + 2 * day }} />
            <LimitMeter window={{ id: "e", label: "重置之后还没再读", used: 0.9, resetsAt: now - minute }} />
            <LimitMeter window={{ id: "f", label: "今天" }} />
          </div>
        </Sample>
        <Sample title="退出了登录"><AccountCard account={{ id: "x", maker: "Brook", plan: "团队版", state: "signed-out", windows: [] }} onSignIn={fail("登录窗口被关掉了")} /></Sample>
        <Sample title="机器读不到，名额满了"><ResourcePanel title="书房的主机" resources={[{ id: "cpu", label: "处理器", icon: "cpu" }, { id: "memory", label: "内存", icon: "layers" }]} slots={{ used: 4, total: 4, waiting: 7 }} /></Sample>
        <Sample title="装得下，和装不下" note="先压次要的，再留下；必须带的都放不下就直说"><CarrySample key={room} room={room} /><div className="du-operations-demo-line">{[260_000, 60_000, 3_000].map((one) => <Button key={one} size="xs" aria-pressed={room === one} onClick={() => setRoom(one)}>{one >= 10_000 ? `${one / 10_000} 万` : one}</Button>)}</div></Sample>
      </Chapter>

      <Chapter id="quality" title="质量">
        <Sample title="还没请人看"><ReviewGate verdicts={[]} pass={{ label: "放出去", onPass: noop }} /></Sample>
        <Sample title="等自己说一句，还能看以前几轮"><ReviewGate me="2" onDecide={fail("没有存上，再试一次")} rounds={[{ id: "r1", title: "第一版", at: now - 3 * day, verdicts: [{ id: "1", who: critic, state: "changes", text: "漏了雨天怎么办" }] }]} verdicts={[{ id: "1", who: critic, angle: "能不能用", state: "passed", at: now - minute }, { id: "2", who: writer, state: "todo", holds: true }]}>第二版改了三处，都在“报名”一节。</ReviewGate></Sample>
        <Sample title="都过了，可以放行"><ReviewGate verdicts={[{ id: "1", who: critic, angle: "能不能用", state: "passed", at: now - minute }, { id: "2", who: writer, angle: "读起来", state: "waived", text: "只改了一个字，不用再看", at: now - minute }]} pass={{ label: "放出去", onPass: fail("场馆网站正在维护，十分钟后再放") }} /></Sample>
        {loops.map((attempts, at) => <Sample key={at} title={at ? "一轮轮地修，问题没少" : "改过去又改回来"}><LoopNotice finding={{ kind: at ? "no-progress" : "back-and-forth", count: at ? 3 : 2, attempts: attempts.map((one) => one.id) }} attempts={attempts} paused={at === 0} onSelect={() => wait(700)} choices={[{ id: "a", title: "换个思路", asks: "告诉它往哪里想", recommended: true }, { id: "b", title: "停下来等我看" }]} /></Sample>)}
        <Sample wide title="修到了上限" note="到了就该问人，不再自己修"><RepairRounds most={3} rounds={[{ id: "1", number: 1, found: 4, fixed: 3, open: 1 }, { id: "2", number: 2, found: 3, fixed: 1, open: 3 }, { id: "3", number: 3, found: 2, fixed: 2, open: 3, text: "修一处坏一处" }]} /></Sample>
      </Chapter>

      <Chapter id="alerts" title="通知与恢复">
        <Sample title="没有通知"><AlertCenter alerts={[]} /></Sample>
        <Sample title="勿扰，还有一条推迟了"><AlertCenter quiet onQuiet={noop} alerts={[{ id: "1", kind: "note", title: "一条很长的通知，长到一行放不下，要看它怎么折、时间和按钮会不会被挤走", text: "说明也很长。".repeat(12), at: now - 3 * day }, { id: "2", kind: "done", title: "推迟的那条", at: now, snoozedUntil: now + hour }]} onSnooze={noop} onRemove={noop} onRead={noop} /></Sample>
        <Sample title="自己会再试"><RecoveryPanel failure={{ ...seedFailure(now), options: [], raw: undefined, retryAt: now + 40_000 }} onHold={noop} onRetryNow={fail("还是断在同一张")} /></Sample>
        <Sample title="要人选一条路"><RecoveryPanel failure={{ ...seedFailure(now), retryAt: undefined, attempts: [], kept: [], lost: [] }} onRecover={fail("相册还是读不出来")} /></Sample>
      </Chapter>
    </div>
  );
}

function CarrySample({ room }: { room: number }) {
  const [plan, setPlan] = useState(carryPlans[room]!);
  return <CarryList items={carryItems} plan={plan} onChange={setPlan} room={room} fitted={room > 3_000 ? carryPlans[room] : undefined} />;
}

// 调度台：所有部件接在同一个本地宿主上，点哪里都会真的发生变化。
import { useState, type ReactNode } from "react";
import { HandoffCard, ReviewCard } from "../../conversation/index.ts";
import { Sparkline, SpanTimeline, type Span } from "../../data/index.ts";
import { useToast } from "../../foundation/Toast.tsx";
import {
  AlertBell, AlertCenter, BackgroundList, BackgroundTray, BatonTrack, CheckpointList, countPhases, CrewBoard, GiveBackDialog, groupOf, isLive, LimitBoard, LimitNotice, LinkBanner, LoopNotice, MoveDialog,
  OperationsCenter, RunPlacePicker, RecoveryPanel, RemotePanel, RepairRounds, ResourcePanel, ReviewGate, RunCounts, RunHeader, RunList, ScheduleEditor, ScheduleList, SetupProgress, StageTrack, SwitchDialog, TakeoverBar, UpcomingRuns,
  type AlertHandlers, type BackgroundHandlers, type CenterSection, type PhaseGroup, type RunData, type RunHandlers, type ScheduleData, type ScheduleDraft,
} from "../index.ts";
import { moment } from "../core/time.ts";
import { useClock } from "../Settings.tsx";
import { phaseTone } from "../run/Phase.tsx";
import { Button, ConfirmDialog, Dialog } from "../parts/shared.ts";
import { carryItems, checkRule, crewAgents, events, moveChecks, places, switchTargets, team, usage } from "./data.ts";
import { judged } from "./data.ts";
import { phaseActs, type Host } from "./host.ts";

const loopChoices = [
  { id: "new", title: "换个思路", description: "把你的提示告诉它，之前四种做法不再试", asks: "告诉它往哪里想", recommended: true, icon: "bulb" as const },
  { id: "other", title: "换望舒来做", description: "带上这四次的经过", icon: "swap" as const }, { id: "less", title: "先放下这一处，做后面的", description: "会记成没解决", icon: "arrowRight" as const }, { id: "ask", title: "停下来等我看", icon: "pause" as const },
];

export function Block({ title, note, children, aside }: { title?: string; note?: ReactNode; aside?: ReactNode; children: ReactNode }) {
  return <section className="du-operations-demo-block" aria-label={title}>{title && <header><h3>{title}</h3>{note && <p>{note}</p>}{aside}</header>}{children}</section>;
}

export function LiveCenter({ host }: { host: Host }) {
  const { world } = host, toast = useToast(), now = useClock();
  const [section, setSection] = useState("runs"), [open, setOpen] = useState<string>(), [group, setGroup] = useState<PhaseGroup>(), [picked, setPicked] = useState<string[]>([]);
  // 对话框关上时还要演完收起的动画，所以记着上一次是谁。
  const [dialog, setDialog] = useState<{ kind: "move" | "switch" | "give-back"; run: string }>(), [shown, setShown] = useState(false), [place, setPlace] = useState("cloud");
  const [editing, setEditing] = useState<ScheduleData>(), [editor, setEditor] = useState(false), [dirty, setDirty] = useState(false), [leaving, setLeaving] = useState(false);
  const { background } = world, runs: RunData[] = world.runs.map((one) => ({ ...one, actions: phaseActs[one.phase] })), run = runs.find((one) => one.id === open), subject = runs.find((one) => one.id === dialog?.run);
  const [check] = useState(() => checkRule(Date.now()));
  const ask = (kind: "move" | "switch" | "give-back") => (id: string) => { setDialog({ kind, run: id }); setShown(true); };
  const show = (id: string) => { setOpen(id); host.change((was) => ({ runs: was.runs.map((one) => (one.id === id ? { ...one, unread: false } : one)) })); };

  const onRun: RunHandlers = {
    onOpen: show, onStart: host.start, onPause: host.pause, onResume: (id) => host.resume(id), onStop: host.stop, onTakeOver: host.takeOver, onGiveBack: ask("give-back"), onMove: ask("move"), onSwitch: ask("switch"), onRetry: host.retry,
    onArchive: (id) => {
      const before = runs;
      host.archive([id]);
      if (open === id) setOpen(undefined);
      toast.show({ title: `收起了“${before.find((one) => one.id === id)?.title}”`, action: { label: "撤销", onPress: () => host.restore(before) } });
    },
  };
  const onItem: BackgroundHandlers = {
    onStop: host.stopItem, onRestart: host.restartItem, onDismiss: host.dismissItem,
    onAddress: (_, address) => toast.show({ title: "这里不会真的打开", description: `${address} 是示例里编的地址` }), onOutput: () => toast.show("宿主可以在这里打开完整输出"),
    onOpen: (id) => { const own = background.find((one) => one.id === id)?.run; if (own) { setSection("runs"); show(own); } },
  };
  const onAlert: AlertHandlers = {
    onOpen: (id) => {
      const source = world.alerts.find((one) => one.id === id)?.source?.id;
      host.readAlerts([id], true);
      if (source && runs.some((one) => one.id === source)) { setSection("runs"); show(source); } else if (source) setSection("schedule");
    },
    onAction: async (id, act) => {
      const source = world.alerts.find((one) => one.id === id)?.source?.id;
      if (act === "17" || act === "18") return host.answer(`${act}:00`);
      if (act === "take") await host.takeOver("deposit");
      if (source) { setSection("runs"); show(source); }
      host.readAlerts([id], true);
    },
    onRead: host.readAlerts, onSnooze: host.snooze, onRemove: host.removeAlerts, onMute: host.mute,
  };
  const loop = world.looping ? { kind: "same-failure" as const, count: world.attempts.length, attempts: world.attempts.map((one) => one.id), sign: world.attempts[0]!.sign } : undefined;
  const loopNotice = loop && <LoopNotice finding={loop} attempts={world.attempts} choices={loopChoices} onSelect={(choice) => host.unloop(choice)} onDismiss={() => host.unloop("go-on")} />;
  const tray = { items: background, ...onItem, onStopAll: host.stopAll, onClear: host.clearItems };
  const spent = world.accounts.find((one) => one.id === "meadow"), stuck = runs.find((one) => one.id === "budget" && one.phase === "limited");

  const spans: Span[] = runs.flatMap((one): Span[] => {
    const start = moment(one.startedAt);
    if (start === undefined || now - start > 8 * 3_600_000) return [];
    const held = !isLive(one.phase) && one.endedAt === undefined;
    return [
      { key: one.id, name: one.title, start, end: held ? now : one.endedAt ?? null, tone: phaseTone[one.phase], note: one.who.name, marks: one.hold && moment(one.hold.until) === undefined ? [{ at: now, label: one.hold.text, tone: "warning" }] : [] },
      ...background.filter((item) => item.run === one.id && item.startedAt !== undefined && moment(item.startedAt)! >= start).map((item): Span => ({ key: item.id, parent: one.id, name: item.title, start: item.startedAt!, end: item.endedAt ?? null, tone: phaseTone[item.phase] })),
    ];
  });

  const sections: CenterSection[] = [
    { id: "runs", label: "运行", icon: "play", badge: countPhases(runs).attention, urgent: true, content: () => (
      <div className="du-operations-demo-stack">
        <RunCounts counts={countPhases(runs)} value={group} onChange={setGroup} />
        <RunList runs={group ? runs.filter((one) => groupOf(one.phase) === group) : runs} current={open} searchable selectable selected={picked} onSelectedChange={setPicked} grouped={!group} {...onRun} />
        {spans.length > 0 && <Block title="先后与重叠" note="图表来自数据组，这里只把运行换成一段段时间"><SpanTimeline label="运行的先后" spans={spans} now={now} height={280} nameWidth={190} current={open ?? null} onSpanOpen={(id) => { if (runs.some((one) => one.id === id)) show(id); }} /></Block>}
      </div>
    ) },
    { id: "background", label: "后台", icon: "layers", badge: background.filter((one) => isLive(one.phase)).length, content: () => <BackgroundList {...tray} /> },
    { id: "schedule", label: "定时", icon: "calendar", badge: world.schedules.some((one) => one.error && one.on), content: () => (
      <div className="du-operations-demo-stack">
        <UpcomingRuns schedules={world.schedules} onOpen={(id) => { setEditing(world.schedules.find((one) => one.id === id)); setEditor(true); }} />
        <ScheduleList schedules={world.schedules} onCreate={() => { setEditing(undefined); setEditor(true); }} onToggle={host.toggleSchedule} onRunNow={host.runSchedule} onEdit={(id) => { setEditing(world.schedules.find((one) => one.id === id)); setEditor(true); }} onCopy={host.copySchedule} onDelete={host.deleteSchedule}
          onOutcome={(outcome) => toast.show({ title: outcome.text ?? "这一次没有留下话", description: "宿主可以在这里打开那次运行" })} />
      </div>
    ) },
    { id: "crew", label: "编队", icon: "people", content: () => (
      <div className="du-operations-demo-stack">
        <CrewBoard title="冬日市集的编队" description="做的人不查自己做的；谁用不了，后面的人自动顶上" roles={world.roles} agents={crewAgents} onChange={host.setRoles} work={[{ role: "build", text: "给手机号一栏写校验", live: true }, { role: "check", text: "在六种手机尺寸上看", live: true }, { role: "words", text: "等你定撤场时间" }]} onOpenAgent={(who) => toast.show(`${who.name}：${who.maker} ${who.model}`)} />
        {world.legs.length > 0 && <Block title="报名页面的接力"><BatonTrack legs={world.legs} onOpen={() => { setSection("runs"); show("form"); }} /></Block>}
        <Block title="正在交接" note="卡片来自会话组"><HandoffCard handoff={world.handoff} onAction={(act) => { toast.show(`示例收到了“${act}”`); }} defaultOpen /></Block>
      </div>
    ) },
    { id: "quality", label: "质量", icon: "shieldCheck", badge: !!loop, content: () => (
      <div className="du-operations-demo-stack">
        {loopNotice}
        <ReviewGate title="报名页面能不能放出去" verdicts={judged(world.verdicts, world.version)} onAsk={host.askReview} onWaive={host.waive} onOpen={() => toast.show("宿主可以在这里打开那份意见")} pass={{ label: "放出去", onPass: () => host.ask(900, () => toast.show({ title: "放出去了", tone: "success", description: "只是示例，没有真的发布" })) }} />
        <RepairRounds rounds={world.rounds} most={5} />
        <Block title="意见全文" note="卡片来自会话组"><ReviewCard review={world.review} onFinding={host.finding} /></Block>
      </div>
    ) },
    { id: "limits", label: "额度与资源", icon: "chart", badge: !!stuck, content: () => (
      <div className="du-operations-demo-stack">
        {stuck && spent && <LimitNotice account={spent} subject={stuck.title} onSelect={(choice) => (choice === "other" ? ask("switch")("budget") : choice === "extra" ? host.resume("budget") : host.ask(300, () => toast.show("好，到时候自己接着做")))} choices={[
          { id: "wait", title: "等它恢复", description: "到点自己接着做，什么都不用管", icon: "clock", recommended: true }, { id: "other", title: "换一个有额度的来做", description: "望舒今天只用了一成多", icon: "swap" }, { id: "extra", title: "用额外付费接着做", description: "照现在的用法大约 ¥3", icon: "bolt" }, { id: "small", title: "换小一点的型号", icon: "circleHalf", disabled: "这个账号没有更小的型号" },
        ]} />}
        <LimitBoard accounts={world.accounts} onRefresh={host.refresh} onExtra={host.extra} onSignIn={host.refresh} onUsing={() => { setGroup(undefined); setSection("runs"); }} />
        <Block title="这一天的用量" note="每小时一根，图表来自数据组"><Sparkline values={usage} kind="bars" height={56} fluid label="过去二十四小时的用量，下午三点和晚上八点最多" /></Block>
        <ResourcePanel readAt={now} slots={{ used: runs.filter((one) => one.phase === "running").length, total: world.slots, waiting: runs.filter((one) => one.phase === "queued").length, max: 12 }} onSlots={host.setSlots} resources={[{ id: "cpu", label: "处理器", used: 0.37, figure: "37%", icon: "cpu" }, { id: "memory", label: "内存", used: 0.82, figure: "26.2 / 32 GB", icon: "layers" }, { id: "disk", label: "磁盘", used: 0.61, figure: "剩 390 GB", icon: "database" }, { id: "gpu", label: "显卡", icon: "monitor" }]} />
      </div>
    ) },
    { id: "remote", label: "地点与遥控", icon: "monitor", content: () => (
      <div className="du-operations-demo-stack">
        <Block title="新的活在哪里做" note="换到“隔离环境”试试：第一次准备会在半路断开" aside={<RunPlacePicker places={places} value={world.place} onChange={host.choosePlace} />}>
          {world.setup && world.place === "box" ? <SetupProgress steps={world.setup} title="准备隔离环境" onRetry={host.resumeSetup} onSkip={host.skipSetup} onCancel={() => host.choosePlace("copy")} /> : <p className="du-operations-demo-note">现在选的是“{places.find((one) => one.id === world.place)?.name}”，随时可以开始。</p>}
        </Block>
        <RemotePanel on={world.remote} onToggle={host.toggleRemote} devices={world.devices} pairing={world.pairing} onPair={host.pair} onRenew={host.pair} onReach={host.reach} onRemove={host.forget} />
      </div>
    ) },
    { id: "alerts", label: "通知", icon: "bell", badge: world.alerts.filter((one) => !one.read).length, content: () => <AlertCenter full alerts={world.alerts} quiet={world.quiet} onQuiet={host.setQuiet} {...onAlert} /> },
  ];

  return (
    <>
      <OperationsCenter section={section} onSectionChange={setSection} sections={sections} footer="示例数据，不连接任何服务"
        tools={<><BackgroundTray {...tray} /><AlertBell alerts={world.alerts} quiet={world.quiet} onQuiet={host.setQuiet} {...onAlert} /></>}
        banner={world.link.state !== "online" && <LinkBanner link={world.link} onRetry={host.reconnect} onLocal={host.local} />}
        aside={run && <RunDetail key={run.id} run={run} host={host} on={onRun} onItem={onItem} loop={run.id === "form" ? loopNotice : undefined} />} asideLabel={run?.title} onAsideClose={() => setOpen(undefined)} />

      {subject && dialog?.kind === "move" && <MoveDialog open={shown} onOpenChange={setShown} run={subject} places={places} onPlace={setPlace} checks={moveChecks(place, world.saved)} onFix={host.fix} goes={["改过的 9 个文件", "到现在的对话", "已经定下的事"]} stays={["“报名页面预览”这个程序", "浏览器里的登录"]} steps={world.moving} onMove={(request) => host.move(subject.id, request)} onOpenMoved={() => show(subject.id)} />}
      {subject && dialog?.kind === "switch" && <SwitchDialog open={shown} onOpenChange={setShown} from={subject.who} targets={switchTargets.filter((one) => one.who.id !== subject.who.id)} items={carryItems} onSwitch={(request) => host.switchTo(subject.id, request)} />}
      {subject && dialog?.kind === "give-back" && <GiveBackDialog open={shown} onOpenChange={setShown} agent={subject.who} onGiveBack={(draft) => host.giveBack(subject.id, draft)} done={[{ id: "login", label: "在场馆网站登录", description: "用短信验证" }, { id: "form", label: "填了押金登记表", description: "800 元，到账后三天内退" }, { id: "file", label: "改了 场馆/押金.md", description: "多 4 行" }]} />}

      <Dialog open={editor} onOpenChange={setEditor} title={editing ? "改这件定时工作" : "新建定时工作"} width="lg" beforeClose={() => { if (dirty) setLeaving(true); return !dirty; }}>
        <ScheduleEditor key={editing?.id ?? "new"} check={check} agents={team} places={places} events={events} onDirtyChange={setDirty} {...(editing ? { value: draftOf(editing) } : {})} onCancel={() => (dirty ? setLeaving(true) : setEditor(false))} onSave={async (draft) => { await host.saveSchedule(editing?.id, draft); setDirty(false); setEditor(false); toast.show({ title: "存好了", tone: "success" }); }} />
      </Dialog>
      <ConfirmDialog open={leaving} onOpenChange={setLeaving} title="改动还没存" description="关上之后，刚才改的就没了。" confirmLabel="不存了" cancelLabel="接着改" tone="danger" onConfirm={() => { setDirty(false); setEditor(false); }} />
    </>
  );
}

const draftOf = ({ title, prompt = "", rule, zone, who, place, overlap = "skip", missed = "run-once" }: ScheduleData): ScheduleDraft => ({ title, prompt, rule, zone, who: who?.id, place: place?.id, overlap, missed });

/** 右边的细节：把一次运行相关的东西收在一起。次序就是人关心的次序：要你做的、出错的、正在做的、可以退回的。 */
function RunDetail({ run, host, on, onItem, loop }: { run: RunData; host: Host; on: RunHandlers; onItem: BackgroundHandlers; loop: ReactNode }) {
  const { world } = host, toast = useToast(), stages = world.stages[run.id], items = world.background.filter((one) => one.run === run.id), person = run.hold?.reason === "person";
  const notice = run.id === "notice" && run.phase === "needs-you" ? <><Button size="sm" action={() => host.answer("17:00")}>17:00</Button><Button size="sm" action={() => host.answer("18:00")}>18:00</Button></> : run.phase === "limited" ? <Button size="sm" onClick={() => on.onSwitch?.(run.id)}>换人做</Button> : undefined;
  return (
    <div className="du-operations-demo-stack">
      <RunHeader run={{ ...run, ...(person ? { hold: undefined } : {}), ...(run.id === "photos" && world.failure ? { error: undefined } : {}) }} above={run.project} onRename={host.rename} onOpenPlace={() => toast.show("宿主可以在这里打开文件夹")} onOpenChanges={() => toast.show("宿主可以在这里打开差异对比")} noticeAction={notice} {...on}
        {...(person ? { onTakeOver: undefined } : {})} {...(run.phase === "manual" ? { onGiveBack: undefined } : {})} />
      {person && <TakeoverBar state="asked" agent={run.who} task={run.hold!.text} onTake={() => host.takeOver(run.id)} onDecline={() => host.resume(run.id)} />}
      {run.phase === "manual" && <TakeoverBar state="mine" agent={run.who} task={run.title} since={world.taken} onGiveBack={() => on.onGiveBack?.(run.id)} />}
      {run.id === "photos" && world.failure && <RecoveryPanel failure={world.failure} onRecover={(option) => (option === "other" ? on.onSwitch?.(run.id) : host.recover(option))} onRetryNow={host.retryNow} onHold={host.holdRetry} />}
      {loop}
      {stages && <Block title="做到哪里"><StageTrack stages={stages} /></Block>}
      {items.length > 0 && <Block title="同时在后台"><BackgroundList items={items} {...onItem} /></Block>}
      {run.id === "form" && <Block title="可以退回的地方"><CheckpointList checkpoints={world.checkpoints} current={world.here} onRewind={host.rewind} onKeep={host.keep} onCompare={() => toast.show("宿主可以在这里打开差异对比")} /></Block>}
    </div>
  );
}

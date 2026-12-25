import { Timeline } from "../data/timeline/Timeline.tsx";
import type { Meta } from "@storybook/react-vite";
import { useRef, useState } from "react";
import type { ReactNode } from "react";
import {
  AnnotatedText, AssigneePicker, Avatar, AvatarStack, Checklist, DiscussionThread, Handoff, Inbox, Participants, PersonChip, Poll,
  PriorityPicker, Review, ReviewBadge, StatusPicker, TaskBoard, TaskCard, Workload, applyChecklistChange, moveCard, translateMove,
} from "./index.ts";
import type {
  Annotation, AssigneeOption, BoardColumn, BoardMove, ChecklistChange, ChecklistItem, Discussion, HandoffState, InboxItem, Participant,
  Person, PollOption, Priority, Reviewer, ReviewPolicy, StatusOption, TaskData, TextBlock, Verdict,
} from "./index.ts";
import "./styles/demo.css";

// ---------- 场景：筹备一场春季陶艺市集 ----------

const lin: Person = { id: "lin", name: "林见青", role: "策展", presence: "online", keywords: ["linjianqing"] };
const shen: Person = { id: "shen", name: "沈一禾", role: "文案", presence: "busy", keywords: ["shenyihe"] };
const zhou: Person = { id: "zhou", name: "周牧", role: "场地", presence: "away", keywords: ["zhoumu"] };
const he: Person = { id: "he", name: "何遥", role: "财务", presence: "offline", keywords: ["heyao"] };
const ink: Person = { id: "ink", name: "砚台", role: "资料整理", kind: "agent", presence: "online", keywords: ["yantai"] };
const abacus: Person = { id: "abacus", name: "算筹", role: "预算核对", kind: "agent", presence: "busy", keywords: ["suanchou"] };
const helpers: Person = { id: "helpers", name: "志愿者组", role: "现场协助", kind: "team", keywords: ["zhiyuanzhe"] };
const everyone = [lin, shen, zhou, he, ink, abacus, helpers];

const options: AssigneeOption[] = [
  { ...lin, load: "2 项" },
  { ...shen, suggested: "写过去年的邀请函", load: "3 项" },
  { ...ink, suggested: "已读过全部摊主资料", load: "空闲" },
  { ...zhou, load: "1 项" },
  { ...he, unavailable: "休假到周四" },
  { ...abacus, load: "1 项" },
  helpers,
];

const HOUR = 3_600_000;
const DAY = 24 * HOUR;
const start = Date.now();
const ago = (time: number) => start - time;
const wait = (time = 650) => new Promise<void>((resolve) => window.setTimeout(resolve, time));

let serial = 0;
const fresh = (prefix: string) => `${prefix}-${(serial += 1)}`;

/** 打开之后，下一次保存会失败，用来看退回和重试。 */
function useFault(): { armed: boolean; toggle: () => void; pass: () => Promise<void> } {
  const [armed, setArmed] = useState(false);
  const now = useRef(false);
  const set = (next: boolean) => {
    now.current = next;
    setArmed(next);
  };
  return {
    armed,
    toggle: () => set(!now.current),
    pass: async () => {
      await wait();
      if (!now.current) return;
      set(false);
      throw new Error("网络断开了");
    },
  };
}

function Section({ title, text, switches, children }: { title: string; text: string; switches?: ReactNode; children: ReactNode }) {
  return (
    <section className="du-workspace-demo-section">
      <header>
        <div>
          <h2>{title}</h2>
          <p>{text}</p>
        </div>
        {switches && <div className="du-workspace-demo-switches">{switches}</div>}
      </header>
      {children}
    </section>
  );
}

function Switch({ on, onClick, children }: { on: boolean; onClick: () => void; children: ReactNode }) {
  return <button type="button" aria-pressed={on} onClick={onClick}>{children}</button>;
}

// ---------- 看板与工作量 ----------

const firstColumns: BoardColumn<TaskData>[] = [
  {
    id: "idea", title: "想法", hue: 2, hint: "先记下来，不急着定。", cards: [
      { id: "t1", title: "请老窑工讲一场拉坯", summary: "上午人少的时候讲，听完可以上手试。", labels: [{ id: "event", name: "活动", hue: 7 }], comments: 2 },
      { id: "t2", title: "旧报纸做包装，每只杯子写一句话", labels: [{ id: "shop", name: "摊位", hue: 1 }] },
    ],
  },
  {
    id: "doing", title: "准备中", hue: 5, limit: 3, cards: [
      { id: "t3", title: "核对四十位摊主的器物清单", reference: "摊位", priority: "high", due: ago(-DAY), assignees: [ink, lin], checklist: { done: 27, total: 40 }, attachments: 6 },
      { id: "t4", title: "谈定河边草坪的租用时段", reference: "场地", priority: "urgent", due: ago(DAY), assignees: [zhou], blocked: "等管理处回电", comments: 5 },
      { id: "t5", title: "写邀请函第二稿", labels: [{ id: "words", name: "文字", hue: 6 }], due: ago(-3 * DAY), assignees: [shen], comments: 1 },
    ],
  },
  {
    id: "confirm", title: "等确认", hue: 3, hint: "指派了负责人的事才能放进来。", cards: [
      { id: "t6", title: "预算表，含雨天备用帐篷", assignees: [abacus, he], due: ago(-5 * DAY), checklist: { done: 8, total: 8 }, attachments: 1 },
    ],
  },
  { id: "done", title: "已完成", hue: 4, cards: [{ id: "t7", title: "定下日期：四月第二个周末", completed: true, assignees: [lin, zhou, shen, he, ink] }] },
  { id: "public", title: "已公布", hue: 8, locked: "已经对外公布，不能再改", cards: [{ id: "t8", title: "摊主报名须知", completed: true, assignees: [shen] }] },
];

function BoardDemo() {
  const [columns, setColumns] = useState<readonly BoardColumn<TaskData>[]>(firstColumns);
  const [picked, setPicked] = useState<string[]>([]);
  const [selected, setSelected] = useState<string>();
  const [compact, setCompact] = useState(false);
  const [readOnly, setReadOnly] = useState(false);
  const [loading, setLoading] = useState(false);
  const fault = useFault();

  const owned = (task: TaskData) => picked.length === 0 || (task.assignees ?? []).some((person) => picked.includes(person.id));
  const visible = columns.map((column) => ({ ...column, cards: column.cards.filter(owned), loading: loading && column.id === "doing" }));
  const load = everyone.slice(0, 6).map((person) => {
    const mine = (id: string) => columns.find((column) => column.id === id)?.cards.filter((task) => task.assignees?.some((item) => item.id === person.id)).length ?? 0;
    return { person, active: mine("doing"), waiting: mine("confirm"), capacity: person.kind === "agent" ? 3 : 2 };
  });

  const onMove = async (move: BoardMove) => {
    const real = translateMove(columns, visible, move);
    await fault.pass();
    setColumns((all) => moveCard(all, real).map((column) => ({
      ...column,
      cards: column.cards.map((task) => (task.id === move.cardId ? { ...task, completed: column.id === "done" } : task)),
    })));
  };
  const canMove = (move: BoardMove) => {
    const task = columns.flatMap((column) => column.cards).find((card) => card.id === move.cardId);
    return move.toColumn === "confirm" && !task?.assignees?.length ? "先指派负责人，才能放到这里" : true;
  };
  const assign = (taskId: string, ids: string[]) => setColumns((all) => all.map((column) => ({
    ...column,
    cards: column.cards.map((task) => (task.id === taskId ? { ...task, assignees: everyone.filter((person) => ids.includes(person.id)) } : task)),
  })));

  return (
    <Section
      title="看板"
      text="拖动卡片，触屏长按再拖；键盘聚焦卡片后按空格拿起，方向键移动。每张卡右上角的菜单也能移动。"
      switches={(
        <>
          <Switch on={compact} onClick={() => setCompact(!compact)}>紧凑</Switch>
          <Switch on={readOnly} onClick={() => setReadOnly(!readOnly)}>只读</Switch>
          <Switch on={loading} onClick={() => setLoading(!loading)}>一列载入中</Switch>
          <Switch on={fault.armed} onClick={fault.toggle}>下次移动失败</Switch>
        </>
      )}
    >
      <div className="du-workspace-demo-board">
        <TaskBoard
          label="市集筹备"
          columns={visible}
          density={compact ? "compact" : "comfortable"}
          selectedId={selected}
          onOpen={setSelected}
          onMove={readOnly ? undefined : onMove}
          canMove={canMove}
          onAddCard={readOnly ? undefined : async (columnId, title) => {
            await fault.pass();
            setColumns((all) => all.map((column) => (column.id === columnId ? { ...column, cards: [...column.cards, { id: fresh("task"), title }] } : column)));
          }}
          columnMenu={(column) => (readOnly || column.locked ? [] : [
            { id: "sort", label: "按截止日期排", onSelect: () => setColumns((all) => all.map((item) => (item.id === column.id ? { ...item, cards: [...item.cards].sort((a, b) => Number(a.due ?? Infinity) - Number(b.due ?? Infinity)) } : item))) },
            { type: "separator" }, { id: "clear", label: "清空这一列", danger: true, disabled: column.cards.length === 0, onSelect: () => setColumns((all) => all.map((item) => (item.id === column.id ? { ...item, cards: [] } : item))) },
          ])}
          renderAssignee={readOnly ? undefined : (task) => (
            <AssigneePicker appearance="avatar" size="sm" multiple options={options} people={everyone} currentUserId="lin" value={task.assignees?.map((person) => person.id) ?? []} onChange={(ids) => assign(task.id, ids)} />
          )}
        />
      </div>
      <Workload entries={load} selectable selected={picked} onSelectedChange={setPicked} title={picked.length > 0 ? "手头工作（看板已按选中的人筛选）" : "手头工作（点人可筛选看板）"} />
    </Section>
  );
}

// ---------- 单张卡、状态、优先级 ----------

const statuses: StatusOption[] = [
  { value: "wait", label: "待安排", progress: 0 },
  { value: "going", label: "进行中", tone: "accent", progress: 0.5 },
  { value: "check", label: "等确认", tone: "info", progress: 0.8 },
  { value: "done", label: "完成", tone: "success", progress: 1 },
  { value: "stop", label: "不做了", hint: "保留记录，不再提醒" },
];

function CardDemo() {
  const [status, setStatus] = useState("going");
  const [priority, setPriority] = useState<Priority>("high");
  const [owners, setOwners] = useState<string[]>(["shen"]);
  const [selected, setSelected] = useState(false);
  return (
    <Section title="任务卡、状态与优先级" text="任务卡离开看板也能单独用。状态由你定义，组件不预设流程。">
      <div className="du-workspace-demo-grid">
        <TaskCard
          task={{ id: "c1", title: "给每个摊位写一段四十字的介绍", reference: "文字", summary: "先说人，再说器物，最后说能不能用来喝茶。", priority, due: ago(-2 * HOUR), checklist: { done: 12, total: 40 }, comments: 3, attachments: 2, completed: status === "done" }}
          selected={selected}
          onOpen={() => setSelected(!selected)}
          assignee={<AssigneePicker appearance="avatar" size="sm" multiple options={options} value={owners} onChange={setOwners} currentUserId="lin" />}
          footer={<div className="du-workspace-row"><StatusPicker options={statuses} value={status} onChange={setStatus} /><PriorityPicker value={priority} onChange={setPriority} /></div>}
        />
        <TaskCard task={{ id: "c2", title: "正在保存的卡片", assignees: [ink], due: ago(-4 * DAY) }} pending />
        <TaskCard density="compact" task={{ id: "c3", title: "标题很长的紧凑卡片，写到第二行也不会撑破，末尾这个编号同样会折行：RIVERSIDE-LAWN-2026-04-11-MORNING", priority: "urgent", due: ago(3 * DAY), assignees: everyone, comments: 128 }} />
      </div>
    </Section>
  );
}

// ---------- 人与指派 ----------

function PeopleDemo() {
  const [remote, setRemote] = useState<{ list: AssigneeOption[]; loading: boolean; error?: string }>({ list: options, loading: false });
  const [remoteValue, setRemoteValue] = useState<string[]>([]);
  const ticket = useRef(0);
  const [people, setPeople] = useState<Participant[]>([
    { ...lin, duty: "lead", fixed: "发起人" },
    { ...ink, duty: "work", activity: "正在核对第 28 份摊主资料" },
    { ...shen, duty: "work" },
    { ...he, duty: "look" },
  ]);
  const [mode, setMode] = useState<"normal" | "empty" | "loading" | "readonly">("normal");
  const fault = useFault();

  const search = async (query: string) => {
    const mine = (ticket.current += 1);
    setRemote((last) => ({ ...last, loading: true, error: undefined }));
    await wait(420);
    if (mine !== ticket.current) return;
    if (query.includes("错")) setRemote({ list: [], loading: false, error: "名录暂时连不上" });
    else setRemote({ list: options.filter((person) => [person.name, person.role ?? "", ...(person.keywords ?? [])].some((text) => text.includes(query.trim()))), loading: false });
  };

  return (
    <Section
      title="参与者与指派"
      text="人是圆形头像，智能体和小组是圆角方形。可以搜名字、职责或拼音。"
      switches={(
        <>
          {([["normal", "正常"], ["empty", "没有人"], ["loading", "载入中"], ["readonly", "只读"]] as const).map(([value, label]) => <Switch key={value} on={mode === value} onClick={() => setMode(value)}>{label}</Switch>)}
          <Switch on={fault.armed} onClick={fault.toggle}>下次保存失败</Switch>
        </>
      )}
    >
      <div className="du-workspace-demo-grid">
        <Participants
          people={mode === "empty" ? [] : people}
          loading={mode === "loading"}
          readOnly={mode === "readonly"}
          currentUserId="lin"
          candidates={options}
          duties={[
            { value: "lead", label: "主持", hint: "定方向，收尾" },
            { value: "work", label: "执行", hint: "可以改动内容" },
            { value: "look", label: "旁听", hint: "能看能评论" },
          ]}
          onAdd={async (ids) => {
            await fault.pass();
            setPeople((list) => [...list, ...everyone.filter((person) => ids.includes(person.id)).map((person) => ({ ...person, duty: "work" }))]);
          }}
          onRemove={async (id) => {
            await fault.pass();
            setPeople((list) => list.filter((person) => person.id !== id));
          }}
          onDutyChange={async (id, duty) => {
            await fault.pass();
            setPeople((list) => list.map((person) => (person.id === id ? { ...person, duty } : person)));
          }}
        />
        <div className="du-workspace-demo-stack">
          <div className="du-workspace-demo-field"><span>负责人，单选</span><AssigneePicker options={options} defaultValue={["shen"]} currentUserId="lin" /></div>
          <div className="du-workspace-demo-field"><span>协助的人，最多三位</span><AssigneePicker multiple max={3} label="协助的人" options={options} defaultValue={["ink", "zhou"]} currentUserId="lin" /></div>
          <div className="du-workspace-demo-field"><span>远程搜索，输入「错」看失败</span><AssigneePicker label="联系人" options={remote.list} people={everyone} loading={remote.loading} error={remote.error} onSearch={(query) => void search(query)} onRetry={() => void search("")} value={remoteValue} onChange={setRemoteValue} /></div>
        </div>
        <div className="du-workspace-demo-stack">
          <div className="du-workspace-row"><AssigneePicker appearance="chip" options={options} currentUserId="lin" /><AssigneePicker appearance="avatar" options={options} multiple defaultValue={["lin", "ink"]} /></div>
          <div className="du-workspace-row"><AssigneePicker options={options} defaultValue={["zhou"]} disabled /></div>
          <div className="du-workspace-row"><AssigneePicker options={options} defaultValue={["ink"]} readOnly /></div>
          <div className="du-workspace-row"><AssigneePicker options={options} invalid placeholder="必须指派一个人" /></div>
          <div className="du-workspace-row">{(["xs", "sm", "md", "lg", "xl"] as const).map((size, index) => <Avatar key={size} person={everyone[index] ?? lin} size={size} showPresence={index > 1} />)}</div>
          <div className="du-workspace-row"><AvatarStack people={everyone} max={3} /><PersonChip person={abacus} /><PersonChip person={zhou} onRemove={() => undefined} /></div>
        </div>
      </div>
    </Section>
  );
}

// ---------- 清单 ----------

const firstChecks: ChecklistItem[] = [
  { id: "k1", text: "电源插座离水槽一米以上", done: true, assignee: zhou },
  { id: "k2", text: "每个摊位留出一米二的通道", done: false, assignee: zhou, due: ago(DAY) },
  { id: "k3", text: "备好急救包和防滑垫", done: false, note: "去年的防滑垫在二楼储物间" },
  { id: "k4", text: "向周边住户发告知信", done: false, locked: "等邀请函定稿", due: ago(-2 * DAY) },
];

function ChecklistDemo() {
  const [items, setItems] = useState<ChecklistItem[]>(firstChecks);
  const [mode, setMode] = useState<"edit" | "tick" | "read" | "loading">("edit");
  const fault = useFault();
  const change = async (_: ChecklistItem[], what: ChecklistChange) => {
    await fault.pass();
    setItems((list) => applyChecklistChange(list, what));
  };
  return (
    <Section
      title="检查清单"
      text="拖动左侧手柄或按 Alt+上下键重排，F2 修改。把一段带编号的文字粘进输入框，会拆成多项。"
      switches={(
        <>
          {([["edit", "可编辑"], ["tick", "只勾选"], ["read", "只读"], ["loading", "载入中"]] as const).map(([value, label]) => <Switch key={value} on={mode === value} onClick={() => setMode(value)}>{label}</Switch>)}
          <Switch on={fault.armed} onClick={fault.toggle}>下次保存失败</Switch>
        </>
      )}
    >
      <div className="du-workspace-demo-grid" data-wide="">
        <Checklist title="开场前" items={items} onChange={change} fixed={mode === "tick"} readOnly={mode === "read"} loading={mode === "loading"} people={options} currentUserId="lin" />
        <Checklist title="收摊后" defaultItems={[]} emptyText="还没写。想到什么就先记下" />
      </div>
    </Section>
  );
}

// ---------- 投票 ----------

function PollDemo() {
  const [names, setNames] = useState<PollOption[]>([
    { id: "river", text: "河边开窑", note: "直接说地点", voters: [zhou, ink] },
    { id: "spring", text: "春泥", voters: [shen, he, abacus] },
    { id: "cup", text: "一只杯子的周末", voters: [] },
  ]);
  const [mine, setMine] = useState<string[]>([]);
  const [closed, setClosed] = useState(false);
  const [times, setTimes] = useState<PollOption[]>([
    { id: "sat-am", text: "周六上午", votes: 9 },
    { id: "sat-pm", text: "周六下午", votes: 12 },
    { id: "sun-am", text: "周日上午", votes: 7 },
  ]);
  const [myTimes, setMyTimes] = useState<string[]>([]);
  const fault = useFault();
  return (
    <Section title="投票" text="默认投完才看到结果，免得跟票。平票、人数不够、匿名、改票都有各自的说法。" switches={<Switch on={fault.armed} onClick={fault.toggle}>下次投票失败</Switch>}>
      <div className="du-workspace-demo-grid">
        <Poll
          question="市集叫什么名字？"
          author={lin}
          options={names}
          value={mine}
          eligible={7}
          closed={closed}
          closesAt={ago(-2 * DAY)}
          onVote={async (ids) => {
            await fault.pass();
            setNames((list) => list.map((option) => {
              const others = (option.voters ?? []).filter((person) => person.id !== lin.id);
              return { ...option, voters: ids.includes(option.id) ? [...others, lin] : others };
            }));
            setMine(ids);
          }}
          onAddOption={async (text) => {
            await wait(300);
            setNames((list) => [...list, { id: fresh("name"), text, voters: [] }]);
          }}
          onClose={async () => {
            await wait(300);
            setClosed(true);
          }}
        />
        <Poll
          question="哪些时段你能到场帮忙？"
          description="只统计人数，不显示是谁。"
          mode="multiple"
          maxChoices={2}
          anonymous
          reveal="always"
          options={times}
          value={myTimes}
          voterCount={myTimes.length > 0 ? 19 : 18}
          onVote={async (ids) => {
            await fault.pass();
            setTimes((list) => list.map((option) => ({ ...option, votes: (option.votes ?? 0) + Number(ids.includes(option.id)) - Number(myTimes.includes(option.id)) })));
            setMyTimes(ids);
          }}
        />
        <div className="du-workspace-demo-stack">
          <Poll question="海报用哪张照片？" closed value={["a"]} options={[{ id: "a", text: "窑口的火光", voters: [lin, ink] }, { id: "b", text: "手和泥", voters: [shen, zhou] }]} />
          <Poll question="要不要收门票？" closed quorum={5} value={[]} options={[{ id: "y", text: "收五元", voters: [he] }, { id: "n", text: "不收", voters: [shen, zhou] }]} />
        </div>
      </div>
    </Section>
  );
}

// ---------- 批注与讨论 ----------

const firstText: TextBlock[] = [
  { id: "p0", kind: "heading", text: "致摊主的邀请函" },
  { id: "p1", text: "四月第二个周末，我们想请你带着自己做的器物，到河边的草坪上摆一天摊。不收摊位费，只请你留一只杯子给下一年的人。" },
  { id: "p2", text: "现场有水、有电，有两座可以临时开火的小窑。若你愿意教人拉坯，请在回信里写明时长，我们会把它排进上午的安静时段。" },
  { id: "p3", kind: "quote", text: "东西不必完美，但要是你自己会每天用的。" },
  { id: "p4", text: "请在三月二十日前回信。下雨照常，草坪上会搭起帐篷。" },
];

function quoteAnchor(blockId: string, quote: string) {
  const at = firstText.find((block) => block.id === blockId)?.text.indexOf(quote) ?? 0;
  return { blockId, start: at, end: at + quote.length, quote };
}

const firstNotes: Annotation[] = [
  {
    id: "n1", anchor: quoteAnchor("p1", "不收摊位费，只请你留一只杯子给下一年的人"), comments: [
      { id: "m1", author: he, text: "不收费的话，帐篷的钱从哪里出？", at: ago(26 * HOUR) },
      { id: "m2", author: lin, text: "@算筹 已经在预算里留了这一项，见第 14 行。", at: ago(25 * HOUR) },
      { id: "m3", author: abacus, text: "确认过：帐篷租金 2400 元，在备用金内。", at: ago(24 * HOUR) },
      { id: "m4", author: he, text: "那我没问题了。", at: ago(5 * HOUR) },
      { id: "m5", author: shen, text: "「留一只杯子」这句很好，不要改。", at: ago(3 * HOUR) },
    ],
  },
  { id: "n2", anchor: quoteAnchor("p1", "留一只杯子"), comments: [{ id: "m6", author: zhou, text: "碗也可以吧？写「一件器物」更宽一些。", at: ago(2 * HOUR) }] },
  { id: "n3", anchor: quoteAnchor("p2", "两座可以临时开火的小窑"), comments: [{ id: "m7", author: zhou, text: "消防那边只批了一座，数字要改。", at: ago(50 * 60_000) }] },
  { id: "n4", anchor: quoteAnchor("p4", "三月二十日前"), resolved: { by: shen, at: ago(30 * HOUR) }, comments: [{ id: "m8", author: ink, text: "与报名须知里的日期一致。", at: ago(2 * DAY) }] },
];

function editThread<T extends Discussion>(list: readonly T[], id: string, change: (thread: T) => T): T[] {
  return list.map((thread) => (thread.id === id ? change(thread) : thread));
}

function NotesDemo() {
  const [blocks, setBlocks] = useState(firstText);
  const [notes, setNotes] = useState<Annotation[]>(firstNotes);
  const [loading, setLoading] = useState(false);
  const fault = useFault();
  const changed = blocks !== firstText;
  const say = (text: string) => ({ id: fresh("comment"), author: lin, text, at: Date.now() });
  return (
    <Section
      title="批注讨论"
      text="选中一段文字就能批注，批注可以重叠。原文改动后，能找回位置的自动跟过去，找不回的列在下方，讨论不丢。"
      switches={(
        <>
          <Switch on={changed} onClick={() => setBlocks(changed ? firstText : firstText.map((block) => (block.id === "p2" ? { ...block, text: "现场有水、有电，有一座小窑。若你愿意教人拉坯，请在回信里写明时长。" } : block.id === "p1" ? { ...block, text: `你好。${block.text}` } : block)))}>原文已改动</Switch>
          <Switch on={loading} onClick={() => setLoading(!loading)}>载入中</Switch>
          <Switch on={fault.armed} onClick={fault.toggle}>下次发送失败</Switch>
        </>
      )}
    >
      <AnnotatedText
        label="邀请函第二稿"
        blocks={blocks}
        annotations={notes}
        loading={loading}
        currentUser={lin}
        people={everyone}
        defaultActiveId="n3"
        onCreate={async (anchor, draft) => {
          await fault.pass();
          const id = fresh("note");
          setNotes((list) => [...list, { id, anchor, comments: [say(draft.text)] }]);
          return id;
        }}
        onReply={async (id, draft) => {
          await fault.pass();
          setNotes((list) => editThread(list, id, (note) => ({ ...note, comments: [...note.comments, say(draft.text)] })));
        }}
        onResolvedChange={async (id, resolved) => {
          await wait(250);
          setNotes((list) => editThread(list, id, (note) => ({ ...note, resolved: resolved ? { by: lin, at: Date.now() } : undefined })));
        }}
        onEdit={async (id, commentId, draft) => {
          await wait(250);
          setNotes((list) => editThread(list, id, (note) => ({ ...note, comments: note.comments.map((comment) => (comment.id === commentId ? { ...comment, text: draft.text, editedAt: Date.now() } : comment)) })));
        }}
        onDelete={async (id, commentId) => {
          await wait(250);
          setNotes((list) => editThread(list, id, (note) => ({ ...note, comments: note.comments.filter((comment) => comment.id !== commentId) })).filter((note) => note.comments.length > 0));
        }}
      />
    </Section>
  );
}

function ThreadDemo() {
  const [thread, setThread] = useState<Discussion>({
    id: "d1",
    comments: [
      { id: "d-1", author: zhou, text: "管理处说周六上午可以，下午要让给合唱团。", at: ago(4 * HOUR) },
      { id: "d-2", author: lin, text: "这句没有发出去，点重试再发。", at: ago(3 * HOUR), state: "failed" },
    ],
  });
  return (
    <Section title="独立讨论" text="同一套讨论也能挂在图片、日期或任何东西旁边。这里设为回车发送，Shift+回车换行。">
      <div className="du-workspace-demo-narrow">
        <DiscussionThread
          thread={thread}
          currentUser={lin}
          people={everyone}
          submitKey="enter"
          subject={<b>场地时段</b>}
          onReply={async (_, draft) => {
            await wait(400);
            setThread((last) => ({ ...last, comments: [...last.comments, { id: fresh("comment"), author: lin, text: draft.text, at: Date.now() }] }));
          }}
          onRetry={(_, commentId) => {
            const mark = (state: "sending" | undefined) => setThread((last) => ({ ...last, comments: last.comments.map((comment) => (comment.id === commentId ? { ...comment, state } : comment)) }));
            mark("sending");
            void wait(700).then(() => mark(undefined));
          }}
          onResolvedChange={(_, resolved) => setThread((last) => ({ ...last, resolved: resolved ? { by: lin, at: Date.now() } : undefined }))}
        />
      </div>
    </Section>
  );
}

// ---------- 审核 ----------

const policies: Array<{ label: string; policy: ReviewPolicy }> = [
  { label: "全部通过", policy: { kind: "all" } },
  { label: "至少两人", policy: { kind: "count", count: 2 } },
  { label: "一人即可", policy: { kind: "any" } },
];

function ReviewDemo() {
  const [who, setWho] = useState<Person>(lin);
  const [rule, setRule] = useState(1);
  const [reviewers, setReviewers] = useState<Reviewer[]>([
    { person: he, required: true },
    { person: abacus, verdict: "approve", comment: "各项合计与分项一致，备用金占 12%。", at: ago(2 * HOUR) },
    { person: lin },
  ]);
  const fault = useFault();
  const policy = policies[rule]?.policy;
  return (
    <Section
      title="审核决定"
      text="结论由各人的表态和规则算出，并说明为什么。内容改动后，旧的表态自动过期。"
      switches={(
        <>
          {[lin, he].map((person) => <Switch key={person.id} on={who.id === person.id} onClick={() => setWho(person)}>以{person.name}的身份</Switch>)}
          {policies.map((entry, index) => <Switch key={entry.label} on={rule === index} onClick={() => setRule(index)}>{entry.label}</Switch>)}
          <Switch on={false} onClick={() => setReviewers((list) => list.map((item) => ({ ...item, stale: item.verdict !== undefined })))}>改动内容</Switch>
          <Switch on={fault.armed} onClick={fault.toggle}>下次提交失败</Switch>
        </>
      )}
    >
      <div className="du-workspace-demo-grid" data-wide="">
        <Review
          key={who.id}
          title="市集预算第三版"
          reviewers={reviewers}
          policy={policy}
          currentUserId={who.id}
          due={ago(-DAY)}
          onRemind={() => wait(400)}
          onDecide={async ({ verdict, comment }: { verdict: Verdict; comment: string }) => {
            await fault.pass();
            setReviewers((list) => list.map((item) => (item.person.id === who.id ? { ...item, verdict, comment: comment || undefined, at: Date.now(), stale: false } : item)));
          }}
          history={[{ id: "r1", title: "第二版", at: ago(3 * DAY), reviewers: [{ person: he, verdict: "changes", comment: "漏了雨天的帐篷" }, { person: abacus, verdict: "approve" }] }]}
        >
          总额 18,600 元，其中帐篷 2,400 元、物料 6,150 元、餐饮 3,800 元，备用金 2,250 元。
        </Review>
        <div className="du-workspace-demo-stack">
          <Review title="海报终稿" closed reviewers={[{ person: shen, verdict: "approve", at: ago(DAY) }, { person: zhou, verdict: "abstain", comment: "我不懂版式。", at: ago(DAY) }]} />
          <div className="du-workspace-row">
            <ReviewBadge reviewers={reviewers} policy={policy} />
            <ReviewBadge reviewers={[{ person: he, verdict: "changes" }]} />
            <ReviewBadge reviewers={[{ person: he, verdict: "reject" }]} />
            <ReviewBadge reviewers={[{ person: he, verdict: "abstain", required: true }]} />
          </div>
        </div>
      </div>
    </Section>
  );
}

// ---------- 交接 ----------

function HandoffDemo() {
  const [who, setWho] = useState<Person>(shen);
  const [state, setState] = useState<HandoffState>("offered");
  const [response, setResponse] = useState<string>();
  const [opened, setOpened] = useState<string>();
  const go = (next: HandoffState, words?: string) => async () => {
    await wait(450);
    setState(next);
    setResponse(words);
  };
  return (
    <Section
      title="交接"
      text="接手的人逐条确认要当心的事之后才能接手，也可以写明缺什么再退回。"
      switches={(
        <>
          <Switch on={who.id === shen.id} onClick={() => setWho(shen)}>以接手人的身份</Switch>
          <Switch on={who.id === ink.id} onClick={() => setWho(ink)}>以交出人的身份</Switch>
          <Switch on={who.id === he.id} onClick={() => setWho(he)}>旁观</Switch>
        </>
      )}
    >
      <div className="du-workspace-demo-grid" data-wide="">
        <Handoff
          key={who.id}
          title="摊主介绍的写作"
          from={ink}
          to={shen}
          state={state}
          response={response}
          at={ago(40 * 60_000)}
          due={ago(-DAY)}
          currentUserId={who.id}
          summary="四十位摊主的资料都整理好了，接下来要把它们写成每人四十字的介绍。"
          done={["读完全部报名表", "核对了 38 位的姓名写法"]}
          remaining={["两位摊主还没回照片", "写四十段介绍", "请摊主本人过目"]}
          cautions={["苏师傅不希望提到以前的工作单位", "第 17 号和第 23 号同名，别写混"]}
          materials={[{ id: "table", name: "摊主资料汇总", hint: "40 行" }, { id: "photo", name: "器物照片", hint: "112 张" }]}
          onOpenMaterial={setOpened}
          onAccept={go("accepted", "沈一禾已接手，周三前给初稿。")}
          onReturn={async (reason) => go("returned", reason)()}
          onWithdraw={go("withdrawn")}
          onSend={go("offered")}
        />
        <div className="du-workspace-demo-stack">
          <Handoff title="现场签到台" from={lin} state="draft" currentUserId="lin" remaining={["借两张长桌", "打印名单"]} onSend={() => undefined} />
          {opened && <p className="du-workspace-hint" role="status">打开了材料：{opened}</p>}
        </div>
      </div>
    </Section>
  );
}

// ---------- 收件箱 ----------

const firstInbox: InboxItem[] = [
  { id: "i1", title: "请你审核市集预算第三版", body: "总额 18,600 元，比上一版多了雨天帐篷。", actors: [he], at: ago(12 * 60_000), unread: true, waiting: true, source: "预算", actions: [{ id: "approve", label: "通过", tone: "primary" }, { id: "later", label: "再看看" }] },
  { id: "i2", title: "在「邀请函第二稿」里提到了你", body: "@林见青 消防那边只批了一座，数字要改。", actors: [zhou], at: ago(50 * 60_000), unread: true, mentioned: true, source: "邀请函" },
  { id: "i3", title: "核对完 27 份摊主资料，有 2 份需要你判断", body: "第 17 号和第 23 号同名，器物照片也很像。", actors: [ink], at: ago(3 * HOUR), unread: true, waiting: true, source: "摊位" },
  { id: "i4", title: "投给了「春泥」", actors: [shen, he, abacus], at: ago(6 * HOUR), source: "投票" },
  { id: "i5", title: "场地租用将在两天后到期", at: ago(25 * HOUR), unread: true, source: "场地" },
  { id: "i6", title: "把「定下日期」标为完成", actors: [zhou], at: ago(2 * DAY), source: "看板" },
  { id: "i7", title: "加入了市集筹备", actors: [helpers], at: ago(9 * DAY) },
];

function InboxDemo() {
  const [items, setItems] = useState<InboxItem[]>(firstInbox);
  const [removed, setRemoved] = useState<InboxItem[]>([]);
  const [mode, setMode] = useState<"normal" | "loading" | "error" | "empty">("normal");
  const fault = useFault();
  const take = (ids: string[]) => {
    setRemoved((list) => [...list, ...items.filter((item) => ids.includes(item.id))]);
    setItems((list) => list.filter((item) => !ids.includes(item.id)));
  };
  return (
    <Section
      title="活动收件箱"
      text="上下键或 J、K 移动，回车打开，空格选择，E 归档，U 切换未读。容器变窄后，列表与内容改为进入和返回。"
      switches={(
        <>
          {([["normal", "正常"], ["empty", "空"], ["loading", "载入中"], ["error", "取不到"]] as const).map(([value, label]) => <Switch key={value} on={mode === value} onClick={() => setMode(value)}>{label}</Switch>)}
          <Switch on={fault.armed} onClick={fault.toggle}>下次归档失败</Switch>
          <Switch on={false} onClick={() => { setItems(firstInbox); setRemoved([]); setMode("normal"); }}>复原</Switch>
        </>
      )}
    >
      <div className="du-workspace-demo-inbox">
        <Inbox
          items={mode === "normal" ? items : []}
          loading={mode === "loading"}
          error={mode === "error" ? "收件箱暂时取不到" : undefined}
          onRetry={() => setMode("normal")}
          onReadChange={(ids, unread) => setItems((list) => list.map((item) => (ids.includes(item.id) ? { ...item, unread } : item)))}
          onArchive={async (ids) => {
            await fault.pass();
            take(ids);
          }}
          onRestore={(ids) => {
            setItems((list) => [...list, ...removed.filter((item) => ids.includes(item.id))]);
            setRemoved((list) => list.filter((item) => !ids.includes(item.id)));
          }}
          onSnooze={(ids) => take(ids)}
          onAction={async (id, action) => {
            await wait(400);
            setItems((list) => list.map((item) => (item.id === id ? { ...item, waiting: action !== "approve", unread: false, actions: action === "approve" ? undefined : item.actions, body: action === "approve" ? "你已通过。" : item.body } : item)));
          }}
          renderDetail={(item) => (
            <article className="du-workspace-demo-stack">
              <h3>{item.title}</h3>
              <p>{item.body ?? "没有更多内容。"}</p>
              {item.actors && <AvatarStack people={item.actors} />}
            </article>
          )}
        />
      </div>
      <div className="du-workspace-demo-inbox du-workspace-demo-narrow">
        <Inbox title="只要列表" items={items.slice(0, 4)} searchable={false} filters={[]} />
      </div>
    </Section>
  );
}

// ---------- 活动记录 ----------

function TimelineDemo() {
  const [earlier, setEarlier] = useState<"idle" | "loading" | "error" | "done">("idle");
  const fault = useFault();
  const by = (person: Person) => ({ actor: person.name, icon: <Avatar person={person} size="xs" decorative /> });
  return (
    <Section title="活动记录" text="一件事从头到尾发生过什么，改动写成「原来 → 现在」。" switches={<Switch on={fault.armed} onClick={fault.toggle}>下次载入失败</Switch>}>
      <div className="du-workspace-demo-grid" data-wide="">
        <Timeline
          most={4} time="relative"
          earlier={earlier === "done" ? undefined : { state: earlier, load: () => { setEarlier("loading"); fault.pass().then(() => setEarlier("done"), () => setEarlier("error")); } }}
          events={[
            { key: "e1", ...by(zhou), title: "改了场地安排", at: ago(20 * 60_000), changes: [{ field: "时段", from: "周六全天", to: "周六上午" }, { field: "备注", to: "下午让给合唱团" }] },
            { key: "e2", ...by(abacus), title: "核对了预算", at: ago(2 * HOUR), tone: "success", detail: "各项合计与分项一致，备用金占 12%。" },
            { key: "e3", title: "回信截止日前三天，已提醒 6 位没有回信的摊主", at: ago(5 * HOUR), tone: "info" },
            { key: "e4", ...by(he), title: "退回了预算第二版", at: ago(27 * HOUR), tone: "warning", note: "漏了雨天的帐篷。" },
            { key: "e5", ...by(lin), title: "把摊位数从三十加到四十", at: ago(3 * DAY), changes: [{ field: "摊位", from: "30", to: "40" }] },
            ...(earlier === "done" ? [{ key: "e6", ...by(lin), title: "发起了市集筹备", at: ago(12 * DAY) }] : []),
          ]}
        />
        <Timeline events={[]} />
      </div>
    </Section>
  );
}

export default {
  title: "协作与看板", id: "workspace",
  decorators: [(Story) => <div className="du-workspace-root du-workspace-demo"><Story /></div>],
} satisfies Meta;

export const Boards = { name: "看板", render: () => <BoardDemo /> };
export const Cards = { name: "任务卡", render: () => <CardDemo /> };
export const People = { name: "成员与选人", render: () => <PeopleDemo /> };
export const Checks = { name: "清单", render: () => <ChecklistDemo /> };
export const Votes = { name: "投票", render: () => <PollDemo /> };
export const Notes = { name: "正文批注", render: () => <NotesDemo /> };
export const Threads = { name: "讨论", render: () => <ThreadDemo /> };
export const Reviews = { name: "复核", render: () => <ReviewDemo /> };
export const Handoffs = { name: "交接", render: () => <HandoffDemo /> };
export const Letters = { name: "收件箱", render: () => <InboxDemo /> };
export const Times = { name: "经过", render: () => <TimelineDemo /> };

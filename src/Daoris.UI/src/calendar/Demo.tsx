/* 日期和时间：每一段都能直接操作。需要演示的失败、加载和限制在各段的开关里。 */
import { useMemo, useState, type ReactNode } from "react";
import { Button, TextButton } from "../foundation/button.tsx";
import {
  ActivityCalendar, addDays, applyScheduleChange, applyTimelineChange, Calendar, CalendarProvider, comingRanges, commonTimes, Countdown, DateField, DateRangeField, DateTimeField,
  DurationField, findSlots, formatDate, formatRange, fromICS, HoursGrid, joinDateTime, localZone, MomentInput, monthOf, OFFICE_HOURS, pastRanges, RecurrenceEditor,
  RelativeTime, Scheduler, settleMoment, SlotPicker, startOfWeek, TimeField, Timeline, TimeRangeField, toICS, toRRule, toWall, useNow, useSchedule, useToday,
  WeeklyHours, weekdayOf, ZonePicker, ZonePlanner,
  type CalendarEvent, type Clock, type DateRange, type DateText, type DateTimeText, type DayMark, type FieldSize, type Moment, type PlannerPlace, type Recurrence,
  type ScheduleChange, type ScheduleView, type Slot, type Span, type TimelineItem, type TimelineRow, type TimeRange, type WeekHours,
} from "./index.ts";
import { Choices } from "./parts/controls.tsx";
import "./styles/demo.css";

type Topic = "dates" | "times" | "rules" | "schedule" | "timeline";
const TOPICS = [
  { value: "schedule", label: "日程" }, { value: "timeline", label: "排期" }, { value: "dates", label: "日期" }, { value: "times", label: "时刻与时区" }, { value: "rules", label: "重复与可用时间" },
] as const satisfies readonly { value: Topic; label: string }[];

export default function Demo() {
  const [topic, setTopic] = useState<Topic>("schedule");
  const [lunar, setLunar] = useState(true);
  const [clock, setClock] = useState<"24" | "12">("24");
  const [sunday, setSunday] = useState(false);
  const today = useToday();
  // 放假与调休每年由国务院公布。这里是演示用的假数据，不是官方安排。
  const marks = useMemo<DayMark[]>(() => {
    const year = Number(today.slice(0, 4)) + 1;
    return [
      { date: `${year}-01-01`, kind: "rest", name: "元旦（示例）" }, { date: `${year}-01-02`, kind: "rest", name: "元旦（示例）" },
      { date: `${year}-01-03`, kind: "rest", name: "元旦（示例）" }, { date: `${year}-01-09`, kind: "work", name: "调休（示例）" },
    ];
  }, [today]);
  return (
    <CalendarProvider lunar={lunar} clock={Number(clock) as Clock} weekStart={sunday ? 0 : 1} marks={marks}>
      <div className="du-calendar-demo">
        <div className="du-calendar-demo-bar">
          <Choices label="看哪一部分" value={topic} options={TOPICS} onChange={setTopic} size="md" />
          <Toggle checked={lunar} onChange={setLunar}>农历和节气</Toggle>
          <Toggle checked={sunday} onChange={setSunday}>周日开始</Toggle>
          <Choices label="钟点写法" value={clock} onChange={setClock} options={[{ value: "24", label: "24 小时" }, { value: "12", label: "上午下午" }]} />
        </div>
        {topic === "schedule" && <ScheduleDemo />}
        {topic === "timeline" && <TimelineDemo />}
        {topic === "dates" && <DatesDemo />}
        {topic === "times" && <TimesDemo />}
        {topic === "rules" && <RulesDemo />}
      </div>
    </CalendarProvider>
  );
}

function Toggle({ checked, onChange, children }: { checked: boolean; onChange: (checked: boolean) => void; children: ReactNode }) {
  return <label className="du-calendar-check"><input type="checkbox" checked={checked} onChange={(event) => onChange(event.target.checked)} />{children}</label>;
}

function Section({ title, about, children }: { title: string; about: string; children: ReactNode }) {
  return <section className="du-calendar-demo-section"><header><h3>{title}</h3><p>{about}</p></header>{children}</section>;
}

const Out = ({ children }: { children: ReactNode }) => <p className="du-calendar-demo-out">{children}</p>;
const wait = (time: number) => new Promise<void>((done) => { window.setTimeout(done, time); });

/* ---------- 日程 ---------- */

function sampleEvents(today: DateText): CalendarEvent[] {
  const monday = startOfWeek(today, 1);
  const at = (day: number, time: string): DateTimeText => joinDateTime(addDays(monday, day), time);
  const zone = localZone();
  return [
    { id: "standup", title: "站会", start: at(-7, "09:30"), end: at(-7, "09:45"), repeat: { every: "week", weekdays: [1, 2, 3, 4, 5] }, hue: 5, place: "三楼茶水间" },
    { id: "review", title: "组件库评审", start: at(1, "10:00"), end: at(1, "11:30"), hue: 1, place: "听雨", people: ["露露", "阿澄", "小满"], note: "先看月视图的拖动，再看窄窗口。", reminders: [15] },
    { id: "clash", title: "和设计对稿", start: at(1, "11:00"), end: at(1, "12:00"), hue: 7, status: "tentative" },
    { id: "lunch", title: "午休", start: at(0, "12:15"), end: at(0, "13:15"), repeat: { every: "day" }, hue: 3, free: true },
    { id: "deep", title: "写排期算法", start: at(2, "14:00"), end: at(2, "17:30"), hue: 4, note: "关掉消息，专心写。" },
    { id: "overseas", title: "与纽约团队同步", start: `${addDays(monday, 3)}T08:30`, end: `${addDays(monday, 3)}T09:15`, zone: "America/New_York", hue: 6, repeat: { every: "week", interval: 2, weekdays: [4] }, link: "https://example.com/meet" },
    { id: "trip", title: "杭州出差", allDay: true, start: addDays(monday, 3), end: addDays(monday, 5), hue: 2, place: "杭州" },
    { id: "night", title: "数据迁移", start: at(4, "22:00"), end: at(5, "02:30"), hue: 8, status: "confirmed" },
    { id: "pay", title: "发工资", allDay: true, start: `${monthOf(today)}-10`, end: `${monthOf(today)}-10`, repeat: { every: "month", nth: { position: -1, weekday: "workday" } }, hue: 3, locked: true },
    { id: "call", title: "回电话", start: `${today}T16:00`, end: `${today}T16:20`, zone, hue: 1 },
    { id: "cancelled", title: "供应商来访", start: at(3, "15:00"), end: at(3, "16:00"), hue: 5, status: "cancelled" },
  ];
}

const ROOMS = [{ id: "rain", name: "听雨", note: "8 人，有屏幕" }, { id: "wind", name: "临风", note: "4 人" }, { id: "snow", name: "煮雪", note: "20 人" }];

function ScheduleDemo() {
  const today = useToday();
  const schedule = useSchedule(() => sampleEvents(today));
  const [view, setView] = useState<ScheduleView>("week");
  const [mode, setMode] = useState<"now" | "slow" | "fail">("now");
  const [state, setState] = useState<"ready" | "loading" | "error" | "readonly">("ready");
  const [zone, setZone] = useState(localZone());
  const [log, setLog] = useState("还没有改动。");
  const [text, setText] = useState("");
  const change = (item: ScheduleChange) => {
    const name = item.kind === "remove" ? item.before.title : item.event.title;
    const scope = item.kind === "create" ? "" : `，范围 ${item.scope}`;
    setLog(`${{ create: "新建", update: "修改", remove: "删除" }[item.kind]}“${name || "没有标题"}”${scope}`);
    if (mode === "now") { schedule.apply(item); return; }
    // 真实的服务：先等结果，成功后才更新自己的数据。
    return wait(900).then(() => {
      if (mode === "fail") throw new Error("网络断开了");
      schedule.apply(item);
    });
  };
  const [roomEvents, setRoomEvents] = useState<CalendarEvent[]>(() => [
    { id: "r1", title: "季度规划", start: `${today}T09:30`, end: `${today}T11:00`, resource: "snow", hue: 1 },
    { id: "r2", title: "面试", start: `${today}T10:00`, end: `${today}T11:00`, resource: "wind", hue: 5 },
    { id: "r3", title: "组件库评审", start: `${today}T14:00`, end: `${today}T15:30`, resource: "rain", hue: 4 },
    { id: "r4", title: "还没定会议室", start: `${today}T16:00`, end: `${today}T17:00`, hue: 7 },
  ]);
  return (
    <>
      <Section title="日周月日程" about="在空处点一下或拖出一段来新建，拖动日程改时间，拖边缘改长短，按住 Alt 拖是复制。按住 Ctrl 滚动可以缩放时间格。拖重复的日程时，会问改哪几次。">
        <div className="du-calendar-demo-row">
          <Choices label="保存方式" value={mode} onChange={setMode} options={[{ value: "now", label: "立即保存" }, { value: "slow", label: "慢一秒" }, { value: "fail", label: "总是失败" }]} />
          <Choices label="状态" value={state} onChange={setState} options={[{ value: "ready", label: "正常" }, { value: "loading", label: "加载中" }, { value: "error", label: "取不到" }, { value: "readonly", label: "只读" }]} />
          <ZonePicker value={zone} onChange={setZone} label="显示时区" hideLabel quiet />
        </div>
        <Scheduler {...schedule.props} onChange={change} view={view} onViewChange={setView} views={["day", "days", "workweek", "week", "month", "agenda", "year"]} timeZone={zone} hours={OFFICE_HOURS} weekNumbers
          extraZones={zone === "America/New_York" ? undefined : ["America/New_York"]} loading={state === "loading"} readOnly={state === "readonly"} error={state === "error" ? "取不到日程，可能是网络断开了。" : undefined}
          onRetry={() => setState("ready")} />
        <Out>{log}</Out>
        <div className="du-calendar-demo-row">
          <Button size="sm" onClick={() => setText(toICS(schedule.events, { name: "道衍示例" }))}>导出日历文件</Button>
          <Button size="sm" disabled={!text} onClick={() => {
            const { events, skipped } = fromICS(text);
            schedule.reset(events);
            setLog(`读回 ${events.length} 项${skipped.length ? `，${skipped.length} 项没有读入：${skipped.map((item) => `${item.title}（${item.reason}）`).join("、")}` : ""}`);
          }}>再读回来</Button>
        </div>
        {text && <Out><code>{text.slice(0, 260)}…</code></Out>}
      </Section>
      <Section title="会议室并排" about="同一天里按会议室或人分列。左右拖就是换会议室，没有指定的列在上面。">
        <Scheduler events={roomEvents} view="day" views={["day"]} resources={ROOMS} hours={OFFICE_HOURS}
          onChange={(item) => setRoomEvents((list) => applyScheduleChange(list, item))} />
      </Section>
    </>
  );
}

/* ---------- 排期 ---------- */

const PEOPLE: TimelineRow[] = [
  { id: "lulu", name: "露露", note: "包入口与画廊" }, { id: "cheng", name: "阿澄", note: "日期和时间" }, { id: "man", name: "小满", note: "画布", capacity: 2 }, { id: "qiu", name: "秋白" },
];

function TimelineDemo() {
  const today = useToday();
  const [readOnly, setReadOnly] = useState(false);
  const [items, setItems] = useState<TimelineItem[]>(() => [
    { id: "a", title: "定共享变量", resource: "lulu", start: addDays(today, -9), end: addDays(today, -4), hue: 1, progress: 1 },
    { id: "b", title: "日期内核", resource: "cheng", start: addDays(today, -3), end: addDays(today, 3), hue: 4, progress: 0.6, after: ["a"] },
    { id: "c", title: "日程视图", resource: "cheng", start: addDays(today, 4), end: addDays(today, 13), hue: 5, progress: 0, after: ["b"] },
    { id: "d", title: "节点画布", resource: "man", start: addDays(today, -5), end: addDays(today, 8), hue: 7, progress: 0.35, after: ["a"] },
    { id: "e", title: "思维导图", resource: "man", start: addDays(today, 2), end: addDays(today, 9), hue: 6, tentative: true },
    { id: "f", title: "画廊", resource: "lulu", start: addDays(today, 10), end: addDays(today, 18), hue: 2, after: ["c", "d"], note: "等日程和画布都能用了再收尾。" },
    { id: "g", title: "发布", resource: "lulu", start: addDays(today, 20), end: addDays(today, 20), hue: 8, locked: true, after: ["f"] },
    { id: "h", title: "键盘走查", days: 4, hue: 3 }, { id: "i", title: "写说明", days: 2, hue: 5 },
  ]);
  return (
    <Section title="人员排期" about="横着拖改日期，竖着拖换人，两头拖改长短，空白处拖出新的一段。下面“还没排”的可以直接拖上去。红色虚线表示后一件排在了前一件完成之前，红色底线表示这个人那天排得太满。">
      <Toggle checked={readOnly} onChange={setReadOnly}>只读</Toggle>
      <Timeline rows={PEOPLE} items={items} readOnly={readOnly} onChange={(change) => setItems((list) => applyTimelineChange(list, change))} />
      <Timeline rows={[]} items={[]} emptyText="没有成员时是这样。" />
    </Section>
  );
}

/* ---------- 日期 ---------- */

function DatesDemo() {
  const today = useToday();
  const [size, setSize] = useState<FieldSize>("md");
  const [disabled, setDisabled] = useState(false);
  const [date, setDate] = useState<DateText | null>(today);
  const [range, setRange] = useState<DateRange | null>({ start: addDays(today, 2), end: addDays(today, 6) });
  const [several, setSeveral] = useState<DateText[]>([today, addDays(today, 3)]);
  const [week, setWeek] = useState<DateRange | null>(null);
  const [due, setDue] = useState<DateText | null>(null);
  const [trip, setTrip] = useState<DateRange | null>(null);
  const [moment, setMoment] = useState<Moment | null>(null);
  const [day, setDay] = useState<DateText | null>(null);
  const activity = useMemo(() => {
    const values: Record<DateText, number> = {};
    for (let index = 0; index < 370; index += 1) {
      const at = addDays(today, -index);
      const wave = Math.sin(index / 9) + Math.sin(index / 2.7) + ((index * 7919) % 13) / 6;
      const count = Math.round(Math.max(0, wave * (weekdayOf(at) % 6 === 0 ? 1.2 : 4.5)));
      if (count) values[at] = count;
    }
    return values;
  }, [today]);
  return (
    <>
      <Section title="月历" about="方向键走格子，PageUp 和 PageDown 翻月，加 Shift 翻年，按 T 回到今天。点月份可以直接挑年月。">
        <div className="du-calendar-demo-row">
          <Choices label="尺寸" value={size} onChange={setSize} options={[{ value: "sm", label: "小" }, { value: "md", label: "中" }, { value: "lg", label: "大" }]} />
          <Toggle checked={disabled} onChange={setDisabled}>停用</Toggle>
        </div>
        <div className="du-calendar-demo-row">
          <div className="du-calendar-demo-box"><Calendar value={date} onChange={setDate} size={size} disabled={disabled} weekNumbers toggle
            dots={(at) => (weekdayOf(at) === 2 ? [{ hue: 1, label: "评审" }, { hue: 5, label: "站会" }] : weekdayOf(at) === 4 ? [{ hue: 6, label: "同步" }] : undefined)} footer={date ? <span>{formatDate(date, "full")}</span> : <span>还没选</span>} /></div>
          <div className="du-calendar-demo-box"><Calendar mode="multiple" value={several} onChange={setSeveral} limit={5} size={size} disabled={disabled} lunar={false} footer={<span>选了 {several.length} 天，最多 5 天</span>} /></div>
          <div className="du-calendar-demo-box"><Calendar mode="week" value={week} onChange={setWeek} size={size} disabled={disabled} lunar={false} footer={<span>{week ? formatRange(week) : "点任意一天选整周"}</span>} /></div>
        </div>
        <div className="du-calendar-demo-row">
          <div className="du-calendar-demo-box"><Calendar mode="range" months={2} value={range} onChange={setRange} size={size} disabled={disabled} min={today} maxDays={14}
            isDisabled={(at) => (at === addDays(today, 9) ? "这天已经订满" : false)} /></div>
        </div>
        <Out>区间最多 14 天，今天以前不能选，中间有一天订满了，不能跨过去。可以按住拖出区间，也可以拖已有区间的一头。</Out>
      </Section>
      <Section title="日期输入" about="直接敲数字，敲满自动去下一格，上下键加减。粘贴“下周三”“12月25日至28日”也认得。Alt 加下方向键打开月历。">
        <div className="du-calendar-demo-fields">
          <DateField label="截止日期" size={size} disabled={disabled} value={due} onChange={setDue} min={today} help="今天或以后"
            presets={[{ label: "今天", date: today }, { label: "明天", date: (at) => addDays(at, 1) }, { label: "下周一", date: (at) => addDays(startOfWeek(at, 1), 7) }, { label: "两周后", date: (at) => addDays(at, 14) }]} />
          <DateRangeField label="出差" size={size} disabled={disabled} value={trip} onChange={setTrip} presets={comingRanges} maxDays={30} />
          <DateRangeField label="筛选记录" size={size} disabled={disabled} presets={pastRanges} max={today} defaultValue={{ start: addDays(today, -6), end: today }} />
          <MomentInput label="用说的写" size={size} disabled={disabled} value={moment} onChange={setMoment} help="试试 明天下午三点、下周五、3 天后、中秋、月底" />
          <DateField label="只读" size={size} readOnly value={today} />
          <DateField label="外面判定的错误" size={size} defaultValue={addDays(today, 1)} required error="这天你已经有别的安排" />
        </div>
        <Out>截止 {due ?? "空"}；出差 {trip ? `${trip.start} 到 ${trip.end}` : "空"}；读成 {moment ? settleMoment(moment, toWall(Date.now(), localZone())) : "空"}</Out>
      </Section>
      <Section title="一年的活动" about="颜色分四档，按实际分布来定，不会被特别忙的一天压平。方向键可以逐天看。">
        <ActivityCalendar values={activity} unit="次对话" value={day} onSelect={setDay} />
      </Section>
    </>
  );
}

/* ---------- 时刻与时区 ---------- */

function TimesDemo() {
  const today = useToday();
  const now = useNow();
  const [time, setTime] = useState<string | null>("09:30");
  const [span, setSpan] = useState<TimeRange | null>({ start: "14:00", end: "15:30" });
  const [length, setLength] = useState<number | null>(45);
  const [when, setWhen] = useState<DateTimeText | null>(`${today}T10:00`);
  const [zone, setZone] = useState("America/New_York");
  const [places, setPlaces] = useState<PlannerPlace[]>([{ zone: "Asia/Shanghai", note: "露露、阿澄" }, { zone: "Europe/London", note: "Mara" }, { zone: "America/New_York", note: "Sam、Noor" }]);
  const [pick, setPick] = useState<Span | null>(null);
  const [day, setDay] = useState<DateText>(today);
  const [adding, setAdding] = useState("Asia/Tokyo");
  const [from] = useState(() => Date.now());
  const [round, setRound] = useState(1);
  // 二〇二七年三月十四日凌晨，纽约从两点直接拨到三点。
  const [gap, setGap] = useState<DateTimeText | null>("2027-03-14T02:30");
  const good = useMemo(() => commonTimes(places, day, 1, 60), [places, day]);
  return (
    <>
      <Section title="时刻、时段和时长" about="时段写反了可以一键对调。时长可以写“90 分钟”“1.5 小时”或“1:30”。">
        <div className="du-calendar-demo-fields">
          <TimeField label="提醒时间" value={time} onChange={setTime} />
          <TimeField label="营业时间内" defaultValue="10:00" min="09:00" max="18:00" step={15} help="9 点到 18 点" />
          <TimeRangeField label="会议" value={span} onChange={setSpan} />
          <TimeRangeField label="夜班" overnight defaultValue={{ start: "22:00", end: "06:00" }} />
          <DurationField label="预计用时" value={length} onChange={setLength} min={5} max={480} />
        </div>
        <Out>提醒 {time ?? "空"}；会议 {span ? `${span.start} 到 ${span.end}` : "空"}；用时 {length ?? "空"} 分钟</Out>
      </Section>
      <Section title="带时区的时间" about="和你不在同一个时区时，下面会写出你这里是几点。遇到夏令时跳过或重复的钟点，会说清楚按哪个算。">
        <div className="du-calendar-demo-fields">
          <DateTimeField label="开始" value={when} onChange={setWhen} zone={zone} onZoneChange={setZone} />
          <DateTimeField label="夏令时跳过的一刻" value={gap} onChange={setGap} zone="America/New_York" />
          <ZonePicker label="时区" defaultValue="Europe/London" help="可以搜城市、国家、缩写或 UTC+8" />
        </div>
      </Section>
      <Section title="跨时区找时间" about="绿色是当地工作时间，灰色是休息时间。拖出一段，或者用左右方向键移动，加 Shift 改长短。">
        <div className="du-calendar-demo-row">
          <DateField label="哪一天" hideLabel size="sm" required value={day} onChange={(next) => { if (next) { setDay(next); setPick(null); } }} />
          <ZonePicker label="加一个城市" hideLabel size="sm" value={adding} onChange={setAdding} />
          <Button size="sm" disabled={places.some((place) => place.zone === adding)} onClick={() => setPlaces([...places, { zone: adding }])}>加上</Button>
          <Button size="sm" hint={good.length ? undefined : "这天没有大家都在工作的时间"} disabled={!good.length} onClick={() => setPick(good[0])}>找共同的工作时间</Button>
        </div>
        <ZonePlanner places={places} date={day} value={pick} onChange={setPick} onRemove={(zone) => setPlaces(places.filter((place) => place.zone !== zone))} />
      </Section>
      <Section title="会走的时间" about="整分刷新，页面切走再回来会立即校正。">
        <div className="du-calendar-demo-row">
          <RelativeTime at={from} /><RelativeTime at={now - 7_200_000} /><RelativeTime at={now - 3 * 86_400_000} /><RelativeTime at={now + 5_400_000} />
          <Countdown key={round} from={from} to={from + 90_000 * round} doneText="歇好了" /><Countdown to={from + 100_000_000} />
          <TextButton onClick={() => setRound(round + 1)}>再加九十秒</TextButton>
        </div>
      </Section>
    </>
  );
}

/* ---------- 重复与可用时间 ---------- */

function RulesDemo() {
  const today = useToday();
  const [start, setStart] = useState<DateText>(today);
  const [rule, setRule] = useState<Recurrence>({ every: "week", weekdays: [weekdayOf(today)] });
  const [hours, setHours] = useState<WeekHours>({ ...OFFICE_HOURS, 3: [{ start: "09:00", end: "12:00" }, { start: "14:00", end: "18:00" }] });
  const [state, setState] = useState<"ready" | "loading" | "error">("ready");
  const [fail, setFail] = useState(false);
  const [slot, setSlot] = useState<Span | null>(null);
  const [taken, setTaken] = useState<Span[]>([]);
  const slots = useMemo<Slot[]>(() => findSlots({
    from: today, to: addDays(today, 30), hours, minutes: 45, step: 45, after: 15, notBefore: toWall(Date.now() + 7_200_000, "Asia/Shanghai"),
    busy: [{ start: `${addDays(today, 1)}T09:00`, end: `${addDays(today, 1)}T11:30` }, ...taken],
  }).map((item, index) => ({ ...item, left: index % 7 === 3 ? 0 : 3 - (index % 3) })), [today, hours, taken]);
  return (
    <>
      <Section title="重复规则" about="改规则时，下面马上列出接下来是哪几天。小月没有的日子会提醒。">
        <div className="du-calendar-demo-row">
          <DateField label="第一次" required value={start} onChange={(next) => { if (next) setStart(next); }} />
        </div>
        <RecurrenceEditor value={rule} onChange={setRule} start={start} />
        <Out><code>RRULE:{toRRule(rule)}</code></Out>
      </Section>
      <Section title="每周可用时间" about="左边用写的，右边用刷的，改的是同一份。刷的时候，从空格子开始是涂上，从满格子开始是擦掉。">
        <div className="du-calendar-demo-fields">
          <WeeklyHours value={hours} onChange={setHours} />
          <HoursGrid value={hours} onChange={setHours} from={8} to={20} />
        </div>
      </Section>
      <Section title="预约" about="空档由上面的可用时间算出，两个预约之间留十五分钟。换个时区看，日子也会跟着变。">
        <div className="du-calendar-demo-row">
          <Choices label="状态" value={state} onChange={setState} options={[{ value: "ready", label: "正常" }, { value: "loading", label: "加载中" }, { value: "error", label: "取不到" }]} />
          <Toggle checked={fail} onChange={setFail}>预约总是失败</Toggle>
        </div>
        <SlotPicker slots={slots} zone="Asia/Shanghai" value={slot} onChange={setSlot} loading={state === "loading"} error={state === "error" ? "取不到空档。" : undefined} onRetry={() => setState("ready")}
          onConfirm={async (item) => { await wait(700); if (fail) throw new Error("被别人先约走了"); setTaken([...taken, item]); }} />
      </Section>
    </>
  );
}

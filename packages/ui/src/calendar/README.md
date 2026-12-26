# 日历 calendar

日期、时刻、时区、周期、可用时间、日程和排期。只依赖 React 19 和 `foundation` 的共享变量，没有第三方日期库。

```tsx
import { Calendar as calendar } from "@daoris/ui";
import "@daoris/ui/style.css";

const { CalendarProvider, DateField, Scheduler, useSchedule } = calendar;

function Page() {
  const schedule = useSchedule([{ id: "1", title: "评审", start: "2026-12-22T10:00", end: "2026-12-22T11:00" }]);
  return (
    <CalendarProvider weekStart={1} lunar>
      <Scheduler {...schedule.props} defaultView="week" />
    </CalendarProvider>
  );
}
```

## 数据怎么写

全部是普通文本，能直接比较先后，也能直接存进 JSON。

|类型|例子|说明|
|---|---|---|
|`DateText`|`2026-12-22`|一天。年份支持 1000 到 9999|
|`TimeText`|`09:30`|时段的结束可以写 `24:00`|
|`DateTimeText`|`2026-12-22T09:30`|墙上时间，不带时区|
|`DateRange`|`{ start, end }`|两端都包含|
|`TimeRange` `Span`|`{ start, end }`|不包含结束那一刻|

墙上时间加时区才是真实时刻：`toInstant(wall, zone)` 得到毫秒数，`toWall(instant, zone)` 反过来。

- 夏令时跳过的钟点顺延同样的长度，重复的钟点默认取前一次，`wallStatus` 告诉你是哪一种。
- 时间格每天都画 24 小时。切换夏令时的那天，跨过切换点的日程按墙上时间画，长度和真实时长差一小时。

## 共同设定

`CalendarProvider`：`weekStart` `timeZone` `clock`（24 或 12）`lunar` `marks` `now`。组件自己的属性优先。可以嵌套，只覆盖写了的几项。`now` 可以固定，方便截图和测试。

`marks` 是放假和调休：`{ date, kind: "rest" | "work", name }`。这份安排每年由国务院公布，库里不带，也不推算。农历、节气和节日由库算出。

## 组件

### 选日期

|组件|要点|
|---|---|
|`Calendar`|`mode` 为 `single` `multiple` `week` `range`。`months` 并排几个月，`min` `max` `isDisabled` 限制（返回文字就是原因），`dots` 画小圆点，`minDays` `maxDays` `acrossDisabled` 约束区间，`toggle` 允许再点一次取消|
|`DateField`|分段输入加月历，`presets` 快捷选项|
|`DateRangeField`|两头连着写。`pastRanges` 和 `comingRanges` 是现成的快捷区间|
|`DateTimeField`|日期加时刻。写了 `zone` 会检查夏令时，并换算给看的人；写了 `onZoneChange` 可以换时区|
|`MomentInput`|写“明天下午三点”“3 天后”“中秋”。给出 `{ date, time }`，用 `settleMoment` 补全|

### 时刻与时区

|组件|要点|
|---|---|
|`TimeField` `TimeRangeField`|`step` 是上下键和列表的步长，直接敲数字不受限。`overnight` 允许跨到第二天|
|`TimeColumns`|只要滚动的时、分两列时用它|
|`DurationField`|值是分钟数。读“90 分钟”“1.5 小时”“1:30”|
|`ZonePicker`|搜城市、国家、缩写、偏移。`at` 指定看哪一刻的偏移|
|`ZonePlanner`|几个城市排在一起拖出时段。拖动中会连续调用 `onChange`。`commonTimes` 直接算出共同的工作时间|
|`RelativeTime` `Countdown`|会走的时间。`Countdown` 到点时调用一次 `onDone`|

### 周期与可用时间

|组件|要点|
|---|---|
|`RecurrenceField`|常用规则的选择框，选“自定义”后展开编辑|
|`RecurrenceEditor`|完整编辑，随时列出接下来几次|
|`WeeklyHours` `HoursGrid`|同一种值的两种改法：写和刷|
|`SlotPicker`|约时间。`onConfirm` 返回 Promise，失败时留在原处可以再试|

`toRRule` 和 `fromRRule` 与标准文本互换。`fromRRule` 遇到表达不了的规则返回 `null`，不会丢掉一半。每月 31 日在小月跳过；要每月都有，用 `monthDays: [-1]`。

### 日程

`Scheduler` 有七种视图：`day` `days` `workweek` `week` `month` `agenda` `year`。数据归使用者，每次操作给一条 `ScheduleChange`：

- 直接用 `applyScheduleChange(events, change)` 得到新列表，或者用 `useSchedule`，它带撤销和重做。
- `onChange` 返回 Promise 时，画面先按改过的样子显示。请在成功之后再更新 `events`。失败会退回原样，并写出原因，可以再试或放弃。
- 改动重复的日程会问“只这一次、这次和以后、全部”，结果在 `change.scope` 里。`change.event` 的起止是这一次改过之后的。

`CalendarEvent` 要留意的几项：

|字段|说明|
|---|---|
|`allDay`|`start` 和 `end` 写 `DateText`，`end` 包含那一天|
|`zone`|起止是哪个时区的。不写就是浮动时间，在哪里看都是同一个钟点|
|`hue`|1 到 8，对应 `--du-hue-*`|
|`locked` `free`|不能修改；不占用时间，也不算冲突|
|`resource`|配合 `resources`，日视图按会议室或人分列|

`onOpen` 返回 `true` 就不弹自带的详情，`renderEvent` 和 `renderDetails` 换掉或补充内容。`EventDetails` `EventEditor` `ScopeDialog` 也可以单独用。

`toICS` 和 `fromICS` 读写日历文件。`fromICS` 把没读进来的放在 `skipped` 里，附上原因。

### 排期

`ScheduleTimeline` 一行一个人，一格一天。`items` 没有行或日期的算“还没排”，列在下面等着拖上去。`after` 写依赖，`brokenLinks` 找出排早了的；`capacity` 是同时能做几件，`overloadedDays` 找出太满的日子。变更用 `applyTimelineChange`。

### 其他

`ActivityCalendar` 画一年里每天的数量。`findSlots` 从可用时间和已占用时间里找空档。

## 按键

|在哪里|按键|
|---|---|
|月历|方向键走格子；Home、End 到周首尾；PageUp、PageDown 翻月，加 Shift 翻年；T 回今天；Esc 放弃选了一半的区间|
|分段输入|数字直接写；上下键加减；左右键换格；退格清除；Alt+↓ 打开浮层；可以复制和粘贴|
|日程|D X O W M A Y 换视图；T 今天；J K 前后翻；N 新建；Ctrl+Z、Ctrl+Y 撤销重做|
|日程块|回车看详情；方向键换到前后一项；Alt+方向键移动，再加 Shift 改结束；Delete 删除|
|时间格空处|方向键选时间，Shift+上下改长短，回车新建；Ctrl+滚轮缩放|
|排期|Alt+方向键移动或换人，Alt+Shift+左右改结束；回车看详情；Delete 删除|

拖动时按 Esc 取消。日程按住 Alt 拖是复制。触摸屏上按住约三分之一秒开始拖。

## 边界

- 界面有中文和英文。农历、节气，以及“下周三下午三点”这种写法只认中文。
- 时刻精确到分，没有秒。
- 日程没有做虚拟滚动。列表和年视图会把范围内的每一次都画出来，几千次以上请先按 `onRangeChange` 取数据。
- 浮层用浏览器的 Popover，颜色用 `light-dark()` 和 `color-mix()`，需要 2024 年以后的浏览器内核。
- 节气由太阳黄经算出，误差十几分钟。交节贴着北京时间零点时，可能差一天。
- `.ics` 里单独改过的某一次（`RECURRENCE-ID`）读不进来，会列在 `skipped`。写出时用 IANA 时区名，不附 `VTIMEZONE`。

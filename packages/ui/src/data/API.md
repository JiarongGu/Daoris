# 数据展示

表格、筛选、图表、指标、时间线、明细、钻取，以及它们共同的加载、空白、出错状态。全部画法都在这里，没有引入图表库或表格库；颜色、按钮、图标、浮层规则来自 `foundation`。

```tsx
import { Data } from "@daoris/ui";
import "@daoris/ui/style.css";

const { DataTable, StatusCell, formatMoney } = Data;

const columns: Data.DataColumn<Task>[] = [
  { key: "title", title: "任务", width: 240, grow: 1, pin: "left", card: "title" },
  { key: "state", title: "状态", groupable: true, render: (row) => <StatusCell tone={row.tone}>{row.state}</StatusCell> },
  { key: "cost", title: "花费", align: "end", firstSort: "desc", format: (value) => formatMoney(Number(value)) },
];

<DataTable label="任务" columns={columns} rows={tasks} rowKey={(row) => row.id} onRowOpen={open} />
```

几条贯穿全部组件的约定：

- 每个图表和表格都要给 `label`。它不显示，是读屏软件听到的名字。
- 选中、展开、视图、路径这类状态，给值就由外面管，不给就自己管。
- `null` 是没有数据，画成断开、空格子或 `–`，不会当成零。
- 数字怎么写由 `format` 决定；不给就按当前语言写。
- 点得开的东西有自己的事件，例如 `onRowOpen`。没给，它就不会显示成能点的样子。

## 表格

|导出|用途|
|---|---|
|`DataTable`|表格本身。行和列都只画看得见的部分。|
|`DataTableTools`|上方一排：排序、分组、列、行高、导出。和表格共用同一个 `view`。|
|`BulkBar`|勾选之后浮在表格底部的批量操作，`count` 为 0 时不出现。|
|`DataPager`|分页。`page` 从 1 开始。|
|`StatusCell` `TitleCell` `BarCell` `TagsCell`|四种常见格子。|
|`toCsv`|把表格写成 CSV 文字，存成文件由宿主做。以 `=`、`+`、`-`、`@` 开头的文字会先处理，表格软件不会当公式执行。|

### 列

|字段|说明|
|---|---|
|`value`|排序、分组、复制、导出都取它，默认读 `row[key]`。|
|`format` `render`|`format` 写成文字，`render` 画成元素。两个都给时，复制和导出仍用文字。|
|`width` `minWidth` `maxWidth` `grow`|`grow` 分剩余宽度；手动调过宽度的列不再参与。|
|`pin`|固定在 `left` 或 `right`。固定列合计超过约六成宽度时只留第一列。|
|`firstSort`|第一次点表头的方向。数字和时间常用 `desc`。|
|`sortable` `resizable` `movable` `hideable`|默认都可以，写 `false` 关掉。`groupable` 默认关。|
|`summary`|合计行与分组行里写什么。|
|`edit`|就地编辑：`text`、`number`、`choice`。`check` 返回一句话就是不通过。|
|`interactive`|格子里有链接或按钮。回车先进到格子里，Escape 回来。|
|`card`|窄处卡片里的位置：`title`、`lead`、`detail`、`hide`。|

`columns` 放在模块里或用 `useMemo` 保持同一引用，换引用会重新排序和排版。

### 常用属性

|属性|说明|
|---|---|
|`height`|最高多高，默认 480，内容少就跟着变矮；`"fill"` 占满外层。|
|`view` `defaultView` `onViewChange`|排序、列次序、隐藏、宽度、固定、分组、行高。一个能存成 JSON 的对象，`emptyTableView` 是空的那份。|
|`manualSort`|排序由服务器做，表格只报告变化。|
|`selection` `selected` `onSelectedChange` `canSelect`|`none`、`single`、`multi`。|
|`onRowOpen` `openOn` `currentRow`|单击或双击打开；`currentRow` 标出旁边正开着的那行。|
|`rowActions`|行菜单，右键、行尾按钮、Shift+F10 都能打开。|
|`detail`|行下展开的内容，高度不限，会自动量。|
|`childRows`|有下级就成了树。|
|`onCellEdit`|返回 Promise 时格子显示正在保存；失败会带着原来输入的内容回到编辑，并写出原因。|
|`more`|滚动加载：`{ state, load, auto }`。看到倒数第六行时自动调用 `load`。|
|`status` `error` `onRetry` `filtered` `empty`|见下方“状态”。已有内容时出错，内容保留，上方出一条提示。|
|`narrow="cards"` `narrowAt`|窄于 560 时换成卡片，状态不变。默认横向滚动。|
|`ref`|`focus()`、`scrollTo(key)`、`toCsv()`、`resetView()`。|

### 键盘

整张表只占一个 Tab 位。

|按键|作用|
|---|---|
|方向键、Home、End、PageUp、PageDown|走格子；Ctrl+Home、Ctrl+End 到首行、末行|
|空格、Shift+空格、Shift+上下|勾选、连选|
|Ctrl+A、Escape、Ctrl+C|全选、取消选择、复制选中的行或当前格|
|回车|打开行；在表头上是排序|
|F2 或双击|编辑；回车保存，Tab 存下并到下一格，Escape 放弃|
|Shift+F10|行菜单或列菜单；表头上也可以用 Alt+下|
|左右（树与分组）|展开、收起、回到上级|
|Shift+左右（表头）|调列宽；再加 Ctrl 是挪列|

## 筛选

`useFilters` 只做计算，不画东西；几个控件读写同一份 `rules`，所以可以任意组合。规则能直接存成 JSON。

```tsx
const [rules, setRules] = useState<Data.FilterRule[]>([]);
const [query, setQuery] = useState("");
const { rows, facet, values, active } = useFilters({ rows: all, fields, rules, query });

<FilterBar fields={fields} rules={rules} onRulesChange={setRules} query={query} onQueryChange={setQuery} facet={facet} count={rows.length} total={all.length} />
<DataTable rows={rows} filtered={active} onClearFilters={() => { setRules([]); setQuery(""); }} {...rest} />
```

|导出|用途|
|---|---|
|`useFilters` `filterRows`|算出剩下的行。`facet(字段)` 给出每个取值还有多少条，不计这个字段自己的条件。|
|`FilterBar`|搜索框、已有条件、添加条件。还没填完的条件不起作用。|
|`FacetList`|侧栏的取值清单，带数量和长度。|
|`RangeHistogram`|带分布图的双头滑杆。筛选会改变数据时，把 `domain` 固定住。|
|`PeriodPicker` `periodRange`|近几天或自定日期；`periodRange` 换算成起止毫秒，止的那一刻不含在内。|
|`ViewTabs`|具名视图：切换、存为、更新、改名、删除。`state` 存什么由你定。|
|`setRule` `toggleChoice` `choiceOf` `newRule`|在代码里改规则，图表联动用得上。|

字段类型有 `text`、`number`、`choice`、`date`、`flag`。`choice` 的 `value` 可以返回数组，命中其中之一就算。

## 图表

|导出|看什么|
|---|---|
|`TrendChart`|随时间的变化。`kind`：`line`、`area`、`stack`。`limits` 是横线，`marks` 是发生过的事。给 `onRangeChange` 就能横向拖出一段。占比给 `max={1}`，走势不会被放大成满幅；给 `gap`，隔得太久的两点之间断开。|
|`BarChart`|类别之间比较。`mode`：`group`、`stack`、`share`；`direction` 横竖都行，可以有负值。类别的 `tick` 是坐标轴上的短名，`partial` 写明这一类缺了什么。|
|`DonutChart`|占比。超过 `limit` 份时，小的合成“其他”。|
|`ScatterChart`|两个量的关系，`size` 决定圆的面积。|
|`Treemap`|层级里谁占得多，可以一层层点进去。|
|`HeatGrid` `CalendarHeat`|两个维度交叉的深浅；后者每天一格，放不下时留最近的几周，并写明少画了几天。|
|`RankBars` `FunnelChart`|排行；一步步剩下多少，流失最多的一步会标出来。`RankBars` 的 `parts` 把一条分成几段，`before` 是用来对比的刻线，叫什么由 `beforeName` 说；给 `selected`，每一条就是能按下和松开的按钮。|
|`Meter` `SplitMeter`|用了多少；由哪几部分占着。`thresholds` 默认 85% 提醒、95% 告急，传 `null` 不变色。只画一条、文字自己排时，用基础层的 `MeterTrack`。|
|`Sparkline`|一行字那么高的走势，没有坐标轴。|

- **没有报告、零和不完整是三件事。** 没有报告给 `null`：画成斜纹，写“未报告”，合计也不把它当零。`0` 是真的零，留一道底线。柱子只知道一部分时给 `partial`：顶上一道虚线，合计写“至少”。日历里没有的日子是“没有记录”，画空格子。
- 占比由基础层的 `formatShare` 写：没满的不写成 100%，不是零的不写成 0%，超出的照实写 118%。
- 点开东西认的是完整的一次点按，右键、滚动和拖动都不算。
- 颜色 `DataColor` 写 1 到 8 取公用分类色，或直接给 CSS 颜色。不给就按次序分配，相邻两类不会相近。
- 图例单击隐藏，双击只看这一条。
- 图放进 `DataPanel switchable`，右上角就能换成表格。自己写的图用 `ChartViewContext` 和 `ChartTable` 接上同一个开关，图例用 `ChartLegend`。
- 键盘：焦点到图上后左右逐点读数，回车打开，Escape 收起；在 `TrendChart` 上加 Shift 选一段；在 `Treemap` 里退格返回上一级。

## 指标

|导出|用途|
|---|---|
|`Metric`|一个数：名字、数值、变化、走势、目标。给 `onOpen` 整块都能点。没有报告时 `value` 给 `null`。|
|`MetricGroup`|排成一行，放不下自己换行。`joined` 连成一条。|
|`Delta`|变化量。箭头表示方向，颜色表示好坏；费用、耗时用 `better="down"`。|
|`RollingNumber`|数值改变时数过去。系统关掉动效时直接到位，读屏只听到最终的数。|

## 时间线

`Timeline` 列出一件件发生过的事：按日分组、日期吸顶、相近的折成一条、展开详情、往前加载。相邻且 `similar` 相同的会折起来。

`SpanTimeline` 看一段段持续的事怎样重叠。`parent` 排成层级，`marks` 标出中途的事，不给 `end` 就是还在进行。条旁边默认写持续了多久，给 `text` 就写它。

|操作|作用|
|---|---|
|Ctrl+滚轮，`+` `-`|缩放|
|拖动，Shift+左右|平移|
|在底部总览里拖|选出一段|
|`0` 或 Escape|看全部|
|上下、左右、回车|换行、收起展开、打开|

还在进行的段画到 `now`。要让它自己往前走，就定时更新 `now`。

`UpcomingTimeline` 看接下来的几件事：轴上看远近，下面逐条写明是什么、还有多久。到点的自己退出；窄处只留单子。

## 明细与钻取

|导出|用途|
|---|---|
|`Facts`|一条记录的字段。空值写“未填写”，给 `copy` 就能复制。|
|`DataTree`|任何能写成 JSON 的内容：展开、搜索、复制路径或值。|
|`useDrill` `DrillTrail` `DrillStage` `useDrillStage`|一层层往里看。路径是普通数据，可以放进网址。返回时焦点和滚动位置都回到原处，Alt+左也能返回。|
|`DetailPane`|列表旁的详情，边可以拖。总宽不足 720 时盖在列表上。|

```tsx
const root = { key: "all", label: "全部项目" };          // 保持同一引用
const drill = useDrill({ root });

<DrillTrail drill={drill} />
<DrillStage drill={drill}>{(step, depth) => <Level step={step} depth={depth} />}</DrillStage>

// 任何一层里
const { enter } = useDrillStage();
<RankBars label="项目" items={items} onItemOpen={(key) => enter({ key, label: key })} />
```

## 状态

`DataPanel` 给一张图或一张表固定的外框：标题、说明、动作、状态、脚注。`DataState` 是其中只管状态的部分，可以单独用。

|`status`|没有内容时|已有内容时|
|---|---|---|
|`loading`|骨架，用 `skeleton` 换形状|同左|
|`refreshing`|照常显示子内容|内容保留，顶上一条细进度|
|`error`|整块说明与重试|内容保留，上方一条提示|
|`offline`|整块说明|内容保留，上方一条提示|
|`stale`|上方一条提示|内容保留，上方一条提示|
|`empty` `filtered` `denied`|整块说明；`filtered` 带清除筛选|同左|

没有内容时子元素要传 `null`，面板靠它判断该保留还是整块替换。

只要那块说明、不要外框时用 `DataNotice`，`small` 适合小图表和卡片。

`Freshness` 写数据是什么时候的，`DataSkeleton` 有 `chart`、`bars`、`donut`、`list`、`metrics`、`text` 六种形状。

## 写法与语言

|导出|例子|
|---|---|
|`formatNumber`|`1,204`；`compact` 写成 `1.2万`|
|`formatMoney` `formatPercent`|`¥286.40`；`11.8%`，传入的是 0.118|
|`formatDuration`|传毫秒，得到 `1 小时 2 分`|
|`formatDate`|`date` `day` `weekday` `month` `time` `second` `minute` `full`|
|`dayKey` `addDays`|本地日期键 `2026-12-22`；加减整天，跨夏令时也对|

界面用词跟随外层语言，词表是 `dataWords`。只想换几个词时：

```tsx
<Foundation.WordsProvider locale="zh" changes={[Foundation.changeWords(Data.dataWords, { empty: "这里还没有任务" })]}>…</Foundation.WordsProvider>
```

## 限度

- 排序、分组、筛选都在浏览器里完成。十万行可用；更多时用 `manualSort` 加服务器分页或 `more`。
- 浏览器对元素高度有上限，一张表大约放得下几十万行。
- 窄处的卡片里不能就地编辑，需要修改时放到 `detail` 或打开后的页面里。
- 图表面向几百个点以内。更密的数据请先汇总。

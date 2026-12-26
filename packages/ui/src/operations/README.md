# 运行与调度中心（operations）

一处看清所有正在做的事：谁在做、做到哪、卡在哪、花了多少，以及怎么停、怎么接、怎么搬、怎么救。
每个组件都能单独用；`OperationsCenter` 把它们装进一个窗口。组件不认识任何厂家、账号或宿主，只收普通数据，只交出回调。

```tsx
import { Operations } from "@daoris/ui";
import "@daoris/ui/style.css";

<Operations.RunList runs={runs} current={id} onOpen={setId}
  onPause={(run, when) => host.pause(run, when)} onStop={(run) => host.stop(run)} />
```

示例（`Demo.tsx`）里的人、额度和进度都是编的，只活在那一页里，不连接任何服务。`demo/host.ts` 是一个假宿主，形状和真的一样：换成真的，只换那一个文件。

## 通用约定

- **数据归宿主。** 组件从不自己改运行、定时或额度。按下之后变成什么样，等宿主更新数据。
- **给了哪个回调，才有哪个按钮。** 再看此刻的处境允不允许。两边都点头才画出来。
- **回调可以返回 Promise。** 等待时，按下的那个按钮显示进行中；被拒绝时，把 `Error.message` 写在按下的地方，已经填的内容保留。
- **读不到就说读不到。** `used` 不写表示未知，画成斜纹，不会当作 0。过了重置时刻的旧读数留在条上，变成灰色，并写明之后没有新读数；它不再算作现在的余量。
- **时刻**接受毫秒、ISO 字符串或 `Date`。定时规则里的时刻是所选时区的墙上时间，夏令时由日历组换算。
- **倒数到点只通知，不行动。** 到了会调用 `onDue`，真正继续或重试的是宿主。
- **宽窄**看组件自己有多宽，不看窗口。放进侧栏会自动折成窄的样子。
- 颜色、字号、间距都取自基础层变量，深浅色跟着 `data-theme`；类名都以 `du-operations-` 开头。开了“减少动态效果”时不播放动画。

### OperationsProvider

不包也能用：中文、本机时区、本机的钟。

| 属性 | 说明 |
| --- | --- |
| `locale` | `zh` 开头用中文，其余用英文 |
| `words` | 逐组替换说法，没给的保持原样 |
| `zone` | 显示时刻用的时区。定时工作各有自己的时区，不受影响 |
| `now` | 把所有的钟停在这一刻，用于截图和测试 |

`operationsChinese`、`operationsEnglish` 是两份完整的词表，`useOperationsSettings()` 读当前设置。

## 运行

一次运行有十五种处境（`Phase`），分成四组：

| 组 | 处境 |
| --- | --- |
| 需要你 `attention` | `needs-you` 等人回答或批准、`failed` 没做成、`manual` 人正在亲手做 |
| 进行中 `active` | `starting` `running` `waiting` `pausing` `moving` `recovering` `stopping` |
| 等着 `held` | `queued` `paused` `limited` 额度用完在等重置 |
| 已结束 `finished` | `done` `stopped` |

每种处境能做什么写在 `core/lifecycle.ts` 的一张表里。`actsOf` `canAct` `phaseAfter` 都可以给宿主用，两边就不会说两样话。
`phaseGroups` 是四组的次序，`groupOf` `groupRuns` `countPhases` 用来分组和计数；`isLive` 说时间还在不在走，`isSettled` 说是不是已经有了结果。

| 组件 | 用处 |
| --- | --- |
| `RunList` | 所有运行。分组、搜索、多选后一起操作、读取中、空白 |
| `RunRow` | 列表里的一行，单独拿出来用 |
| `RunCounts` | 四组各有几个，按一下就筛选 |
| `RunHeader` | 一次运行的头：标题可就地改名、处境、谁、在哪、用时、改动、花费、操作 |
| `RunControls` | 只要操作按钮。`look="compact"` 只有图标 |
| `RunNotice` | 被什么拦住、出了什么错；知道何时恢复就倒数 |
| `PhaseMark` `PhaseTag` | 处境的记号。形状各不相同，不靠颜色也分得清 |
| `StageTrack` | 这次运行分几段、各段的结局和用时 |
| `CheckpointList` | 可以退回的地方。退回前选文件、对话，或两样都退 |

`RunHandlers`：`onOpen` `onStart` `onPause(run, "step" | "now")` `onResume` `onStop` `onTakeOver` `onGiveBack` `onMove` `onSwitch` `onRetry` `onArchive`。
其中 `onGiveBack` `onMove` `onSwitch` 只表示“人想这样做”，由外面打开 `GiveBackDialog` `MoveDialog` `SwitchDialog`。

`pausing` 是“做完手上这一步再停”，和立刻停下的 `paused` 是两回事，所以暂停有两种选法。

## 后台任务与程序

`BackgroundItem.kind` 有四种：`agent` 派出去的帮手、`program` 一直开着的程序、`command` 跑完就结束的命令、`watch` 盯着某件事。

| 组件 | 用处 |
| --- | --- |
| `BackgroundList` | 一组后台，展开看输出；`onStopAll` `onClear` 成批处理 |
| `BackgroundTray` | 收进一个按钮，放在窗口顶部 |
| `BackgroundRow` | 单独一行 |
| `OutputTail` | 输出的末尾。停在底部时跟着新行走，往上翻了就不打扰 |

`renderOutput` 可以换成自己的终端。不给 `onAddress` 时，程序的地址只是可以复制的字。

## 地点、搬家、接手

| 组件 | 用处 |
| --- | --- |
| `PlaceList` `PlacePicker` | 选在哪里做。`blocked` 写明选不了的原因 |
| `PlaceChip` | 一个地点的小牌子 |
| `SetupProgress` | 准备环境的过程，断在哪步就从哪步接着来 |
| `MoveDialog` | 换个地方接着做。`onPlace` 时宿主开始检查，结果放进 `checks`；有 `stop` 就搬不了，能当场解决的写上 `fix` |
| `TakeoverBar` | 这件活现在在谁手里：`asked` 请你来、`mine` 你在做、`elsewhere` 别处在做、`returning` 正在交还 |
| `GiveBackDialog` | 交还时写清楚你做了什么、接下来让它怎样 |

搬家没成时，活还在原处，对话框会这样说。`RunHeader` 用在细节栏里时，若旁边已有 `TakeoverBar` 或 `RecoveryPanel`，把 `hold` 或 `problem` 去掉再传，同一句话就不会说两遍。

## 定时

`ScheduleRule` 有六种：`daily` `interval` `monthly` `once` `event` `manual`。日历组的重复规则只管“哪几天”，这里还要管“一天里隔多久”和“等一件事发生”，所以单独定义。

| 组件 | 用处 |
| --- | --- |
| `ScheduleList` `ScheduleRow` | 定时工作：规则、下一次、最近几次的结果、开关 |
| `UpcomingRuns` | 接下来一段时间里的每一次，按先后排 |
| `OutcomeStrip` | 最近几次的结果，每格一次 |
| `ScheduleEditor` | 新建和修改。写的时候就列出接下来五次；有说不通的地方不让存 |
| `RuleField` | 只要“什么时候”这一格 |

纯函数：`nextRuns(rule, zone, after, count)` 算接下来几次；`ruleProblem` 说哪里不对；`runsPerDay` 估一天几次；`useRuleText()` 把规则说成一句话；`workdays` `weekend` 是现成的两组星期。

- 没有 31 日的月份跳过 31 日；`-1` 是当月最后一天，两者落在同一天只跑一次。
- 拨快的那一夜，两个时刻落到同一刻，只跑一次。
- `overlap` 管“上次还没做完”，`missed` 管“到点时电脑关着”。

## 从别的设备接着做

| 组件 | 用处 |
| --- | --- |
| `RemotePanel` | 开关、连过的设备、每台能做到哪一步：`view` 只能看、`steer` 能说话和批准、`full` 全都能做 |
| `PairingCard` | 配对码与倒数。过期后变灰，不会自己换；二维码由宿主画好放进 `picture` |
| `LinkBanner` | 断开时才出现：第几次重连、几句话存在这里还没送到。连着时什么都不画 |

## 额度与资源

| 组件 | 用处 |
| --- | --- |
| `LimitMeter` | 一个窗口用了多少，时间过去了几成。给了 `length` 就估算会不会提前用完；不想估算时给 `ahead={false}` |
| `useLimitLines` | 同样的几个窗口写成一行行文字，用在菜单和小提示里。读法和 `LimitMeter` 一致，倒数会自己走 |
| `AccountCard` `LimitBoard` | 一个账号的几个窗口；多个账号按余量排，读不到的不当作有余量 |
| `LimitNotice` | 用完之后怎么办。选项由宿主给，这里不猜 |
| `ResourcePanel` | 处理器、内存等，以及同时能跑几件 |

纯函数：`levelOf` `forecast` `tightest` `accountLevel` `freeAt` `byRoom`。几个窗口都用完时，`freeAt` 取最晚重置的那个。
来源已经给出结论时写 `level`（`clear`、`close`、`spent`）和 `state`，组件照它说，不再按用量猜。来源不按百分比报时，`value` 写它自己的数。`readAt` 是什么时候读到的。窗口名字和长短由宿主读懂后传进来，这里不认识任何一家的写法。
走势图没有内置：`LimitBoard` 的 `aside` 或旁边都可以放数据组的 `Sparkline`。

## 换人做与带过去什么

`SwitchForm` 和 `SwitchDialog` 是同一份，前者直接放在页面里。先选人，再决定每样东西是原样带、只带摘要，还是留下，并实时画出对方装得下多少。`CarryList` 是其中的清单，可以单独用。

`fitCarry(items, room)` 给出一个装得下的带法：先都原样带；装不下时，从 `weight` 最小、最占地方的开始压成摘要；还不够才留下。`fixed` 的一定原样带，连它们都放不下时结果仍然超出，界面会说明这个去处不合适。

其余几个小函数：`roomOf(target)` 对方装得下多少（默认留两成余地），`wayOf` `sizeOf` 一样东西实际怎么带、占多少，`carried` 一共带多少。

### 同一位换个模型

上面说的是换一位来做。人不变、只换背后的模型时用 `RelayDialog`：它不让人挑，因为次序是宿主定的。

| 组件 | 用处 |
| --- | --- |
| `RelayDialog` | 这一位是谁、现在用哪个模型、按什么次序问下一个、什么跟着走、换过几次。`blocked` 是此刻不能换的真实原因，`first` 是要先做的那件事。被拒绝时原因写在按钮旁，窗口不关 |
| `RelayPanel` | 只要中间的说明，没有按钮 |

`next` 里每一个的 `state` 只说已经知道的：`ready` 账号可用，`same` 就是现在这个，`off` 现在接不了，`unknown` 没有读到。`ready` 不等于一定会接，所以界面不指明会是哪一个。整个 `next` 不写是还没读到，写成空的是没有安排。
`steps` 是真正发生过的每一次。没接成的一次仍按原来想换的方向写：`from` 是接着做的那个，`to` 是没接成的那个。

## 编队与接力

| 组件 | 用处 |
| --- | --- |
| `CrewBoard` | 职责、担任的人、依次顶替的人。改动先显示，没存成就退回 |
| `BatonTrack` | 一件活从谁传到谁，包括退回和下一棒。窄栏里用 `column` 从上往下排 |
| `CrewLine` | 一位成员一行：是谁、处境、手上几件。给 `open` 就能展开，展开的内容由使用方放在它下面 |
| `LoadBar` | 手上各有几件，一件一格，旁边写成文字 |

`checkCrew(roles, agents)` 逐个职责看：必需的没人担也没人顶、担任的人用不了又没人顶、和 `apartFrom` 里的职责出自同一厂家（自己审自己）。`acting` `standIn` 说这一刻真正是谁在做。

会话组的 `HandoffTrail` 说的是“经过了谁”；`BatonTrack` 还要说出“退回来了”“还没轮到谁”和每一棒的职责，所以分开。单次交接的内容直接用会话组的 `HandoffCard`，选人交接用 `SwitchForm`。

## 质量与绕圈

| 组件 | 用处 |
| --- | --- |
| `ReviewGate` | 几位复核者的结论，还差谁。看的是旧版的结论标成过时，不算数。不等某一位要写理由 |
| `RepairRounds` | 一轮轮修补：找到几个、修好几个、还剩几个。到了 `most` 就该问人 |
| `LoopNotice` | 看出在打转时出现：依据是哪几次、怎么拉回来 |

`readGate(verdicts, version)` 说能不能放行；没有任何结论时不放行。`findLoop(attempts)` 认三种打转：

| 种类 | 什么时候算 |
| --- | --- |
| `same-failure` | 同一种失败（`sign` 相同）连着三次，中间没有通过 |
| `back-and-forth` | 内容（`shape`）甲乙甲乙，至少回到原样两次 |
| `no-progress` | 连着三轮，剩下的问题（`open`）没有变少 |

它只数发生过的事，不猜原因。一条条意见的全文用会话组的 `ReviewCard`。

## 通知与恢复

| 组件 | 用处 |
| --- | --- |
| `AlertCenter` | 等人决定的排在最前。看过、推迟、移走、不再提醒、勿扰 |
| `AlertRow` | 单独一条通知 |
| `AlertBell` | 收进铃铛。数字只数要人决定的，其余没看的用一个点 |
| `RecoveryPanel` | 出了什么事、哪些还在、哪些没了、试过什么、有哪几条路。先让人放心，再让人选 |

推迟的通知先不出现，到点自己回来。勿扰时，等人决定的仍会记下来。

## 总览：OperationsCenter

| 属性 | 说明 |
| --- | --- |
| `sections` | `{ id, label, icon, badge?, urgent?, content }[]`；`content` 是函数，打开那一处才画 |
| `section` `defaultSection` `onSectionChange` | 现在在哪一处 |
| `banner` | 内容上方一直看得见：断线、额度用完、正在接手 |
| `aside` `asideLabel` `onAsideClose` | 右边的细节。放不下三栏时盖在内容上，并接管焦点 |
| `tools` `footer` | 顶部右边、左栏底部 |

高度由外面给。放在普通页面里时，外层要有确定的高度。

## 键盘

| 哪里 | 键 |
| --- | --- |
| 运行列表 | 上下移动，`Home` `End` 到头尾，回车打开；可多选时空格选中，`Shift` 选一段，`Ctrl` 或 `⌘` 加点按选几个，`Esc` 不选了 |
| 左栏 | 方向键换一处；整栏只占一个 Tab 位 |
| 细节 | `Esc` 收起，焦点回到打开它的那一行 |
| 对话框与菜单 | 沿用导航组：`Esc` 关闭，焦点回到原处；正在进行时不会被关掉 |
| 地点、恢复办法、换人 | 原生单选，方向键直接换 |

倒数和用时不会被朗读软件每秒念一遍；状态变化和报错会念。

## 用到的别的目录

从 `parts/shared.ts` 和 `core/dates.ts` 两处引入，对方改名时只改这两个文件：

- 基础层：按钮、图标、提示、`useActing`、时间格式。
- 导航：对话框、菜单、浮层。
- 表单：字段、文字、数字、下拉、分段选择、开关。
- 日历：时刻、时段、日期、时区控件与换算。
- 会话：头像、处境记号，以及交接的数据类型。

示例另外组合了会话组的 `HandoffCard` `ReviewCard` 和数据组的 `SpanTimeline` `Sparkline`。

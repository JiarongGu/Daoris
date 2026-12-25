# 协作工作组件（workspace）

看板、任务卡、清单、参与者、指派、投票、批注讨论、审核、交接、收件箱、活动记录。每个组件可以单独使用，也可以互相嵌套。
组件只认「人」和「事」，不预设角色、状态或流程；这些名称都由使用方给出。

```tsx
import { Workspace } from "@daoris/ui";
import "@daoris/ui/style.css";

<Workspace.TaskBoard columns={columns} onMove={(move) => setColumns((all) => Workspace.moveCard(all, move))} />
```

## 通用约定

- **数据归使用方。** 带 `value` / `items` / `columns` 的由外面更新。标有 `default…` 的属性可以让组件自己记。
- **回调可以返回 Promise。** 等待时显示进行中；拒绝时在原处显示 `Error.message`，已写的内容保留。看板和清单会先显示结果，失败再退回。
- **时间**接受 ISO 字符串、毫秒数或 `Date`。`"2026-12-25"` 按本地当天理解。传 `now` 可以固定「现在」，便于截图和测试。
- **输入法**选字时的回车和方向键不会触发提交或移动。
- **不给回调就是只读。** 例如看板没有 `onMove` 就不能移动，审核没有 `onDecide` 就只能看。
- **浮层**使用浏览器原生 popover，不受父级裁切，并继承所在位置的主题。连同 foundation 的 `light-dark()`，需要 Chrome 123、Safari 17.5、Firefox 125 以上。
- 颜色、间距、字号取自 foundation 的变量，类名都以 `du-workspace-` 开头。

### Person

| 字段 | 说明 |
| --- | --- |
| `id` `name` | 必填 |
| `role` | 职责，显示在名字下方 |
| `kind` | `human`（圆形头像，默认）、`agent`、`team`（圆角方形） |
| `avatarUrl` | 加载失败时改用名字缩写 |
| `presence` | `online` `busy` `away` `offline` |
| `hue` | 1 到 8；不给则按 `id` 固定算出 |
| `keywords` | 额外的搜索词，例如拼音 |

## 看板

### TaskBoard / Board

`TaskBoard` 以 `TaskCard` 为卡面。`Board<T>` 接受任意带 `id` 的数据，需要自己给 `renderCard` 和 `getCardLabel`。

| 属性 | 说明 |
| --- | --- |
| `columns` | `{ id, title, cards, hint?, hue?, limit?, locked?, loading? }[]` |
| `onMove(move)` | `{ cardId, fromColumn, fromIndex, toColumn, toIndex }`；`toIndex` 是拿走这张卡之后的下标 |
| `canMove(move)` | 返回 `true` 放行，返回一句话则拦下并显示原因 |
| `onAddCard(columnId, title)` | 给了就在列底出现添加入口 |
| `onOpen` `selectedId` | 打开与选中 |
| `collapsed` `defaultCollapsed` `onCollapsedChange` | 收起的列 |
| `columnMenu(column)` `renderEmpty(column)` | 列菜单与空列内容 |
| `columnWidth` `maxColumnHeight` | 父级高度固定时列内滚动；否则用 `maxColumnHeight` 限高 |
| `density` `renderAssignee(task)` | 只有 `TaskBoard` 有 |

`limit` 只提醒不阻拦，要阻拦请用 `canMove`。`locked` 的列不能放入、拿出或重排。
`Board` 的 `renderCard(card, state)` 会收到 `lifted`、`selected`、`pending` 和 `menu`。请把 `menu` 放进卡面，它让不能拖动的人也能移动卡片。
卡面里的按钮、输入框不会引发拖动；想让某个按钮也能拖，加上 `data-du-drag`。

| 操作 | 方式 |
| --- | --- |
| 移动 | 鼠标拖动；触屏长按后拖动；卡片菜单 |
| 键盘 | 方向键走动，空格拿起，方向键移动，空格或回车放下，Esc 取消，回车打开 |

纯函数：`moveCard(columns, move)` 得到移动后的列；`findCard(columns, id)`；看板显示筛选结果时，用 `translateMove(全部列, 可见列, move)` 换算成完整列里的位置。

### TaskCard

`task`：`{ id, title, summary?, reference?, priority?, labels?, due?, assignees?, checklist?, comments?, attachments?, blocked?, completed? }`。
其余属性：`density`、`selected`、`pending`、`lifted`、`onOpen`、`actions`（右上角）、`assignee`（代替头像）、`footer`。

### StatusPicker / PriorityPicker

`StatusPicker` 的 `options` 为 `{ value, label, tone?, hint?, progress?, disabled? }[]`，`progress` 画成渐满的圆。`PriorityPicker` 固定为紧急、高、普通、低。只显示时用 `StatusDot`、`PriorityMark`。

## 人

| 组件 | 用途与主要属性 |
| --- | --- |
| `Avatar` | `person` `size`（xs 到 xl）`decorative` `showPresence` |
| `AvatarStack` | `people` `max` `size`；多出的收进「+N」，点开看全部 |
| `PersonLine` `PersonChip` | 一行人名；可移除的小标 |
| `AssigneePicker` | `options` `value` `onChange(ids)` `multiple` `max` `appearance`（field、chip、avatar）`currentUserId` `readOnly` `disabled` `invalid` |
| `PeoplePalette` | 不带触发按钮的人员搜索列表，可放进侧栏或对话框 |
| `Participants` | `people` `duties` `candidates` `onAdd` `onRemove` `onDutyChange` `loading` `readOnly` |
| `Workload` | `entries`：`{ person, active, waiting?, capacity?, note? }`；`selectable` 时可用来筛选 |

候选人可带 `suggested`（推荐理由，排在最前）、`load`（工作量说明）、`unavailable`（不能选的原因）。
远程搜索：给 `onSearch`、`loading`、`error`、`onRetry`，并用 `people` 传入已选但不在当前结果里的人。

## 检查清单 Checklist

`items` 或 `defaultItems`：`{ id, text, done, note?, assignee?, due?, locked? }[]`。
`onChange(items, change)` 同时给出整份新清单和这次的改动，类型为 toggle、add、edit、assign、move、remove、restore。
`fixed` 只能勾选；`readOnly` 只能看；给 `people` 后每项可以指派。

拖动手柄、在手柄上按上下键、或 Alt+上下键重排；F2 修改；删除后可撤销；粘贴多行会拆成多项，并认得编号和 `[x]`。
纯函数：`applyChecklistChange(items, change)`、`parseChecklist(text)`。

## 投票 Poll

| 属性 | 说明 |
| --- | --- |
| `question` `description` `options` | 选项为 `{ id, text, note?, voters?, votes? }`；匿名时给 `votes`，不要给 `voters` |
| `value` `onVote(ids)` | 我已投的项；票数由外面更新 |
| `mode` `maxChoices` | 单选或多选 |
| `reveal` | `after-vote`（默认）、`always`、`after-close` |
| `closesAt` `closed` `onClose` | 结束时间与结束 |
| `quorum` `eligible` `voterCount` | 至少几人才算数、应投人数、已投人数；匿名多选必须给 `voterCount` |
| `onAddOption(text)` | 允许补选项 |

纯函数 `tallyPoll(options, mode, voterCount)` 返回票数、占比和领先项；领先项多于一个就是平票。

## 批注与讨论

### AnnotatedText

`blocks`：`{ id, text, kind? }[]`，`kind` 为 heading、paragraph、quote、item。
`annotations`：`{ id, anchor, comments, resolved? }[]`，`anchor` 为 `{ blockId, start, end, quote }`。

| 属性 | 说明 |
| --- | --- |
| `onCreate(anchor, draft)` | 选中文字或点段落旁的图标新增；返回新 id 会自动选中 |
| `onReply` `onEdit` `onDelete` `onResolvedChange` `onRetry` | 与 `DiscussionThread` 相同 |
| `activeId` `defaultActiveId` `onActiveChange` | 当前批注 |
| `sideFrom` | 容器达到多宽时边注排在正文旁，默认 760 |

原文改动后，先按原下标核对，再找最近的同样文字；都找不到时列在正文下方。一次批注只能在同一段内，跨段选择取起头那一段。

### DiscussionThread / CommentComposer

`DiscussionThread` 可以挂在任何对象旁：`thread`、`subject`、`expanded`、`visibleComments`，加上面的回调。评论的 `state` 可为 `sending` 或 `failed`。
`CommentComposer`：`onSubmit({ text, mentions })`、`people`（可以 @ 的人）、`submitKey`（`mod-enter` 默认，或 `enter`）、`onCancel`。

纯函数：`resolveAnchor`、`segmentText`、`layoutNotes`。

## 审核 Review

`reviewers`：`{ person, required?, verdict?, comment?, at?, stale? }[]`，`verdict` 为 approve、changes、reject、abstain。
`policy`：`{ kind: "all" }`（默认）、`{ kind: "count", count }`、`{ kind: "any" }`。

结论的先后：否决、要求修改、通过。标为 `stale` 的表态不计入。必须表态的人弃权，或剩下的人不够时，显示「无法完成」并说明原因。
其他属性：`onDecide({ verdict, comment })`、`onRemind(personId)`、`verdicts`、`wording`（换掉选项文字）、`requireComment`（默认要求修改和否决必须写理由）、`due`、`closed`、`history`。
`ReviewBadge` 只显示结论；纯函数 `summarizeReview(reviewers, policy)`。

组件只展示和收集决定，不代表权限判断。能否真正生效由应用核实。

## 交接 Handoff

`from`、`to`、`state`（draft、offered、accepted、returned、withdrawn）、`summary`、`done`、`remaining`、`cautions`、`materials`、`response`。
按 `currentUserId` 决定出现哪些动作：交出人有 `onSend`、`onWithdraw`；接手人有 `onAccept`、`onReturn(reason)`；其他人只看。
有 `cautions` 时，接手人逐条确认后才能接手。

## 收件箱 Inbox

`items`：`{ id, title, body?, actors?, at, unread?, mentioned?, waiting?, source?, icon?, actions? }[]`。

| 属性 | 说明 |
| --- | --- |
| `onReadChange(ids, unread)` | 打开一条时也会以 `false` 调用 |
| `onArchive(ids)` `onRestore(ids)` | 给了 `onRestore` 才能撤销归档 |
| `onSnooze(ids, until)` | 稍后提醒 |
| `onAction(itemId, actionId)` | 条目自带的动作 |
| `filters` `defaultFilter` `searchable` | 默认筛选为 `INBOX_FILTERS` |
| `renderDetail(item)` | 给了就是左右两栏；容器窄于 720 时改为进入与返回 |
| `loading` `error` `onRetry` `onLoadMore` | 载入状态 |

键盘：上下键或 J、K 移动，回车打开，空格或 X 选择（Shift 连选），E 归档，U 切换未读，Esc 取消选择或关闭。

## 活动记录 Timeline

`events`：`{ id, actor?, text, at, tone?, icon?, changes?, detail? }[]`，`changes` 为 `{ field, from?, to? }[]`。
其他属性：`order`、`initialCount`、`onLoadEarlier`、`loading`、`emptyText`。

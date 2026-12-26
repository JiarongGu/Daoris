# 会话导航与详情

一套组件管三件事：找到要去的那段对话，回来时一切还在原处，旁边看得见它在哪里做、改了什么、后台还有什么。完整接法见示例“会话与活动”（`catalog/examples/sessions`）。

## 列表

```tsx
<ConversationList
  items={items} current={id} sections={sections}
  onOpen={(id, { entry, hit }) => open(id, entry, hit?.place)}
  onArrange={change => { const next = arrangeConversations(items, sections, change); save(next.items, next.sections); }}
  onUnread={(ids, unread) => markUnread(ids, unread)}
  defaultView={plainListView} hits={seekEntries(talks, query)} query={query} onQueryChange={setQuery}
/>
```

- 顺序：置顶、自建分区、等你的、进行中的、按时段的其余部分、归档。
- 列表上面只有一行：左边是最先出现的那一类叫什么，右边是对整个列表能做的事。列表里有东西，才有整理按钮；对话和项目合起来超过 8 个，才有搜索按钮。按下搜索，输入框就在这一行里打开，下面的内容不动；空着离开或按 Esc 就收起来。`/` 和 `ref` 上的 `search` 随时能打开它，外面给的 `query` 一直看得见。
- 按项目或角色分组时，标题自成一行，对话排在它下面，每组先显示 6 条。同时在动的项目超过 3 个时，每个项目先显示这两天动过的，最少 3 条、最多 6 条；人自己展开的那个照旧 6 条。只差一条时直接显示，不另写一行。等人的、在做的、没看过的、有话没发出的和打开着的不会被截掉。收起的标题写明里面有几条，以及最要紧的状态。
- 列表长过一眼看得完时，那一行下面数出此刻“等你”“在做”“未读”各有几条，不管它们在哪个项目里、有没有被收起。点“等你”直接打开下一个；另两个把列表收窄到只剩这一类，再点一次放开。为零的不出现；按时间或状态分组时不数“在做”，它们已经排在最前。
- 按项目分组时，两周没有动静的项目默认收起，标题写明里面有几条。有在做的、等人的、没看过的、有话没发出的，或者打开着的，就照常展开。人自己展开或收起过的，以人的为准。项目多于 8 个时，排在后面又收着的合成一行“还有几个项目”，点开就都在；写了 `kept` 的不收进去，例如正要在那里开始新的对话。
- 给了 `projects`，按项目分组时每个项目都有一行，没有对话的也在；`id` 是分组用的键，显示的是 `title`，同名的地方各写各的 `id`。`id` 为空的那一项给不属于任何项目的对话命名，排在最后。给了 `onOpenProject`，“项目”二字旁边多一个新建或打开项目的按钮；一个项目都没有时，这件事自成一行，不另写说明。
- 项目里可以有房间：在 `projects` 里多写一项，`within` 是那个项目的 `id`，`title` 只写房间自己的名字。它缩进一层，排在项目自己的对话后面，只有这一层。项目收起时，房间里的条数和状态一并算进标题；离开那一行时叫“项目 / 房间”，两个项目里的同名房间因此分得清。往下读时，项目和房间的标题都留在顶上。
- 不排在自己项目下面的对话，标题下写明属于哪个项目：置顶、自建分区、归档，和按时间、角色、状态分组时都这样。
- 给了 `projects`，搜索也找项目和房间，排在找到的对话上面，还没有对话的也在。点一下回到列表里它那一行，收起的会展开；不按项目分组时，列表收窄到只剩它。旁边的加号在那里开始。回车打开标亮的那一行：名字正好就是所输的，或者只找到了项目，就去项目，否则打开第一个对话。
- 搜索结果从头显示。清空以后，列表回到搜索前的位置；从结果里打开了别的对话，就让那一个出现在眼前。
- 给了 `onCreateRoom`，写了 `rooms` 的项目，菜单里有“新建房间”，名字就在那里填。写了 `removable` 的房间（刚开、还没有对话）能用 `onRemoveRoom` 拿掉；写了 `archived` 的不列出来。
- 一条写了 `fixed`，就只能打开，不能改名、移动或归档。从别处交过来、由别处管着的事用它。`origin` 写它的来处：在做时跟在状态后面，做完以后是标题前的一个记号，停在上面能读到。
- 指针停在一行上，出现归档和更多操作；在做的和等人的不给一键归档。
- 给了 `onArrange` 才能拖动、排序和建分区。`arrangeConversations` 算出结果，也可以只看 `change` 自己存。宿主只存分区、不存先后时写 `ordered={false}`，换位置的操作就不出现。
- 给了 `view`、`defaultView` 或 `onViewChange` 之一，列表里有东西时出现整理按钮：按时间、项目或状态分组，按状态和项目筛选，也能一次收起或展开全部分组。每一项都写了 `role` 时，用 `groupings` 加上按角色分组。`ConversationListView` 能直接存成 JSON。
- `preview="active"` 只给还没停下的对话显示第二行：在做什么、等什么。
- `hits` 是命中的地方，挂在各自的对话下面，写明是谁说的，还是思考、结果或附件里的。`seekEntries` 从载入的条目里找，每条内容算一处。
- 一次没找完时给 `hasMore` 和 `onLoadMore`，列表下面有“载入更多”，在找完之前不说没有。
- 点了命中，`onOpen` 的 `hit.place` 就是那几个字的位置，交给 `ConversationFlow` 的 `toPlace`；没有 `place` 时把 `entry` 交给 `toEntry`。那一条还没载入时，先载入再去。
- 服务端有搜索时，照 `ConversationHit` 的样子给就行。`place` 只写 `entry` 和 `text` 也能停在那几个字上。
- 打开时何时算看过由宿主决定，所以标回未读不会被列表自己清掉。
- `ref` 上有 `focus`、`search`、`reveal`、`showProject`、`step`、`nextWaiting`，给应用自己的快捷键和入口用。

焦点在列表里时：

| 键 | 做什么 |
|---|---|
| ↑ ↓ Home End | 移动，经过分组的标题 |
| ← | 从一行回到它的标题；在标题上收起分组 |
| Enter | 打开 |
| / | 开始搜索。在第一条按 ↑ 也到搜索 |
| → | 展开收起的分组；否则走到这一行的操作 |
| Shift+F10 | 打开这一行的菜单 |
| F2 · P · U · E · Delete | 改名 · 置顶 · 未读 · 归档 · 删除 |
| Alt+↑ ↓ | 在置顶或分区里换位置 |
| Ctrl 或 Shift 加点击，Ctrl+A | 多选 |

## 每段对话各自的草稿和位置

```tsx
const drafts = useConversationDrafts<PromptDraft>({ initial: saved, blank: isBlank, onChange: save });
const folds = useReadingPlace(flow, id, { skip: !!entry });
<ConversationFlow key={id} ref={flow} folds={folds} … />
```

`useReadingPlace` 所在的组件不要跟着对话换 `key`，否则记不住。要跨重启留着，自己给一份 `places`，开始时放进上次存下的，再用 `onRest` 存新的：读的人停下、离开这段对话或关掉窗口时会叫它。

## 详情

`ConversationDetails` 有三张内置的卡：`environment`、`changes`、`work`，没给的不画。项目不必是仓库，`facts` 写什么由宿主定；数不出行数的改动用 `note`。

`work` 和运行中心的 `BackgroundItem` 是同一份数据。出错的留在最上面，做完的收成一行。

自己的内容写成旁边栏的 `RailSection` 放进 `children`。哪几组收起了由 `folded` 记，换对话时不变。

`ConversationDetailsButton` 放在标题栏。详情收起时，它说出最要紧的一件：连接断了、后台出错、几件在做，或者改了多少。

## 缩小的面板

同一份 `panels` 有两个去处：详情开着时交给 `ConversationDetails`，收起时放进 `ConversationFlow` 的 `children`，写 `<MinimizedPanels floating />`。浮着的可以拖到四个角，也可以在拖动柄上按方向键。

# 上下文、记忆与研究

让一件事能做几个月的那一层：项目、指令、知识、上下文窗口、记忆、决定，以及带引用的研究。组件只负责显示和收集操作，不读文件、不联网、不认识任何模型厂家；数据由宿主给，改动经回调交回宿主。

```tsx
import { Context } from "@daoris/ui";
import "@daoris/ui/style.css";

const { MemoryLibrary } = Context;

<MemoryLibrary
  memories={memories}
  status={status}
  onCorrect={async (memory, change) => { await save(memory.id, change); }}
  onWithdraw={async (list, reason) => { await withdraw(list, reason); }}
  onOpenOrigin={(origin) => open(origin.href)}
/>
```

示例页里的内容、数字和来源都是编的，只在当前页面生效。右上角可以切到空、读取中和读取失败，也可以让下一次操作失败。

## 与宿主的约定

- **给什么就有什么。** 可选回调不传，对应的按钮和菜单项就不出现，不用另外写开关。
- **回调可以返回 Promise。** 进行中时按钮显示忙碌并且不会重复提交；拒绝时把 `Error.message` 显示在操作旁边，已经写下的字留着。成功之后，由宿主更新传入的数据，组件不会自己假装已经改好。
- **读取状态统一是三样：** `status` 为 `ready`、`loading`、`error`，配 `error` 与 `onRetry`（知识库是 `onRetryLoad`）。已经有内容时，读取和失败都不清空画面。
- **草稿可以交给宿主保管。** 指令、补充和分配方案接受 `draft` 与 `onDraftChange`，关掉面板也不丢；不传就由组件自己拿着。
- **不能做的事写原因。** `locked`、`blocked` 是写给人看的一句话时，会原样显示。
- **时间** 接受 ISO 字符串、毫秒数或 `Date`。列表的次序：修订新的在前，`trail` 从最早开始，指令层从最宽到最具体。
- 每个根元素接受 `className` 和 `id`。对话框类没有，它们由宿主决定何时渲染，关掉时调用 `onClose`。

通用的几种数据：

|类型|用来说明|
|---|---|
|`Actor`|谁。人是圆头像，智能体是圆角方形|
|`Scope`|管到哪里：所有项目、项目、角色、任务、对话、某些文件|
|`Origin`|从哪里来：原话、位置、时间；`missing` 表示原始内容已经不在|
|`Revision`|一次修订的全文、原因和做了什么|

## 项目

|组件|做什么|
|---|---|
|`ProjectLibrary`|项目库：搜索、置顶、共享与归档、排序、卡片和列表|
|`ProjectCard` `ProjectMark`|单独一张卡、一个标识|
|`ProjectHeader`|项目页的标题，名字和目标点一下就能改|
|`ProjectDialog`|新建与编辑；`starts` 决定可以从哪里开始|
|`ProjectPicker`|放在输入框旁，给一次对话选项目|
|`ProjectConversations`|项目里的对话，等人回答的标得最清楚|
|`ProjectAccess`|谁能用；最后一位拥有者不能降级或移出|
|`RepositoryMap`|几个仓库和它们的依赖，指着一个就看到影响范围|

`Project.role` 为 `viewer` 时修改入口自动消失。`onDelete` 之前组件已经请人照着输入过项目名。`RepositoryMap` 的 `uses` 写依赖的仓库 id；会形成循环的选项不能选，数据里已有的循环会指出是哪几个。只要分层结果可以用 `layerRepositories`。

## 侧栏

|组件|做什么|
|---|---|
|`ContextRail`|会话旁边的一窄栏，平铺几组单行；记住哪几组收起，也可以让人调整先后和隐藏|
|`RailSection`|一组：标题、数目、收起后的一句概括、标题右边的按钮；不给标题就只是细线隔开的一组|
|`RailSlot`|包住自己决定画不画的一组，写上和里面 `RailSection` 相同的编号|
|`RailRows`|一列行，`most` 之后的收在“还有几项”里；`ordered` 用线连起先后|
|`RailRow`|一行一件东西：图标或头像、名字、浅色补充、行尾数字，点开它，或直接用行尾的动作。有下级时 `disclosure` 在行下面加一行，说下级怎样，按它展开和收起|
|`ShelfRows`（在 `@daoris/ui/outputs`）|放进一组里的几样产出，和产出清单是同一行|
|`RailFacts`|行下面写全的几项：完整路径、怎样处理文件。可以选中，每项末尾能放一枚按钮|

```tsx
<ContextRail label="概览" folded={folded} onFoldedChange={setFolded}>
  <RailSection id="place" title="环境" summary="手册">
    <RailRows>
      <RailRow icon="folder" label="手册" detail="D:/展览" hint="D:/展览/手册" onOpen={open}
        actions={<IconButton size="xs" icon="copy" label="复制路径" onClick={copy} />} />
    </RailRows>
  </RailSection>
</ContextRail>
```

- 没有资料的组不要画。组件不替宿主写“暂无”。
- `folded` 按组的编号记，没记的按 `startsFolded`。按住 Alt 点标题，所有的组一起收起或展开。
- 收起的组和没放出来的行仍在页面里，只是藏着，里面写到一半的东西不会丢。
- 行里不能再放按钮，动作一律放进 `actions`；要就地展开的内容放进 `children`，展开时把 `acting` 打开。
- 一行只写眼下要认的东西，写不下的全文放进 `RailFacts`，由标题右边的一枚按钮展开，用 `aria-expanded` 说明开没开。
- `RailSection` 可以单独使用，这时自己记收起与否。
- 给了 `onArrangementChange` 就能整理：鼠标拖标题，键盘在标题上按 Alt 加上下键，标题旁的菜单里有上移、下移和隐藏。顺序变了或有藏起来的组时，栏底出现恢复用的按钮。
- `arrangement` 是 `{ order, hidden }`，都按组的编号记，由宿主保存。`order` 没提到的组跟在它原来的前一组后面；提到了、眼下没有的组留着位置。
- 直接放在栏里的每个孩子要有 `id`：`RailSection` 自己有，别的组件用 `RailSlot` 包。没有标题的组不能移动或隐藏。
- 里面有事等人时给 `needed`：藏起来的也会显出来，处理完再藏回去。

## 指令

|组件|做什么|
|---|---|
|`InstructionEditor`|写指令：词元上限、样例、提醒、Ctrl+S 保存|
|`InstructionStack`|指令由哪几层合成，哪一句被更具体的说法取代|
|`GuidanceComposer`|补充或改正一句话，并选它管到哪里|

别人在编辑期间保存了新版本时，把它传给 `incoming`。组件先给看差别，再由人决定用哪一份，不会悄悄覆盖。接受对方版本后调用 `onTakeIncoming`，宿主随后更新 `value`。没读到内容时给 `status`，编辑框不会出现，免得有人对着空白重写一份。

`InstructionLayer.replaced` 里的 `quote` 要与原文完全一致。哪句被取代由宿主判断，组件只负责标出来。

```tsx
<GuidanceComposer
  reaches={[
    { id: "agent", label: "这个智能体", description: "只管这一次" },
    { id: "project", label: "这个项目", needsReason: true, effect: "新开始的工作立即使用。" },
  ]}
  onSubmit={({ text, reason, reach }) => tell(reach, text, reason)}
/>
```

## 知识

|组件|做什么|
|---|---|
|`KnowledgeLibrary`|资料库：拖入文件、批量处理、筛出有问题的|
|`KnowledgeCapacity`|占用多少，以及现在是全文带上还是按需查找|
|`KnowledgeDetail`|核对智能体实际读到的文字，和它用在哪里|
|`KnowledgeNoteDialog`|直接写一段文字|
|`KnowledgeProbe`|问一句，看会取到哪几段、哪几段分数不够|

每份资料有三种用法：`always` 每次带全文，`search` 需要时查找，`off` 先不用。原文变了把 `status` 设为 `stale`，并在 `problem` 里写清变了什么。

## 上下文窗口

|组件|做什么|
|---|---|
|`ContextGauge`|模型旁的名字、小条和百分比，向上展开看总数、分项和没有计数的部分，也能在这里压缩。没有输入框时也能单独放|
|`ContextBreakdown`|浮窗里的总数与明细，不带浮窗，放在侧栏或页面里|
|`ContextMap`|空间用在哪里，条形或方格，可以往里点|
|`ContextInventory`|智能体现在看得到什么、为什么在、是否过期|
|`ContextBudget`|空间怎么分；没指定的自动让位|
|`CompactionPanel` `CompactionMark`|整理：先选去留，再核对要点，之后可以恢复；对话里的分界|
|`ContextFlow`|每一轮的用量，以及整理和交接发生在哪里|

- 数字是估算时把 `measured` 设为 `estimate`，界面会照实写。估算只数了会话记录时再给 `partial`，界面写明没算上程序自带的部分。不知道上限就不给 `limit`，不会显示假的百分比。只知道上限时给 `limit` 和空的 `shares`，界面写出上限，不把已用写成零。
- `ContextUsage` 里有三种数，各占一段，互不相加：

|字段|是什么|占比|
|---|---|---|
|`shares`|算进已用的分项。`split` 为 `provider` 时由服务方提供，分项可以是估算。用 `description` 保留本地化前的名称|有|
|`deferred`|备好了、用到才加载的，现在不在窗口里|没有|
|`contents`|会话内容的逐条估算，用在 `shares` 另有来历时。收着只写合计，展开到每一条|没有|

- 总数比 `shares` 之和多出的部分单列一行。`split` 为 `provider` 时差额可能含估算误差。只报总数时，按本地可见内容估算分项。
- 每一类的 `parts` 先列最大的 6 项，其余合成一行，按下去每次再列 20 项。给了 `text` 的那一项可以在原地看原文，太长时只放开头并写明。
- `BudgetPlan` 只写人指定的分类，没写的就是自动。`allocateBudget(total, shares, plan)` 给出同样的分配结果，宿主可以直接用。各条滑块按自己的 `max` 画，长短不能互相比较，比较请看上方的条。
- `ContextGauge` 的 `onCompact` 只表示受理。做到哪一步由 `compaction` 说：`waiting` 和 `running` 期间按钮不能再按，其余几种是结果。受理时抛出的错误写在按钮旁边。浮窗一直开着，能看到读数降下来，焦点也留在按钮上。
- 焦点在标题或底部时，方向键、翻页键、Home 和 End 滚动中间的明细。正按着的控件被撤走时，焦点回到标题。
- `CompactionPanel` 由 `phase` 驱动：`idle` → `running` → `review` → `done`。`review` 里的要点可以改，改过的文字随 `onApply` 交回。

## 记忆

|组件|做什么|
|---|---|
|`MemoryLibrary` `MemoryCard`|记忆库：按范围、类别或时间分组，改正、撤回、恢复、改范围|
|`MemoryReview`|新学到的逐条确认，会取代谁、与谁冲突都写在上面|
|`MemoryNotice`|对话里的一行“已记住”，可以撤销|
|`MemorySummary`|它对人的整体了解，直接说要改什么|
|`MemoryControls`|是否记、先看过再用、能否查以前的对话|
|`MemoryImportDialog`|从别的助手搬过来；`parseMemories` 负责拆成一条条|
|`MemoryImpact`|改正之后，哪些做过的工作用过旧的说法|
|`MethodTrials`|新做法先试，证据够了才说可以推广|
|`SelfRuleReview`|智能体给自己立的规矩，管得太宽可以放宽或撤掉|

改正和撤回都不是删除：宿主应当留下一条 `Revision`，让人看得到改过什么、为什么。只有 `onForget` 是彻底删除。`trust` 区分亲口说的、做事时看到的和推断的，请如实填写。

```tsx
<MemoryLibrary
  memories={memories}
  renderDetails={(memory) => <MemoryImpact works={worksUsing(memory)} onRecheck={recheck} />}
/>
```

## 长期连续

|组件|做什么|
|---|---|
|`ContinuityBrief`|隔几天回来先看：等你决定的、做完的、变了的|
|`DecisionLog` `DecisionCard`|定过什么、为什么、当时没选什么；同一 `topic` 的旧决定收在新的下面|
|`DecisionNotice`|动手之前发现和以前定的不一样|
|`StatementConflict`|两种以上说法不一致：选一个、分场合，或者重写|
|`RepeatQuestion`|同一个问题以前答过，照旧答或以后都这么答|
|`StandingAnswers`|不用再问的事，替人答过几次，随时收回|
|`RecallSearch`|找以前怎么说的，找到的带进这次对话|
|`ContinuityTimeline`|一路走来，停了很久的地方会标出来|

`RecallSearch` 的 `onSearch(query, { everywhere, signal })` 在继续输入时会中止上一次，请把 `signal` 传给请求；晚到的旧结果不会盖住新的。

## 研究

依次是 `ResearchSetup` 提问、`ResearchQuestions` 确认、`ResearchPlanEditor` 改计划、`ResearchProgress` 看过程、`ResearchReport` 读报告。每一步都能单独用，也都可以跳过。

`ResearchPhase` 里 `paused` 是人按的，`interrupted` 是断线或关机；两者都从断的地方接着来。

报告是分块的数据，不是一段网页。每处引用写来源 id，可以再指明是哪一段原文：

```tsx
const report: Context.Report = {
  title: "展柜照明",
  blocks: [
    { id: "p1", kind: "paragraph", runs: Context.parseRuns("控制在 **50 勒克斯**以内。[^guide#lux]") },
  ],
};
const sources: Context.ResearchSource[] = [
  { id: "guide", kind: "paper", title: "照明指南", trust: "primary", quotes: [{ id: "lux", text: "不超过 50 勒克斯", locator: "第 4.2 节" }] },
];

<Context.ResearchReport report={report} sources={sources} claims={claims} onRecheck={recheck} />
```

编号按第一次出现的次序自动生成，正文、来源列表和导出共用一套；同一处引用同一来源的几句原话合成一个编号。`claims` 逐条写明哪些来源支持、哪些反对，没依据的和有分歧的排在前面。`reportMarkdown` 把引用转成脚注。来源找不到时会写明“这个来源不见了”，不会悄悄略过。

`ResearchSourceList` `ResearchSourceCard` `ClaimList` `ResearchCitation` 可以放进自己的版面。

## 历史与来源

`RevisionHistory`、`ProvenanceTrail` 和 `TextDiff` 在指令、记忆和决定里通用。对比按字标出，`diffText` 是它背后的函数。

## 小工具

|名称|做什么|
|---|---|
|`ScopeTag` `SourceMark`|范围标签、来源标识，可以放进自己的列表|
|`usedTokens` `fullnessOf`|一份用量合计多少，是充足、快满还是放不下|
|`isLive`|一条记忆是否还在起作用|
|`numberSources`|报告里每个来源的编号和引用次数|
|`useContextWords`|自己的组件里取用同一套说法|

## 键盘

|在哪里|按键|
|---|---|
|侧栏|上下键走过标题和每一行，Home、End 到两头；行尾的动作用 Tab；能整理时在标题上按 Alt+上下换位置，拖动中按 Esc 放弃|
|菜单、单选、选择列表|方向键、Home、End，菜单里直接打字母定位；Esc 关掉并回到原来的按钮|
|指令|Ctrl+S 保存|
|补充、研究提问、裁决冲突|Ctrl+回车提交|
|知识库|Ctrl+A 全选，按住 Shift 连选，Esc 退出多选|
|确认记忆|A 记住，E 修改，R 不要，Z 撤销；正在打字时不触发|
|裁决冲突|数字键直接选|
|找以前的话|上下选择，回车打开，Ctrl+回车带进对话|
|研究计划|回车加一步，空行退格删掉，Alt+上下换位置|
|用量曲线|左右逐轮移动|

Mac 上 Ctrl 都可以换成 ⌘。输入法选词时的回车不会提交。对话框打开时焦点先到要填的那一处；有没保存的内容，关掉前会问一句。

## 换说法与外观

所有文字都在 `contextChinese` 里，按组件分组。只写要换的句子：

```tsx
<ContextWordsProvider words={{ memory: { title: "笔记" }, common: { save: "存好" } }}>
```

日期和数字的写法跟随 foundation 的 `WordsProvider`。颜色、圆角和日夜都取 `--du-*` 变量，不另设颜色。组件按自己所在的宽度排版，放进侧栏和整页都可以；大约 320 像素起可用。

## 对应的目的

|目的|由哪些组件承担|
|---|---|
|5 智能体在使用中成长|`MemoryReview` `MethodTrials` `MemorySummary` `ContextInventory` `ContextBudget`|
|6 人说得最少|`RepeatQuestion` `StandingAnswers` `GuidanceComposer` `RecallSearch`|
|9 走偏了能拉回来|`SelfRuleReview` `MemoryImpact` `RevisionHistory` `ProvenanceTrail` 与撤回、恢复|
|10 适合任何项目|`ProjectLibrary` `RepositoryMap` `InstructionStack` `KnowledgeLibrary`|
|11 几个月不走散|`DecisionLog` `DecisionNotice` `StatementConflict` `ContinuityBrief` `ContinuityTimeline`|

## 组件不做的事

- 不判断哪些记忆冲突、哪句指令被取代、来源可不可靠。这些由宿主算好传入。
- 词元数都由宿主给：`InstructionEditor` 的 `countTokens`、`InstructionLayer.tokens`、`BudgetShare.auto`。不给就不显示。
- 列表没有虚拟滚动，条数很多时请由宿主分页。
- 拖入文件只收浏览器交出的 `File`，不读取内容，也不展开文件夹。
- Word、PDF 等格式的导出由宿主完成，组件只交出 Markdown。

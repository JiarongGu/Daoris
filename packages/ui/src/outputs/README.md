# 产出

一次会话里，命令在跑、文件在改、报告写好了又改了一版。这一层把它们聚到一处：对话里看得到这次回复交出了什么，旁边能跟着读、展开、找回来，再跳回生成它的那句话。

一样东西在哪里都只占一行。交出来的文件和它这次改了几行是同一样东西，所以并在同一行：按名字打开它，按行数审阅改动。做过的事由对话里的工具行说，从文件行的更多菜单可在旁边查看这轮执行过程。

它只管关联和摆放。代码、差异、终端、表格、图片和 Markdown 都由库里现成的组件画，别的内容由应用自己插入。不认识任何厂家、账号或宿主；停下、重试、取回、打开都是回调。

```tsx
import { OutputButton, OutputLayout, OutputsProvider, OutputTasks, joinOutputs, outputsFromConversation, withReplyOutputs } from "@daoris/ui/outputs";
import "@daoris/ui/style.css";
```

查看提问里附带的原件时，把它作为 `reference` 交给 `OutputsProvider`，用 `open(reference.id)` 打开。阅读器可以回到附件所在的消息。原件不进入 `items`，也不会计入交付、未读或自动跟随。

## 三步接上

```tsx
const { items, turns } = useMemo(() => outputsFromConversation(session, entries), [session, entries]);
const all = useMemo(() => joinOutputs(items, deliveries), [items, deliveries]);
const shown = useMemo(() => withReplyOutputs(entries, { items: all }), [entries, all]);

<OutputsProvider
  session={session} items={all} turns={turns}
  onLoad={(item, { part, signal }) => readOutput(item, part, signal)}
  onReveal={(item) => flow.current?.toEntry(item.entry ?? item.turn, { mark: true, focus: true }) ?? false}
  onSave={download} onStop={stop} onRetry={retry}
>
  <OutputLayout>
    <Conversation header={<ConversationHeader title={title}><OutputButton /></ConversationHeader>} dock={<><OutputTasks /><Composer /></>}>
      <ConversationFlow ref={flow} entries={shown} />
    </Conversation>
  </OutputLayout>
</OutputsProvider>
```

1. `outputsFromConversation` 从对话条目里取出过程和改动。文档、图片这类交付从对话里认不出来，由应用给出，用 `joinOutputs` 按开始的先后合在一起。
2. `withReplyOutputs` 在每次回复说完的话下面放一条“这次回复交出的东西”，在这一轮的小结上面。之后对话里又发生了什么，它都留在做出它的那一轮末尾。没有交付的那次什么都不画。传入 `items` 后，在会话中也能查找交付名、路径和改动的文件。原来的条目一条不动。
3. `OutputLayout` 把面板摆在对话旁边。给它一个有高度的父元素。

反过来，从对话里的工具卡点到产出：

```tsx
<ConversationFlow onOpenTarget={(path, call) => { const item = outputOfCall(items, call); if (item) open(item.id, path); }} />
```

`open` 来自 `useOutputs()`，要在 `OutputsProvider` 里面调用。

## 该用哪个

| 要做的事 | 用 |
| --- | --- |
| 对话旁边整块面板，能浮起、收起 | `OutputLayout` |
| 自己安排位置，只要清单加阅读区 | `OutputDesk` |
| 对话顶上的入口，带交付的数目和没看过的提示 | `OutputButton` |
| 一次回复交出了什么 | `ReplyOutputs`，或用 `withReplyOutputs` 自动放好 |
| 输入框上方正在后台跑的 | `OutputTasks` |
| 对话里露几行，说清截到哪里 | `OutputExcerpt` |
| 只看一项 | `OutputReader` |
| 没有会话，只是把手上的文件、改动和资料列清楚 | `Shelf`，要同时读就放进 `ShelfSplit`，阅读区上面用 `ReadingHead` |
| 在别的一栏里列几样东西，例如概览 | `ShelfRows`，放进 `RailSection` |
| 自己拼 | `OutputList` `OutputRows` `OutputRow` `OutputContentView` `ExtentNote` `ChangeCount` `ChangeFiles` `OutputMark` `OutputThumb` |

## 一项产出

```ts
{ id: "stats", session: "review", turn: "ask-2", entry: "work-3", kind: "command", state: "done",
  title: "重新统计全年的借阅", command: "node 统计/全年.mjs", place: "输出/统计.log",
  content: { type: "terminal", text: tail }, extent: { unit: "line", shown: 200, total: 1284 } }
```

| 字段 | 说明 |
| --- | --- |
| `session` `id` | 合起来才是唯一的名字。两个会话里 `id` 相同也不会认错 |
| `turn` `entry` `call` | 哪次回复、对话里哪一条、哪次工具调用。来回定位都靠它们 |
| `kind` | `command` `task` `tool` 是过程；`change` `document` `report` `sheet` `slides` `image` `page` `artifact` `file` 是交付 |
| `state` | `queued` `running` `waiting` `done` `failed` `stopped` `gone`。`gone` 是做出来过，现在取不到了 |
| `background` | 在后台跑。不参与“跟着最新的看”，还没结束时单列一组 |
| `series` `version` | 同一样东西反复做时用同一个 `series`，旧的几版收在最新一版下面。新的一版还没有、这一版却已经不该用了，把原因写进 `outdated`，清单和阅读区都会说。两份文件只是位置相同，不算同一样 |
| `from` | 从哪里交来的，例如另一个项目的房间。写在名字后面，同名的几件先靠它分清，按它也找得到。这个会话自己做的不写 |
| `told` | 全文已经在对话里。回复下面不再列一遍，面板里照样有 |
| `content` | 手上已有的内容。不给就用 `onLoad` 去取 |
| `extent` | 现在能看到多少、一共多少、是哪一头。没截短就不写 |
| `place` | 完整结果在哪里，写在截短说明后面，可以复制和打开 |
| `changes` | 改了哪些文件、各增减几行。清单里一个文件一行；同一次回复里有 `place` 相同的交付时，并进那一行 |
| `now` | 还没有输出时，此刻在做什么 |
| `error` | 没成、停下、取不到的原因，写成一句能给人看的话 |
| `revision` | 内容换了就给个新值，会重新取，旧的留到新的到了为止 |
| `every` | 还在写时，看着它就隔这么多毫秒重取一次，例如一直开着的命令的输出 |

没变的产出请保持同一个对象。`outputsFromConversation` 已经做到：条目没变，还给的就是原来那个对象；它的 `adjust` 和 `words` 也请放在组件外面，或用 `useCallback`、`useMemo` 固定住。

### 内容

| `type` | 由谁画 |
| --- | --- |
| `terminal` | `TerminalView`。`text` 是写完的，`buffer` 是正在写的 `TerminalBuffer` |
| `code` | `CodeView` |
| `markdown` | `Markdown`，进行中按流式处理 |
| `table` | `DataTable`，在这里就能排序和滚动 |
| `image` | `ZoomPane`，摘录里是 `Picture` |
| `changes` | `ChangeReview`，数据来自 `diffText` 或 `parsePatch` |
| `custom` | 你自己画：`render({ item, variant, live })`。网页可以放 `PreviewFrame`，演示放 `SlideDeck`。阅读区是名为 `du-outputs-pane` 的容器，要占满高度就用 `cqh` |

画的时候出了错，只有那一格显示错误，面板其余部分照常。

## 面板

清单分三组，每组一个小标题，按一下收起或展开：

- **后台** 还没结束的后台任务。
- **交付** 交出来的东西和改过的文件，新的在前。先前几次的改动和旧的几版收在同一行下面。
- **过程** 做过的事，跟着提问走。最近一次展开，先前的各收成一行，写着几项、有没有没成的。

交付里最前面有得看的几件（最多 4 件）排成两列卡片，露出开头，其余一样一行。内容已经在手上的图片、`markdown`、表格和小图自己就画得出；要读才有的，用 `onPeek(item)` 给出和 `ShelfItem.peek` 一样的东西。没读到的退回一行，旁边开着阅读区时也都是一行。左右键在卡片间走一张，上下键走一排。

一行只写名字、在哪里、什么时候。名字最后才截，截的是中间，扩展名一直在；种类由图标说，没有文件夹可写时才写出来。先前几份是一个小数字，按下去在原处展开。指到这一行时，按钮换到时间的位置上。

产出还没取全时给 `OutputsProvider` 写 `waiting`：清单先占住位置，不说“还没有产出”，已经在的也不算新来的。取全那一刻把它们记成看过，并通知 `onViewChange`；之后来的才提醒。

每组先列几行，其余按“展开另外几项”在原处展开。正在进行的、没成的和正开着的不收。收起哪几组记在 `view.folded` 里，`list({ turn, section })` 可以只看一次回复的，并保证那一组是展开的。

只列清单时面板窄，打开一项才用 `width` 那么宽，两边各记各的。浮起、收起和跟着最新的看，都在“面板选项”里。

`bundleOutputs` 和 `outlineOf` 给出同样的归类，不碰界面，宿主也能用。

## 不靠会话的清单

`Shelf` 不需要 `OutputsProvider`，每一行说什么、按下去做什么都由你给。

```tsx
<ShelfSplit
  reading={open?.id} label={open?.name ?? "结果"}
  list={<Shelf label="结果" current={open?.id} groups={[
    { id: "files", title: "文件", items: files.map((file) => ({
      id: file.path, name: file.name, place: file.folder, at: file.at, title: file.path,
      mark: file.changed && { label: "有更改", title: `查看 ${file.name} 的更改`, added: file.added, removed: file.removed, onOpen: () => review(file) },
      actions: [{ id: "path", icon: "link", label: "复制路径", run: () => copyPath(file) }],
      onOpen: () => read(file),
    })) },
  ]} />}
>
  {open && <><ReadingHead name={open.name} back={{ label: "回到结果", onBack: close }} actions={acts} />{content}</>}
</ShelfSplit>
```

- 一行约 32px。`from`（从哪里交来的）和 `says`（它自己说的话，给全文）在窄于 28rem 的清单里放到名字下面占满一行，约 49px；宽的时候接在名字后面。`from` 的最后一节就是名字时不再说一遍。
- `says` 平时露出开头；几件开头一样的，各从第一处不同的那一行露起。找东西时也在里面找，露出对上的那一行。
- `under` 的几件跟着上一件，算一家：组的数目只数每家一件，`most` 也按家算，每家先列 3 件，所以一件带着很多文件时，后面几件照样看得见。
- 刚读过的那一行回来时淡淡标着，也不会被收起。
- 名字最后才截，截的是中间，末尾几个字和扩展名一直在；图标按扩展名认。
- `place` 写在哪个文件夹，`description` 是再后面的一句，地方不够时它们先让位。清单里有同名的，就只露出文件夹里分得清的那一截，这一截不先让位。
- `bytes` 是有多大，写法只有一种。没有时间的写在行尾，有时间的写在说明里。
- `mark` 是同一样东西的另一面，按它打开的不是名字那一面。给了 `added` 和 `removed` 就写成 `+12 −3`，没有才写 `label`；不给 `onOpen` 就只是写着。组的 `stat` 把整组的写在标题里。
- 行尾的时间和按钮占同一格，指到或键盘走到这一行才换成按钮，`mark` 不会在指针底下挪开。
- 每组先列 `most` 行，其余在原处展开，很长的一次展开 50 行；`folded` 的组一开始收着。一共到 `findAt` 行就有找的框，收起的组也找得到；不到的时候，焦点在清单里按 Ctrl+F 才出来。在框里按 ↓ 走进清单，按 Enter 打开第一件，按 Esc 清空再收起。外层若在 `window` 上抢先接 Ctrl+F，请放过带 `data-finds` 的区域。
- `peek` 是打开之前先看到的开头：图片、`markdown`、表格的前几行、一张完整的网页或一段文字。每组最前面有得看的几件（`peeks`，默认 4）排成两列卡片，再多的和没有 `peek` 的照样一行。只在光看名字认不出时给；代码、日志这类开头都差不多的不必给。
- 内容在手上就直接给 `peek`；要读才有的给 `{ key, load }`，卡片露出来才读，`key` 不变只读一次。读不到或没有可看的，`load` 给 `undefined` 或抛出错误，那一件就退回一行，不留空框。
- 打开以后也不自己去取外面的图：正文里的、单独一张的，都按一下才取。
- 预览只给眼睛看，里面的链接按不到，文里写的外部图片不会去取。`page` 的脚本不运行；网页里别的外部资源要不要拦，由使用者写进 `html`。
- 旁边开着阅读区时卡片也收成一行，先挑再读。左右键在卡片间走一张，上下键走一排。
- 清单还没取到时写 `waiting`，照上次的行数占住位置，很快就到的不会闪一下。
- 鼠标停在清单上时，已经在的几行不换位置，新来的排在后面，离开以后才照给的次序排。
- `ShelfRows` 用同样的 `ShelfItem` 画同样的行，没有标题、卡片和查找，这些归外面那一栏。图标那一格 20px 宽，名字和 `RailRow` 的字在一条线上，`ContextRail` 的上下键也走得到它。先列 `most` 行（默认 6），其余在原处展开。
- `ShelfAct` 是能做的一件事：`pinned` 的直接露着，其余收进“更多”。`run` 可以返回 Promise，最后给的一句话和抛出的错误都写在这一行下面。`entries` 代替 `run`，里面还有几样可选。
- `ShelfSplit` 窄于 `splitAt`（默认 720）时一次看一个，清单藏起来但不拆，回来时滚动、展开和焦点都还在；够宽就并排，`ReadingHead` 的返回按钮随之省去。给它一个有高度的父元素。
- 读过的每一件回来时接着上次的地方；要从指定的一行看起就写 `fresh`。清单整个撤掉再回来也要认得，就用 `createShelfMemory()` 做一份 `memory`，一张清单一份，回来时还给它。里面是哪几组开着、展开到几行、找的词、滚到哪里和每一件读到哪里。
- `ReadingHead` 在阅读区里一直贴在最上面，读到多深都能回去、回到来源和前后翻。窄的时候 `description` 在名字下面一行。它底下垫着 `--du-surface`，放在别的底色上时写 `--du-outputs-ground`。
- `ReadingHead` 的 `steps` 给出前后翻，阅读区里按 Alt+↑、Alt+↓ 也行。次序用 `leadingPeeks(items)` 的 `[...cards, ...rows]`，和清单上看到的一致。翻过之后再回去，焦点落在最后读的那一行，它也不会又被收起。
- `ActBar` 是单独一排按钮，旁边没有名字可以跟的时候用。放在产出的阅读区里（内容类型 `custom`），它会自己排到标题右边，阅读区原有的取回、带回和复制随之让出，不会有两排。

## 截短

终端输出算末尾，其余算开头；要改就写 `extent.part`。过程和没给全的交付，底下那一行写着看到了多少、一共多少、完整的在哪里；交付整份都在眼前就不写。给了 `onLoad`，做完的产出就有“载入全部”，请求里 `part` 是 `"whole"`。

- 不知道总数：不写 `total`，界面会说“总数还不知道”。
- 其余的没有保留：写 `dropped: true`，就不再给“载入全部”。都还在、只是太大载入不了的，写 `tooLarge: true`。
- 正在写的缓冲自己数行数，宿主不用报。

`onLoad` 没取到请抛出错误，`message` 会写给人看，旁边有重试。没有可以预览的，返回 `undefined`，界面会请人取回到本机看。

## 跨会话不串

可以把几个会话的产出一起给，组件只显示 `session` 这一个的。每个会话各记各的：看哪一项、放在哪里、收起了哪几组、找的词、看过哪些。切走时不会中止正在取的内容，晚到的结果只记在自己名下。

要跨次打开保留，用 `onViewChange(session, view)` 存下，用 `startView={(session) => saved[session]}` 取回。`view` 可以直接存成 JSON。

## 进行中不打断阅读

- 人点开哪一项就停在哪一项，来了新的只在底下说“后面又有 2 项”。
- 选了“跟着最新的看”才会自己换。往上滚、按下鼠标、按向上的键，都会停在当前这一项。
- 做完、失败、停下的消息都写在底下一行，不往正文上面插。
- 看过的最近五项留在原处。换回去时，滚到哪里、展开了什么都还在；旁边、浮起、收起之间切换也一样。
- 从末尾一截换成完整输出，眼前那几行不动。

## 键盘

| 键 | 做什么 |
| --- | --- |
| ↑ ↓ Home End | 在清单里走。整张清单只占一个 Tab 位，再按 Tab 进到这一行的按钮 |
| Enter | 打开这一项 |
| Alt+↑ Alt+↓ | 看上一项、下一项。只在同一类里走：找到的、后台的、交付、改动、过程各翻各的，底下的数目也只数这一类 |
| Ctrl+F 或 ⌘F | 在清单里找。名字、命令、路径、当时说的话和交回的答复里写的都能找，也认拼音首字母 |
| Esc | 从内容回到清单，再按关上面板；浮着或盖在对话上时收成一小条 |
| ← → | 停在分隔线上时调宽度，按住 Shift 走大步；停在浮窗的把手上时移动浮窗 |

## 窄的地方

`OutputLayout` 比 `narrowAt`（默认 820）还窄时，面板盖在对话上，焦点跟进去，关上再还回来；按“回到对话里的位置”会先让开。浮窗在窄处贴着底边。面板自己够宽（默认 780）时，清单和阅读区并排。

## 换说法

用基础层的 `WordsProvider` 换，词表是 `outputsWords`。从对话取出的名字另由 `outputsFromConversation` 的 `words` 决定。

## 示例

故事有这几条：“工作中”按真实快慢走一遍，“收尾”是做完之后，清单里有卡片、先前几份和改动行数，“各种情况”列出空、等、没取到、没成、截短等处境，“结果与文件”是不靠会话的清单和阅读区，可以换看“交了很多”“几处交回”“只有一段话”和“还在写”，每一件都点得开；“还在写”有 72 份同名的文件，隔几秒重写一份。内容都是编的，不运行命令，也不写文件。

# prompt：对话与任务的输入

一整套输入：草稿编辑器、`@` 与 `/`、附件和引用、模型与账号、权限、排队与送达、语音、就地批准。可以用装好的 `PromptComposer`，也可以自己拼。

所有状态都从外面传进来，所有动作都从回调出去。这里不认识任何厂家、宿主、账号或存储，不发请求，不打开麦克风。

## 最短的用法

```tsx
import { PromptComposer } from "./prompt/index.ts";

<PromptComposer onSubmit={({ text }) => send(text)} />
```

要什么能力就给什么属性，没给的不出现：

```tsx
<PromptComposer
  draft={draft} onDraftChange={setDraft}
  activity={running ? "running" : "idle"} onStop={stop}
  attachments={files} onFiles={addFiles} attach={{ onRemove, onRetry, onRetryAll, onOpen, onClear }}
  sources={[{ id: "files", title: "文件", trigger: "@", items: searchFiles }]}
  run={{ models, efforts, tiers, accounts, value: run, onChange: setRun }}
  permission={{ modes, value: mode, onChange: setMode }}
  queue={{ items: queue, onReorder, onRemove, onEdit, onSendNow }}
  onSubmit={submit}
/>
```

## 几条约定

**发送。** `onSubmit` 的返回值决定草稿去留：

| 返回 | 草稿 |
| --- | --- |
| 什么都不返回 | 马上清空 |
| `false`，或抛出错误 | 留着，错误的话显示在输入框下面 |
| `Promise` | 完成之前不能改；成功清空，失败留着并显示原因 |

想让人马上接着写，就不要返回 Promise，用 `queue` 和 `DeliveryReceipt` 表示进展。附件与引用由应用自己清，`kept` 的附件每轮都带着。

**受控的草稿要同步更新。** `onDraftChange` 里直接 `setState` 即可。等一次网络往返再给回来，光标会跳。草稿若另有来源会改它（例如发送后清空），用第二个参数里的 `from` 和 `rebaseDraft(from, next, 现在的草稿)`，只把刚写的字并进去。

**停下和发送是两个按钮。** 对方在忙时停下一直在，写了字才多出发送，不会想补一句却按掉正在做的事。

**没有报告的就写“未报告”。** `RunReadout` 不拿所选的顶替实际的；没有 `used` 的额度不画进度；几段额度各自显示，不相加，也不折算价钱。

**不能用的写原因。** 选项的 `unavailable` 是一句话，选项仍列出来。

**批准时草稿还在。** `request` 出现时输入框收起但没有卸载，决定以后焦点回到原处。焦点刚转到整张卡片时，前 650 毫秒内忽略数字快捷键，避免把正在输入的数字当成答复。直接点击或移到具体选项后可以立即选择。框里有写了一半的话时给 `PermissionRequest` 的 `drafted`，卡片上才写草稿还在。答到一半的话也能由应用留着：`PermissionRequest` 给 `note`、`onNoteChange`，`QuestionRequest` 给 `answers`、`onAnswersChange`，换走再回来还在。

**几件事一起等人时用 `RequestList`。** 展开的一件是整张卡片，其余各占一行，写明是谁、为什么、等了多久。卡片由 `children` 画，用 `PermissionRequest`、`QuestionRequest`，或者用 `RequestCard` 自己放依据和输入框，要挑的放 `RequestChoices`，按一下就是答复，`useChoiceKeys` 让数字键和上下键也能挑。办完的从 `items` 里拿掉，后面一件自动展开，键盘也跟过去；新来的不抢走正在答的那一件。答复已经交出、结果还没回来时，把选了的那一项给 `answering`，其余选项会锁住。

## 发送的四种方式

| `how` | 意思 |
| --- | --- |
| `send` | 平常发送 |
| `queue` | 等这一轮做完再送。对方在忙时回车的默认，用 `whileRunning` 改 |
| `steer` | 不打断，在下一个空隙递进去。Ctrl 加回车的默认，用 `alternate` 改 |
| `interrupt` | 停下手上的，马上听这句 |

`send={{ ways, later, onPickTime }}` 决定下拉里有哪几种、能不能定时。定时的时刻在 `submission.at`。

## 草稿

`PromptDraft` 是文字与标记按先后排开的数组，能直接存成 JSON：

```ts
["看看 ", { id: "1", kind: "file", label: "入口.tsx", text: "@src/入口.tsx" }, " 为什么报错"]
```

`submission.text` 里标记已换成 `text`。标记整枚插入、整枚删除，复制粘贴也保持完整。

| 函数 | 作用 |
| --- | --- |
| `draftOf` `draftText` | 文字与草稿互换 |
| `parseDraft(value)` | 读回存过的草稿，不认识的内容丢掉 |
| `isBlank` `draftLength` `sameDraft` `trimDraft` | 查看与整理 |
| `sliceDraft` `replaceDraft` `tokensIn` `tidyDraft` | 截取与替换 |
| `mentionsOf(draft)` | 草稿里的标记，可只取一种，例如 `mentionsOf(draft, "person")` |

只显示不编辑用 `<DraftView draft={…} />`；改已经发出的消息用 `<EditComposer draft onSave onCancel />`。给了 `onPutAway`，改过以后按 Esc 走它，写的字由调用方留着。

系统辅助功能或别的程序直接往编辑器里填字时，浏览器不发输入事件。编辑器自己看得到，照样从 `onDraftChange` 出来，原因是 `type`，撤销算一步。只读或停用时填进来的不收，恢复原来的内容。

`editorRef` 拿到 `focus(at?)`、`insert(content)`、`openSource("@")`、`undo()`、`redo()`。

## `@`、`/` 与输入方式

`PromptSource` 的 `items` 可以是数组，由这里检索；也可以是函数，自己检索，能异步，过时的查询由 `signal` 中止。

- `more: true` 的一项还有下一层，走进去以后 `query.path` 里有它。
- `run` 选中就做，不留在草稿里；`insert` 换成一段内容；都不写就插入标记。
- `aliases` 收中文输入法打出的字：`@` 配 `＠`，`/` 配 `／` 和 `、`。`、` 只在草稿开头算。
- `where` 决定在哪里触发，默认 `@` 不接在英文单词后面即可，其余要在开头或空白之后。

`modes` 是首字符切换的输入方式，例如 `!` 运行命令、`#` 记一笔。首字符不留在草稿里，在空草稿里按退格离开，方式的编号在 `submission.mode`。

## 附件、引用与上下文

- `onFiles(files, via)`：选择、粘贴、拖放都从这里来，`via` 说明是哪一种。
- `PromptAttachment.state`：`loading`（可带 `progress`）、`ready`、`failed`（带 `error`）。有附件没准备好或失败时不能发送，并说明原因。
- `PromptAttachment.acts` 写这一份能做哪几样（`remove`、`open`、`retry`、`unpack`）。不写就是给了回调的都能做。
- 超过 `limit` 张（默认 6，只多一张时照样摆出来）就先露出这几张，下面一行写共多少、多大、几份没成功，展开是一份最高七行的清单，只画看得见的几行。没成功的总排在最前面。`onRetryAll` 一次重试全部，`onClear` 全部移除。组件不设数量上限，也不替应用去重。
- 图多的时候给 `loadPreview`，不给 `preview`：滚到眼前才去取，取不到就按普通文件显示。同一张图要一直给同一个函数，换了就会重新取。
- `caution` 写能用但要知道的事，例如这个模型不看图。
- `onLongText` 收长粘贴，默认 2000 字或 40 行起，用 `longText` 改；按住 Shift 粘贴则照原样放进来。
- 预览图打不开时按普通文件显示。
- `asAttachment` 把附件转成 `conversation` 目录认识的样子。
- 上下文用了多少，用 `context` 组的 `ContextGauge`，放进 `FootLine` 的 `end`。`FootLine` 就是输入框下面那一行，可以单独使用。

## 模型、账号、预算、权限

| 组件 | 作用 |
| --- | --- |
| `RunPicker` | 一枚里选齐模型、推理强度、速度、账号。打开就是下面的模型目录 |
| `ModelCatalogue` | 模型目录：搜索、按厂商看、调强度与账号，都在一张对话框里。几个到几百个都用它 |
| `ModelField` | 表单里的一格，长得和 `Select` 一样，打开的是模型目录。`onSelect`、`onName` 的最后一个参数带着一起定下的强度 |
| `RunSwitch` | 已经在进行的对话下面：正在用的模型和强度各一枚，点哪枚换哪样 |
| `RunRoster` | 几位同在一段对话里：一枚写着几位的模型，打开是每位用着什么、要换成什么，点一位去换他的 |
| `EffortField` | 表单里的强度：有几档就是单子，没有报告就是一格文字，不能调就关着并写明 |
| `ModelPicker` `EffortPicker` `AccountPicker` `BudgetPicker` | 分开放。强度那一枚选定一档就收起 |
| `EffortControl` `AccountOptions` `BudgetControl` `UsageWindows` | 不带弹层，放进设置页 |
| `RunReadout` | 想要的与实际的，不同时说明原因 |
| `PermissionPicker` | 权限模式与另外的开关。带 `confirm` 的模式先再问一次 |
| `PlacePicker` `OptionPicker` | 项目、分支、副本等单选。选项给了 `group` 就分组，`path` 写在名字右边，`ask` 是没选时按钮上请人来选的话，`entry` 让搜索框也接受新名字或路径。放在 `footer`，后果写在 `footNote` |
| `RecipientPicker` | 交给谁：不指定、一位或几位。放在 `end`。点名字是只和这一位；行尾的加号，或 Ctrl+回车，是几位一起。`alone` 的那些只能单独选，例如角色 |
| `RecipientParts` | 各位以什么角色来。一位时直接列角色，几位时先选是谁的。列表里没有的可以照着写 |
| `RecipientSeats` | 输入框下面的几个位子：脸、名字、负责什么。点一下选中，再点放开，已经有人时加号是一起聊 |
| `RecipientLine` | 发给几位，写在文字上面 |
| `ToolMenu` | 加号菜单：动作、开关、单选、子菜单。`entries` 和别处的菜单是同一种，写法见导航组。只有一件能做时，按下就做 |

名单里的每一位是同一份数据 `Recipient`：`duty` 是负责什么，`scope` 是适用在哪里，`note` 是行尾的短语，`unavailable` 写明为什么现在不能收。脸由对话目录的 `faces` 来画。

模型目录里，点一行和上下键都只是看中；回车、双击或“使用”才定下来，`onChange` 只叫这一次。取消和 Escape 不改原来的选择。Ctrl 加上下键调看中的这个模型的强度。

- `ModelOption` 只有 `id` 和 `name` 必须给。给了说明或能收什么，行才变成两行；有说明、上下文或能力，右边才有详情。`code` 是厂家自己的写法，和显示的名字不同才要给，也能搜到。
- `efforts` 有三种：不写是没有报告，给一格文字照着写；空的是明确不能调；有几档就按给的次序摆出来，名字照厂家的写。第一格总是“默认”，选它就不带 `effort`；`defaultEffort` 说明默认是哪一档。选定以后回不到“默认”的，给 `EffortPicker` 的 `resettable={false}`，单子里就不列它。
- 同一个模型在各账号上不一样时，模型自己写的是哪个账号都算数的那一份，`byAccount` 写每个不同的账号各自的全部说法。选定账号就看它自己的，没选时会说明各账号不同。
- 强度和账号各家记各家的。看别家的模型从那一家的默认开始，看回来还是原来要的。
- `unavailable` 写为什么现在不能用：看得到，定不下来。`caution` 写能用、但选了会连带改变什么。`minor` 是不常用的，排在最后。
- `makers` 给厂商的次序和标志。`note` 写它为什么没有模型，`named` 表示可以照着写一个名单里没有的名字，写好的从 `onName` 出来，第三个参数是一起定下的强度和账号。
- `recent` 是最近用过的编号，近的在前。模型超过 12 个才单独列在上面。
- 名字后面可以接一档强度，“opus high”。名字或厂家里没有最后那个词，它又是某一档的名字，就按前面的找，并把强度定为这一档。只写开头也行，但要整句都找不到。自己再调过就听手的。
- `findModels(models, query)` 是同一套搜索，可以单独用。名单不变时请一直给同一个数组，整理好的索引会留着。

对话开始以后再换，用 `RunSwitch` 放在 `FootLine` 的 `end`，和 `ContextGauge` 分开站：

- 模型那一枚只叫 `onOpen`，打开哪张单子由应用决定，通常是 `ModelCatalogue`。强度就地弹出一列：上下键只是走，回车或点一下才叫一次 `onChange`，Escape 不改。
- 选好了、还没换上时给 `next`。会变的那一枚写成将要用的，带一个时钟；`arriving` 表示已经在换。强度的 `value` 是将要用的那一档，`now` 是正在用的。
- `effort.busy` 表示还在读有哪几档：先列默认和正在用的一档，读到再补齐。读完仍没有报告，就照着写，按“使用”才算。
- `effort.note` 是单子最下面的一两句：什么时候改，改了会怎样。`effort.strayed` 写上一次实际用的不是所选的这一档，那一枚就标出来，停在上面看得到；等着换的时候不标。
- 目录里 `value` 始终是正在用的，`wanted` 是选好还没换上的。`note` 写什么时候换上，给函数就按看中的那一个来说，`tone` 是 `warning` 时表示选了可能不成。不能选的原因、换成了哪一档写在它前面。`title` 换掉对话框的名字。`returnFocus` 让选完以后焦点回到输入框。
- 几位同在时，`start` 放一枚不写字的 `RunRoster`，用 `on` 写明眼下说的是谁；一次说几位时单独放一枚写了字的。

换模型时用 `fitRun(choice, models, efforts, accounts)`：不支持当前强度就往下落到最近的一档，下面没有就用最低的；厂家自己起的名字排不进次序，回到默认；没有报告的原样留着。账号不属于它就回到自动。不给 `accounts` 时，只有模型自己写明的账号才算数。`compareRun(wanted, ran)` 找出想要与实际的不同。

## 排队、送达与提醒

- `PromptQueue`：拖把手或按 Alt 加上下键调整次序。`steering`、`sending` 的不能再动。给了哪个回调，就有哪个操作。
- `DeliveryReceipt` / `DeliveryTrail`：已发出、已送达、已读到、已收下。只画确认过的步骤，停住的写原因。
- `ComposerNotice`、`ComposerLimitNotice`：接在输入框上沿的一条。

## 语音

宿主把麦克风、识别与通话的进展翻成 `VoiceEvent` 送进来，`reduceVoice` 推进状态：

```tsx
const [voice, tell] = useVoice();
const [levels] = useState(createLevelFeed);

recognizer.onstart = () => tell({ type: "listen", at: Date.now() });
recognizer.onpartial = text => tell({ type: "partial", text });
recognizer.onfinal = text => tell({ type: "final", text });
meter.onlevel = level => levels.push(level);   // 0 到 1，不经过 React

<PromptComposer dictation={{ state: voice, levels, onStart, onDiscard, onAccept, onPause, onResume }} … />
```

听写点一下开始；给了 `onRelease` 就支持按住说话。`onCall` 在没写字时把发送换成通话，`call` 是进行中的通话，`VoiceCall variant="stage"` 占一整块。失败时已经听到的字都留着。

## 建议、历史与任务

`StarterPrompts` 开头建议，`FollowUps` 接着问，`PromptHistory` 说过的话，`PromptLibrary` 提示词，`IntentSwitch` 与 `TaskFields` 把同一个输入框换成交代任务，`ShortcutSheet` 快捷键。

提示词的空格写成 `{{名称}}`、`{{名称=默认}}`、`{{名称:甲|乙}}`，同名的只填一次。没填的交出去时写成〔名称〕。

## 自己拼

```tsx
<Composer onSubmit={submit} variant="hero">
  <ComposerBox>
    <ComposerShelf><AttachmentTray items={files} /></ComposerShelf>
    <ComposerEditor placeholder="想做什么？" sources={sources} />
    <ComposerBar start={<ToolMenu entries={entries} />} end={<SendControl />} />
  </ComposerBox>
  <ComposerFoot />
</Composer>
```

里面的任何组件都能用 `useComposer()` 拿到草稿、状态与 `submit`，用 `useComposerKey("mod+k", act)` 加自己的快捷键。`variant`：`dock` 默认，`hero` 首页大框，`inline` 卡片里，`compact` 一行。

## 键盘

| 键 | 作用 |
| --- | --- |
| Enter | 发送。`sendKey="mod+enter"` 时换行 |
| Shift 或 Alt + Enter | 换行 |
| Ctrl + Enter | 对方在忙时用另一种送法 |
| Esc | 先关面板，再停下对方 |
| 上、下 | 光标在首尾行时翻旧话 |
| Tab | 收下浅字建议，或选中面板里的一项 |
| Shift + Tab | 轮换权限，跳过要确认的 |
| Ctrl + R、Ctrl + / | 说过的话、快捷键 |
| Ctrl + Z、Ctrl + Shift + Z | 撤销、重做 |

中文输入法组词时，回车和方向键都归输入法。macOS 上 Ctrl 换成 Command。

## 文字与外观

界面文字默认中文。语言和说法由基础层的 `WordsProvider` 给，词表是 `promptWords`。

颜色、圆角、字号全部来自 `foundation/tokens.css` 的 `--du-*`，深浅色看根元素的 `data-theme`。类名都以 `du-prompt-` 开头。样式随组件引入，窄处理看输入框自己的宽度，不看窗口。560 像素以下的窗口，弹层改从底部出来。

## 已知边界

- 需要支持 `popover`、容器查询和 `:has()` 的浏览器。
- 编辑器只收文字与标记，不收加粗、标题这类格式；要写格式用 `forms` 的富文本。
- 定时发送、草稿保存、账号登录都由应用做，这里只给入口。

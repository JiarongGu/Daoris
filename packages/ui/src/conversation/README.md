# 对话组件

会话流、会话列表、消息、推理、工具、许可与提问、交接、运行活动和协作。只接收数据和回调，不读取账号，也不保存内容。

## 最少要写什么

```tsx
import { useRef } from "react";
import { Conversation } from "@daoris/ui";

export function Room({ id, title, entries, send }: {
  id: string;
  title: string;
  entries: Conversation.ConversationEntry[];
  send: (text: string) => Promise<void>;
}) {
  const flow = useRef<Conversation.ConversationFlowHandle>(null);
  return <Conversation.Conversation
    header={<Conversation.ConversationHeader title={title} />}
    dock={<button onClick={() => void send("继续")}>继续</button>}
  >
    <Conversation.ConversationFlow key={id} ref={flow} entries={entries} />
  </Conversation.Conversation>;
}
```

外层要有确定的高度。输入框不在这里，把 `prompt` 里的放进 `dock` 即可。

## 三条约定

**数据是一串条目。** 会话流按 `entries` 的顺序显示，每条用 `kind` 说明是什么。没变的条目请保持同一个对象，这样写长回答时别的消息不会重画。

**给了回调才有按钮。** 没写 `onEdit` 就没有编辑，没写 `onStop` 就没有停下。

**回调返回 Promise，按钮就等它。** 等待时转圈，再按无效。失败时 `Error.message` 显示在按下的地方，写到一半的内容会留着。所以错误文字要能直接给人看。

```tsx
import { Conversation } from "@daoris/ui";

const me: Conversation.Participant = { id: "me", name: "我", kind: "person" };
const lead: Conversation.Participant = { id: "lead", name: "青禾", role: "统筹" };

export const entries: Conversation.ConversationEntry[] = [
  { id: "1", kind: "message", at: Date.now(), message: { id: "1", from: me, text: "把摊位排一下。" } },
  { id: "2", kind: "work", work: { id: "2", from: lead, calls: [
    { id: "c1", kind: "read", target: "场地约定.md", state: "done" },
    { id: "c2", kind: "edit", target: "摊位安排.md", state: "running" },
  ] } },
  { id: "3", kind: "message", message: { id: "3", from: lead, text: "正在排，", state: "streaming" } },
];

export async function edit(message: string, text: string) {
  const reply = await fetch(`/messages/${message}`, { method: "PUT", body: text });
  if (!reply.ok) throw new Error("没存上，再试一次");
}
```

## 条目

| `kind` | 内容 | 用到的回调 |
| --- | --- | --- |
| `message` | 消息，含附件、引用、版本和发送状态。`given` 表示这段话是从别处交给智能体的 | `onQuote` `onEdit` `onRetry` `onBranch` `onCancel` `onVersion` `onOpenAttachment` `onOpenLink` |
| `reasoning` | 推理。`withheld` 时只说明不公开 | `onOpenLink` |
| `work` | 一段工作里的几次工具调用 | `onStopCall` `onRetryCall` `onOpenTarget`，审阅改动用 `onOpenChange`，会带上是哪一次调用 |
| `permission` | 做之前先问能不能做 | `onPermission` |
| `question` | 请人决定一件事 | `onAnswer` |
| `handoff` | 交接，每一步都是同样高的一行，交回时后面的字不动；进行中有 `reason` 就用它说现在怎样，有人接手却停着等别的事时用 `waiting`，不走计时，没成的原因露在行下，其余点开看。`actions` 写明这一次能做什么，不写就按状态给出，空的就没有操作。只是问一句、等一个答复时写 `asks`，说法换成“问”“已答复”“没有答复”。同一位只换了背后的模型时写 `relay`，两边是同一个 `id`，行里写厂家和型号，不写“交给” | `onHandoff`，打开材料时用 `onOpenTarget` |
| `exchange` | 智能体之间的往来 | `onOpenParticipant` |
| `review` | 审阅结论与问题。只有通过说明时收成一行，点开或搜索命中可看全文。需要修改时直接展示。`failed` 是没能查完，`stopped` 是被叫停，`superseded` 是要查的东西变了，后两种不算失败 | `onFinding` |
| `compare` | 同一个问题的几份回答 | `onPickAnswer` |
| `turn` | 一轮结束 | `onOpenChange`，`onRetry` 收到的是这一轮的编号 |
| `step` | 一行说明，例如谁加入了。`error` 一直在下面，`facts` 点开才看。说的是智能体自己做的事（例如压缩会话）时写上 `from`，它接着说就不再署名 | 无 |
| `custom` | 自己画 | 无 |

## 会话流

`ConversationFlow` 自己处理滚动：在底部时跟着新内容走；往上翻或点开什么，就停在原处，并显示回到底部的按钮。载入更早的内容时，眼前的位置不动。

| 属性 | 作用 |
| --- | --- |
| `loading` `error` `onReload` | 载入中显示骨架，没载入成时显示原因和重试 |
| `earlier` `onLoadEarlier` | `more` 时滚到顶部附近会请求更早的内容 |
| `unreadFrom` | 第一条没看过的条目，打开时停在这里 |
| `view="words"` | 只看说过的话、等人决定的事和出错的地方 |
| `empty` | 没有内容时显示什么，可以用 `ConversationEmpty` |
| `content` `menu` | 自己画正文；在三个点里加选项 |
| `trails` | `folded` 把做完的过程收成一行，`open` 总是摊开。默认 `folded` |
| `folds` | 人展开和收起过什么。给 `useReadingPlace` 返回的那一份，切走再回来还是原样 |
| `keepQuestion` | 往下读长回答时，对应的提问和正在读的那一节停在顶上。默认开 |
| `sentTo` | 人刚发的话停在哪里。`top` 停在顶端，回答在下面展开；`foot` 一直跟着最末一行。默认 `top` |
| `onOpenPlace` | 打开会话流里不显示的文字，例如附件的内容，并停在那几个字上 |
| `children` | 放在上面的内容：`ConversationFind` 占最上面一条，`ConversationOutline` 浮在旁边 |

用 `ref` 可以调用：

- `toLatest()`：回到最新一条，接着跟随。
- `toEntry(id)`：停在一条内容的开头。
- `toPlace(place)`：停在一条内容里的某几个字上。
- `resume(place)`：直接停在上次读到的那一行，守到人自己滚动为止。
- `reveal(元素)`：让会话流里的一处可见。加上 `{ start: true }` 就停在它的开头。
- `focus()`：焦点移到正在读的那一条，画面不动。

`toEntry` 和 `toPlace` 在没有载入时返回 `false`，这时先载入再调用。

换对话时给它一个新的 `key`，否则会沿用上一个对话的滚动位置。

## 长对话怎么读

示例目录的“长问答”里能把下面每一条都试一遍，宽窄也在那里切换。

**看得出答的是哪一问。** 提问滚出去以后，它的第一行停在顶上，旁边写着第几问。点文字回到提问，上下箭头在一段段问答之间走，往下几段再往上几段，还是原来那几处。同一问有几个智能体回答时，还会写明正在看的是谁。窄栏里打开查找时，它让出位置。

**回信晚到，也归得到那一问。** 派出去的事有了回音，人可能已经问了别的。条目照原来的次序画，不挪动；给回信写上 `given.answers`，也就是派它出去的那张卡片的编号，后面这一段就算到原来那一问：

- 这一段上面写一行“接着前面这一问”，点它过去；原来那一答停下的地方写着“后来的回答”，点它过来。
- 顶上写的是原来那一问，`ConversationOutline` 也把这一段列在那一问下面。上下箭头在这里也停。
- 几条回信一起到，各回各的，就把那几问都列出来。回的是人自己派出的事，列的是那件事。
- 对前面一问的回答，和对后面一问的回答，各收各的过程。

知道它是回信、却说不准回的是哪一件，就写 `given.answers: null`：哪一问都不写，也没有入口。同一件事交回来第二次，中间又问过别的，也按说不准算。`given.about` 写那件事的名字，画在回信这一行上；展开回信能去看那张卡片，展开卡片能去看回信。同一轮做到一半才来的回信，不改变这一轮答的是哪一问。

```tsx
{ id: "b1", kind: "message", message: { id: "b1", from: site, text: "北门 8:00 开。", given: { as: "交回结果", answers: "h1", about: "北门几点开" } } }
```

**长回答能按节走。** 回答里写了标题，顶上的提问后面就接着写读到了哪一节，点它回到这一节的开头。`ConversationOutline` 在正在读的那一问下面列出各节，按下就去；三个提问起显示，只问了一次但回答有三节以上时也显示。罩着全文的那一个大标题不算一节，还在写的回答写完再分。顶上、目录和跳转停下的位置认的是同一条线：停在顶上的提问下面一点；最后一屏里这条线跟着往下走，末尾的短问答也轮得到。

**分得清是谁的话。** 人说的话在右边的气泡里，回答直接是正文。任务说明、别的对话发来的话、接手时的交代，既不是人说的也不是回答，给消息写上 `given`：它占一个有边的框，上面写明是谁、从哪里来，太长时先显示开头。`given.asks` 为真时从这里开始新的一轮，它和提问一样停在顶上、进目录；不写就接着上一轮。

```tsx
{ id: "b", kind: "message", message: { id: "b", from: { id: "stock", name: "备货" }, text: "雨棚周五送到。", given: { as: "来自另一处对话", asks: true } } }
```

**过程收成一行。** 一轮结束后，同一个智能体在回答之前的思考、工具、已经答复的许可，和中间随口说的一句，合成一行小字，箭头跟在最后。它写明改了什么、读了什么、重试了几处、派出几件、收到几条回复，到最后也没做成的另外标红。点开就在原处，里面展开过的工具还是展开的。只有一段工作时，点开直接列出每一次，不再多一层。下面这些不收：

- 正在运行的一轮，以及没做完、停下来的一轮。
- 成段的回答，带附件、引用或多个版本的话。
- 提问、审阅、比较，还在等人答复的许可，和还没交回、没成的或人自己派出的交接。
- 派出的事还在外面时，人又问了别的：对后一问的回答一直留着，不算前一问的过程。

点开的回复或交接较长时，末尾也能收起，焦点回到它那一行。

看着它做完的那一轮不会当场收起，等人问了下一句再收。收不收要看条目：宿主可以在一轮结束时加一条 `turn`；没有 `turn` 时，下一句提问或下一段开始新一轮的 `given` 算作上一轮结束。

**字写进来，眼前不动。** 刚发的话停在顶端，回答从它下面往下写，写满一屏才开始跟随。往上滚、按住触屏、选中文字，都会马上停止跟随，回到底部再接着跟。展开或收起什么，按下的那一行留在指针下面。在底部展开一处就停止跟随，后来的内容不会把它带走；收起后还在底部，就接着跟。

**跳走能回来。** 引用、提问、目录、查找和 `toEntry` 都能跳到收起的过程里，会先把它展开。引用停在那几个字上；一条消息可以引几段，`message` 只在说得准出自哪一条时写，不写就只能看、不能点。`toExchange` 去一段问答的开头，不展开过程。从中间跳远了，下沿会出现回到刚才那里的按钮；接连跳了几处，也是回到第一次跳走的地方。有许可或提问在等，而人看不到它时，那里也有一个去看的按钮。

**切走再回来，还在那一行。** 用 `useReadingPlace` 接上，见 [SESSIONS.md](SESSIONS.md)。读到一半离开的，回到那一行，展开过的还是展开的；这期间的新内容在下面等着，下沿的按钮写明有几条。离开时在底部的，从没看过的那一条打开；新内容一屏放得下时，就接着跟随。

**正在读的一步不会被收走。** 展开着一步时又来了下一步，它们合成一组，但这一组是展开的，那一步也还展开着。

**连着说的话靠在一起。** 人连发几句时气泡相接。单独使用 `Message` 时用 `joined` 写明：`above` 接着上一条，`below` 下面还有，`both` 两边都有。

**每件事只说一遍。** 换了人才写名字，同一个智能体接着答就直接是正文，中间有人派出任务、有回复交回也一样；隔了一天会再写一次。一轮做完后，回答的操作和用时在同一行，一直看得见；实际运行的模型只在和上一轮不同时写出来，相同时移到用时上能看到。宿主在回答后面放了交付（`custom`）时，这一行排在交付下面。没做完或停下的一轮自己占一行，写明原因。改了几行只跟着文件说，过程那一行不重复。回复还没列出文件时，改过的文件在那段工作下面各占一行；这一轮里有了 `custom`，或者 `turn` 写了 `changes`，就由它们来说，正展开着的那份改动留到收起为止。

**工具能扫过，也能钻进去。** 一段工作先说改了什么，再说看了什么。正在做时，先写手上这一件，再写已经做完的；一件刚结束、下一件马上开始时，这一行不来回跳。一次动了几个文件，用 `files` 写明个数。没做成的收起来也看得见；后来把同一件事重做成了，就只算进“重试了几处”，点开仍能看到当时的原因。展开后每一行先写文件名，再用浅色写它在哪个文件夹，放不下时先省文件夹；右边写着读了几行、找到几处。连着看四个以上同类的东西，再合成一行。上下键在各行之间走。

其余消息的操作移上去、焦点到了或点了它才出现，最新的回答一直有。没有位置时，人说的话的操作浮在气泡下面。

这几处的文字在 `readingWords`，跟着外面的语言走。

## 找回说过的和做过的

```tsx
const flow = useRef<ConversationFlowHandle>(null), finding = useConversationFind(flow);

<div onKeyDown={finding.onKeyDown}>
  <ConversationFlow ref={flow} entries={entries}>
    {finding.open && <ConversationFind {...finding.bar} entries={entries} />}
  </ConversationFlow>
</div>
```

**什么都找得到。** 查找读的是条目里的数据，不看画没画出来。提问、回答、思考、工具收到的和给出的、附件、交付、许可、交接、审阅都在内，收着的也算。去一处时，装着它的过程、工具、卡片和长文字自己展开，自己滚动的输出也滚到那一行。走到下一处，刚才为它展开的收回去；关掉查找，最后那一处留着。

**不挡内容，不抢位置。** 查找栏在会话流上方占自己的一条，打开和收起时，正在读的那几行不动。只有输入文字或按上一处、下一处才会移动画面。新写进来的字和补载的内容只改总数，不动停着的那一处。

**一次带了很多附件。** 六份以内逐张摆出来。再多就摆五张，后面写还有几份、一共多大，按一下展开成最高七行的清单。查找照样读得到收着的名字，去到那一份时清单自己展开并停在那一行。图用 `Attachment.loadPreview` 给，看得见时才取，同一张图要一直给同一个函数。

**附件和自己画的内容。** 组件看不到它们里面写了什么，给了文字才找得到：`Attachment.text`、`custom` 条目的 `text`、`custom` 工具结果的 `text`。命中时停在装着它的那一块，标出来；给了 `onOpenPlace`，旁边就有打开的按钮。

**还没载入的。** 有两种接法，可以一起用：

| 属性 | 什么时候用 |
| --- | --- |
| `earlier` `onLoadEarlier` | 只能一段一段往前载。找到头时给出“载入更早的”，载入后接着往前找 |
| `beyond` `searching` `onReach` | 服务端已经搜出更早的命中。它们算进总数，也列在结果里；走到时调用 `onReach`，把那一段放进 `entries`，画面自己停过去。载入后才知道它落在哪一条时，用同一个 `id` 把新的 `entry` 交回来 |

`onWiden` 给出“在所有对话里找”。`defaultListed` 一打开就列出每一处。

**从别处来。** 一处用 `ConversationPlace` 表示：哪一条、哪一部分、哪几个字和前后文。它是普通数据，可以存、可以发给另一个窗口。`seekEntries` 找出的每一处都带着它，交给 `toPlace` 就到。只写 `entry` 和 `text` 也行，会停在这一条里第一次出现的地方。

`part` 的写法：

| 内容 | `part` |
| --- | --- |
| 消息、思考、自己画的 | `text` |
| 附件的名字 / 内容 | `attachment/编号`、`attachment/编号/text` |
| 工具 / 收到的 / 第几份结果 | `call/编号`、`call/编号/input`、`call/编号/output/0` |
| 审阅里的一条 | `finding/编号` |
| 几份回答中的一份 | `answer/编号` |

## 各部分

| 组件 | 说明 |
| --- | --- |
| `Conversation` | 标题栏、会话流、输入区和侧面板的排布。窄的时候侧面板盖在上面 |
| `ConversationHeader` | 标题、状态、返回和菜单，可以原地改名 |
| `ConversationFind` `useConversationFind` `ConversationOutline` | 在对话里查找，和它的开关、快捷键；提问的目录，正在读的回答分了节就列出各节 |
| `ConversationList` | 搜索、分组、改名、置顶、归档、删除、多选和撤销归档 |
| `Message` `MessageEditor` `Reasoning` `MessageProse` | 单独使用消息、编辑框、推理和正文 |
| `MessageCode` `MessageDiff` `MessageTerminal` | 代码、改动和终端输出 |
| `ToolCard` `ToolGroup` | 一次工具调用；几次合成一行。`bare` 只列出每一次，用在外面已经有一行说过的地方。`files` 在收起时列出改过的文件，`going` 表示后面还没有别的内容，展开和收起由 `onFold` 通知 |
| `PermissionCard` `QuestionCard` | 许可和提问，回答后收成一行 |
| `HandoffCard` `HandoffTrail` | 交接的状态；依次经过谁。选人交接用运行中心的 `SwitchForm` |
| `ActivityBar` `ActivityTimeline` `PlanList` `TurnSummary` | 正在做什么、过程、计划和一轮的结果。`TurnSummary` 的 `again` 表示和上一轮用的是同一个模型，不再写出来；`wanted` 是当时选的强度，只在实际用的和它不同时给，写在实际用的后面 |
| `TeamPanel` `ExchangeCard` `ReviewCard` `CompareAnswers` `PresenceLine` | 成员、往来、审阅、比较和标题栏里的成员概况 |

会话列表的分组：置顶在最前，然后是等你的、进行中的，其余按时间。归档默认收起。`groupBy="project"` 时按项目分。搜索由服务器完成时，写上 `searched`，并用 `query`、`onQueryChange` 接过搜索文字。

`onOpen` 的第二个参数里，`aside` 为真表示用鼠标中键点的，应当在旁边打开。

## 键盘

| 位置 | 按键 | 作用 |
| --- | --- | --- |
| 会话流 | ↑ ↓ Home End | 逐条移动，长回答先滚完再走 |
| | Alt+↑ Alt+↓ | 回到这一段问答的开头，再按到上一段 / 下一段 |
| | Enter / Esc | 进入这一条里的按钮 / 回到这一条 |
| 一段工作 | ↑ ↓ Home End | 在各行之间移动 |
| 对话外层接了 `onKeyDown` | Ctrl+F | 打开查找，选中的字直接拿来找 |
| 查找 | Enter / Shift+Enter | 往更早 / 往更新 |
| | ↓ | 列出每一处，并走进去 |
| | Esc | 从结果回到输入框，再按一次关闭 |
| 会话列表 | ↑ ↓ | 移动，在第一条按 ↑ 到搜索 |
| | / | 开始搜索 |
| | → | 到这一行的三个点 |
| | F2 / E / Delete | 改名 / 归档 / 删除 |
| | Ctrl+点击、Shift+点击、Ctrl+A | 多选 |
| | Shift+F10 | 右键菜单 |
| 编辑消息 | Enter / Shift+Enter / Esc | 保存 / 换行 / 取消 |
| 许可、提问 | 1 至 9 | 许可直接回答，提问选中一项 |
| 提问 | Ctrl+Enter | 提交 |
| 交接表单 | Ctrl+Enter / Esc | 交出去 / 取消 |
| 菜单 | ↑ ↓、输入开头几个字 | 移动 |

输入法正在选字时，Enter 和 Esc 不会触发这些操作。

许可卡片刚出现的一小段时间不接受回答，免得把正在按的那一下当成同意。

## 语言、尺寸和时间

```tsx
import type { ReactNode } from "react";
import { Conversation, Foundation } from "@daoris/ui";

export const Settings = ({ children }: { children: ReactNode }) =>
  <Foundation.WordsProvider locale="zh-CN" changes={[Foundation.changeWords(Conversation.conversationWords, { stop: "先停下" })]}>
    <Conversation.ConversationProvider size="sm">{children}</Conversation.ConversationProvider>
  </Foundation.WordsProvider>;
```

- 语言和说法由基础层的 `WordsProvider` 给：`locale` 以 `zh` 开头用中文，其余用英文，日期也跟着变；`changes` 只写要换的句子。
- `size`：`sm`、`md`、`lg`，也可以单独写在某个组件上。
- `now`：把计时停在一个时刻，截图和测试时用。
- `faces`：有自己样子的人怎么画。参与者带上 `face`，这个函数按给的大小画整张脸，标题、消息、列表和选人的名单都用它；没有 `face` 的仍是字母方块。

颜色、圆角和字体来自共用的 `--du-*` 变量，随 `data-theme` 切换深浅。正文最宽由 `--du-conversation-measure` 决定。

## 边界

- 正文里的 HTML 原样显示，不会执行。`javascript:` 之类的地址不会变成链接。
- 正文里的外部图片点一下才加载，因为智能体写的地址可能把对话内容带出去。
- 查找看不到 `omitted` 省掉的输出、`custom` 没给 `text` 的内容，也不看引用里的原文（在它原来那条里找得到）。一次最多记 2000 处，留下新的。
- `content` 自己画正文时，字要和 `message.text` 对得上，否则只能停在那一条。
- 正文的 Markdown 归 `documents`，代码、改动和终端归 `developer`，这里只把它们接上。不认识的语言按纯文字显示；很长的改动和终端输出在自己的框里滚动。
- 给太长的输出写上 `omitted`，界面会说明省略了多少。
- 条目很多时，浏览器会跳过看不见的部分，但条目仍在页面里。几千条以上请用 `earlier` 分段载入。
- 系统设置为减少动态效果时，移动和闪动会停掉。

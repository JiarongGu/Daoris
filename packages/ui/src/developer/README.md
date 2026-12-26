# 代码、变更与终端

读代码、审阅变更、看终端输出的一套组件。只依赖 React 19 和同库的 `foundation`；高亮、差异、补丁、终端控制序列都自己算，没有别的包。

```tsx
import { ChangeReview, CodeView, TerminalView, TerminalBuffer } from "./developer/index.ts";
```

引入 `index.ts` 就带上了样式。面板类组件（`CodeView`、`ChangeReview`、`TerminalView`、`TerminalSession`、`MergeConflict`、`ProblemList`、没给 `scroller` 的 `DiffFile`）会填满容器：给它们一个有高度的父元素。没给的话会随内容长，到一屏高为止再滚。

所有尺寸都是 `size="small" | "medium" | "large"`，对应行高 18、20、24 像素。

## 该用哪个

| 要做的事 | 用 |
| --- | --- |
| 读一份文件 | `CodeView` |
| 对话、文档里的一段代码 | `CodeBlock`，几种写法用 `CodeGroup`，一行之内用 `CodeText` |
| 审阅一次改动里的多份文件 | `ChangeReview` |
| 只看一份文件的改动 | `DiffFile`；连页眉都不要就用 `DiffView` |
| 一句话前后改了什么 | `InlineDiff` |
| 合并冲突 | `MergeConflict` |
| 一段或不断增长的输出 | `TerminalView` |
| 一条命令和它的结果 | `CommandCard` |
| 能敲命令的面板 | `TerminalSession`；只有一条在跑的，用 `TerminalView` 加 `CommandInput` |
| 检查出来的问题、报错的调用栈 | `ProblemList`、`StackTrace` |

## CodeView

```tsx
<CodeView value={text} path="src/reader/progress.ts" diagnostics={problems} actions={[{ id: "quote", label: "放进对话", shortcut: "q", onSelect: (lines, text) => quote(lines, text) }]} />
```

| 属性 | 说明 |
| --- | --- |
| `value` `path` `language` | 全文；语言不给就从路径认，路径认不出再看内容开头，都认不出按纯文本 |
| `line` | 打开时停在哪一行。还没载到就先接着要，载到了再停过去 |
| `loading` `error` `onRetry` | 载入中；没载入成时说原因、给重试 |
| `firstLine` | 只展示文件的一段时，第一行的行号 |
| `lineNumbers` `foldable` `toolbar` `stickyScope` | 都默认开。`stickyScope` 把外层函数、类钉在顶上 |
| `wrap` `defaultWrap` `onWrapChange` | 自动换行，可由外面控制 |
| `selected` `defaultSelected` `onSelectedChange` | 选中的几段 `[{ start, end }]`，从 1 起，两头都含，按先后排好；没选是空的。`formatRanges` 写成 `3-5,9` |
| `highlights` | 标出几段：`tone` 为 `accent`、`added`、`removed`、`changed` |
| `diagnostics` | 问题：`line`、`column`、`endColumn`（不含）、`severity`、`message`、`source`、`code` |
| `notes` | 插在某一行下面的内容，高度随意 |
| `blame` `onOpenBlame` | 每行是谁哪次写的；`agent` 标出由 AI 写的 |
| `actions` | 对所选几行做的事，在行菜单里，选了行也浮在下方，旁边总有复制。`onSelect(lines, text)` 收到选中的各段。`shortcut` 是单个字母时，停在行上按它就生效；组合键只显示，由应用监听 |
| `partial` | 没载全：`{ total, busy, ahead, onMore }`。不知道一共多少行就不写 `total`；`ahead` 是快看到末尾时自己接着要 |
| `notice` `end` | 代码上方的一句话；工具栏里自己的按钮 |
| `ref` | `focus` `reveal(line)` `select(lines)` `find(text)` `foldAll` `unfoldAll` |

选行：点行号或在行号上拖，Shift 接着选，Ctrl 或 ⌘ 另选一处、再点一下去掉。折叠起来的行只要在选区里，就一起复制和发送。

键盘：上下键走行，Shift 连选，Ctrl+A 全选；左右键折叠与展开；Enter 或 Shift+F10 开菜单；Ctrl+F 查找，F3 下一处；Ctrl+G 去某行；Alt+Z 换行。选了行再复制，没画出来的行也会带上。

## CodeBlock、CodeGroup、CodeText

`CodeBlock` 接受 `value`、`language` 或 `path`、`title`、`lineNumbers`、`firstLine`、`highlights`、`actions`、`onOpen`。超过 `collapseAfter`（默认 24）行先收起；展开后超过 600 行会换成 `CodeView`。`streaming` 表示还在写：末尾有光标，不收起。

`CodeGroup` 的 `items` 是带 `id`、`label` 的一组 `CodeBlock` 属性；`value` 与 `onChange` 可由外面记住选了哪种。

## 变更数据

一份文件的改动是 `FileChange`。两种来法：

```ts
const change = diffText(before, after, { path: "src/a.ts" });  // 有全文；before 为 null 是新文件，after 为 null 是删除
const changes = parsePatch(gitDiffOutput);                      // 只有补丁
```

`diffText` 带着全文，变更块之间没显示的行可以直接展开。`parsePatch` 没有，给了 `onRequestContext` 就有「载入」按钮；取到全文后换成 `diffText` 的结果即可。

有的来源只给 `@@` 段、没写文件名，用第二个参数补上路径：`parsePatch(text, "src/a.ts")`。

`*** Update File:` 这种写法也认。它的 `@@` 不带行号，读出来的块标着 `unnumbered`：不显示行号，也不给要靠行号的操作。

相关的函数：`countChanges` 数增删；`formatPatch`、`formatHunk` 写回补丁；`splitChange`、`splitHunk` 把大块拆小；`applyDecisions(file, decisions, otherwise)` 按取舍拼出结果；`diffWords` 比一行之内的词。

## ChangeReview

```tsx
<ChangeReview
  files={changes} title="写失败时重试" threads={threads} drafts
  onComment={(file, anchor, body, { draft }) => save(file.id, anchor, body, draft)}
  onReply={reply} onResolve={resolve} onApplySuggestion={apply} onSubmit={({ verdict, summary }) => submit(verdict, summary)}
/>
```

| 属性 | 说明 |
| --- | --- |
| `files` `title` `description` | 要看的文件；`files` 为空时说没有改动。不止一份才有清单；窄于 720 时清单盖在内容上，按了才打开，挑好就收起 |
| `loading` `error` `onRetry` | 整次改动的载入状态；单份文件的用 `fileProps(file)` 给 |
| `mode` `layout` `wrap` | `unified`、`split`，或 `auto`：宽到 880 才左右对照；窄于 560 时不论选了哪种都是一列。`stream` 连着看，`focus` 一次一份。都有 `default…` 与 `on…Change` |
| `plain` | 外面已经是一块面板时用：只有一份就不画文件自己的页眉，名字和操作都在顶栏 |
| `patch` | 补丁原文。`plain` 时顶栏的复制照原样给它，不给就从 `files` 写出来 |
| `actions` | 对所选几行做的事，见下面「选行」 |
| `partial` | 补丁没载全：`{ busy, onMore }`，快看到末尾时自己接着要 |
| `current` `viewed` | 正在看的文件与看过的文件，都可由外面控制 |
| `threads` | 评论串，`file` 对应 `FileChange.id` |
| `decisions` `onDecide` | 给了就能逐块采用、退回。`decisions` 先按文件 id、再按块 id 放；撤回时收到 `null` |
| `drafts` | 写评论时可以先攒着，提交审阅时一起发 |
| `onSubmit` | 给了就有「提交审阅」。结论是 `approve`、`request-changes`、`comment` |
| `onOpenFile` `onRequestContext` `end` | 打开文件（第二个参数是正看着的行，补丁没写行号时没有）、取全文、工具栏里自己的按钮 |

滚动条旁的标尺标出每处改动在哪，点一下就到；不到 30 行时不画。

键盘：N、P 或 F7、Shift+F7 走改动，走到头绕回另一头；Ctrl+A 选中这份文件的全部；`]` `[` 换文件；`.` `,` 走评论；C 评论；A、X 采用与退回；V 看过；U 换排法；W 或 Alt+Z 换行；`/` 筛文件；Ctrl+F 在全部改动里找；`?` 看全部按键。

### 选行

手势与 `CodeView` 相同。一列时可以跨着增删选；左右对照时只取按下的那一侧，用 Ctrl 再点另一侧就两侧都有。

- 复制给出原文，不带增减号；`actions` 收到的文字带增减号。
- 选的不止一处时，`actions` 的文字里每处前面有自己的 `@@`，看得出不相连。
- 选区跨过没显示的行：有全文就一起带上；没有全文就在浮条上写明少了多少行，发出的文字也从那里断开。补丁没写行号时不编数目。

### 评论

`ReviewThread` 有 `id`、`file`、`anchor`、`comments`、`resolved`、`resolvedBy`、`outdated`。`anchor` 是 `{ side: "old" | "new", line, startLine? }`，`line` 是最后一行，评论画在它下面。过时的和行号已不存在的评论列在文件末尾，不会消失。

`ReviewComment.state` 是 `sent`、`sending`、`failed`（配 `error`，可重发）、`draft`。正文支持段落、列表、粗体、行内代码、链接、围栏代码；标成 `suggestion` 的围栏会画成对照，并能直接采用。正文只当文字处理，不会执行其中的 HTML。

`onComment`、`onReply` 等可以返回 Promise：等它完成才收起输入框；抛错时原文留着，并写出错误里的话。没写完的字滚出视野、换文件都还在，整个组件卸下才丢；要跨组件保留，在外面包一层 `<DraftContext value={useDraftStore()}>`。

单独可用的零件：`ThreadCard`、`CodeCommentComposer`、`CommentBody`、`ReviewSubmit`、`ChangeTree`、`StatusMark`。增减几行用基础层的 `ChangeCount`。

## DiffFile 与 DiffView

`DiffFile` 是带页眉的一份文件，除了 `DiffView` 的属性，还有 `loading`、`error`、`collapsed`、`viewed`、`onModeChange`、`heavyAfter`（改动超过多少行先不画，默认 3000）、`menu`、`end`，以及 `bare`（不画页眉和边框）。二进制、只改名、只改权限都有各自的说法。

不给 `scroller` 时自己滚，`fit` 让 `DiffView` 随内容长到最多几行；几份连着放时，把外层滚动元素用状态存好传给它们（`<div ref={setScroller}>`），还没有时传 `null`。`ref` 有 `focus`、`reveal(anchor)`、`revealChange("first" | "last")`、`step(1 | -1)`、`place()`、`comment(anchor)`。

## MergeConflict

`value` 是带冲突标记的全文，两方和三方的都认。`choices`、`defaultChoices`、`onChoicesChange` 记每处怎么选：`ours`、`theirs`、`both`、`both-reversed`、`none`，或 `{ lines }` 自己写。全选完才能按「完成」，`onResolve(text)` 收到合好的全文；抛错会显示原因。键盘：1、2、3 选，0 撤回，N、P 换一处。

## TerminalView

```tsx
const [buffer] = useState(() => new TerminalBuffer({ limit: 50_000 }));
socket.onmessage = (event) => buffer.write(event.data);
<TerminalView buffer={buffer} command="pnpm serve" state="running" onStop={stop} />
```

内容二选一：`buffer` 还在增长；`text` 是整段文字，接着变长时只读多出来的部分。来源只留末尾一截时，用 `start` 说明前面放掉了多少个字符，接得上就接着读，接不上会在断的地方写明。

| 属性 | 说明 |
| --- | --- |
| `title` `command` | 标题；跑的是哪条命令，用等宽字写 |
| `state` `status` | `idle` `running` `done` `failed` `stopped`；`status` 换一种说法，例如带上退出码 |
| `toolbar` | 默认有。`"over"` 平时不占地方，指上去或用键盘走进来才浮出来 |
| `fit` | 高度随内容长到最多几行，再长就滚，也能展开；不给就填满容器 |
| `lineNumbers` `timestamps` `defaultWrap` | 行号；时间；折行，默认折 |
| `defaultFollow` | 是否一开始就跟着最新一行，默认跟。从头读起的文件给 `false` |
| `reading` | 读到哪里由外面留着，离开再回来还在原处，见下 |
| `earlier` | 前面还有没载入的：`{ count, busy, onLoad }` |
| `onOpenFile` `onOpenLink` | 给了 `onOpenFile`，输出里的文件位置就能点 |
| `onStop` `onClear` `onExport` | 给了才有对应的按钮；给了 `buffer`，不写 `onClear` 也能清空 |
| `footer` | 输出下面的一行，通常是 `CommandInput` |
| `ref` | `focus` `toEnd` `reveal(line)` `find(text)` |

往上滚就停下跟随，眼前的字不动，前面丢了旧的、补了更早的、换了宽度也一样；底部的按钮写着又来了多少行。拖着选字，双击选词，三击选行，Shift 接着选，拖出边会自己滚。选中的、查到的、复制的都按全部文字算，不管画没画出来；折下来的一行复制出去仍是一行。查找时可以只看匹配的行；菜单里能只看问题、只看错误流。E、Shift+E 走错误；End 回到底。`::group::` 与 `##[group]` 会变成能收起的组。

`TerminalBuffer` 的 `write(chunk, { stream })` 可以在任何字符处断开。`stream` 是 `out`、`error`、`input`、`system`，几路交错着写，颜色和没写完的行各管各的。超过 `limit` 行（默认二十万）或 `characters` 个字符（默认一千六百万）丢掉最早的，行号照旧接着数。只要文字时用 `stripAnsi`。

`useTerminalReading({ buffer, text, start })` 或 `new TerminalReading(buffer)` 是读这份输出的位置、选区、查找与筛选，不含界面。把它留在组件外面，换一页回来还是原样；没有人看时它不跟着算。

它是看输出的，不是整屏终端：认颜色、链接、回车改写、光标移动、删改与清屏，清屏以前的字仍能往上翻到；`vim`、`top` 这类占满全屏的程序画不对。哪一行算错误是按常见字眼猜的，只用来标记和跳转，成败请以退出码为准。

## CommandInput

敲命令的一行，也用来回答正在跑的程序（`answering`）。`value`、`onChange`、`onSubmit` 由外面管；`readOnly` 时不收字，但焦点还在。`onRecall` 翻历史，配 `useRecall(lines, value)`；`hint` 是浅色的补全；`onStop` 接 Ctrl+C，`onEnd` 接空着时的 Ctrl+D，`onClear` 接 Ctrl+L。放在 `children` 里的按钮，窄的时候换到下一行。

## CommandCard 与 TerminalSession

`CommandRun` 是一条命令：`id`、`command`、`purpose`（为了什么）、`cwd`、`state`、`startedAt`、`endedAt`、`exitCode`、`output`（文字或 `TerminalBuffer`）。`state` 是 `queued` `running` `done` `failed` `stopped` `timeout` `refused`。

`CommandCard` 正在跑的和没成的默认展开。`onStop`、`onRerun`、`onExpand`、`actions` 给了才出现。

`TerminalSession` 把一串 `runs` 排好，给了 `onRun` 才有输入行。上下键翻历史，右方向键或 Tab 接受补全，Shift+Enter 换行，Ctrl+C 打断，Ctrl+L 清空。`complete(text)` 返回整条补全；`disabledReason` 停用输入并说明原因。组件只交出命令文字，运行、权限与排队都由应用决定。

## ProblemList 与 StackTrace

`ProblemList` 接受 `problems`（`CodeDiagnostic` 加 `path`）、`onOpen`、`busy`、`renderActions`。严重的文件排前面，能按种类和文字筛。

`StackTrace` 认 JavaScript、C#、Java、Python 的调用栈，依赖里的帧先收起；认不出时原样显示。

## 语言

自带：JavaScript、JSX、TypeScript、TSX、JSON、CSS、HTML、Markdown、YAML、TOML、Diff、C#、Java、Kotlin、Swift、Go、Rust、C、C++、PHP、Python、Ruby、Shell、Dockerfile、PowerShell、SQL、Scala、Dart、Protocol Buffers、Zig、Perl、R、Elixir、Nim、Lua、Haskell、Ada、XML、INI、Makefile，以及 `log`（`.log` 文件与标成 `output` 的代码块：标出时间、出错、警告、通过、路径与链接）。Vue、Svelte、SCSS 等借用相近的语法。用 `registerLanguage(id, grammar)` 添别的，在首次显示之前调用。高亮按行分词，不做语法分析；单行超过 6000 个字符按纯文本显示。

## 颜色与文字

颜色全部取自 `foundation` 的变量，跟着 `data-theme` 变。想单独调，可以在外层改 `--du-code-*`、`--du-added`、`--du-removed`、`--du-found`、`--du-found-now`，或本目录的 `--du-developer-pick`、`--du-developer-ansi-0` 到 `-15`（终端 16 色，设在 `.du-developer-terminal` 上）。

界面文字默认中文，跟着基础层的 `WordsProvider` 切换英文，词表是 `developerWords`。改个别说法：

```tsx
<Foundation.WordsProvider locale="zh" changes={[Foundation.changeWords(Developer.developerWords, { submitReview: "交卷" })]}>…</Foundation.WordsProvider>
```

## 边界

- 换行符只算内容的分隔：只差末尾换行的两份全文，`diffText` 看不出区别；补丁里的「末尾没有换行」会照样标出。
- 不计空白时，块里的上下文显示新的那一侧。用这样的差异拼结果或写补丁，空白可能对不上，请另算一份。
- 相同的选择、评论与取舍都由外面保存。组件不发请求，也不写文件。

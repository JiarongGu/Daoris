# 文档与批注

读长文、批注、校阅、对比版本，也看固定页面。正文是结构而不是 HTML，所以标注、查找和校阅说的都是同一个位置，换字号、翻页或换新版本之后仍然找得到。

结构和 Markdown 的读法来自 `@daoris/documents`，本组只管画出来和在上面做的事。同一段文字在对话、文件和插件面板里读法一样。富文本输入在“表单与输入”里；这里负责把写好的东西读好。

```tsx
import { Documents } from "@daoris/ui";
import "@daoris/ui/style.css";

const { DocumentReader, filed, Markdown, parseMarkdown, spoken } = Documents;
```

## 先选一个用法

- 对话里的一段回答：`<Markdown text={text} streaming={running} pictures="ask" {...spoken} />`
- 别人写的 Markdown 文件：`<Markdown text={text} {...filed} />`
- 页面里的一篇文章：`<Article content={content} />`
- 完整的阅读器，带目录、批注、查找和设置：`<DocumentReader title content />`
- 扫描件、幻灯片、排好版的稿子：`<PageViewer total size renderPage />`
- 两个版本对着看：`<DocumentCompare before after />`

## 阅读器

```tsx
const content = useMemo(() => parseMarkdown(text), [text]);

<DocumentReader
  title="搬迁说明"
  content={content}
  sources={sources}
  me={me}
  annotations={annotations}
  onAnnotate={async (draft) => { await save(draft); }}
  comments={{ onReply, onEdit, onDelete, onResolve, onRetry }}
/>
```

外层要给它一个高度。宽度由它自己量，与窗口无关：

- 宽：目录、正文、旁注三栏。没有批注时一千像素起，有批注时一千二百四十起。
- 中：目录收成一列短线，停上去展开。九百四十以上旁注仍在正文右边。
- 窄：按一下标注，批注贴着那段文字弹出；全部批注从侧面盖上来。

主要属性：

- `content`：不给就显示占位；给了空的，说明还没有内容。
- `state`：代替正文，例如 `<DocumentState kind="denied" />`。
- `header` 篇首，`notice` 正文上方的一行，`start` 与 `actions` 是工具条两端。
- `me`：正在读的人。只有自己的话能改能删。
- `onAnnotate(draft)`：`draft.text` 有字是批注，没有就是划线。给了它才能划线、写批注。
- `onSuggest(draft)`、`revisions`、`review`：校阅。见下文。
- `onQuote`、`selectionActions`：选中文字后的其他动作。
- `currentMark` 与 `onCurrentMarkChange`：正在看的一条，没有是 `null`。
- `preferences` 与 `onPreferencesChange`：字号、字体、行宽、行距、段首空格、两端对齐、滚动或翻页。存下来，下次原样给回。
- `article`：交给正文的其余设置，例如 `numbered`、`parts`、`onOpenLink`、`onTask`、`onImage`、`onHeadingLink`。
- `shortcuts`：默认焦点在阅读器里才有效；整个窗口只有它时写 `"page"`。

凡是返回 Promise 的动作都会等。失败时字留在输入框里，并说一声没有发出去。

## 正文

`parseMarkdown(text, options)` 得到 `DocumentContent`，`Article` 把它画出来。`Markdown` 把两步合在一起，文字变长时只重画变了的块。

选项：

- `streaming`：文字还在生长。末尾没写完的加粗、代码、表格先按写完的样子显示。
- `breaks`：单个换行也另起一行。
- `basic`：只认没打算写成文章的人也会用的写法。`$`、`==`、`[@资料]`、标签都照原样当文字。

常用的两种已经配好，直接展开：`spoken` 是说出来的话，换行就是换行；`filed` 是 Markdown 文件，换行可能只是为了折行。都不给，就是为本库写的完整文章。

序号 `1.` `1)` `1、`、待办、表格、提示块、代码和脚注在三种读法里都一样。脚注是正文里的注号加文末的注文，不是链接，点它不会离开本文。`basic` 下没人写注文的 `[^x]` 仍是文字，它多半是正则或下标。

认得的写法：

```text
## 标题 {#自定编号}          - [x] 待办            > 引用
~~~ts:文件名.ts              | 表 | 格 |           > —— 出处
> [!TIP]- 收起的提示         ![图](a.png "图注")   ==高亮==
正文[^注]  [^注]: 脚注       正文[@资料; @资料]    $a+b$  $$公式$$
<details><summary>折叠</summary> … </details>
```

提示块有 `NOTE`、`TIP`、`IMPORTANT`、`WARNING`、`CAUTION`。HTML 只认 `u` `mark` `sup` `sub` `kbd` `br` 这类无害的标签，其余当文字；`javascript:` 之类的链接只剩下字。

换掉某种内容的画法用 `parts`，放在组件外面定义：

```tsx
const parts: ArticleParts = {
  codeText: (text, language) => highlight(text, language), // 文字须一字不差
  math: (text, display) => <Formula text={text} display={display} />,
  custom: (block) => <Chart data={block.data} />,
};
```

还有 `code`、`figure`、`table`、`grid`、`link`、`image`、`mention`。库里不带公式排版和代码着色，不给就显示原文。`grid` 是单元格能合并、里面能放整段内容的表，多半来自 Word。自己画表时，用 `Leaf` 放一格的字，用 `Blocks` 放格子里的整段内容，查找、标注和链接才照常。

别人或智能体写的正文给 `pictures="ask"`：外面的图按一下才取，因为取一次就可能把话带给地址的主人。自己画图时同样的事用 `OutsidePicture`。

标题降了级（`headingShift`）会跟着变小，适合夹在话里。单独打开的一篇用 `titles="own"`，按文档自己的级别显示大小。

其他：`Prose` 只要排版、标签自己写；`InlineMarkdown` 是一小段话，也收 `parts`；`DocumentCode`、`Figure`、`Citation`、`SourceCard`、`SourceList` 可以单独用。`statsOf` 数字数和阅读时间，`setTask` 勾选待办，`toMarkdown` 写回 Markdown，`previewText` 取开头一截。

## 位置与批注

一条批注钉在 `TextAnchor` 上：段落编号、偏移，再加原话和前后各一小段。原文改动后按这个次序找：原位、原话、前后文。都对不上就不猜，`placeMarks` 的结果里没有它，界面写明“原文已改动”。

```ts
const anchor = anchorOf(content, "门前的人流少了近四成");
const annotation: Annotation = { id, anchor, author, at: Date.now(), tone: "yellow", comments: [] };
```

- `comments` 是空的，就只是划线。
- `resolved` 有值，正文里不再标出，列表里仍可找到。
- 评论的 `state` 是 `"sending"` 或 `"failed"`；没有就是已送达。
- `id` 里不要有空格。

自己搭界面时用这些：

- `SelectionToolbar`：选中文字后的工具条。要自己画，就用 `useTextSelection(root)`。
- `CommentThread` 一串讨论，`CommentPanel` 全部批注，`MarginNotes` 跟着正文走的旁注，`CommentComposer` 输入框。
- `revealAnchor(root, anchor)`、`revealMark(root, id)`：带读者过去，折叠的会展开，翻页的会翻过去。
- 自己的折叠块里装着正文时，用 `useOpenOnSeek(ref, open)`，有人要看里面时会叫它展开。

## 校阅与对比

`Revision` 是“把这一段换成这几个字”。锚点的原话为空是插入，`insert` 为空是删除。原文始终不动，接受与否写在 `state` 里：

```tsx
<DocumentReader content={content} revisions={revisions}
  review={{ onAccept, onReject, onAcceptAll, onRejectAll }} onSuggest={addSuggestion} />

const { content: final, missed } = applyRevisions(content, revisions);
```

`missed` 是没能改上的：原文没了，或与另一条重叠。

`DocumentCompare` 收结构，也收 Markdown 文字。先对齐段落，再逐词比，改过的地方仍是排好版的文章。不到七百二十像素宽时自动合并成一栏。只比一句话用 `TextDiff`，只要结果用 `compareDocuments`。

## 目录与查找

```tsx
const root = useRef<HTMLElement>(null);
const outline = outlineOf(content);
const [section, hold] = useActiveHeading(root, flattenOutline(outline).map((item) => item.id));
const find = useFind(root);
```

- `DocumentOutline` 是目录，`OutlineRail` 是窄处的一列短线。
- `ReadingProgress` 进度线，`BackToTop` 回到开头。
- `FindBar` 查找栏，`FindResults` 按小节列出每一处。默认不分大小写与全角半角，跨行、跨样式也找得到。着色不改动页面结构。

## 翻页与缩放

`PagedArticle` 把流动的文章排成一页一页，宽处摊开两页，外层要有高度。改变大小或字号后仍停在刚才那一段。

```tsx
<PageViewer total={24} size={{ width: 595, height: 842 }}
  renderPage={({ page, width, height, scale }) => <canvas />} />
```

`PageViewer` 只画眼前的几页，一页画坏了不影响别的页。`size` 可以是函数，横竖混排也行。`zoom` 收倍数、`"width"` 或 `"page"`。页码都从 1 起。

## 键盘

`Mod` 是 Windows 的 Ctrl、苹果的 ⌘。

阅读器：

- `Mod F` 查找；`Enter`、`Shift Enter` 或 `F3`、`Shift F3` 下一处、上一处
- `Mod +`、`Mod -`、`Mod 0` 字号
- `Alt ↓`、`Alt ↑` 下一条、上一条建议或批注
- `Esc` 依次收起查找、批注、侧栏

选中文字之后：

- `Mod Alt M` 批注，`Mod Alt H` 划线，`Mod Alt E` 建议修改，`Mod Alt Q` 引用
- `Alt F10` 走进工具条

其他：

- 标注用 `Tab` 走到，`Enter` 打开；输入框里 `Mod Enter` 发出，`Esc` 收起
- 翻页的文章：`←` `→`、空格、`PageUp` `PageDown`、`Home` `End`
- 固定页面：同上，另有 `Mod +/-/0`、`Mod` 加滚轮、双指缩放、按住中键拖动
- 目录：`↑` `↓` 走动，`←` `→` 收起展开，`Enter` 跳过去

## 状态

- `DocumentSkeleton`：正在打开。很快就好时不闪。
- `DocumentState`：`empty` `failed` `missing` `denied` `unsupported`，`title` 和 `description` 换掉默认的话，`detail` 放失败原文，`onRetry` 给重试。
- `DocumentNotice`：正文上方的一行，例如有新版本。不替读者换内容。

## 换文案

默认中文。语言和改几句话都由基础层的 `WordsProvider` 给，词表是 `documentWords`；“复制”“关闭”等共用的话在 `commonWords`。

```tsx
<Foundation.WordsProvider locale="zh" changes={[Foundation.changeWords(Documents.documentWords, { comment: "旁批", comments: "旁批" })]}>…</Foundation.WordsProvider>
```

## 要知道的几件事

- 查找着色用 CSS Custom Highlight。不支持的浏览器里查找照常走动，只是不着色。
- 图片失败时留着位置和说明，可以重新载入。
- `parts`、`selectionActions` 这类对象放在组件外面或记住它，正文才不会跟着重画。
- 图片与链接里的地址来自文档。`Article` 拦下会执行脚本的链接，其余由 `onOpenLink` 决定怎么打开。

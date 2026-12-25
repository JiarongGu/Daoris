# 产物与应用工作台

助手做出来的东西，从生成、预览、修改到分享，都在这一组里：对话里的卡片、旁边的工作台、版本与比较、选中内容请求修改、批注、微调、分享与导出、产物库与模板、幻灯片，还有带开发工具的浏览器和网站操作确认。

组件只管画面和操作。内容、版本、权限由应用给，要做的事通过回调交回应用，不认识任何模型、账号或宿主。

```tsx
import { ArtifactWorkbench, PreviewFrame, SourcePane } from "@daoris/ui/artifacts";
import "@daoris/ui/style.css";
```

## 该用哪个

| 要做的事 | 用 |
| --- | --- |
| 对话里露出一个产物 | `ArtifactCard` |
| 旁边打开它，看、改、换版本 | `ArtifactWorkbench`，同时开几个时上面加 `ArtifactTabs` |
| 生成中、失败、停下、被拦下 | `ArtifactStage`；跑起来以后的报错用 `RuntimeProblems` |
| 隔离地跑一页 HTML | `PreviewFrame` |
| 看源代码、直接改 | `SourcePane` |
| 换版本、恢复、命名、比较 | 工作台自带；单独用 `VersionStepper` `VersionNotice` `VersionHistory` `CompareView` |
| 说一句话请求修改 | `RevisionComposer`，进度用 `RevisionList` |
| 选中一段文字请求修改 | `useTextSelection` 加 `SelectionAsk` |
| 在图上框一块 | `RegionPicker` |
| 批注 | `AnnotationLayer` 钉在内容上，`AnnotationList` 列在侧边 |
| 不重新生成，拖一拖就变 | `TweakPanel` |
| 分享、导出、另存 | `ShareDialog` `ExportDialog` `SaveAsDialog`，只要几个格式时用 `QuickExport` |
| 打开别人分享的应用 | `PublishedFrame`，先问权限用 `CapabilityGate` |
| 应用的权限、数据、刷新、外链 | `CapabilityList` `StoragePanel` `LiveStatus` `LeaveDialog` |
| 找以前的产物、从模板开始 | `ArtifactLibrary` `StartPanel` `TemplateGallery` `TemplateDialog` |
| 幻灯片 | `SlideDeck`，放映 `SlideShow` |
| 浏览器和本机预览 | `BrowserWorkbench`，见“浏览器” |
| 助手操作网站 | `SitePlanRequest` `SiteActionRequest` `ControlBanner` `BrowserActivity` `SiteRuleList` |

## 共同约定

**有回调才有按钮。** 不给 `onRestore` 就没有“恢复”，不给 `onShare` 就没有“分享”。不用另设开关。

**回调可以返回 Promise。** 等待时按钮显示进行中，不会重复触发；抛错时把 `Error.message` 显示在原处，用户写的内容还在。所以错误信息要写成给人看的话。标成返回 `void` 的回调不等待。

**状态在应用手里。** 组件不改传进来的数据。恢复、改名、删除之后，由应用给新的 `artifact` 或 `items`。`view`、`side`、`value` 这类当前选择，多数可以不给，由组件自己记。

**删除和覆盖由应用兜底。** 组件不替应用弹“确定吗”。撤得回的，做完给一个撤销；撤不回的，在回调里先问。`StoragePanel` 清空是例外，它自己要按两次。

**时间**收毫秒数、`Date` 或 ISO 字符串。**区域**（`Area`）四个数都是 0 到 1 的比例，与缩放无关；**矩形**（`Rect`）是视口像素。

**高度。** 工作台、预览、幻灯片、浏览器会填满父元素，父元素要有高度，并且是 flex 或 grid。

## 一个完整的例子

```tsx
function Page({ artifact }: { artifact: Artifact }) {
  const [versionId, setVersionId] = useState<string | null>(null);
  const [problems, setProblems] = useState<RuntimeProblem[]>([]);
  const [targets, setTargets] = useState<ContentTarget[]>([]);
  const [picking, setPicking] = useState(false);

  const views: WorkbenchView[] = [
    {
      id: "look", label: "预览", icon: "eye",
      render: ({ version, reloads }) => (
        <ArtifactStage kind={artifact.kind} status={artifact.status}>
          <PreviewFrame title={artifact.title} html={textOf(version)} reloads={reloads} picking={picking}
            onEvent={(event) => {
              if (event.type === "ready") setProblems([]);
              if (event.type === "error") setProblems((old) => [...old, { id: `${old.length}`, message: event.message, source: event.source }]);
              if (event.type === "pick") { setTargets((old) => [...old, event.target]); setPicking(false); }
              if (event.type === "escape") setPicking(false);
            }} />
        </ArtifactStage>
      ),
    },
    { id: "source", label: "源代码", icon: "code", render: ({ version }) => <SourcePane files={[{ path: "index.html", text: textOf(version) }]} /> },
  ];

  return (
    <ArtifactWorkbench artifact={artifact} views={views} versionId={versionId} onVersionChange={setVersionId}
      copyText={({ version }) => textOf(version)}
      overlay={<RuntimeProblems problems={problems} onRepair={(list, note) => revise({ text: `${note}\n${list.map((item) => item.message).join("\n")}`, targets: [] })} />}
      footer={<RevisionComposer targets={targets} picking={picking} onPickingChange={setPicking}
        onSubmit={async (request) => { await revise(request); setTargets([]); }}
        onRemoveTarget={(id) => setTargets((old) => old.filter((item) => item.id !== id))} />} />
  );
}
```

`textOf` 取某一版的内容，`revise` 把请求交给助手，都由应用写。

## 接上别的目录

这里不解析 Markdown、不高亮代码、不算差异、不播放音视频。下面几个插槽把画面交出去，不给时有简单的样子兜底。

```tsx
// 源代码：高亮、折叠、查找来自 developer。不给 render 时是带行号的纯文本。
<SourcePane files={files} render={(file, { wrap, selected, onSelectLines }) => (
  <Developer.CodeView value={file.text} path={file.path} variant="bare" toolbar={false} wrap={wrap}
    selection={selected ?? null} onSelectionChange={(range) => onSelectLines(range ?? undefined)} />
)} />

// 比较：逐行改动来自 developer；给了 renderVersion 才有并排和叠看。
<CompareView versions={versions} from={from} to={to} onChange={change}
  renderChanges={(before, after) => <Developer.DiffView file={Developer.diffText(textOf(before), textOf(after), { path: "index.html" })} />}
  renderVersion={(version) => <PreviewFrame title={`版本 ${version.number}`} html={textOf(version)} />} />

// 文稿：正文来自 documents，选中文字以后的动作来自这里。
const [selection, clear] = useTextSelection(box);
<div ref={box}>
  <Documents.Markdown text={text} />
  {selection && <SelectionAsk target={{ id: "selection", kind: "text", label: "选中的文字", text: selection.text }}
    rect={selection.rect} onAsk={revise} onClose={clear} />}
</div>

// 图片、音频、视频：作为一种看法放进工作台。
{ id: "look", label: "预览", icon: "eye", render: () => <Media.AssetPreview asset={asset} /> }
```

| 插槽 | 可以放 |
| --- | --- |
| `WorkbenchView.render` | 任何内容。`context` 有这一版 `version`、第几版 `number`、是否最新 `latest`、重新载入次数 `reloads`、工作台宽窄 `width` |
| `WorkbenchSide.render` | 批注、微调、数据。版本历史自动排在最前 |
| `ArtifactWorkbench` 的 `tools` `overlay` `cover` `footer` | 头部工具；浮在内容上；盖住内容，例如比较；贴在底部 |
| `SourcePane.render` | `Developer.CodeView` |
| `CompareView.renderChanges` | `Developer.DiffView`，文稿用 `Documents.DocumentCompare` |
| `CompareView.renderVersion` | 那一版的预览 |
| `ArtifactStage.live` | 边写边出的内容。不给就画骨架 |
| `SlideDeck.renderSlide` | 一页的内容，见“幻灯片” |
| `ViewportFrame` 的 `children` | `PreviewFrame`、宿主自己的浏览器画面，或一张截图 |
| `NetworkPanel.renderDetail` | 一次请求的头和内容 |
| `SaveAsDialog.renderPlaces` | 应用自己的文件夹选择器 |
| 各处 `thumbnail` | 缩略图，不给就画种类图标 |

## 工作台

`ArtifactWorkbench` 按自己的宽度排版，不看窗口：不到 620 像素时，看法和版本换到第二行，复制收进“更多”；620 到 760 之间，刷新、全屏和侧边的开关收进“更多”；再宽就都摆出来。

| 属性 | 说明 |
| --- | --- |
| `artifact` `views` | 必给。`versions` 从旧到新，最后一个是最新的 |
| `view` `defaultView` `onViewChange` | 当前看法。切走再切回，原来的滚动和状态都在 |
| `versionId` `onVersionChange` | `null` 是跟着最新的走，出了新版自动跟上。看旧版本时会提示，并能回到最新、恢复或比较 |
| `artifacts` `onSelectArtifact` | 从标题处切换同一段对话里的其他产物 |
| `onRestore` `onCompare` `onNameVersion` | 恢复通常是新建一版，旧的仍在历史里，用 `restoredFrom` 写明来自哪一版 |
| `sides` `side` `onSideChange` | 侧边。`footer` 固定在底部 |
| `copyText` `copyMenu` | 复制按钮和旁边的下拉。`copyText` 可以是函数，可以异步 |
| `onRefresh` `onShare` `shared` `onRename` `menu` `onClose` | 头部的动作。刷新总会让 `reloads` 加一 |
| `expanded` `onExpandedChange` | 铺满窗口 |

`ArtifactCard` 的 `status` 与产物相同；`outdated` 表示这张卡片说的是旧版本；`active` 表示旁边正开着它。

`ArtifactStage` 的 `status`：

| 状态 | 画面 | 相关回调 |
| --- | --- | --- |
| `generating` | 骨架或 `live`，带进度 | `onStop` |
| `ready` | `children`；`loading` 时压暗一点，不清空 | |
| `failed` | 原因、可展开的完整报错 | `onRetry` 重新生成，`onRepair` 交给助手修，`onFallback` 回到上一个能用的版本 |
| `stopped` | 已经写出的部分 | `onResume` `onRetry` |
| `blocked` | 被什么拦下 | `blockedActions` |

## 请求修改与批注

选中的东西统一是 `ContentTarget`：一段文字、一个元素、一块区域、一页或几行。`label` 给人看，`locator` 给助手定位。`RevisionRequest` 是一句话加几处目标；目标为空，就是对整个产物说的。

- 选文字：自己画的内容用 `useTextSelection`；预览页里的由 `PreviewFrame` 报 `select` 事件。写要求时，选区不会因为焦点移进输入框而丢掉。
- 点元素：`PreviewFrame` 的 `picking` 打开后，移动描边，点下去报 `pick`，页面自己不响应。
- 框一块：`RegionPicker` 盖在内容上，`onPick` 给出 `Area`。
- 几行代码：`SourcePane` 的 `onSelectionChange` 与 `selectionActions`。

`RevisionComposer` 在 `working` 时仍能写，发出去的由应用排队。看旧版本时给 `disabledReason`，写明为什么不能改。

批注的位置：把 `{ 批注 id: 选择器 }` 给 `PreviewFrame` 的 `marks`，它在滚动、改大小、内容变化时报 `areas`；再把 `areas` 交给 `AnnotationLayer`。元素没了，那一项是 `undefined`，图钉不画，这时可以把批注标成 `lost`。不是网页的内容，直接用 `target.area`。

微调：`TweakPanel` 每动一下就报 `onChange`。值写成 CSS 变量交给 `PreviewFrame` 的 `vars`，预览马上变，不重新载入。`onSave` 时再真正写进源代码、存成新版本。`Control` 的写法也用在模板要填的内容和导出选项上：`text` `range` `number` `color` `choice` `switch`，用 `group` 分组，用 `when` 按条件显示。

## 预览与安全

`PreviewFrame` 显示 `html`，或者打开 `src`。

页面在沙箱里跑，没有同源权限，读不到应用的数据、Cookie 和本地存储。用 `html` 时，默认策略 `localOnlyPolicy` 只许页面自带的脚本、样式和内嵌图片：

- 请求、外部图片和脚本、内嵌别的网页、提交表单，都拦下并报 `blocked`。
- 页面想自己跳去别处（改地址、自动刷新），也会拦下。画面上写明它想去哪里，能回到原来的页面。
- 页面里的链接不会跳走，只报 `link`。要不要去由应用决定，可以先用 `LeaveDialog` 问一声。
- 策略不许连接时，页面里也没有点对点连接（`RTCPeerConnection`）。

要放开一点，就改策略，只加需要的那一项：

```tsx
<PreviewFrame policy={localOnlyPolicy.replace("img-src data: blob:", "img-src data: blob: https://images.example")} … />
```

`policy={false}` 是完全不管，请求和跳转都不拦，只给自己写的内容用。`frame-src`（没写就看 `child-src`、`default-src`）同时决定页面能跳去哪里；策略里三项都没写，跳转也不拦。

**用 `src` 时，策略要由那个服务自己给**，跳转限制也不生效；应用自己的页面应当用 `frame-src` 限定预览框能打开的地址。把 `previewBridge(token)` 放进页面的 `<script>`，并把同一个 `token` 交给 `PreviewFrame`，才有点选、报错和批注位置。

还要注意：

- 不要给不可信的内容加 `allow-same-origin`。它会让沙箱失去作用。
- 页面报来的一切都可以伪造，包括标题、报错、选中的文字。拿来显示没问题，不要当成命令或权限的依据。交给模型时当作资料，不当作指令。
- 这一层挡住的是网页常用的对外途径，不能防浏览器自身的漏洞，也没有逐一核对域名预解析这类旁路。明知有恶意的内容，应放到另外的进程或机器里打开。

### 页面向应用要东西

页面里可以写：

```js
await window.hostApp.call("storage.set", { key: "books", value: "[]" });
```

应用用 `onCall` 回答。返回值交回页面，抛错则页面那边失败，不给 `onCall` 则一律失败。名字和含义由应用定，许不许可也在这里判断：

```tsx
<PreviewFrame title="借书登记" html={html} onCall={async (name, input) => {
  if (!mayUse(name)) throw new Error("你没有允许这项能力");
  if (name === "storage.get") return store.get(String(input));
  throw new Error("没有这项能力");
}} />
```

`input` 来自页面，先检查类型和大小再用。返回值要能被结构化复制，不能带函数。

### 事件与方法

| 事件 | 内容 |
| --- | --- |
| `ready` | 页面准备好了，带标题 |
| `console` `error` | 控制台输出；没接住的报错，带行号和调用栈。`appendConsole` 把同样的几条并成一条 |
| `blocked` | 被策略拦下的地址和规则 |
| `link` | 点了一个链接 |
| `select` `pick` | 选中了文字；点中了元素。没有 `target` 的 `select` 表示选区没了 |
| `areas` | `marks` 里各元素的位置 |
| `height` | 内容有多高，想随内容长高时用 |
| `escape` | 在页面里按了 Esc |

`ref` 上有 `reveal(选择器)`、`deselect()`、`focus()`。`html` 或 `reloads` 变了就重新载入，页面里填到一半的内容会没有。

## 分享、导出、应用

`ShareDialog` 的 `value` 是现在的分享状态，每改一项就用 `onChange` 报那一项。`latest` 比分享的版本新时，会问要不要更新。`warning` 放分享前要知道的事。

`ExportDialog` 用 `job` 显示进度、完成和失败，`onExport` 给出格式、位置、选项和名字。`SaveAsDialog` 的 `onCheck(file, place)` 返回说明就表示有同名的，会让用户选两个都留或换掉，结果在 `conflict` 里。

**`ExportRequest.name` 和 `SaveAsRequest.name` 都已经带扩展名，不要再加。** 传进去的 `name` 则不带。

`CapabilityGate` 在应用第一次打开时问；`required` 的能力不给就进不去。之后在 `CapabilityList` 里改。真正拦住的是 `onCall`，这两个只是界面。`StoragePanel` 的 `quota` 只用来显示，上限由应用执行。

## 库与模板

`ArtifactLibrary` 自己搜索、筛选、排序、多选。给了 `query` 就改由应用搜索，组件不再筛。`onDelete` 一次可能收到几个。

`TemplateDialog` 的 `renderPreview(template, values)` 跟着正在填的内容变，`onUse` 带着填好的值。`StartPanel` 从一句话开始，`tools` 里可以放附件和模型选择。

## 幻灯片

`renderSlide` 按 `width × height`（默认 1280 × 720）的固定大小画，缩放由组件负责，所以字号和边距直接按这个大小写。`context.mode` 为 `thumbnail` 时，画简单些，不要放能点的东西。

```tsx
<SlideDeck title="介绍" slides={slides} presenter onReorder={save}
  renderSlide={(slide, { mode }) => <div style={{ padding: 72, fontSize: 32 }}>{pages[slide.id]}</div>} />
```

`overlay(slide)` 盖在当前页上，可以放批注或 `RegionPicker`。一页没做成时给它 `status: "failed"` 和 `problem`，别的页不受影响。`presenter` 让放映多一个讲者视图：下一页、备注、用时。

## 浏览器

`BrowserWorkbench` 是外框：`tabs` 放 `BrowserTabs`，`address` 放 `AddressBar`，`banner` 放 `ControlBanner` 或 `DeviceBar`，`panels` 是底部的开发面板，`side` 是右侧。

中间放 `ViewportFrame`，管设备大小、缩放和拖边。里面可以是 `PreviewFrame`，也可以是宿主自己的浏览器画面。`PreviewFrame` 打不开禁止内嵌的网站，真正上网的浏览器要由宿主提供画面。

开发面板有 `ConsolePanel`、`NetworkPanel`、`ServerList`、`ShotStrip`。点选之后的详情用 `ElementInspector`。`commonDevices` 是几个常用尺寸。

助手操作网站：

1. `SitePlanRequest` 先说清会去哪些网站、做哪几步、不做什么。`onApprove` 给出用户同意的网站。
2. 做的过程用 `BrowserActivity` 记下来，`ControlBanner` 说明谁在操作，随时能接手或停下。`AgentPointer` 画助手的指针。
3. 要提交、上传、付款、删除时，用 `SiteActionRequest` 逐件问。`fields` 原样列出要发出去的内容，`secret` 的遮住。

`risk: "high"` 默认只允许一次，先勾选确认。可用 `allowances` 指定可选的授权范围。传空数组时隐藏允许按钮。焦点不会自动落在“允许”上。过了 `expiresAt` 就不能再允许。**界面上过期不等于应用里过期，执行前要自己再核对一次。** `SiteRuleList` 里 `locked` 的由管理员定，改不了。

## 键盘

| 在哪里 | 按键 |
| --- | --- |
| 工作台 | `Alt+1` 到 `Alt+9` 换看法；`Alt+,` `Alt+.` 看前后一版；`Esc` 退出铺满或收起侧边 |
| 产物标签、浏览器标签 | 左右键、`Home` `End` 切换；`Delete` 关掉 |
| 版本历史 | 上下键走，回车查看 |
| 源代码 | 上下键走行，回车选中这一行，`Shift` 连选，`Esc` 取消；编辑时 `Ctrl+S` 保存，`Tab` 缩进，先按 `Esc` 再按 `Tab` 离开编辑框 |
| 比较的叠看 | 左右键移动分界线，`Home` `End` 到两头 |
| 写要求、写批注 | 回车发送，`Shift+回车` 换行 |
| 框选 | 回车放一个框，方向键挪，`Shift+方向键` 改大小，再按回车选定，`Esc` 取消 |
| 产物库 | 方向键走，空格勾选，`Ctrl+A` 全选，`Delete` 删除，`Esc` 清掉勾选 |
| 幻灯片 | 左右键、`PageUp` `PageDown` 翻页；缩略图里 `Alt+上下键` 挪位置 |
| 放映 | 空格、回车、右、下往后，`Backspace`、左、上往前；输入页码再按回车；`B` 黑屏，`N` 讲者视图，`Esc` 退出 |
| 网站操作确认 | `Ctrl+回车` 允许 |
| 视口的边 | 方向键每次 10 像素，加 `Shift` 每次 50 |

苹果电脑上 `Ctrl` 换成 `⌘`，`Alt` 是 `⌥`。输入法正在选字时，回车和 `Esc` 归输入法。

## 文字、种类、外观

默认中文，不用包任何东西。换语言、改几句话、登记自己的种类：

```tsx
<ArtifactsProvider words={englishArtifacts} kinds={{ recipe: { label: "Recipe", icon: "book" } }}>…</ArtifactsProvider>
```

`words` 可以只写要改的几句，其余沿用外层。`ArtifactKind` 可以是任意字符串，没登记的用通用图标。换语言会让 `html` 预览重新载入，因为元素的叫法写在页面里。

颜色、圆角、字体都取 `--du-*` 变量，根节点的 `data-theme` 取 `light` 或 `dark`。预览页的底色固定是白的，深色由页面自己决定。系统设了减少动态效果时，循环的动画和平滑滚动会停掉。

## 示例

`Demo.tsx` 有六块：工作台、产物库与模板、幻灯片、浏览器、应用与权限、各种情形。全部是本地内容，不联网，也不连接模型：“助手”的修改是几条写好的本地规则，网站和付款也是假的。底部一行显示最近一次回调。“情形”可以切到生成中、失败、停下、被拦下。示例用本地段落展示正文，版本变动的计数和逐行对比都使用开发组件中的 `diffText` 和 `DiffView`。

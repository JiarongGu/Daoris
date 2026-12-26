# canvas：画布与思维导图

可缩放的画布，带节点、连线、分区、框选、对齐吸附、缩略地图、撤回重做；另有一个自动布局的思维导图。
图解、关系、规划、协作都用同一套，不预设用途。没有第三方依赖，样式只用 `--du-*` 变量，日夜自动跟随。

## 最小用法

```tsx
const history = useCanvasHistory({
  nodes: [
    { id: "a", type: "card", x: 0, y: 0, width: 220, data: { title: "定地点" } },
    { id: "b", type: "card", x: 320, y: 0, width: 220, data: { title: "带吃的" } },
  ],
  edges: [{ id: "ab", source: "a", target: "b", label: "然后" }],
});

<div style={{ height: 520 }}>
  <Canvas label="周末安排" document={history.value} onChange={history.change} history={history}>
    <CanvasPanel position="bottom"><CanvasToolbar /></CanvasPanel>
    <CanvasPanel position="bottom-left"><ZoomControls /></CanvasPanel>
    <CanvasPanel position="bottom-right"><MiniMap /></CanvasPanel>
    <CanvasSelectionBar />
  </Canvas>
</div>
```

画布填满父元素，父元素要有高度。浮层都是可选的子组件，用几个放几个。

## 数据

- `CanvasDocument` 是 `{ nodes, edges }`，不可变。节点和连线的 `id` 共用一个空间，不能重复。
- 坐标都是世界坐标，分区里的节点也一样；`parent` 只表示跟着谁一起动。
- `width`、`height` 不写就由内容撑开，画布自己量。
- 连线不写 `sourcePort`、`targetPort` 时，按两端位置自动选最顺的一边。节点默认四边各一个连接点，`ports` 可换成自己的。
- `locked` 的节点能选中、能解锁，不能移动、改大小和删除。`deletable: false` 只禁止删除。

`onChange(next, change)` 每个完整动作只来一次：拖动途中不来，松手才来；Esc 取消就不来。
`change.label` 是给人看的说法，`change.kind` 是机器用的分类。不给 `onChange` 就是只读。

拖动途中的样子由最新的 `document` 现算，所以别人同时改的内容不会被这次拖动盖掉。
历史则是整份快照：`undo` 会回到之前的整份文档。多人协作要按人撤回，请自己实现 `HistoryControls` 交给 `history`。

## Canvas 的属性

|属性|默认|说明|
|---|---|---|
|`document` `onChange` `history`||内容、改动、撤回重做|
|`kinds`|`standardKinds`|节点类型表|
|`tools`|`standardTools`|工具；只读时只剩选择和拖动画布|
|`tool` `defaultTool` `onToolChange`|`"select"`|受控或自管|
|`selected` `defaultSelected` `onSelectedChange`|空|节点与连线的 id，受控或自管|
|`viewport` `defaultViewport` `onViewportChange`|自动放进视野|`{ x, y, zoom }`，受控或自管|
|`readOnly`|`false`|可以看、选、复制，不能改|
|`label`|画布|读屏念的名字|
|`grid` `gridSize` `snapToGrid`|`"dots"` `20` `false`|网格与吸附|
|`guides`|`true`|对齐与等距参考线，移动时按住 Ctrl/⌘ 暂时关掉|
|`minZoom` `maxZoom`|`0.1` `4`||
|`wheel`|`"pan"`|滚轮平移或缩放；Ctrl/⌘ 加滚轮和捏合总是缩放|
|`cullAbove`|`160`|节点超过这么多，只画视野附近的|
|`loading` `error` `onRetry` `empty`||载入、没载入成的原因、空白|
|`edgeDefaults`||新连线的样子；其中 `shape` 也是没写线形的连线的默认|
|`canConnect(source, target, document)`||能不能连。同两个连接点不会重复连|
|`onConnectBlank(from, point)`||连线拉到空白处；返回新节点就建好并连上，算一步|
|`onOpenNode` `onOpenEdge` `onBlankDoubleClick`||双击或 Enter。能编辑的节点先进入编辑|
|`onMenu(request)`||右键、长按、菜单键。给了才拦下系统菜单，菜单由你画|
|`onDropData` `onPasteData` `onCopyData`||拖入、粘贴、复制自己的内容|
|`onPointerWorld(point)`||指针的世界坐标，协作时发给别人|
|`onKey(event, selection, actions)`||先于画布处理按键，返回真表示已处理|
|`onEditEnd` `onMeasure`||编辑结束；量到了由内容撑开的尺寸|
|`dropRule`||节点不自由摆放，只能落到别的节点上。思维导图用的就是它|

画布自己的话在 `canvasWords`，用基础层的 `WordsProvider` 换。

`ref` 和 `useCanvas().actions` 是同一组动作：`fit` `zoomTo` `zoomBy` `centerOn` `reveal` `focusNode` `select` `commit` `remove` `duplicate`
`align` `distribute` `arrange` `order` `lock` `connect` `startEditing` `startLinking` `undo` `redo` `announce` 等。
从外面改内容用 `commit(update, change)`，它与手上的改动走同一条路，进同一份历史。

## 浮层

|组件|做什么|
|---|---|
|`CanvasPanel`|停在八个位置之一的一格，里面的点按和滚动不影响画布|
|`CanvasToolbar`|工具、撤回重做；单击换工具，双击连续使用。`orientation` `size` `showHistory` `children`|
|`ZoomControls`|缩放、回到 100%、看全部或看选中的|
|`MiniMap`|点一下去那里，拖动视野框平移，滚轮缩放，方向键移动|
|`CanvasSelectionBar`|跟着所选内容：颜色、对齐、等距、前后、再制、锁定、删除；连线给线形、箭头、虚线、对调、说明。`tones` `children`|
|`CanvasFinder`|按名字找节点，Ctrl/⌘ + F 打开。`wordsOf` 加上别的可搜的字|
|`CanvasHelp`|快捷键一览，`?` 打开|
|`CanvasPresence`|一起在场的指针、名字、各自选中的东西|
|`CanvasFloat`|跟着世界里一块地方走的浮层，自己的菜单和提示可以用它|

自己的浮层直接放进 `Canvas`，用 `useCanvas()` 读状态；最外层加上 `data-canvas-ui`，画布就不会抢它的指针。

## 自己的节点

```tsx
function Person({ node, selected, editing, readOnly, update, finishEditing }: CanvasNodeProps<{ name: string }>) {
  return <InlineText label="名字" value={node.data.name} editing={editing} onCommit={(name) => update({ name })} onFinish={finishEditing} />;
}

const kinds = { ...standardKinds, person: { component: Person, label: "人物", editable: true, resize: "none" } } satisfies CanvasNodeKinds;
```

- 自带的类型：`card` `note` `text` `shape` `frame` `image` `ink`。认不出的类型画成一张说明，内容不丢。
- `container` 是分区，`resize` 是 `both` / `width` / `none`，`tones` 让选择条能改 `data.tone`，`isEmpty` 让写完是空的节点不留下。
- 节点里的按钮、链接、输入框照常使用，不会引起拖动；别的地方要同样对待就加 `data-canvas-nodrag`，要自己滚动就加 `data-canvas-scroll`。
- 工具是 `{ id, label, icon, shortcut, behavior, group, create }`，`create` 收到点或拖出的范围，返回新节点。`placeNew` 帮忙算位置。

## 键盘

- 画布占一个 Tab 位，节点再占一个。Alt + 方向键在节点间走，加 Shift 连着选。
- 方向键微移，Shift 十倍；没有选中时移动视野。Enter、F2 编辑或打开。
- `C` 从所选节点连线，方向键或 Tab 选目标，Enter 连上，Esc 取消。`E` 轮流选它的连线。
- 选中新建类工具后按 Enter，在视野正中放一个。
- Esc 依次取消：正在拖的、当前工具、选中。都没有时让给外层。
- 输入法选字时不响应任何快捷键。完整列表见 `canvasShortcuts`。

## 思维导图

```tsx
const history = useHistory<MindTopic>({ id: "root", text: "搬家", children: [] });

<MindMap label="搬家" root={history.value} onChange={history.change} history={history} direction="both">
  <MindMapBar />
</MindMap>
```

- `MindTopic` 是一棵树：`id` `text` `note` `tone` `collapsed` `side` `children`。
- `direction`：`both` 两侧、`right`、`left`、`down`。位置全由布局算，拖动是搬到别的主题里面或前后。
- Tab 加下级，Enter 加同级，空格改字，句点收起，Alt + ↑↓ 换次序，Ctrl/⌘ + D 再制。Esc 取消选中后，Tab 照常离开。
- 复制得到缩进大纲；粘贴缩进文字、Markdown 列表或标题会变成主题。`topicToOutline`、`outlineToTopics` 可单独用。
- 只读时仍能收起展开，那只是看的人自己的视图，不会触发 `onChange`。
- 视野、选中、状态、浮层等属性与 `Canvas` 相同。`CanvasSelectionBar` 是给自由画布的，这里用 `MindMapBar`。

## 不依赖界面的函数

- 文档：`addNodes` `updateNodes` `updateNodeData` `updateEdges` `removeElements` `copyElements` `insertElements` `alignNodes` `distributeNodes` `orderNodes` `placeNodes`。没有变化时返回原对象。
- 布局：`layoutLayers` 按连线方向分层，有环也能排；`layoutMind` 排思维导图。
- 历史：`useHistory<T>` 管任何不可变的值，`historyReducer` 是它的纯函数。
- 几何与吸附：`fitRect` `zoomAround` `edgeGeometry` `snapMove` `snapResize`。

## 还没有的

- 导出成图片或 SVG。节点是真实的 DOM，导出需要另外一条画法。
- 连线绕开节点。折线只看两端，不避让中间的东西。
- 节点旋转，以及比整份快照更细的协作合并。
- 连线不随视野裁剪；上千条连线时先收拢或分画布。

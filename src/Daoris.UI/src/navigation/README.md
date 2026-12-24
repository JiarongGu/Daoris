# 导航、布局、浮层与命令

窗口怎么分、东西在哪里、上面能打开什么、能做哪些事。只依赖 React 19 和同库的 `foundation`，不依赖应用。

```tsx
import { useState } from "react";
import { Navigation } from "@daoris/ui";
import "@daoris/ui/style.css";

const { CommandProvider, CommandPalette, Workspace, TitleBar, Sidebar, SidebarItem, Dock, createDock, openTab } = Navigation;

function App() {
  const [dock, setDock] = useState(() => createDock(["plan"]));
  return <CommandProvider>
    <Workspace titleBar={<TitleBar title="改版方案" />}
      sidebar={<Sidebar label="文件"><SidebarItem label="备注" icon="file" onSelect={() => setDock(openTab(dock, "notes"))} /></Sidebar>}>
      <Dock label="打开的文件" state={dock} onStateChange={setDock} tab={id => ({ label: id })} render={id => <Page id={id} />} />
    </Workspace>
    <CommandPalette />
  </CommandProvider>;
}
```

每个组件的完整属性见「公开接口」。这里写选哪个、怎么配合，以及属性表里看不出来的约定。

## 共同约定

|约定|说明|
|---|---|
|受控与不受控|`value` / `open` / `selected` 给了就由调用者保管，不给就用 `default…`。两种都会通知 `on…Change`。|
|尺寸|`size`：`sm`、`md`、`lg`。不写就用外层 `NavigationProvider` 的，再没有就是 `md`。触摸屏上行高至少 40px。|
|图标|`icon` 收图标名（`"folder"`）或自己的元素。`null`、`false` 不画，可以直接写 `条件 && "pin"`。|
|快捷键|写成 `"Mod+K"`，`Mod` 在 Mac 是 ⌘，其他系统是 Ctrl。空格隔开表示先后两段：`"Mod+M S"`。|
|输入法|组字时的回车、方向键和 Esc 归输入法，组件不处理。|
|查找|筛选、按字母跳转、命令面板都认拼音首字母：`zlg` 找到「整理稿」。|
|没有加载、空、失败|`Tree` 与 `List` 用同一组属性：`loading`、`empty`、`problem` 加 `onRetry`。|

```tsx
<NavigationProvider size="sm" labels={{ close: "关掉" }} container={layerRoot}>…</NavigationProvider>
```

`labels` 只需写要换的几句；整套英文是 `labels={enLabels}`。`container` 决定浮层放在哪个元素里，默认是 `document.body`。

## 窗口

|组件|用途|
|---|---|
|`Workspace`|整个窗口：标题栏、横幅、侧栏、主区、详情栏、状态栏。|
|`TitleBar`|自绘标题栏。空白处可拖动窗口，双击触发 `onMaximize`。`platform="mac"` 只给系统按钮留位置。|
|`HistoryButtons`|前进与后退。右键列出去过的地方。提示里写着系统习惯的快捷键，监听由应用负责。|
|`Toolbar`|一排操作，整条只占一次 Tab。放不下的从末尾收进「更多」，`keep` 的不收。|
|`StatusBar` `StatusItem`|底部状态。有 `onClick` 的是按钮，没有的只是文字。|

`Workspace` 自己变窄时会换布局，看的是它自身的宽度，不是屏幕：

- 窄于 `sidebarFrom`（720）时侧栏离开这一行，打开时盖在主区上面；详情栏对应 `inspectorFrom`（1000）。
- `rail={52}` 让侧栏收起后留一列图标，`Sidebar` 会自己换成图标样子。`rail={0}` 整个收起。
- 里面的组件用 `useWorkspace()` 取得 `{ sidebar, inspector, leave }`。在列表里选中一项后调用 `leave()`，盖在上面的侧栏就会让开。它在 `Workspace` 之外返回 `null`。

`TitleBar` 不直接控制窗口。桌面壳要接上 `onMinimize`、`onMaximize`、`onClose`，并把 `maximized` 传回来。

## 分栏与停靠

`Split` 用于固定的几栏，`Dock` 用于使用者自己拖出来的标签和分组。

```tsx
<Split onLayoutChange={save} defaultLayout={saved}>
  <SplitPanel id="list" label="目录" defaultSize={240} min={180} collapsible>…</SplitPanel>
  <SplitPanel id="page" grow>…</SplitPanel>
</Split>
```

- `SplitPanel` 必须是 `Split` 的直接子元素，`id` 要稳定，保存的布局按它对应。
- `onLayoutChange` 在松手或折叠后通知一次，拖动途中不通知。`reset()` 之后收到的 `sizes` 是空的，意思是全部用默认值。
- 想用代码收起、展开、恢复，取 `ref`：`toggle(id)`、`collapse(id)`、`expand(id)`、`reset()`、`layout()`。
- 只需要一条能拖的边，用 `ResizeEdge`。

`Dock` 的状态是普通数据，可以直接存成 JSON。改动都用函数，返回新的状态，没有变化时返回原来那份：

|函数|做什么|
|---|---|
|`createDock(tabs, active)`|新建。|
|`openTab(state, id, { group, front })`|打开；已经开着就切过去。`front: false` 在后台打开。|
|`closeTabs(state, ids)`|关闭。空的分组会自动合并。|
|`moveTab(state, id, target)`|`{ group, at }` 移到某个位置；`{ group, edge }` 在那一侧分出新的一组。|
|`splitWith(state, group, edge, id)`|把还没打开的标签放进新的一组。|
|`arrangeTabs(state, group, ids)`|按给出的次序重排一组。|
|`zoomGroup(state, group)`|一组铺满，`null` 恢复。|
|`activeTab` `groupOfTab` `dockGroups`|查询。|
|`reviveDock(json, exists)`|读回保存的状态，去掉已经不存在的标签。数据坏了返回 `null`。|

- `render(id, shown)` 的内容第一次显示时创建，之后一直保留到标签关闭。在分组之间拖动不会重建，草稿、滚动和播放都不断。
- `beforeClose(ids)` 返回 `false` 或会得出 `false` 的 Promise，标签就不关。它只在使用者关标签时询问；自己调用 `closeTabs` 不会触发。

## 去往各处

|组件|用途|
|---|---|
|`Sidebar` `SidebarSection` `SidebarItem` `SidebarAction`|侧栏。项目可以嵌套、带状态、带菜单、原地改名。|
|`Tabs` `TabList` `TabPanel`|标签与内容。`TabPanel keep` 切走后保留内容。|
|`TabStrip`|只有标签。`variant`：`line` 分页面，`soft` 作筛选，`segment` 二到五选一，`document` 打开的文件。|
|`Breadcrumbs`|当前位置。放不下时收起中间，最后一项始终看得见。|
|`Pagination`|分页，`page` 从 1 开始。超过十页时自动出现跳转框。|
|`Steps`|分步。默认只能回到走过的，`free` 才能随意跳。|
|`Outline`|页面目录，跟着滚动走。`variant="ticks"` 是右侧短线，适合长对话。|

- `SidebarItem` 的 `state` 有四种：`busy`、`attention`、`failed`、`unread`。请同时给 `stateLabel`，读屏念的是它。
- 改名由调用者保管：`onRenameStart` 时把 `renaming` 设为真，`onRenameEnd` 时设回。`checkName` 返回一句话就不提交，并显示这句话。
- `Outline` 的 `items[].id` 是正文里元素的 `id`，`scroll` 指向滚动的那个容器。

## 树与列表

```tsx
<Tree label="项目文件" nodes={nodes} selectionMode="multiple"
  loadChildren={(node, signal) => api.list(node.id, { signal })}
  onMove={(ids, target) => setNodes(moveNodes(nodes, ids, target))}
  onRename={(node, label) => setNodes(changeNode(nodes, node.id, old => ({ ...old, label })))} />
```

- 树不改你的数据，只说要改什么。`moveNodes`、`changeNode`、`removeNodes`、`findNode`、`pathTo`、`filterTree` 是配套的函数。
- `branch: true` 而没有 `children` 的节点，在展开时调用 `loadChildren`。失败的留在原处，可以重试；重新读取或树离开页面时，旧的 `signal` 会中止。
- `ticked` 只记末端节点，上级是全选、半选还是未选由它算出来。它与 `selected` 互不影响。
- 菜单里 `id: "rename"` 又没写 `onSelect` 的那一项，点了就直接在原处改名。
- `fixed` 的节点不能改名和移动，`disabled` 的不能选。`canMove` 可以再收紧能放的地方。
- 行多时只画看得见的，数量不用自己限制。
- 列表项的左侧用 `leading`，可以放任何元素；整行自绘用 `render`，并给一个大致的 `rowHeight`。
- `hasMore` 为真时，快滚到末尾会调用一次 `onLoadMore`；失败时给 `moreProblem`，不会自动重复请求。
- `List` 的 `onReorder` 在筛选或分组时不生效，那时看到的不是完整次序。
- 用 `ref` 调用 `reveal(id)` 会展开上级、滚到看得见并设为当前行。

## 浮层

|组件|什么时候用|
|---|---|
|`Menu` `ContextMenu` `MenuAt` `Menubar`|一串操作。右键用 `ContextMenu`；位置由自己决定用 `MenuAt`。|
|`Popover`|贴着按钮的一小块内容，可以有输入框。|
|`HoverCard`|停留时的补充。触摸时看不到，不要放必须看到的东西。|
|`Dialog`|要先处理完才能继续。|
|`ConfirmDialog` `useConfirm`|只问一句是否。|
|`Drawer`|从边上滑出，`modal={false}` 时旁边仍可操作。|

一句话的提示用 `foundation` 的 `Hint`，或按钮自带的 `hint`。

菜单可以写成元素，也可以给数据，两种能混用：

```tsx
<Menu trigger={<Button>更多</Button>}>
  <MenuItem icon="edit" shortcut="F2" onSelect={rename}>重命名</MenuItem>
  <MenuSub label="移到"><MenuEntries entries={projects} /></MenuSub>
</Menu>
<Menu trigger={<Button>更多</Button>} entries={[{ id: "rename", label: "重命名", onSelect: rename }, canDelete && remove]} />
```

- `trigger` 是你自己的元素，要能接收 `ref` 和事件。不需要另写 `onClick`。
- `entries` 里可以直接写 `条件 && 项`，多余的分隔线会自动去掉。
- 菜单项的 `shortcut` 只是显示。要让按键生效，用命令。

```tsx
const [ask, question] = useConfirm();
const remove = async () => {
  if (await ask({ title: "删除这段对话？", confirmLabel: "删除", tone: "danger", onConfirm: () => api.remove(id) })) refresh();
};
return <>{question}…</>;
```

- 记得把 `question` 画出来，否则什么也不会出现。
- `onConfirm` 返回 Promise 时，对话框保持进行中；失败会显示原因并允许重试，成功才关闭。
- `tone="danger"` 时焦点先落在取消上。`word` 要求输入一个词才能确认。

关闭的规则，`Dialog` 与 `Drawer` 相同：

- Esc 每次只关最上面一层。点外面、关闭按钮、代码关闭都会经过 `beforeClose(reason)`，可以在那里询问。
- `busy` 时不能关。`dismissable={false}` 只留你自己放的按钮。
- 关闭后焦点回到打开它的地方；那里已经不在时，用 `returnFocus` 指定。
- `Drawer container={元素}` 只盖住那个元素，它要有自己的定位（`position: relative`）。

库里的层都接在同一个栈上。自己写的全局按键，先用 `floating()` 判断有没有打开的层。

## 命令

一件事只登记一次，面板、菜单、工具栏和键盘都从那里取名称、快捷键与可用状态。

```tsx
useCommands([
  { id: "file.save", title: "保存", group: "文件", icon: "archive", shortcut: "Mod+S", disabled: clean && "没有修改", run: save },
  { id: "view.model", title: "切换模型", children: (query, signal) => api.models(query, { signal }) },
]);
```

- 放在 `CommandProvider` 里。组件离开页面，它登记的命令也跟着消失。
- `run` 返回 Promise 时，各处都显示进行中，也不会重复执行。失败交给 `CommandProvider` 的 `onError`。
- `disabled` 写成一句话，面板和菜单会显示原因。
- `keywords` 写别的叫法，同样认拼音首字母。
- `children` 让命令在面板里打开下一页；空输入时按退格返回。
- `CommandScope` 圈出一块区域。焦点在里面时，那里的命令先于窗口的同名快捷键。
- 有模态对话框时，后面的命令不响应，除非写了 `overDialogs`。单个字符的快捷键在输入框里不响应，除非写了 `typing`。

|导出|用途|
|---|---|
|`CommandPalette`|命令面板，自带 `Mod+K`。`shortcut=""` 可以去掉。|
|`MenuCommand` `useCommandEntries(ids)`|把命令放进菜单。`"-"` 是分隔线。|
|`useCommand(id)`|放进自己的按钮：`{ command, busy, disabled, shortcut, run }`。|
|`ShortcutList` `ShortcutDialog`|查看与重设快捷键，重复时先提示。|
|`ShortcutRecorder`|只要录一次按键时用它。|
|`CommandRegistry`|需要在 React 之外登记或执行时，自己建一个传给 `CommandProvider`。|

`CommandPalette` 的 `sources` 可以查命令以外的东西。`prefix: "@"` 让使用者只查这一类，`search` 会收到 `signal`，输入变化时旧的请求被中止。`fallback` 在什么都没找到时给一个去处。

使用者改过的快捷键由 `onBindingsChange` 交给你保存，下次用 `defaultBindings` 传回；最近用过的命令对应 `onRecentChange` 与 `defaultRecent`。

## 键盘

|位置|按键|
|---|---|
|窗口|`F6` 在各区之间走，加 `Shift` 反向|
|分界线|方向键微调，加 `Shift` 更快；`Home` `End` 到两端；`Enter` 折叠；双击恢复|
|标签|方向键切换，`Delete` 关闭，`Ctrl+Shift+PageUp/PageDown` 换位置，中键关闭|
|停靠|`Ctrl+Alt+方向键` 去旁边一组，`Ctrl+Tab` 下一个标签|
|树|`←` `→` 收起与展开，`*` 展开同级，`F2` 改名，`Alt+方向键` 移动，`Space` 勾选或选中|
|列表|`Space` 选中，`Shift+方向键` 连选，`Ctrl+A` 全选，`Alt+↑↓` 换位置，`Esc` 取消多选|
|树与列表|直接打字跳到，`Shift+F10` 打开菜单，`Enter` 打开|
|菜单|方向键，首字母，`Home` `End`；菜单栏用 `Alt+字母`（Mac 除外）|
|命令面板|`↑` `↓`，`Enter` 执行，`Ctrl+Enter` 执行命令的 `aside`，`Tab` 进入下一页，`Esc` 先清空再关闭|

浏览器自己占用 `Ctrl+Tab` 等按键，网页里收不到；桌面壳里可以。

## 外观

颜色、圆角、动效都取自 `foundation/tokens.css`。换主色、换主题不需要改这里。

|变量|用途|
|---|---|
|`--du-nav-row`|行高，跟着 `size`、疏密和字号走|
|`--du-nav-titlebar`|标题栏高度，默认 40px|
|`--du-nav-ground`|粘在顶上的部分用的底色。放在 `--du-surface` 以外的底上时写它|

浮层会带上触发处的 `data-theme`，浅色页面里的深色区域打开的菜单也是深色。系统设为减少动态效果时，位移会去掉。

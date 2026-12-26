# 文件与传输

文件管理要用的整套交互：文件格与明细、目录树、路径、选择器、素材排序、拖放、传输队列、同名冲突、版本和操作历史。

组件只画应用给的数据，只送出事件。它们不读写磁盘、不上传、不读文件内容。拖进来或选中的 `File` 会原样转交，组件自己只看名字、类型和大小。

```tsx
import { Files } from "@daoris/ui";
import "@daoris/ui/style.css";

const { FileView } = Files;

<FileView
  label="冬日市集"
  entries={entries}
  onOpen={([first]) => open(first)}
  onRename={(entry, name) => rename(entry.id, name)}
  onMove={({ ids, targetId, copy }) => (copy ? duplicate(ids, targetId) : move(ids, targetId))}
  onDelete={(targets) => recycle(targets)}
/>
```

没传的事件，对应的操作就不出现：没有 `onRename` 就不能按 F2，没有 `onMove` 就拖不动。

## 选哪一个

|要做什么|用|
|---|---|
|显示一个文件夹|`FileView`，`layout` 是 `grid`、`list` 或 `details`|
|筛选、排序、分组、换布局|`FileToolbar`|
|对选中的几项做事|`FileSelectionBar`|
|看在哪、去别处|`PathBar`、`FolderTree`|
|看一项或几项的信息，改标签和备注|`FileDetails`|
|空间用在哪|`StorageMeter`|
|排好一组素材的先后|`AssetBoard`|
|收外面来的文件|`DropZone`；只要检查规则时用 `sortIntake`|
|打开、多选、选文件夹、另存|`FilePicker`|
|传输进度|`TransferQueue`；标题栏里用 `TransferSummary`|
|处理同名|`NameConflicts`|
|一个文件的旧版本|`VersionHistory`|
|文件夹里发生过的事|`OperationHistory`；刚做完时用 `UndoNotice`|
|把以上拼成一页|`FileShell`|
|单独画图形、名字|`FileGlyph`、`FileThumb`、`FileName`、`FileLabel`、`NameField`|

## 数据

`FileEntry` 只有 `id` 和 `name` 必填，其余知道什么写什么。

|字段|作用|
|---|---|
|`kind`|不写就按扩展名推断。文件夹必须写 `folder`|
|`size` `count`|文件的字节数，文件夹里有几项|
|`thumbnail` `cover`|缩略图地址，或自己画的预览。图坏了会退回类型图形|
|`status` `progress` `statusText`|`syncing` `synced` `cloud` `modified` `failed` `missing`，以及补充说明|
|`locked` `lockedReason`|锁住后不能改名、移动、删除，操作时会显示原因|
|`tags` `favorite` `note` `owner`|标签、收藏、备注、谁放的|
|`searchText`|筛选时额外匹配的文字。键入定位本来就认拼音首字母，不用为它写|

时间可以是毫秒数、ISO 字符串或 `Date`。相对时间每分钟自己更新；截图时传 `now` 固定住。

## 受控与不受控

`selectedIds`、`renamingId`、`columnWidths`、`expandedIds`、`collapsed`、`filter`、`decisions`、`comparing` 都是传了就听外面的，不传就自己记，并各有对应的变化事件。大多数还有 `default…`，用来给初值。

## FileView

|事件|什么时候|
|---|---|
|`onOpen(entries, { alternate })`|双击、回车、中键。按着 Ctrl 或用中键时 `alternate` 为真|
|`onPreview(entry)`|空格。不传时空格用来勾选|
|`onSelectionChange(ids)`|选择变了，按画面先后排列|
|`onRename(entry, name)`|名字已经查过：不空、没有非法字符、不重名。用 `validateName` 换成自己的规则|
|`onDelete(entries, { permanent })`|Delete。按着 Shift 时 `permanent` 为真|
|`onClipboard({ action, ids })`|复制、剪切、粘贴。剪切后把 `ids` 传回 `cutIds`，会画淡|
|`onMove({ ids, targetId, copy })`|拖进文件夹。`targetId` 为 `null` 是放进当前这层|
|`onReorder({ ids, beforeId, order })`|拖动排序。只在没有 `sort` 或 `sort.key` 为 `manual`，并且不分组时|
|`onReceive({ files, folders }, targetId)`|从系统拖进来或粘贴。`folders` 只有名字|
|`onHoverOpen(folder)`|拖着文件在文件夹上停了约一秒|
|`onLoadMore()`|`hasMore` 为真并且快滚到底|

- `canDrop(drag, targetId)` 返回一句话就是不能放的原因，途中直接显示。组件只知道自己画出来的层级，“不能放进自己的下级”要在这里判断。
- `menu(targets)` 给右键菜单，空数组表示点在空白处。选中后送 `onAction(id, targets)`；`rename` 由组件自己打开改名框。
- 给了 `sort` 就由组件排，文件夹总在前面，“图2”在“图10”前面。已经在别处排好时加 `presorted`。
- 明细的列用内置名字或自己的 `FileColumn`。放不下时按 `priority` 从大到小藏，名字一直在。
- `ref` 有 `focus`、`reveal(id)`、`rename(id)`、`selectAll`。
- 高度由外面给，自己滚动。

### 键盘

|键|作用|
|---|---|
|方向键、Home、End、PageUp、PageDown|移动并选中。缩略图里上下键找位置最近的一项|
|Shift 加上面这些|选一段|
|Ctrl 加方向键，再按 Ctrl 加空格|只移动不改选择，然后加减这一项|
|Ctrl A，Ctrl Shift A，Ctrl Shift I|全选，不选，反选|
|直接打字|跳到以它开头的一项，汉字认拼音首字母|
|回车，F2，Delete，Esc|打开，改名，删除，取消选择|
|改名时再按 F2|依次选中全名、扩展名、主名|

苹果电脑上 Ctrl 换成 ⌘。鼠标可以从空白处框选，碰到边缘会自己滚。

## 导航

- `PathBar`：窄时收起中间几级，首尾一直看得见。给了 `onSubmitPath` 就能按 Ctrl L 或 F4 直接键入，它返回一句话表示去不了。`suggest` 可以是异步的，晚到的旧回答会丢掉。`onCopyPath` 由应用写剪贴板，返回 `false` 表示没成。每一级都能接拖放。
- `FolderTree`：就是导航的 `Tree`，加上文件夹的图标、名字规矩和拖放。`children` 没给而 `hasChildren` 为真时，展开会问 `loadChildren`；它抛错，那一行就说明原因并给重试。`creatingIn` 指明在哪一层新建；最上一层是 `null`，没有在建是 `undefined`。
- `FileToolbar`：每一块只在给了对应事件时出现。用输入法组字时先不送出，组好了再搜。

## 选择器

`mode` 是 `open`、`open-many`、`folder` 或 `save`。应用给 `path` 和当前文件夹的 `entries`，在 `onNavigate` 里换内容。筛选、选中、名字检查和“要不要替换”都由选择器处理。

`onConfirm` 送出 `{ entries, folderId, name, filterId, overwrite }`。`name` 只在另存时有，已经按所选格式补好扩展名；`overwrite` 为真表示人已经同意替换。确定之后应用设 `busy`，出错写进 `problem`，成功再把 `open` 设为假。默认是弹窗，关闭后焦点回到原来的按钮；`inline` 直接画在页面里。

## 素材排序

`AssetBoard` 的先后就是 `entries` 的先后，在 `onReorder` 里用 `order` 重排。拖动时其他素材让位，选了几项就一起走，途中按 Esc 放回。触屏要按住一小会儿才会拿起，不妨碍滚动。

键盘：空格拿起，方向键挪，空格放下；Alt 加方向键直接挪一格；Delete 移除。

## 收文件

`DropZone` 按 `accept`、`maxSize`、`maxFiles`、`taken`、`validate` 逐个检查，`onFiles` 送出 `{ accepted, folders, rejected }`。不收的各有原因，不影响收下的。`variant="cover"` 包住任意内容，只在拖着文件经过时盖上来。默认用浏览器的选择框，写了 `onBrowse` 就交给应用。

拖动途中浏览器不给文件名，只按扩展名限制时，要放下才知道收不收。

自己画外观时用底下这几样，行为和 `DropZone` 一致：

- `useFileDrop({ onDrop, disabled })`：把任何一块变成接文件的地方，`props` 铺上去，`over` 有值就画提示。一层套一层时只有最里面的收下。还要接文字、网址等别的东西用 `useDropRegion`。
- `readOutsideFiles(data)` 只报文件夹的名字；`unfoldFiles(data)` 把文件夹里的文件也取出来，默认凑满五百个就不再往里找。
- `useFilePick(onFiles)`：系统的选择文件框，`open` 可以限定类型、单选、选文件夹或打开相机。

## 传输

`Transfer.state` 有 `queued` `running` `checking` `paused` `conflict` `failed` `done` `canceled`。组件不推算完成，界面与应用的记录总是一致。

`onPause`、`onResume`、`onCancel`、`onRetry`、`onDismiss` 都收一组 `id`，单个和全部走同一个事件。`onReorder` 的 `order` 只含还在排队的。`reason` 会原样显示，写清楚人能做什么。完成、失败和撞名会报给读屏，进度不报。

`totalTransfers` 和 `describeTransfers` 能单独用，算出总进度、剩余时间和一句话说明。

## 同名冲突

`decisions` 以冲突的 `id` 为键，值是 `{ action, name }`。`action` 有 `replace`、`keep-both`、`skip` 和给文件夹用的 `merge`。全部定下来，并且新名字都能用，才能继续；组件不会替人默认选。`identical` 由应用比对后填写。数字键选择并跳到下一个没定的。

## 版本与历史

- `VersionHistory` 从新到旧，第一个是现在的内容。连着的自动保存收成一行，有名字的、固定的不收。恢复前会问一次，应用应当新增一版，并写上 `restoredFrom`。`onCompare(older, newer)` 的先后总是对的。
- `OperationHistory` 从新到旧。撤销过的留在原位，状态改成 `undone`，还能重做。`onRewind(to, operations)` 给出要依次撤销的几步，从新到旧。不能撤销的写 `locked`，会显示原因。焦点在里面时，Ctrl Z 和 Ctrl Shift Z 可用。
- `UndoNotice` 换一个 `id` 就是新的一条。鼠标或焦点在上面时不计时。`describeOperation` 让提示和历史说同一句话。

## 和别的组件互相拖

`FileView`、`FolderTree` 拖出来的数据类型是 `FILE_DRAG_TYPE`。自己的落点用 `isOutsideDrag` 分清来源，在 `drop` 里用 `readFileDrag()` 取到拖的是哪些；`useFileDrag()` 能在拖动时让落点亮起来。

## 边界

- 文件格不做虚拟滚动，屏幕外的项目由浏览器跳过绘制。示例里有三千项。更多时用 `hasMore` 分批给。
- 框选只用鼠标。触屏点一下选中，再点别的接着加。
- 拖放、菜单和选择器用到 `popover`、`<dialog>`、`:has()` 和容器查询，需要 2023 年下半年以后的浏览器。
- 样式只用公共变量，类名都以 `du-files-` 开头。

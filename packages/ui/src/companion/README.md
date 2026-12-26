# 桌面伴随

从桌面唤起一扇小窗，拿到眼前的内容，处理完再放回去，之后随时回到那次会话。

这里只有界面。截屏、读选区、列窗口、写回应用、注册快捷键、弹系统通知、打开链接，全部由宿主做；组件显示宿主报告的情形，把人的决定通过回调交回去。

```tsx
import { Companion } from "@daoris/ui";
```

故事“走一遍”把下面这些串成了一条完整流程。

## 有什么

| 做什么 | 组件 | 不用界面时的函数 |
| --- | --- | --- |
| 小窗与把手 | `CompanionWindow` `CompanionHandle` `SessionSwitch` `SourceChip` `AppMark` | `dockSpot` |
| 取材 | `GatherBar` `MaterialList` `MaterialCard` | `materialAttachment` `sourceName` |
| 截屏与窗口 | `RegionPicker` `WindowPicker` | |
| 拖入与连着的应用 | `DropIntake` `AppShelf` `AppLinks` `SharingBar` | `glanceDrop` `readDrop` `beginAppDrag` |
| 选中文字 | `SelectionPopup` `SelectionActionBar` `RewritePanel` `VersionCompare` | `revisionParts` `hunksOf` `mergeRevision` |
| 放回来源 | `ReturnBar` `DeliveryMark` | |
| 回到会话 | `SessionReturn` `LinkGate` | |
| 通知 | `NoticeStack` `NoticeCard` `QuickReply` | `pileNotices` |
| 托盘 | `TrayPanel` `TrayIcon` | `trayStatus` `groupTray` `trayImage` |

## 小窗怎么拼

`CompanionWindow` 只管位置和焦点，里面放什么都是槽位。输入框用已有的提示栏，附件用已有的附件条。

```tsx
<CompanionWindow
  open={open}
  heading={<SessionSwitch sessions={recent} value={session} onChange={setSession} />}
  notice={links.length > 0 && <SharingBar links={links} onStop={stopAll} />}
  composer={
    <Composer variant="compact" attachments={materials.map((item) => materialAttachment(item))} onSubmit={send}>
      <ComposerBox>
        <ComposerShelf><AttachmentTray items={materials.map((item) => materialAttachment(item))} onRemove={drop} /></ComposerShelf>
        <ComposerEditor />
        <ComposerBar end={<SendControl size="sm" />} />
      </ComposerBox>
    </Composer>
  }
  footer={<GatherBar sources={sources} onGather={gather} onGrant={openSystemSettings} />}
  onHide={hide} onMoveStart={beginMove} onMeasure={resizeWindow}
>
  {conversation}
</CompanionWindow>
```

- 变成打开的那一刻，焦点进输入框；没有输入框就进正文。
- Esc 先给里面的菜单和输入框，都不用时才收起小窗。
- 无边框窗口用 `onMoveStart` 开始移动，用 `onMeasure` 跟着内容改大小。标题栏带 `data-du-companion-drag`，宿主也可以按它设拖动区域。
- 取来的内容有两种显示。要紧凑，用 `materialAttachment` 换成附件；要看清来源、时间，并能重新取或跟着更新，用 `MaterialList` 放进 `materials`。两种选一种。

## 改写与放回

`RewritePanel` 的 `original` 是取走那一刻的原文，`versions` 由宿主一边生成一边更新。还在写的版本只显示文字，写完才比较，写完才能放回。

- 逐处取舍按版本分开记。同一版的文字变了，之前的取舍作废。
- `onAdopt` 给的 `text` 已经是取舍和手改之后的全文，照着写回就行。
- 写回前请宿主再读一次来源。和取走时不同就报告 `conflict`，并把现在的文字放进 `current`。人看过后仍要替换，回调会带 `{ force: true }`。
- `sent` 只能在真的写进去之后报告。组件不会自己宣布成功。
- 放不回去的时候，复制始终可用。

`SelectionPopup` 的 `anchor` 给选区的位置，可以直接用 `range.getBoundingClientRect()`。鼠标选出来时它不抢焦点；由快捷键叫出来时给 `keyed`，焦点会进第一个做法。

## 深链

地址是 `scheme://session/编号?message=&draft=&from=`，`scheme` 由宿主决定，没有默认值。

链接谁都能写，所以：

1. 宿主先读地址，把结果写成 `LinkReading`。只认自己的 `scheme`，太长、残缺的说明是哪一种；看不见的控制字符和改变文字方向的标记要去掉。
2. 再用 `LinkGate` 问一声。`from` 只当作对方自称；会话标题用自己这边存着的。
3. `draft` 只放进输入框。不要替人发送，也不要因为链接就跳过权限确认。

## 通知与托盘

`NoticeStack` 用的是运行与调度里 `AlertData` 的数据，多出快捷回复、进度和链接，所以通知中心能用同一份。分工是：

- **页面里的轻提示**用基础组的 toast。
- **看历史、筛选、勿扰**用运行与调度的通知中心。
- **浮在桌面角落、当场处理**用这里的 `NoticeStack`。收起只是不再浮着，不等于已读或删除。

什么时候自动消失由宿主计时；`onHoldChange(true)` 时先停下，指针或焦点还在里面。要在通知里放完整的输入栏，用 `renderReply`。

`TrayPanel` 里的快捷键只作显示，写明能用、被占用还是没启用。`trayImage(status)` 返回单色 SVG 文字，宿主自己转成系统要的图标格式。

## 键盘

| 在哪里 | 按键 |
| --- | --- |
| 划词条 | 左右键走动，1–9 直接选，Esc 收起 |
| 逐处改动 | 方向键换一处，空格或回车切换采纳与留原文 |
| 截屏 | 方向键移动，Alt 加方向键改大小，Shift 加快，回车使用，Esc 先重选再退出 |
| 通知 | 上下键换一条，回车打开，R 回复，Delete 收起 |
| 快捷回复 | 回车发送，Shift 加回车换行，Esc 收起，写了一半的字留着 |
| 取来的内容 | Delete 移除 |
| 把手 | 回车打开，方向键移动，Shift 加 F10 打开菜单 |

全部只在焦点位于组件内时生效，不监听全局按键。输入法组字时的按键不会误触。

## 会失败的回调

`onGather`、`onAdopt`、`onReply` 这类回调可以返回 Promise。完成前按钮显示进行中，同一处不接受第二次；抛出的 `Error` 会把 `message` 显示在按下的地方，写了一半的内容留着。

## 换语言

默认中文。语言和改几句话都由基础层的 `WordsProvider` 给，词表是 `companionWords`：

```tsx
<Foundation.WordsProvider locale="zh" changes={[Foundation.changeWords(Companion.companionWords, { window: { fresh: "随手问" } })]}>…</Foundation.WordsProvider>
```

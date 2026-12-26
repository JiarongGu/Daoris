# 基础与反馈

其他目录都建立在这一层上：颜色与尺寸变量、日夜主题、文字、图标、按钮、头像、状态、提示、通知、加载与空白。只依赖 React 19，不依赖应用，也不联网取任何东西。

```tsx
import { Foundation } from "@daoris/ui";
import "@daoris/ui/style.css";

const { ThemeProvider, ToastProvider, Button } = Foundation;

<ThemeProvider storageKey="appearance">
  <ToastProvider>
    <Button variant="solid" icon="plus" action={create}>新建任务</Button>
  </ToastProvider>
</ThemeProvider>
```

库内其他目录直接引用文件，例如 `../foundation/Button.tsx`，不要绕到自己的总入口。

## 变量

`tokens.css` 是唯一写颜色数值的地方。每个颜色用 `light-dark()` 同时写日夜两面，所以只声明一次。

|用途|变量|
|---|---|
|面，从底到高|`--du-sunken` `--du-bg` `--du-surface` `--du-raised`，次要填充 `--du-muted`|
|字，三级|`--du-ink` `--du-subtle` `--du-faint`，不可用 `--du-disabled`|
|线|`--du-line` 分隔，`--du-line-strong` 控件描边|
|主色|`--du-accent` `--du-on-accent` `--du-accent-ink` `--du-accent-soft` `--du-accent-line` `--du-accent-hover` `--du-accent-active`|
|语义|`danger` `success` `warning` `info`，各有本色、`--du-on-*`、`--du-*-ink`、`--du-*-soft`|
|分类|`--du-hue-1` 到 `--du-hue-8`，各带 `-soft`|
|叠加|`--du-hover` `--du-active` `--du-selected`，盖在任何底上都成立|
|代码|`--du-code-*`，对比用 `--du-added` `--du-removed` 与各自的 `-strong`|
|查找|`--du-found` 每一处命中，`--du-found-now` 眼下这一处，字色取 `--du-on-found` 与 `--du-on-found-now`|
|尺寸|`--du-space-*` `--du-radius-*` `--du-text-*` `--du-control-xs/sm/md/lg`|
|动与层|`--du-fast` `--du-normal` `--du-slow` `--du-ease`，`--du-z-*`，`--du-shadow-1/2/3`|
|焦点|按钮类用 `outline: 2px solid var(--du-accent)`；只能用阴影时取 `--du-focus`；输入框取 `--du-focus-field`|

三条容易弄错的约定：

- `--du-muted` 是底色，`--du-subtle` 是字色。
- `--du-*-soft` 上的字用对应的 `-ink`，不用本色。
- `--du-faint` 只给不看也不影响使用的内容，在 `muted` 底上对比度不足 4.5:1。

控件高度在用手指操作时自动放大（`xs` 到 `lg` 为 32、36、40、46 像素），各目录不用再写一遍 `pointer: coarse`。

换主色只要在外层覆盖 `--du-accent`、`--du-on-accent`、`--du-accent-ink`、`--du-accent-soft`，悬停、按下、描边会跟着重新计算。

## 主题

|导出|说明|
|---|---|
|`ThemeProvider`|一个页面一个。把 `data-theme`、`data-density`、`data-text-size` 写在 `<html>` 上，`system` 会跟随系统。给 `storageKey` 才会记住，并在同源的其他窗口同步。|
|`ThemeScope`|页面里的一座小岛，自己的日夜、疏密、字号，外面不变。|
|`useTheme()`|`{ mode, theme, density, textSize, set }`。`theme` 是换算后的 `light` 或 `dark`。|
|`ThemeSwitch`|三选一，方向键直接切换。不接 Provider 时自己给 `value` 与 `onChange`。|
|`themeScript(key)`|返回一段脚本，内联到 `<head>` 最前面，首屏不会先白一下。|

## 按钮

|导出|什么时候用|
|---|---|
|`Button`|`variant`：`solid` 一屏一个，`outline` 默认，`soft`、`ghost` 更轻。`tone`：`neutral`、`accent`、`danger`。`size`：`xs` 到 `lg`。|
|`IconButton`|只有图标。`label` 必填，同时是读屏名字和悬停提示。`badge` 是角上的点或数字。|
|`TextButton`|夹在句子里、跟在说明后面的文字按钮。字号跟着旁边的字，`tone` 默认 `accent`，`neutral` 更安静，`danger` 用于删除。|
|`ButtonLink`|去某个地址，中键和右键照常可用。|
|`ButtonGroup`|拼成一体，统一尺寸与样式；单个按钮自己写的优先。|
|`ToggleButton`|按下、弹起两种状态，文字保持不变。|
|`CopyButton`|`value` 可以是函数或异步函数。成功、失败都会显示并播报。|
|`ConfirmButton`|按两次才执行。双击不算；Esc、移开焦点或过几秒都会还原。|
|`HoldButton`|按住才执行，用于不可挽回的事。空格与回车同样要按住；读屏激活直接执行。|
|`Pressable`|没有样子的按钮，整行整格用。`onPress` 说明来源与修饰键，另有 `onLongPress`。|
|`buttonClass()`|只取样子，给路由库的链接组件。|

- **进行中**：`action` 返回 Promise 时自动显示，或用 `busy` 自己管。宽度和焦点不变，第二次按无效。失败会照常抛出，按钮不吞错误。
- **不能按**：写 `disabledReason` 的按钮仍可聚焦，能看到原因；只写 `disabled` 的不能。触屏上点一下就看到原因。自己写 `aria-disabled` 的按钮同样不会执行。
- **快捷键**：`shortcut` 写进提示，同时写进 `aria-keyshortcuts`；`Button` 还会显示在文字后面。

## 文字、图标、布局

- `Text` `Heading`：`level` 决定大纲，`size` 决定外观，两者分开。`display` 是衬线，只给大字。
- `Truncate`：确实放不下才有提示；`at="middle"` 保住文件名。`Clamp`：长文先露几行。`Highlight`：标出命中的词。
- `Link` `InlineCode` `Kbd` `Shortcut` `VisuallyHidden` `SkipLink`。快捷键写作 `mod+shift+k`，自动换成当前系统的写法；连续按键用空格隔开。
- `Icon`：169 个，名字见 `iconNames`。旁边有字时不要给 `label`。接受图标的属性都是 `IconSource`，可以放自己的元素。
- 某个目录自己才用得上的图标用 `extendIcons({ 名字: 笔画 })`，画在同一张 20 格画布上，得到的组件也认得全部共用名字。两个目录以上要用的写进 `glyphs.ts`。单独一组笔画用 `GlyphDrawing`。线粗、大小、读屏都在这里管，不要另写 `svg`。
- `Stack` `Row` `Grid` `Container` `Center` `Spacer` `Divider` `Surface` `Section` `Aspect`。`Stack`、`Row`、`Grid`、`Surface`、`Text` 可以用 `as` 换标签。
- `ScrollArea`：还有内容的一边渐隐，超出时才能用键盘走进来。

## 身份、状态、信息

- `Avatar` `AvatarGroup`：`kind` 说明是谁，人是圆的，智能体与小组是方的；应用和项目自己写 `shape="square"`。同名同色，图片坏了退回文字。旁边已有名字时加 `decorative`。`hue` 除了 1 到 8，还有 `ink`（墨底反白）与 `neutral`（灰底，给系统）；`badge` 是右下角的小记号。`AvatarGroup` 的 `more` 可以把 +N 换成自己的按钮。叠放的描边取 `--du-behind`，放在别的底上时改它。
- `StateMark`：`draft` `queued` `running` `waiting` `paused` `done` `failed` `cancelled`，形状各不相同。别处要画同样的状态从 `stateLook` 取。
- `Badge` 说明是什么，不能点；`Tag` 可以点选、可以移除；`Counter` 为零时不显示；`StatusDot` 单独出现时必须有 `label`。
- `Card`：给 `onPress` 或 `href` 后整张可点，`title` 必须有，它才是真正的按钮。`actions` 仍然单独可点。
- `Facts` 名字与值，`columns` 分几列，`layout="stack"` 名字在值上面。`Stat` 一个要紧的数字，`Timestamp` 时刻，`Duration` 用时，`ChangeCount` 增减了几行。
- `Person` 头像、名字和说明排成一行。`PickedBar` 是选中几项之后出现的一条，`floating` 时浮在内容上面。
- `Disclosure` `DisclosureGroup` `Collapse`：收起的内容不会被键盘走到。

## 反馈

- `useToast()`：`show` `update` `dismiss` `clear` `track`。同一个 `id` 再发就是更新。`track(promise, …)` 用一条通知走完进行中、完成、失败，并返回原来的 Promise，失败仍要自己接住。
- 组件之外发通知：`const toaster = createToaster()`，再交给 `<ToastProvider controller={toaster}>`。
- `Callout` 在内容里，`Banner` 在窗口顶上，`InlineMessage` 在控件旁边。`announce()` 只让读屏说一句。
- `Hint`：一句短话的提示，里面不能放可以点的东西。同一时刻只出现一条。套在菜单、气泡的触发器外面也可以：外层给的属性与引用都转给里面的控件，弹层开着时提示让开。触屏上不出现，只有点了不能按的控件才说原因。
- `Loading` 与 `Pending` 默认等 180 毫秒才出现，出现后至少留 400 毫秒，不会闪。`Pending` 第一次加载用 `placeholder`，之后不给它，旧内容会压淡留在原处。
- `ProgressBar` `ProgressRing`：不给 `value` 就是不知道要多久。圆环可以放进按钮和一行字里，旁边已经写了数目时给 `aria-hidden`。`Spinner` `Skeleton` `SkeletonText` `Shimmer` `TypingDots`。
- `Empty`：`page` `panel` `line` 三种大小。`art` 是小画的名字，也可以放一枚 24 像素的图标。`ErrorState`：`onRetry` 返回 Promise 时按钮自动进行中，`detail` 是可以复制的原文。`Illustration` 有八张小画。

## 语言

整个库只有一个 `WordsProvider`。`locale` 以 `zh` 开头用中文，其余用英文，日期、数字和相对时间也跟着它。每一组的话是一张中英对照的表，例如 `commonWords`、`formsWords`；要换几句，写 `changes={[changeWords(commonWords, { more: "还有" })]}`。组件里用 `useTable(表)` 取，不要把话写在代码里。

## 给其他目录的工具

`cx` `chain` `mergeRefs` `isComposing` `hueOf` `initials` `place`，以及 `useControlled` `useLatest` `useRoving` `useDelayed` `useCopy` `useNow` `useElementSize` `useMedia` `useReducedMotion`。键盘处理先问 `isComposing`，输入法选字时的回车不是提交。

### 写新部件前先看这里

直接从下面的文件导入，不经过 `index.ts`。

- `hooks.ts`：`useControlled`（受控与自管，可带说明、可传函数）、`useLatest`、`useNow`、`useCopy`、`useWidth`、`useTypeahead`、`useRoving`。
- `act.ts`：`useActing`，按下、等结果、说清楚失败；同一时间只做一件。
- `format.ts`：时间、相对时间、计时、文件大小。只有日期的字符串按本地零点算。
- `focus.ts`：能停焦点的元素、Tab 转圈、方向键走到第几项、是不是正在打字。
- `search.ts`：折叠写法、拼音首字母、键入定位。
- `float.ts`：浮在页面上的一块。各目录的面板用 `useFloat`，菜单用 `useMenuFloat`；菜单的内容画在别人的浮层里时，只取 `useMenuKeys`。
- `drag.ts`、`reorder.ts` 和 `Grip.tsx`：拖动、列表调先后和它的把手，键盘、鼠标、手指都算好了。
- `virtual.ts`：只画看得见的行。
- `modal.ts`：`useModal`，原生 `dialog` 的打开、关闭与焦点。
- `Segments.tsx`：`Segments`，几个里选一个。各目录只给自己的类名和尺寸。要随表单提交的用 `forms` 的 `Segmented`。
- `place.ts` 与 `layers.ts`：放哪里、跟着锚点走、全库排一队。上面两样已经用了它们；不是浮层却要用 Escape 的，例如拖动，用 `enterLayer` 排进来，Escape 才会一次只退一步。
- `slot.ts`：`mergeProps`、`useSlot`，把行为套到调用处自己的元素上，两边的处理函数、类名、说明都保留。
- `Shortcut.tsx`：`describeShortcut` 换成当前系统的写法，`ariaShortcut` 给 `aria-keyshortcuts`。
- 只给读屏听的字用 `VisuallyHidden` 或类名 `du-foundation-hidden`，各目录不要再写一份。
- `utils.ts`：`cx`、`clamp`、`isComposing`、`commandKey`、`newId`、`moveItem`、`reasonOf`、`writeClipboard`、`scrollerOf` 等。

### 浮层的共同规矩

外观归各目录，行为只有这一份。

|情形|行为|
|---|---|
|挂在控件旁|跟着控件走。读到一半的列表停在原处|
|挂在右键的那一点|那一点所在的地方滚动或窗口变了大小就收起，别处滚动不管它|
|Escape|一次只退一层。`yields` 让里面的输入先用；焦点落到页面上时照样有效|
|点外面|收起；`stay` 的留着|
|菜单|方向键首尾相接，Home、End，打字定位；Tab 收起；窗口不在前面了也收起|
|面板|窗口不在前面时留着，去别处抄一段回来还能接着填。`loop` 让 Tab 在里面转，`leave` 让焦点走开就收起|
|对话框|Escape 都由我们接下。`onLeave` 没有关它，它就留着，正在进行时也不会被浏览器关掉|
|关上之后|焦点还给原来的地方；已经被带去别处的不抢|
|几个里选一个|四个方向键、Home、End 直接选；眼下的值不在其中时，Tab 停在第一个能选的|

打开时焦点先到标了 `data-autofocus` 的，没有就到第一个能停的。

## 边界

- 现成的对话框、菜单、气泡在 `navigation`，输入与选择在 `forms`。这里只有它们背后的行为，没有样子。
- 需要支持 `light-dark()`、`popover`、`:has()` 和 `:nth-child(… of …)` 的浏览器内核，约为 Chromium 123 之后。
- 提示与通知放在浏览器顶层。模态对话框打开时，外面的通知看得见，但点不到。

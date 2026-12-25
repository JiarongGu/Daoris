# 设计定义（初稿）

从现有组件归纳，不改现在的样子。数值只写在一处：[`src/foundation/tokens.css`](src/foundation/tokens.css)。本文说每个变量管什么、怎么用，不重复数值。标"待加"的还没进 `tokens.css`，定了再加。

## 一、变量

组件只取变量，不写数值。三种情况例外：0、1px 的线、百分比。变量后面不再抄后备值。

### 颜色

每个颜色用 `light-dark()` 同时写日夜两面，由根上的 `data-theme` 决定取哪面，不写就跟随系统。

|用途|变量|规矩|
|---|---|---|
|面，从低到高|`sunken` `bg` `surface` `raised`，次要填充 `muted`|浮起来的才用 `raised`|
|字|`ink` `subtle` `faint` `disabled`|`faint` 只给不看也不影响使用的内容|
|线|`line` 分隔，`line-strong` 控件描边|一条细线或一级灰度分层，不同时用|
|主色|`accent` 及其 `on- -ink -soft -line -hover -active`|一屏只有一个主色填充的按钮|
|语义|`success` `warning` `danger` `info`，各有本色、`on-`、`-ink`、`-soft`|软底上的字用 `-ink`|
|叠加|`hover` `active` `selected`|盖在任何底上都成立|
|分类|`hue-1` 到 `hue-8`，各带 `-soft`|只用来区分，不表达好坏|
|代码与查找|`code-*` `added` `removed` `found` `found-now`||
|盖在图片和视频上（待加）|`on-media` `media-scrim`|不分日夜，取代写死的二十多处|

名字前面都有 `--du-`。语义只有这几种：蓝是可以做的事，绿是成了，黄是等人决定，红只给失败和删除。等待、空闲、停用不用颜色，用形状。

高对比模式那一段还是早先的暖色，要换成现在这套灰。

### 字

- 三种字体：界面 `font`，大标题 `font-display`（衬线，只给大字），代码 `font-mono`。
- 九档字号：`text-2xs` 到 `text-4xl`，11 到 36 像素，正文 `md` 是 14。汉字不小于 `xs`。
- 三档字重：`normal` `medium` `strong`。
- 行高现在三档，不够。待加两档：`leading-dense` 1.4 给列表和菜单，`leading-normal` 1.5 给控件里的多行字。`leading-tight` 给标题，`leading` 给正文，`leading-loose` 给长文。

### 间距

四的倍数：`space-1` 到 `space-16`，另有 2 和 6 留给控件内部。待加 10 和 14 两档，它们在现有组件里分别用了 390 次和 194 次。3、5、7、9、11 归到最近的一档，差一个像素。

### 圆角

`xs` 4、`sm` 6、标准 10、`lg` 14、`xl` 20、`full`。待加 8，给卡片里的控件。里层比外层小一档。细条和标记的两头用 `full`。

### 尺寸

- 控件高：`control-xs/sm/md/lg`，24、28、34、42 像素。触屏自动放大，组件不自己写 `pointer: coarse`。
- 行高（待加）：`row-sm/md/lg`，26、30、36 像素，给列表、树和菜单。现在有四种写法。
- 图标（待加）：12、14、16、20、24 五档，现在有 18 种。

### 层次

- 阴影三级：`shadow-1` 贴着面，`shadow-2` 菜单和面板，`shadow-3` 对话框。不浮起来的不用阴影。
- 前后顺序六级：`z-sticky` `drawer` `dialog` `popover` `toast` `hint`。组件内部叠放用 0 到 9，并在组件根上写 `isolation: isolate`。

### 动效

- 时长 `fast` 110、`normal` 180、`slow` 300 毫秒。出现用 `ease`，离开用 `ease-in`。
- 共用的动作只有五个：淡入、浮起、转圈、呼吸、扫光。放在 foundation，取代各组的 114 个。
- 系统要求减少动效时，时长归零，转圈改成缓慢的呼吸。

### 疏密和字号

根上写 `data-density` 和 `data-text-size`。控件高、行高、字号都跟着变。布局窄了看容器，不看窗口，只用三个断点：420、560、720 像素。

## 二、分层

只能往下引用。

|层|是什么|组|
|---|---|---|
|1 变量|颜色、尺寸、动效|`tokens.css` `base.css`|
|2 基础|不知道装的是什么内容|foundation、forms、navigation|
|3 内容|知道一种内容怎么画|documents、developer、data、media、files、calendar、canvas|
|4 面板|知道智能体干活时有哪些事|prompt、conversation、outputs、context、operations、identity、preferences、displays、artifacts、companion、workspace|

- 第 4 层也只管显示。数据从属性进来，人做了什么从事件出去。不存储，不联网，不替宿主拿主意。
- 第 4 层几个组都要的东西（人、时刻、运行状态、文件标记）放到第 2 层。
- 现在有三处倒着引用，要理顺：`forms/attach` 用到 files 和 media；`conversation` 和 `operations` 互相引用；`operations`、`outputs`、`prompt` 从 `conversation` 借人和状态的画法。

## 三、命名

**文件和类名。** 一个组件一个文件，文件名就是组件名，样式同名放旁边。类名 `du-<组>-<组件>`，里面的部分接着写。组件私有变量写 `--_名字`，不进共用表。

**组件名。** 说它是什么，不说它像什么。全库不重名。

**属性。**

|意思|叫法|取值|
|---|---|---|
|颜色语气|`tone`|`neutral accent success warning danger info`，或其中几个|
|样子|`variant`|按钮是 `solid outline soft ghost`|
|排法|`layout`|由组件定|
|尺寸|`size`|`xs sm md lg`，默认 `md`|
|名字、说明、悬停提示|`label`（读屏也用它）、`description`、`hint`||
|标题|`title`|给有标题栏的|
|前面、后面、按钮、底部|`start` `end` `actions` `footer`||
|没有内容时|`empty`||

**状态。** 能由外面管的都成对：`value` 和 `defaultValue`、`open` 和 `defaultOpen`、`selected` 和 `defaultSelected`。

**事件。**

|发生了什么|叫法|
|---|---|
|值变了|`onChange(value)`，给值，不给浏览器事件|
|开合变了|`onOpenChange(open)`|
|选中变了|`onSelectedChange(ids)`|
|点了一项|`onSelect(item)`|
|要做一件事|`on` 加动词：`onSend` `onStop` `onRetry` `onRename`|
|从列表里拿掉|`onRemove`；不可恢复的用 `onDelete`|
|关上|`onClose`；不要它了用 `onDismiss`|

- 要等结果的事件可以返回 Promise，组件据此显示进行中和失败。
- 不用一个 `onEvent` 装所有事。
- 每个组件都收 `className`、`style` 和 `ref`。

**文案。** 组件自己说的话放在各组的文案表里，中英文都有，由一个提供者统一给。代码里不写中文。

## 四、状态

每个能操作的组件都要说清下面这些。用不上的不做，用得上的写成一个故事。

|状态|属性|画面标记|样子|
|---|---|---|---|
|平常||||
|悬停||`:hover`|叠一层 `hover`。没有悬停的设备不画|
|按下||`:active`|叠一层 `active`|
|焦点||`:focus-visible`|2 像素主色描边；输入框用 `focus-field`|
|打开|`open`|`aria-expanded` 或 `data-open`|触发它的按钮保持按下的样子|
|选中|`selected`|`aria-selected`|叠一层 `selected`|
|正在看的|`current`|`aria-current`|同上|
|勾选|`checked`|`aria-checked`|主色填充|
|不能用|`disabled`，最好给 `disabledReason`|`aria-disabled`|字用 `disabled` 色。给了原因的仍能停焦点，看得到原因|
|只读|`readOnly`|`aria-readonly`|底色凹下一级，边线变细线的颜色，字色不变|
|进行中|`busy`|`aria-busy`|转圈，宽度不变，再按无效|
|内容没到|`loading`|`aria-busy`|等 180 毫秒才出现骨架，出现后至少留 400 毫秒|
|出错|`error`|`aria-invalid` 或 `role="alert"`|说清出了什么事，给下一步|
|没有内容|`empty`||一句话，能做的话给一个按钮|
|拖到上面||`data-over`|主色描边，收不下就说原因|

**一件活的状态**只有八种，配固定的形状和颜色：草稿、排队、进行中、等人、暂停、完成、失败、取消。对应 `draft queued running waiting paused done failed cancelled`，画法都从 foundation 的 `StateMark` 取。

## 五、怎么算做好

一个组件要有：故事，覆盖用得上的状态，日夜两套；行为测试，按人会做的事写，键盘走得通；取值全部来自变量；说清它不管什么。

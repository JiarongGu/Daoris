# 表单与输入

填写、选择、撰写要用的整套控件：文字与数字、下拉与多级、组合输入、富文本、附件、撰写框、多选列表，以及把它们串起来的校验。

组件只收数据、送事件，不读写磁盘，也不发请求。上传、远程选项、异步检查都由应用给一个函数。

```tsx
import { Forms } from "@daoris/ui";
import "@daoris/ui/style.css";

const { Form, FormBar, FormField, FormIssues, required, Select, TextField, useForm } = Forms;

function NewProject() {
  const form = useForm({
    initial: { name: "", owner: null as string | null },
    rules: { name: required("给项目起个名字"), owner: required("选一位负责人") },
    submit: async (values) => save(values),
  });
  return (
    <Form form={form} onSaved={close}>
      <FormIssues form={form} />
      <FormField form={form} name="name" label="项目名称" required>
        {(field) => <TextField {...field.bind} />}
      </FormField>
      <FormField form={form} name="owner" label="负责人" required>
        {(field) => <Select {...field.bind} options={people} searchable />}
      </FormField>
      <FormBar form={form} submitLabel="建立项目" always />
    </Form>
  );
}
```

## 选哪一个

|要填什么|用|
|---|---|
|一行字、多行字、代码片段|`TextField`、`TextArea`（`code`）|
|密码、搜索词、就地改名|`PasswordField`、`SearchField`、`InlineEdit`|
|准确的数、大概的数、一段范围|`NumberField`、`Slider`、`RangeSlider`|
|验证码、快捷键、颜色|`PinField`、`ShortcutField`、`ColorField`|
|开或关，立即生效|`Switch`；要等提交才生效用 `Checkbox`|
|2 到 5 个里选一个|`Segmented`；每项需要说明时用 `RadioGroup`|
|更多里选一个|`Select`|
|选几个|`CheckboxGroup`、`Chips`；很多时用 `MultiSelect`|
|可以选，也可以写新的|`Combobox`；一次写多个用 `TokenField`|
|有上下级|`TreeSelect`；层级固定、每层都要看见时用 `Cascader`|
|几格合成一格|`InputGroup`|
|可增减、可排序的几行|`ListEditor`、`KeyValueEditor`、`ConditionEditor`|
|带格式的正文|`RichEditor`，只看用 `RichText`|
|带文件|`AttachmentEditor`；撰写框里用 `AttachmentTray`|
|给助手或同事发消息|`Composer`|
|从一列东西里选中几项做事|`SelectableList`；两栏来回挪用 `TransferList`|

日期与时间在 `calendar` 目录。

## 共同的约定

**受控与不受控。** 都收 `value`、`defaultValue`、`onValueChange`。`value` 是 `undefined` 表示组件自己记；清空一个受控的单选或数字要传 `null`。`Checkbox` 和 `Switch` 对应的是 `checked`、`defaultChecked`、`onCheckedChange`。

**事件带来由。** `onValueChange(value, meta)` 的 `meta.reason` 说明这次改动从哪来：

|来由|意思|
|---|---|
|`type`|打字|
|`pick`|从列表或选项里选|
|`clear`|清空|
|`step`|加减按钮、方向键|
|`paste`|粘贴|
|`drag`|拖动|
|`create`、`remove`、`move`|新增、移除、换位置|
|`commit`|离开或回车时整理成最后的样子|

**两种时机。** `onValueChange` 每次改动都来，`onCommit` 只在离开、回车或松手后来一次，适合存盘和请求。

**尺寸。** `size` 是 `sm`、`md`、`lg`。写在 `Field`、`Form` 或 `FormsProvider` 上，里面的都跟着变。

**状态。** 每个控件都收 `disabled`、`readOnly`、`required`、`invalid`。停用的不能聚焦、不参与填写；只读的能聚焦、能复制。

**名字。** 放进 `Field` 就有名字。单独使用时写 `aria-label` 或 `aria-labelledby`。

**浮层。** 下拉、建议、颜色板都画在浏览器的顶层，不会被滚动区裁掉，也不需要挂载点。位置不够时翻到另一侧，滚动时跟着走。

**样式。** 类名以 `du-forms-` 开头，颜色、圆角和字号来自 `--du-*` 变量。`data-theme="light"` 或 `dark` 写在任意外层元素上。

## 全局设置

```tsx
<FormsProvider words={Forms.en} locale="en" size="sm">…</FormsProvider>
```

`words` 可以只写要改的几句，其余沿用外层。默认是中文，`zh` 和 `en` 两套文字都导出。规则的默认说明是中文参数，换语言时在规则里传自己的说明。

## Field

|属性|说明|
|---|---|
|`label`、`description`|标签，和填之前要知道的一句|
|`hint`|控件下面的提示；有错误时让位|
|`error`|一句或几句。有错误时边框变红，读屏会念|
|`warning`、`success`|提醒与通过，不挡提交|
|`required`、`optional`|星号，或“选填”|
|`busy`|提示行改成“正在检查…”|
|`action`|标签右侧的链接或按钮|
|`layout`|`stack` 上下排，`row` 左右排；窄了自动变回上下排|
|`group`|里面是一组控件时写上，标签不再指向单个输入|

`FieldGroup` 是一段表单：`title`、`description`、`action`、`columns`（1 到 3，放不下自动减少）、`disabled`（整组停用）。

## 表单

### 什么时候说错

1. 正在填、还没离开的格子，不说。
2. 只是路过、什么都没写，不说。
3. 写过并离开之后检查。
4. 出过错的格子，边改边查，改对立刻消失。
5. 提交时全部检查，焦点到第一处错误，`FormIssues` 列出全部，点一条就到那一格。

### useForm

|选项|说明|
|---|---|
|`initial`|最初的内容，“有没有改动”以它为准|
|`rules`|路径 → 一条或几条规则。列表用 `*`：`"stages.*.title"`|
|`check(values)`|牵涉几格的检查，返回 `{ 路径: 说明 }`|
|`affects`|改了左边，右边已填过的也重查：`{ password: ["confirm"] }`|
|`submit(values, { signal })`|提交。返回 `{ message, issues }` 表示被退回，`issues` 落到对应的格子；抛错当作失败|
|`delay`|异步规则等停笔多久再查，默认 350 毫秒|

返回的 `form` 可以直接用：`form.get(路径)`、`form.set(路径, 值)`、`form.submit()`、`form.reset(值?)`、`form.insert`、`form.removeAt`、`form.move`、`form.focus(路径)`。路径有类型检查，写错会在编译时发现。

`useFormState(form, (state) => …)` 只在选中的那部分变化时重画，可取 `values`、`issues`、`dirty`、`submitting`、`attempts`、`failure`、`saved`。

### 规则

`required`、`minLength`、`maxLength`、`minItems`、`maxItems`、`between`、`pattern`、`email`、`webAddress`、`sameAs`。最后一个参数都是说明文字。除 `required` 外，空着时都放行。

- `advise(规则)`：改成提醒，不挡提交。
- `when((values) => 条件, 规则)`：满足条件才检查。
- 自己写：`(value, { values, path, signal }) => 说明 | null`，可以是异步的。前面的规则都通过后才会发出异步检查；又改了一次时 `signal` 中止，旧结果作废。

### 组件

|组件|说明|
|---|---|
|`Form`|`onSaved`；`saveKey` 时 Ctrl/⌘+S 提交（有改动才提交）；`size`、`disabled` 影响里面全部|
|`FormField`|收 `Field` 的属性，加 `form`、`name`。内容是函数，得到 `field`|
|`FormList`|列表：`items`、`add`、`remove`、`move`。用 `item.key` 作 key，移动后不丢焦点|
|`FormIssues`|错误汇总，改好一条少一条|
|`FormBar`|提交与放弃。没改动时不能提交，新建类表单写 `always`；`sticky` 贴在底部|

`field.bind` 铺到收 `value` 的控件上，`field.check` 铺到 `Checkbox` 和 `Switch` 上。还有 `field.set`、`field.error`、`field.touched`、`field.dirty`、`field.checking`。

## 文字与数字

**TextField**：`prefix`、`suffix`、`start`、`end`、`clearable`、`copyable`、`loading`、`limit`。`limit` 按人眼看到的字数算，超出只提示，不截断。其余属性照常传给 `input`。

**TextArea**：高度从 `minRows` 长到 `maxRows`。`code` 时等宽字体，Tab 缩进；先按 Esc 再按 Tab 可以离开。

**PasswordField**：能看能藏，大写锁定时提醒。`strength` 显示强度，也可以传自己的算法（返回 0 到 4）。

**SearchField**：`onSearch` 在停笔 `delay` 毫秒后发出，清空和回车立刻发出。`hotkey="k"` 表示 Ctrl/⌘+K 聚焦。

**InlineEdit**：点按或 F2 开始，回车保存，Esc 放弃。`onCommit` 可以是异步的，返回 `false` 或抛错时编辑框留着。`check` 拦下不合格的内容。

**NumberField**：可以写算式（`12.5*3`）和全角数字。方向键走一个 `step`，Shift 十倍，Alt 十分之一。写到一半不改你的字，离开时才整理进范围。`steppers` 是 `stacked`、`split` 或 `none`。

**Slider、RangeSlider**：`marks` 画刻度，`snapToMarks` 只停在刻度上，`format` 决定读出来的样子。`RangeSlider` 的 `gap` 是两端至少隔多远。

**PinField**：整串粘贴自动铺开，填满触发 `onComplete`。

**ShortcutField**：值写成 `"Mod+Shift+K"`，`Mod` 在 Windows 是 Ctrl，在 Mac 是 ⌘。`check` 返回说明就不采用，继续等下一个组合。只显示用 foundation 的 `Shortcut`。

**ColorField**：值是 `#rrggbb`。`swatches` 要带名字。`swatchesOnly` 时只能从常用色里选。

## 选择

选项的样子：

```ts
interface Option {
  value: string | number;
  label: string;
  description?: string;
  icon?: ReactNode;
  end?: ReactNode;               // 右侧的小字
  group?: string;                // 同名的归到一组
  disabled?: boolean | string;   // 写成一句话就是停用的原因
  keywords?: readonly string[];  // 另外能搜到它的词
}
```

**搜索**认中文、英文和拼音首字母：`bj` 找到北京。多音字按最常见的读音算，“重庆”的 `cq` 要写进 `keywords`。

**远程选项**传 `load(query, { signal, offset })`。停笔才请求，换了词旧请求中止；失败时列表里有重试；滚到底接着取。`minQuery` 是至少几个字才搜。已选的一项不在结果里时，用 `selected` 告诉它名字。

**长列表**超过一百行只画看得见的，几千项也不慢。

|组件|要点|
|---|---|
|`Select`|`searchable`、`clearable`、`onCreate`、`footer`、`renderValue`。`look="quiet"` 是工具条里的小样子|
|`MultiSelect`|`max` 最多几个，`visible` 最多显示几个（其余写成“另有 3 项”），`bulk` 加上全选|
|`Combobox`|值就是文字本身，选项只是建议|
|`TokenField`|`splitOn` 决定哪些字符断开，`tidy` 整理，`check` 拦下不合格的。可以一次粘贴多个，双击改字|
|`TreeSelect`|`multiple` 时勾上级等于勾齐下级，值只含最下级。`leavesOnly`、`showPath`、`loadChildren`（配合节点的 `lazy`）|
|`Cascader`|值是从上到下的一条路径|
|`TreeList`|不带输入框的树，自己摆在面板里用|

键盘：

|键|作用|
|---|---|
|↓、↑、空格、回车|打开|
|直接打字|不打开也能按首字母跳|
|回车|选定|
|Esc、Alt+↑|关上，焦点回到输入框|
|空着按退格|多选里先点中最后一个，再按一次才移除|
|→、←|树里展开与收起，级联里进出一层|

**Switch** 的 `onCheckedChange` 返回 Promise 时先拨过去并显示进行中，失败自己拨回来。

## 组合输入

**InputGroup**：几个控件共用一条边线，里面放 `Select`、`TextField`、`NumberField` 和按钮。

**ListEditor**：`create` 给出新的一项，`renderItem(item, change, { index, disabled })` 画一项。拖手柄排序，或在手柄上按上下键。移除后可以撤销。

**KeyValueEditor**：直接粘贴整个 `.env` 会拆成多行，同名的更新而不是重复。`secret` 的值平时盖住。`readKeyValues(text)` 单独可用。

**ConditionEditor**：`fields` 的 `type` 是 `text`、`number`、`choice`、`choices`、`yes`，决定有哪些关系、值怎么填。换字段时关系和值跟着换。`depth` 是最多套几层。从 `emptyConditions()` 开始。

## 富文本

内容是一串平铺的段落，可以直接存成 JSON：

```ts
type Doc = readonly Block[];
interface Block {
  id: string;
  type: "paragraph" | "heading1" | "heading2" | "heading3" | "bullet" | "number"
      | "todo" | "quote" | "code" | "divider" | "picture";
  pieces: readonly ({ text: string; marks?: MarkName[]; link?: string } | { mention: Mention })[];
  indent?: number; done?: boolean; language?: string; src?: string; alt?: string;
}
```

进出：`fromMarkdown`、`toMarkdown`、`fromHtml`、`toHtml`、`fromText`、`toText`。新的一篇用 `emptyDoc()`，是否空着用 `isEmptyDoc(doc)`。链接只收 `http`、`https` 和 `mailto`，贴进来的网页只留认识的格式。

|属性|说明|
|---|---|
|`toolbar`|上方固定的格式栏；`bubble` 是选中文字时浮出的，默认有|
|`triggers`|@ 与 / 的建议，见下|
|`onFiles(files)`|粘贴或拖进来的文件，不给就忽略|
|`onPasteText(text)`|返回 `true` 表示已经处理|
|`submitOn`、`onSubmit`|`enter` 或 `mod-enter`|
|`minRows`、`maxRows`|高度随内容长|
|`ref`|`store`、`focus`、`insertText`、`insertMention`、`insertDoc`、`clear`|

边写边成形，紧接着按退格还原成原来的字：

|写|变成|
|---|---|
|`# `、`## `、`### `|标题|
|`- `、`1. `、`1、`、`[] `|项目、编号、待办|
|`> `、`》 `|引用|
|` ``` ` 或 ` ```ts ` 加空格或回车|代码块|
|`---`、`——`|分隔线|
|`**粗**`、`*斜*`、`~~删~~`、`` `码` ``|对应的样式|

|键|作用|
|---|---|
|Ctrl/⌘ + B、I、U、E|加粗、斜体、下划线、代码|
|Ctrl/⌘ + Shift + X|删除线|
|Ctrl/⌘ + K|链接|
|Ctrl/⌘ + \\|清除样式|
|Ctrl/⌘ + Alt + 0、1、2、3、C|正文、三级标题、代码块|
|Ctrl/⌘ + Shift + 7、8、9、句号|编号、项目、待办、引用|
|Tab、Shift + Tab|列表缩进；代码块里是两个空格|
|Alt + ↑、↓|整段上移、下移|
|Ctrl/⌘ + 回车|没有 `onSubmit` 时，在下面另起一段，也用来离开代码块|
|Alt + F10|焦点到格式栏|

**建议：**

```tsx
const triggers = [
  { ...mentionTrigger({ kind: "person", label: "提到" }), load: findPeople },
  commandTrigger([
    { value: "review", label: "审阅改动", run: ({ store }) => store.insert("请审阅当前的改动：") },
    ...blockCommands(zh),
  ]),
];
```

`triggers` 要放在组件外，或用 `useMemo` 记住。中文键盘打出来的 `＠` 和 `、` 也算。

## 附件

```tsx
const attachments = useAttachments({
  accept: ".pdf,image/*",
  maxSize: 20 * 1024 * 1024,
  maxCount: 8,
  upload: async (item, { signal, onProgress }) => {
    const { id } = await send(item.file, { signal, onProgress });
    return { remote: id };
  },
});

<AttachmentEditor attachments={attachments} layout="list" captions />
```

`upload` 不给就不上传，加进来立即可用。`onProgress` 收 0 到 1。抛错时这一项变成失败，说明就是错误的文字，可以重试。暂停和移除会中止 `signal`。`parallel` 是同时传几个。

一项的 `state` 是 `waiting`、`uploading`、`paused`、`ready`、`failed`。文本类附件带 `text`，图片带 `url`。

`AttachmentEditor` 能改名、写说明、排序、替换、裁图、改文本、暂停、重试；移除后八秒内可以撤销。能选、能拖、能粘贴，也收整个文件夹。不合格的会写明原因。`AttachmentTray` 是撰写框里的小样子，`AttachmentPreview` 是看大图和文本的对话框。

`store` 上可以直接调用：`add`、`addText`、`remove`、`restore`、`rename`、`caption`、`move`、`replace`、`setText`、`retry`、`pause`、`take`、`giveBack`、`clear`。

## 撰写框

```tsx
<Composer
  value={draft}
  onValueChange={setDraft}
  onSend={async ({ markdown, attachments }) => post(markdown, attachments)}
  busy={working}
  onStop={stop}
  attachments={attachments}
  triggers={triggers}
  history={sent}
  start={<Select look="quiet" size="sm" aria-label="模型" options={models} />}
/>
```

- 发送时先清空，再调用 `onSend`。返回 `false` 或抛错，文字和附件都放回来，并在下面写明原因；这期间新写的接在后面。
- `busy` 时，没写字的按钮是停止，写了字就是照常发送。要不要排队由应用决定，用 `queue`、`onQueueEdit`、`onQueueRemove` 显示。
- 附件还在上传、超过 `limit`、`disabled` 时发不出去，并说明为什么。
- 空着按 ↑ 取回 `history` 里的上一条，↓ 往回走。
- 粘贴超过 `longPaste`（默认 6000）个字时转成文本附件。
- `sendOn="mod-enter"` 时回车换行，Ctrl/⌘+回车发送。选字时的回车不会发送。
- `references` 是引用的原文，`start`、`end`、`note` 是三处可以放东西的地方。

## 多选列表

`SelectableList` 的 `behavior`：`replace` 像文件管理器，点一下只选它；`toggle` 像勾选清单，点一下就是加减。`marquee` 能在空白处拖出一个框，`checks` 显示勾选框，`actions` 是选中后顶上的一条。

|操作|作用|
|---|---|
|点按|只选这一项|
|Ctrl/⌘ + 点按、空格|加上或去掉|
|Shift + 点按、方向键|从上一次的位置连选|
|Ctrl/⌘ + A|全选，跳过停用的|
|Esc|清空|
|回车、双击|`onOpen`|
|Delete|`onDelete`|

列表自己画的话，用 `useSelection`：`box` 铺在容器上，`item(key)` 铺在每一项上。排序用 `useReorder`。

## 现在的边界

- 富文本没有表格、文字颜色和多人同时编辑。
- 图片在正文里只能用地址；粘贴的图片交给 `onFiles`，由应用决定放哪。
- PDF 和办公文档只显示图标、大小和名字，不能预览。
- GIF 和 SVG 不能裁剪。
- 拼音只认首字母，不认全拼。
- 需要支持 `popover` 和 `light-dark()` 的浏览器（Chrome 与 Edge 123 起，Safari 17.5 起，Firefox 125 起）。

# 扩展面板

把任意来源给出的内容放进界面，并让它在原处更新。来源可以是插件、后台任务或一次工具调用。来源给内容，宿主给画法，这一组负责放在哪里、怎么更新、出错时怎么办。

## 最小用法

```tsx
import { Displays, Foundation } from "@daoris/ui";
import "@daoris/ui/style.css";

const renderers: Displays.DisplayRenderers = {
  fields: Displays.displayRenderer<Foundation.Fact[]>({
    read: (data) => Array.isArray(data) ? data as Foundation.Fact[] : undefined,
    Draw: ({ value }) => <Foundation.Facts items={value} />,
  }),
};

export function Side({ displays, session, go, act }: {
  displays: Displays.Display[];
  session: string;
  go: (to: string) => void;
  act: (event: Displays.DisplayActionEvent) => Promise<void>;
}) {
  return (
    <Displays.DisplayProvider renderers={renderers} displays={displays} place={session}
      onVisit={({ to, outside }) => { if (!outside) go(to); }} onAction={act}>
      <Displays.DisplaySlot name="side" />
    </Displays.DisplayProvider>
  );
}
```

`renderers` 放在组件外面，或用 `useMemo` 保持引用。`DisplayProvider` 可以嵌套，里层没有的画法继续用外层的。

## 放在哪里

| 组件 | 适合 |
| --- | --- |
| `DisplayPanel` | 单独一个。`variant` 取 `card`、`line` 或没有标题的 `bare` |
| `DisplayList` | 一次放多个，排成一列，或用 `layout="grid"` 排成卡片 |
| `DisplayTabs` | 地方小，一次看一个。看过的保留着，切回来还是原样 |
| `DisplayStrip` | 输入框上方或状态栏里只露一行，点开看全部。关上后内容不保留 |
| `DisplaySlot` | 在界面上留一个位置，只取 `slot` 和 `place` 都对得上的显示。没有就不占地方 |
| `DisplayBlocks` | 只画内容，不要面板。画法里也用它来画里面装着的块 |
| `DisplayValue` | 画一个格子或一行字里的值 |

`DisplaySlot` 默认排成一列，也可以自己决定：`<DisplaySlot name="composer">{(shown) => <DisplayStrip displays={shown} />}</DisplaySlot>`。用 `extras` 可以往每个面板里加自己的筛选、反馈或标题旁的东西。

## 更新、停止和撤回

每次更新给一份新的 `Display`，`id` 不变就在原处更新。没有变化的块不会重画，表格的排序、展开的段落、滚动位置和焦点都留着。会增减或换位置的块要给 `key`。`id` 在同一个宿主里不能重复。

| `state` | 看到什么 |
| --- | --- |
| `live` | 正在更新。可以先停在这一份慢慢看，旁边会数着之后又更新了几次 |
| `idle` | 还接着，暂时没有新内容。不写时就是它 |
| `done` | 已结束，内容不再变 |
| `stopped` | 中途停了。说明原因，保留停止前的内容。`actions` 里有 `resume` 时，按钮在说明旁边 |
| `withdrawn` | 来源收回了，只留一行说明 |

直接从 `displays` 里拿掉也是撤回，这时连说明也不留。焦点正在里面的话，会移到旁边的显示，并向读屏说一声。

`trouble` 写更新时遇到的问题，不影响已有内容。`blocks` 不写表示还没收到第一份，空数组表示现在没有内容。

第一次出现时开哪些由 `defaultOpen` 决定，默认开第一个。换到没去过的 `place` 时再算一次。之后只听使用者的，更新和换次序都不会替他开合。

## 画法

一种画法有两部分。`read` 把 `data` 读成自己要的样子，读不懂返回 `undefined`。`Draw` 负责画，会拿到读好的值、原来的块，以及 `visit`、`leads` 和 `inline`。种类的名字没有限制，来源可以自己起，例如 `tide.stake`。

画法可以晚到：

- 写成 `"pending"`，表示知道有，正在取。
- `Draw` 用 `React.lazy`，第一次用到时才取。
- 之后换一份 `renderers`，对应的块就地接上，别的块不动。

| 遇到的情况 | 怎么显示 |
| --- | --- |
| 没有这种画法 | 说明还没有显示方式，再给出 `text`、里面装着的块或原始数据 |
| 画法正在来 | 先显示 `text` |
| 数据读不懂 | 有上一份就留着并说明，没有就给出 `text` 和原始数据 |
| 画的时候出错 | 只换掉那一块，写出原因，可以重试。新数据到了自动恢复 |
| 整个面板出错 | 只换掉那个面板，其他面板照常 |

请来源总是写上 `text`，它是每一种回落的依据。自己画的一部分也想单独隔开时，用 `DisplayBoundary` 包起来。

## 常见种类用什么画

库里不内置“种类到组件”的对照表，因为每个来源的数据格式由宿主约定。示例里的 `demo/standard.tsx` 给二十七种常见的块各写了一种画法，可以复制过去再改。

| 种类 | 组件 |
| --- | --- |
| `text`、`document` | `Documents.Markdown`，代码文件用 `Developer.CodeBlock` |
| `code`、`diff`、`log` | `Developer.CodeBlock`、`DiffFile`、`TerminalView` |
| `notice` | `Foundation.Callout` |
| `fields`、`stats`、`table` | `Foundation.Facts`、`Data.MetricGroup`、`DataTable` |
| `list`、`tree` | `Navigation.List`、`Tree` |
| `progress`、`share` | `Foundation.ProgressBar`、`ProgressRing` |
| `bars`、`chart`、`trend` | `Data.RankBars`、`BarChart`、`TrendChart` |
| `timeline` | `Data.Timeline` |
| `figure` | `Media.Picture` |
| `actions`、`link` | `DisplayLink` |
| `stack`、`columns` | `DisplayBlocks` |
| `section`、`tabs` | `Foundation.Disclosure`、`Navigation.Tabs` |
| `time`、`duration`、`tag` | `Foundation.Timestamp`、`spokenDuration`、`Badge` |

`demo/custom.tsx` 还有来源自己起名的几种：图片前后对比、录音波形、倒计时、水尺、投票，以及晚到的关系图。

## 交给宿主的事件

| 事件 | 什么时候 |
| --- | --- |
| `onVisit` | 点了链接或“打开”。界面里的地方由宿主来走。网址默认交给浏览器，宿主已经自己打开时返回 `true` |
| `onAction` | 按了 `actions` 里的一项。返回 Promise 时按钮显示进行中，失败的原因写在那个面板里 |
| `onProblem` | 有一块没有画法、读不懂或画出错。同一个问题只说一次 |
| `onRetry` | 按了“重试”。可以在这里重新取画法，完成后再画 |
| `onOpenChange` | 面板开合，并说明是按的还是 Esc |

`refresh`、`stop`、`resume` 和 `dismiss` 只写名字就有说法和图标，其他操作写成 `{ id, label, icon }`。没有给 `onAction` 时不显示操作。组件不会自己停止或移除什么，等宿主给出新的一份才变。

地址只认 `http`、`https` 和界面里的地方。`javascript:`、`file:` 这类只显示文字，不能点。没有给 `onVisit` 时，界面里的地方也只显示文字，因为没有人来走。要换掉认地址的规则用 `places`。

## 键盘

| 按键 | 作用 |
| --- | --- |
| ↑ ↓ | 在一列面板的标题之间移动 |
| ← → | 在标签页或小牌子之间移动 |
| 回车、空格 | 开合面板，点开小牌子 |
| Esc | 收起所在的面板，焦点回到标题。上面有菜单或正在打字时，先归它们 |

停止、继续、看最新这些按钮按下后会消失，焦点留在同一个面板里。

## 不包括什么

这里没有插件的发现、安装和配置，也不解析消息、不保存画法的登记。前者见“设置与扩展”组。说法默认是中文，用基础层的 `WordsProvider` 换语言或改几句，词表是 `displayWords`。

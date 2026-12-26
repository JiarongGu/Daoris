// 一次会话里产生的东西：过程（工具、命令、后台任务）和交付（改动、文档、表格、图片、产物）。
// 全是普通数据和回调，不认识任何厂家、账号或宿主。
import type { ToolOutput } from "../conversation/types.ts";
import type { ReactNode } from "react";
import type { CellValue } from "../data/table/types.ts";
import type { TerminalBuffer } from "../developer/core/terminal.ts";
import type { FileChange } from "../developer/core/diff.ts";
import type { Moment } from "../foundation/format.ts";
import type { MenuEntryList } from "../navigation/overlay/Menu";
import type { ShelfPeekSource } from "./shelf/PeekView.tsx";

export type { Moment } from "../foundation/format.ts";

/** 前三种是过程，其余是交付。 */
export type OutputKind =
  | "command" | "task" | "tool"
  | "change" | "document" | "report" | "sheet" | "slides" | "image" | "page" | "artifact" | "file";

/** gone 是做出来过，现在取不到了：被清理、被移走、没有权限。 */
export type OutputState = "queued" | "running" | "waiting" | "done" | "failed" | "stopped" | "gone";

/** 给出来的是全部里的哪一段。没有截短就不写。 */
export interface OutputExtent {
  unit: "line" | "row" | "page" | "item" | "byte";
  /** 现在能看到多少。 */
  shown: number;
  /** 一共多少。不知道就不写，界面会说“总数还不知道”。 */
  total?: number;
  /** 看到的是哪一头。不写时，终端输出算末尾，其余算开头。 */
  part?: "head" | "tail";
  /** 没给的那部分没有保留，载入全部也没有。 */
  dropped?: boolean;
  /** 都还在，只是太大，不能在这里全部载入。 */
  tooLarge?: boolean;
}

export interface OutputColumn {
  key: string;
  title: string;
  align?: "start" | "center" | "end";
  width?: number;
}

/** 内容本身。画法都是库里现成的部件；这些都不合适时用 custom 放自己的。 */
export type OutputContent =
  | { type: "terminal"; text?: string; /** `text` 只是末尾一截时，前面放掉了多少个字符。给了，接着变长时才接得上，停在原处不跳。 */ start?: number; /** 还在写的输出。和 text 给一个。 */ buffer?: TerminalBuffer }
  | { type: "code"; text: string; path?: string; language?: string }
  | { type: "markdown"; text: string; /** 换行就是换行，话是一句句说的。不给就按 Markdown 文件读。 */ breaks?: boolean }
  | { type: "table"; columns: readonly OutputColumn[]; rows: readonly Readonly<Record<string, CellValue>>[] }
  | { type: "image"; src: string; alt: string; width?: number; height?: number }
  | { type: "changes"; files: readonly FileChange[] }
  /** 工具交回来的查找结果和网址，照对话里的样子画。 */
  | { type: "found"; outputs: readonly ToolOutput[] }
  | { type: "custom"; render: (shown: OutputShown) => ReactNode };

/** 画内容时的处境。 */
export interface OutputShown {
  item: OutputItem;
  /** excerpt 是对话里的几行摘录，reader 是旁边的阅读区。 */
  variant: "excerpt" | "reader";
  live: boolean;
}

export interface OutputPiece {
  content: OutputContent;
  extent?: OutputExtent;
}

export interface OutputItem {
  id: string;
  /** 属于哪个会话。所有组件只认当前会话的，别的会话的不会混进来。 */
  session: string;
  /** 属于哪一次回复，对应 OutputTurn 的 id。 */
  turn: string;
  /** 对话里生成它的那一条。不写就回到这次回复的开头。 */
  entry?: string;
  /** 对应的工具调用。几次调用合成一份时，把它们都写上。 */
  call?: string | readonly string[] | undefined;
  kind: OutputKind;
  title: string;
  state: OutputState;
  /** 在后台跑，不占着回复。 */
  background?: boolean;
  /** 还在进行，但不能单独停下，例如回复里正在运行的一步：不给“停下”。 */
  stoppable?: false | undefined;
  /** 真正执行的那一行。 */
  command?: string;
  /** 完整结果放在哪里：文件路径，或者一句话。 */
  place?: string;
  /** 程序开着的地址，例如本地预览。 */
  address?: string;
  /** 此刻在做什么，一行。没有输出可以取末行时用它。 */
  now?: string;
  startedAt?: Moment;
  endedAt?: Moment;
  exitCode?: number;
  /** 没成、停下或取不到的原因，一句能给人看的话。 */
  error?: string;
  /** 一句说明，跟在种类后面，例如“12 行 · 5 列”。 */
  note?: string;
  /** 从哪里交来的，例如另一个项目的房间。同名的几件先靠它分清。这个会话自己做的不写。 */
  from?: string | undefined;
  /** 全文已经在对话里。回复下面不再列一遍，面板里照样有。 */
  told?: boolean | undefined;
  /** 字节数。 */
  size?: number;
  /** 同一样东西反复做出来时用同一个名字，新的一份会接在旧的后面。 */
  series?: string;
  version?: number;
  /** 后面还没有新的一份，但它已经不是该用的那一份了：一句原因，例如“要求改了，新版还没交回”。有了更新的一份就不再写它。 */
  outdated?: string | undefined;
  /** 改动了哪些文件。kind 是 change 时，清单里一个文件一行。 */
  changes?: readonly OutputChange[];
  /** 手上已有的内容。没有就由 onLoad 去取。 */
  content?: OutputContent;
  extent?: OutputExtent;
  /** 内容换了就给个新值，会重新取，旧的留在原处直到新的到。 */
  revision?: string | number;
  /** 还在写的，例如一直开着的命令：看着它时，隔这么多毫秒重取一次。不写就只在 `revision` 换了时取。 */
  every?: number | undefined;
  /** 缩略图地址，或自己的小图。不给时，图片用它自己，别的用这一类的图标。 */
  thumbnail?: ReactNode;
}

export interface OutputChange {
  path: string;
  added: number;
  removed: number;
}

/** 一次回复：人说了什么，后面的产出都归在它下面。 */
export interface OutputTurn {
  id: string;
  session: string;
  /** 人说的那句话，用来认出是哪一次。 */
  ask: string;
  at?: Moment;
}

/** 面板里的三组：还在后台的、交付、做过的事。 */
export type OutputSection = "background" | "delivery" | "process";

/** side 在对话旁边，float 浮在对话上，tucked 收成一小条，closed 不显示。 */
export type OutputPlacement = "side" | "float" | "tucked" | "closed";

/** 一个会话看到哪里了。能存成 JSON，下次原样回来。 */
export interface OutputsView {
  placement: OutputPlacement;
  /** 正在看哪一项。空着就是列表。 */
  reading?: string;
  /** 跟着最新的一项走。人一动手就停在当前这一项。 */
  following: boolean;
  /** 停下来时，最后一项是谁。用来数后面又有几项。 */
  mark?: string;
  /** 收起来的几组。 */
  folded: readonly OutputSection[];
  query: string;
  /** 只看某一次回复的。 */
  turn?: string;
  /** 看改动时停在哪个文件。 */
  file?: string;
  /** 看过的每一项当时的样子。 */
  seen: Readonly<Record<string, string>>;
}

export interface OutputLoadRequest {
  /** preview 够看就行；whole 是人要看完整的。 */
  part: "preview" | "whole";
  /** 组件整个撤掉、或者有了更新的请求时中止。切换会话不会中止，结果只记在自己名下。 */
  signal: AbortSignal;
}

/** 都由宿主去做。给了哪个，才有哪个按钮；返回 Promise 时按钮一直等到有结果，失败原因写在旁边。 */
export interface OutputHandlers {
  /** 取内容。没有可以预览的就给 undefined，界面会请人取回到本机看；取不到请抛出错误。 */
  onLoad?: (item: OutputItem, request: OutputLoadRequest) => Promise<OutputPiece | undefined>;
  /** 一件交付打开之前能先看到的开头。没有可看的给 undefined；不写时，手上有内容的用内容的开头。 */
  onPeek?: (item: OutputItem) => ShelfPeekSource | undefined;
  /** 回到对话里生成它的地方。那一条还没载入时返回 false。 */
  onReveal?: (item: OutputItem) => unknown;
  /** 取回：另存、下载。 */
  onSave?: (item: OutputItem) => unknown;
  /** 打开完整结果所在的地方。 */
  onOpenPlace?: (item: OutputItem) => unknown;
  /** 带回对话接着说。 */
  onQuote?: (item: OutputItem) => unknown;
  onStop?: (item: OutputItem) => unknown;
  onRetry?: (item: OutputItem) => unknown;
  /** 打开输出里写着的文件位置，或改动里的文件。 */
  onOpenFile?: (path: string, line: number | undefined, item: OutputItem) => void;
  onOpenLink?: (url: string, item: OutputItem) => void;
  /** “更多”里另外的动作。 */
  menu?: (item: OutputItem) => MenuEntryList;
}

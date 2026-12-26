/*
  桌面伴随操作要用到的数据。全是平常的数据和回调：组件只显示宿主报告的情形，再把人的决定交回去。
  截屏、读选区、放回原处、注册快捷键、打开链接都由宿主去做，这里不认识任何系统接口或厂家。
*/
import type { IconSource } from "../foundation/icon.tsx";
import type { Tone } from "../foundation/utils.ts";
import type { WorkState } from "../foundation/words.tsx";
import type { Moment } from "../foundation/format.ts";
import type { FileKind } from "../files/types.ts";
import type { Rect } from "../media/core/types.ts";
import type { AlertData } from "../operations/types.ts";

export type { Moment, Rect, Tone, WorkState };
export type { Point, Size } from "../media/core/types.ts";

/** 回调可以返回的东西。返回 Promise 时按钮忙到它结束；失败的原因显示在按下的地方。 */
export type Handled = unknown;

/* ---------------------------------------------------------------- 来源应用 */

/** changed 原文在取走之后改过；readonly 只能读；gone 窗口或文档已经不在。 */
export type SourceState = "ready" | "changed" | "readonly" | "gone";

export interface SourceApp {
  id: string;
  /** 应用的名字。 */
  name: string;
  /** 窗口或文档的标题。 */
  title?: string;
  /** 应用图标；不给就用名字的第一个字。 */
  icon?: IconSource;
  /** 1 到 8 号分类色，默认由名字算出。 */
  hue?: number;
  state?: SourceState;
}

/* ---------------------------------------------------------------- 取材 */

export type MaterialKind = "selection" | "screenshot" | "window" | "app" | "files" | "clipboard" | "link";

export interface MaterialFile {
  name: string;
  size?: number;
  kind?: FileKind;
}

/** 从桌面取来的一样东西。比附件多出来的是：从哪里来、什么时候取的、现在还准不准。 */
export interface Material {
  id: string;
  kind: MaterialKind;
  name: string;
  from?: SourceApp;
  /** 选中的文字、剪贴板里的文字、窗口里读到的文字。 */
  text?: string;
  /** 截图或窗口的缩略图。 */
  preview?: string;
  previewAlt?: string;
  files?: readonly MaterialFile[];
  /** 在桌面上的位置与大小，像素。 */
  rect?: Rect;
  /** 取了多大范围，例如“可见部分”“第 3 页”。 */
  scope?: string;
  /** stale 表示来源已经变了，手上这份是旧的。 */
  state?: "ready" | "reading" | "failed" | "stale";
  error?: string;
  /** 0 到 1。知道进度才给。 */
  progress?: number;
  takenAt?: Moment;
  /** 跟着来源走，每次发送前重新读。 */
  follow?: boolean;
  /** 能用但要知道的事，例如“只读到前 20 页”。 */
  caution?: string;
}

/** 一种取材的办法，以及它现在能不能用。 */
export interface GatherSource {
  id: string;
  kind: MaterialKind;
  label: string;
  description?: string;
  icon?: IconSource;
  /** 只显示，不监听。 */
  shortcut?: string;
  /** permission 表示系统还没有许可，按下去走 onGrant。 */
  state?: "ready" | "busy" | "permission" | "unavailable";
  /** 不能用的原因，或者需要哪一项许可。 */
  reason?: string;
}

export interface CaptureScope {
  id: string;
  label: string;
  description?: string;
  unavailable?: string;
}

/** 可以取的一个窗口或一块屏幕。数组按前后排，最前面的窗口在第一个。 */
export interface CaptureTarget {
  id: string;
  kind: "window" | "screen";
  title: string;
  app?: SourceApp;
  /** 在桌面上的位置，像素。框选时用来认出指针下面的窗口。 */
  rect?: Rect;
  preview?: string;
  /** 正在用的那个。 */
  active?: boolean;
  minimized?: boolean;
  /** 不能取的原因，例如“内容受保护”。写了仍列出来。 */
  unavailable?: string;
  /** 能取的范围：整个窗口、可见部分、当前标签页。 */
  scopes?: readonly CaptureScope[];
}

export type RegionMode = "region" | "window" | "screen";

export interface RegionPick {
  kind: RegionMode;
  rect: Rect;
  /** 点中的窗口或屏幕；拖出来的框是它主要落在的窗口。 */
  target?: CaptureTarget;
}

export type DropKind = "app" | "window" | "files" | "text" | "link";

/** 宿主报告的一次系统拖动。网页自己收不到从任务栏、窗口标题拖来的东西，要靠它。 */
export interface IncomingDrag {
  kind: DropKind;
  name?: string;
  count?: number;
  icon?: IconSource;
  /** 不收的原因。写了就画成不收。 */
  refused?: string;
}

/** 放下来的东西。 */
export interface DroppedStuff {
  apps: SourceApp[];
  files: File[];
  /** 文件夹只有名字，内容由宿主自己取。 */
  folders: string[];
  text?: string;
  link?: string;
}

/** 一直连着的应用：读到哪里、能不能写回。 */
export interface AppLink {
  app: SourceApp;
  state: "connecting" | "live" | "paused" | "failed" | "ended";
  /** 看得到什么，例如“当前文档”“选中的单元格”。 */
  scope?: string;
  readAt?: Moment;
  /** 允许把结果写回去。不写表示这个应用不支持。 */
  writable?: boolean;
  error?: string;
}

/* ---------------------------------------------------------------- 选区与改写 */

export interface SelectionAction {
  id: string;
  label: string;
  icon?: IconSource;
  description?: string;
  shortcut?: string;
  /** 不能用的原因。 */
  unavailable?: string;
}

/** changes 逐处标出改动，side 原文与结果并排，result 只看结果。 */
export type CompareView = "changes" | "side" | "result";

export interface RewriteChoice { id: string; label: string; description?: string }

export interface RewriteOption {
  id: string;
  /** 例如“译成”“语气”。 */
  label: string;
  value: string;
  choices: readonly RewriteChoice[];
}

export interface RewriteTask {
  id: string;
  label: string;
  icon?: IconSource;
  /** 默认怎么比较。翻译适合并排，改写适合逐处。 */
  compare?: CompareView;
  options?: readonly RewriteOption[];
}

export interface RewriteVersion {
  id: string;
  text: string;
  label?: string;
  state?: "running" | "done" | "stopped" | "failed";
  error?: string;
  /** 谁写的，原样显示，例如实际用上的模型。 */
  by?: string;
  /** 对这一版的一句说明。 */
  note?: string;
}

/** 采纳的结果。text 是逐处取舍、动手改过之后的全文。 */
export interface Adoption {
  version: string;
  text: string;
  /** 用了几处改动，一共几处。整版采纳时两个数相同。 */
  accepted: number;
  total: number;
  /** 自己又改过字。 */
  edited: boolean;
}

/* ---------------------------------------------------------------- 回送 */

/** 放回去的一种做法，例如替换、插在后面。 */
export interface ReturnWay {
  id: string;
  label: string;
  description?: string;
  icon?: IconSource;
  shortcut?: string;
  unavailable?: string;
}

/** 放回去走到了哪一步。由宿主报告，组件不自己宣布成功。 */
export interface ReturnDelivery {
  state: "ready" | "sending" | "sent" | "undone" | "conflict" | "failed" | "unavailable";
  /** 用的是哪一种做法。 */
  way?: string;
  error?: string;
  /** 有冲突时，来源里现在的文字。 */
  current?: string;
  /** 还能不能撤回。 */
  undoable?: boolean;
  at?: Moment;
}

/* ---------------------------------------------------------------- 会话与链接 */

export interface SessionRef {
  id: string;
  title: string;
  state?: WorkState;
  /** 属于哪个项目。 */
  project?: string;
  /** 最后一句，帮人想起停在哪里。 */
  last?: string;
  at?: Moment;
  unread?: number;
  /** 能再次回到这里的地址。 */
  link?: string;
}

/** 深链里写着的东西。 */
export interface SessionLink {
  session: string;
  message?: string;
  /** 预先写好的文字。只能放进输入框，不能自动发送。 */
  draft?: string;
  /** 从哪里来的，由发出的一方自己写，不能当作凭据。 */
  from?: string;
}

/* ---------------------------------------------------------------- 通知与托盘 */

/** 在提醒的数据上多出快捷回复与进度，同一份数据通知中心也能用。 */
export interface DesktopNotice extends AlertData {
  icon?: IconSource;
  /** 可以直接回一句。 */
  reply?: { placeholder?: string; suggestions?: readonly string[] };
  /** 0 到 1。 */
  progress?: number;
  link?: string;
}

/** 伴随入口此刻的样子，小窗把手、托盘图标和托盘面板用同一套。 */
export type CompanionStatus = "idle" | "listening" | "working" | "needs-you" | "paused" | "offline" | "trouble";

export interface TrayItem extends SessionRef {
  /** 正在做什么。 */
  description?: string;
  progress?: number;
  actions?: readonly { id: string; label: string; primary?: boolean; danger?: boolean }[];
}

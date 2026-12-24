import type { ComponentType, ReactNode } from "react";
import type { Moment } from "../foundation/format.ts";
import type { IconSource } from "../foundation/icon.tsx";
import type { Tone } from "../foundation/utils.ts";

/* ---------- 内容 ---------- */

/** 一块内容。kind 说它是什么，data 只有画它的人看得懂，所以种类没有上限。 */
export interface DisplayBlock {
  kind: string;
  data?: unknown;
  /** 同样的意思，用一句话说。没有合适的画法时先显示它。 */
  text?: string;
  /** 里面装着的块，例如一栏、一页标签。 */
  items?: readonly DisplayBlock[];
  /** 在同一层里认出自己。会增减、会换位置的块给一个，排序和展开才跟得住它；不给就按种类和先后认。 */
  key?: string;
}

/** 一行字或一个格子里放得下的值：文字、数字、是否，或者一块能画在行内的内容。 */
export type DisplayCell = string | number | boolean | null | undefined | DisplayBlock;

/* ---------- 画法 ---------- */

/** 画一块内容时拿到的东西。 */
export interface DisplayDrawing<T = unknown> {
  /** read 读出来的值。没写 read 就是原来的 data。 */
  value: T;
  block: DisplayBlock;
  /** 要画在一行字或一个格子里，不要占一整块。 */
  inline: boolean;
  /** 去一个地方。在外层的 onVisit 里处理。 */
  visit: (to: string, options?: { newWindow?: boolean }) => void;
  /** 这个地方去得了吗。去不了就别画成能点的。 */
  leads: (to: string | undefined) => to is string;
}

export interface DisplayRenderer<T = unknown> {
  /** 把 data 读成自己要的样子，读不懂就返回 undefined，这时会说明读不懂，不会留一片空白。 */
  read?: (data: unknown, block: DisplayBlock) => T | undefined;
  /** 可以是 React.lazy 的组件，没到之前先显示这块的文字。 */
  Draw: ComponentType<DisplayDrawing<T>>;
}

/** 找画法的结果。"pending" 是已经知道有，正在来。 */
export type DisplayRendererEntry = DisplayRenderer<any> | "pending" | undefined;

/** 种类到画法。放在组件外面或用 useMemo 保持引用：换一份就会重新找一遍，晚到的画法也是这样接上的。 */
export type DisplayRenderers = Readonly<Record<string, DisplayRendererEntry>> | ((kind: string) => DisplayRendererEntry);

/* ---------- 一个显示 ---------- */

/**
 * live 正在更新；idle 还接着，暂时没有新内容；done 正常结束，不会再变；
 * stopped 中途停了，内容停在那一刻；withdrawn 来源收回了，只留一行说明。
 */
export type DisplayState = "live" | "idle" | "done" | "stopped" | "withdrawn";

/** 常用的几件事只写名字，说法和图标由组件给。 */
export type DisplayActionName = "refresh" | "stop" | "resume" | "dismiss";

export interface DisplayAction {
  id: string;
  label: string;
  icon?: IconSource;
  tone?: "neutral" | "danger";
  disabled?: boolean;
  /** 补充说明；不能按时写原因。 */
  hint?: string;
}

export interface DisplayTarget {
  to: string;
  label?: string;
}

/** 某个来源此刻要给人看的一份东西。每次更新给一份新的，id 不变就在原处更新；从列表里拿掉就是撤回。 */
export interface Display {
  id: string;
  title: string;
  /** 收起时也看得见的一句话。 */
  summary?: string;
  icon?: IconSource;
  tone?: Tone;
  state?: DisplayState;
  /** 出了什么事，用一句话说。原来的内容照样留着。 */
  trouble?: string;
  updatedAt?: Moment;
  /** 谁给的。 */
  source?: { name: string; to?: string };
  /** 要放在界面的哪个位置，和 DisplaySlot 的 name 对应。 */
  slot?: string;
  /** 只属于哪个地方，例如某一次会话。不写就到处都在。 */
  place?: string;
  /** undefined 是还没给过内容，空数组是现在没有内容。 */
  blocks?: readonly DisplayBlock[];
  /** 不用分块，直接给画好的内容。和 blocks 都给时，它在前面。 */
  content?: ReactNode;
  /** 可以对它做的事。没有给 onAction 时不显示。 */
  actions?: readonly (DisplayActionName | DisplayAction)[];
  /** 与它有关的地方，放在内容末尾。 */
  target?: DisplayTarget;
}

/* ---------- 事件 ---------- */

/** 某一块在哪里：哪个显示，从外到里经过哪几块。 */
export interface DisplaySpot {
  display?: string;
  path: readonly string[];
}

export interface DisplayVisit extends DisplaySpot {
  to: string;
  /** 是网址，不是界面里的地方。 */
  outside: boolean;
  /** 按着 Ctrl（Mac 上是 ⌘）点的，或者画它的人要求另开一处。 */
  newWindow: boolean;
}

export interface DisplayActionEvent {
  display: Display;
  /** DisplayAction 的 id，或者那几个现成的名字。 */
  action: string;
}

/** unknown 没有这种画法；unread 画法读不懂这份数据；threw 画的时候出错。 */
export type DisplayProblemReason = "unknown" | "unread" | "threw";

export interface DisplayProblem extends DisplaySpot {
  reason: DisplayProblemReason;
  /** 画法之外的地方出错时没有，例如整个面板。 */
  block?: DisplayBlock;
  error?: unknown;
}

export type DisplayOpenReason = "press" | "escape";

export interface DisplayOpenChange {
  id: string;
  open: boolean;
  reason: DisplayOpenReason;
}

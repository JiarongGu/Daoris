import type { Actor, Hue, Origin, TimeInput } from "../core/types.ts";

export interface ContextShare {
  id: string;
  label: string;
  tokens: number;
  hue?: Hue;
  description?: string;
  /** 里面有几样，写在名字后面。 */
  count?: number;
  /** 点开看到的每一项，最大的在前。给了 `text` 的那一项还能再打开看原文。 */
  parts?: readonly { id: string; label: string; tokens: number; description?: string; text?: string }[];
}

/** 知道在里面、却没有单独计数的一类，例如程序自带的工具说明。只有名字，没有数字。 */
export interface ContextUncounted {
  id: string;
  label: string;
  items: readonly { id: string; label: string; description?: string }[];
}

export interface ContextUsage {
  shares: readonly ContextShare[];
  /** 另有来历的总数，例如模型服务报的。给了就以它为准，它比各项之和多出的部分单列一行。不给就是各项相加。连一项也没有，就是还没有读数。 */
  total?: number;
  /** 分项的来历。默认由本地估算。`provider` 表示服务方提供的分项，合计可能和总数不同。 */
  split?: "provider" | "estimate";
  /** 备好了、用到才加载的内容。现在不在窗口里，所以不算已用，不画进条子，也不写占比。 */
  deferred?: readonly ContextShare[];
  /** 会话内容的逐条估算，用在分项另有来历时。它和 `shares` 是同一片空间的两种数法，所以单独成段，绝不相加。 */
  contents?: readonly ContextShare[];
  uncounted?: readonly ContextUncounted[];
  /** 窗口大小；还不知道就不给。 */
  limit?: number;
  /** 留给回答的部分，不能放内容。 */
  reserved?: number;
  /** 用到多少词元时自动压缩。 */
  compactAt?: number;
  /** 总数的来历。估算值会照实标出。 */
  measured?: "provider" | "estimate";
  /** 估算只数了会话记录，程序自带的提示和工具不在里面。会照实写出来，免得看成全部。 */
  partial?: boolean;
}

export type EntryState = "in" | "summarized" | "dropped" | "queued";

export interface ContextEntry {
  id: string;
  /** 属于哪一段，对应 parts 里的 id。 */
  part: string;
  title: string;
  text?: string;
  tokens: number;
  state?: EntryState;
  pinned?: boolean;
  /** 为什么会带上它。 */
  why?: string;
  origin?: Origin;
  at?: TimeInput;
  by?: Actor;
  /** 不能移出，写明原因。 */
  locked?: string;
  /** 源头已经变了，这里还是旧的。 */
  stale?: string;
}

/** 窗口里的几段，按人会问的次序：要做什么、怎么做、学到什么、说过什么、做到哪里。 */
export interface ContextPart {
  id: string;
  label: string;
  description?: string;
}

const summed = (usage: ContextUsage) => usage.shares.reduce((sum, share) => sum + share.tokens, 0);

export const usedTokens = (usage: ContextUsage): number => usage.total ?? summed(usage);

/** 有没有读数。真的报了零也算有。 */
export const isRead = (usage: ContextUsage): boolean => usage.total !== undefined || usage.shares.length > 0;

/** 总数里没有分项的那一段用的编号。 */
export const REST = "du-rest";

/** 要画的每一段。总数比各项之和大时，差额也占着位置，单独成一段。 */
export function sharesOf(usage: ContextUsage, rest: string): readonly ContextShare[] {
  const tokens = usedTokens(usage) - summed(usage);
  return tokens > 0 ? [...usage.shares, { id: REST, label: rest, tokens }] : usage.shares;
}

/** 各项之和比总数大时，条子按这个比例收短，长度始终等于总数。 */
export const fitOf = (usage: ContextUsage): number => Math.min(1, usedTokens(usage) / Math.max(1, summed(usage)));

export type Fullness = "unknown" | "normal" | "tight" | "full";

export function fullnessOf(usage: ContextUsage): Fullness {
  if (!usage.limit || !isRead(usage)) return "unknown";
  const used = usedTokens(usage);
  const room = usage.limit - (usage.reserved ?? 0);
  if (used >= room) return "full";
  return used >= (usage.compactAt ?? room * 0.85) * 0.94 ? "tight" : "normal";
}

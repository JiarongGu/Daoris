import type { Actor, Origin, Revision, Scope, TimeInput } from "../core/types.ts";

export type MemoryKind = "preference" | "fact" | "lesson" | "rule" | "method";
export type MemoryStatus = "active" | "pending" | "questioned" | "superseded" | "withdrawn" | "expired";
/** 可信程度的来由：亲口说的、做事时看到的、推断的。 */
export type MemoryTrust = "stated" | "observed" | "inferred";

export interface Memory {
  id: string;
  text: string;
  kind: MemoryKind;
  scope: Scope;
  status?: MemoryStatus;
  trust?: MemoryTrust;
  /** 为什么记下它。 */
  reason?: string;
  /** 最直接的来源，卡片上只显示这一条。 */
  origin?: Origin;
  /** 完整的来龙去脉，从最早开始。 */
  trail?: readonly Origin[];
  revisions?: readonly Revision[];
  by?: Actor;
  createdAt?: TimeInput;
  updatedAt?: TimeInput;
  usedAt?: TimeInput;
  used?: number;
  expiresAt?: TimeInput;
  pinned?: boolean;
  /** 说法不一致的另外几条。 */
  conflicts?: readonly string[];
  /** 只读，例如组织统一下发的。 */
  locked?: boolean;
}

export const isLive = (memory: Memory): boolean => !["superseded", "withdrawn", "expired"].includes(memory.status ?? "active");

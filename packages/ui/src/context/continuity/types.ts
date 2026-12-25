import type { Actor, Origin, Scope, TimeInput } from "../core/types.ts";

export type DecisionStatus = "standing" | "proposed" | "questioned" | "superseded" | "withdrawn";

export interface Decision {
  id: string;
  /** 同一议题的决定排在一起，新的取代旧的。 */
  topic: string;
  statement: string;
  reason?: string;
  status?: DecisionStatus;
  by?: Actor;
  at: TimeInput;
  scope?: Scope;
  origin?: Origin;
  /** 当时没选的几种，和为什么没选。 */
  rejected?: readonly { text: string; reason?: string }[];
  affects?: readonly Origin[];
  /** 取代了哪一条。 */
  replaces?: string;
  /** 有疑问时写明疑问是什么。 */
  question?: string;
}

/** 说法不一致的一方。 */
export interface Claim {
  id: string;
  text: string;
  by?: Actor;
  at?: TimeInput;
  origin?: Origin;
  scope?: Scope;
  /** 是人亲口说的。 */
  stated?: boolean;
  used?: number;
}

export type ConflictAnswer =
  | { kind: "pick"; id: string; reason: string }
  | { kind: "both"; when: Readonly<Record<string, string>>; reason: string }
  | { kind: "write"; text: string; reason: string };

export interface PastAnswer { id: string; text: string; at: TimeInput; origin?: Origin }

export interface StandingAnswer {
  id: string;
  question: string;
  answer: string;
  /** 替人答过几次。 */
  used?: number;
  usedAt?: TimeInput;
  scope?: Scope;
}

export interface BriefItem {
  id: string;
  title: string;
  note?: string;
  at?: TimeInput;
  by?: Actor;
  /** 变化前后，写出来比说“有变化”清楚。 */
  from?: string;
  to?: string;
}

export type MilestoneKind = "decision" | "milestone" | "handover" | "correction" | "learned" | "started";
export interface Milestone { id: string; kind: MilestoneKind; title: string; note?: string; at: TimeInput; by?: Actor }

export type RecallKind = "conversation" | "memory" | "decision" | "knowledge" | "work";
export interface RecallHit {
  id: string;
  kind: RecallKind;
  title: string;
  /** 命中的那一段原话。 */
  text: string;
  at?: TimeInput;
  by?: Actor;
  /** 哪个项目。 */
  place?: string;
  locator?: string;
  /** 已经带进这次对话。 */
  used?: boolean;
}

import type { Moment } from "../../conversation/types.ts";

export interface Attempt {
  id: string;
  at?: Moment;
  /** 做了什么，一行。 */
  text: string;
  result: "failed" | "passed" | "unclear";
  /** 失败的样子，一行。 */
  sign?: string;
  /** 做完之后还剩几个问题。 */
  open?: number;
  description?: string;
}

/** 宿主看出来的一种原地打转。 */
export interface LoopFinding {
  kind: "same-failure" | "back-and-forth" | "no-progress";
  /** 连着几次。 */
  count: number;
  /** 构成这个判断的那几次，从早到晚。 */
  attempts: readonly string[];
  sign?: string;
}

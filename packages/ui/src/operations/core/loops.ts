// 看出一次运行是不是在原地打转。只数发生过的事，不猜原因：说法和对策由界面给人选。
import type { Moment } from "../../conversation/types.ts";

export interface Attempt {
  id: string;
  at?: Moment;
  /** 做了什么，一行。 */
  text: string;
  result: "failed" | "passed" | "unclear";
  /** 失败的样子：同一种失败给同一个字符串，比如去掉行号后的报错。 */
  sign?: string;
  /** 做完之后内容是什么样子，比如文件的摘要。用来看出改来又改回去。 */
  shape?: string;
  /** 做完之后还剩几个问题。 */
  open?: number;
  detail?: string;
}

export interface LoopFinding {
  kind: "same-failure" | "back-and-forth" | "no-progress";
  /** 连着几次。 */
  count: number;
  /** 构成这个判断的那几次，从早到晚。 */
  attempts: string[];
  sign?: string;
}

const last = <T,>(list: readonly T[], count: number) => list.slice(Math.max(0, list.length - count));

/** 从最后往前数，同一种失败连着几次。中间没有失败特征的尝试不算打断，通过才算。 */
function sameFailure(attempts: readonly Attempt[], limit: number): LoopFinding | undefined {
  const run: Attempt[] = [];
  let sign: string | undefined;
  for (let at = attempts.length - 1; at >= 0; at--) {
    const one = attempts[at]!;
    if (one.result === "passed") break;
    if (one.result !== "failed" || !one.sign) continue;
    if (sign === undefined) sign = one.sign;
    if (one.sign !== sign) break;
    run.unshift(one);
  }
  return run.length >= limit ? { kind: "same-failure", count: run.length, attempts: run.map((one) => one.id), sign } : undefined;
}

/** 内容在两个样子之间来回：甲乙甲乙。至少回到原样两次才算。 */
function backAndForth(attempts: readonly Attempt[]): LoopFinding | undefined {
  const shaped = attempts.filter((one) => one.shape !== undefined);
  const a = shaped[shaped.length - 1]?.shape, b = shaped[shaped.length - 2]?.shape;
  if (a === undefined || b === undefined || a === b) return undefined;
  let count = 0;
  while (count < shaped.length && shaped[shaped.length - 1 - count]!.shape === (count % 2 ? b : a)) count++;
  return count >= 4 ? { kind: "back-and-forth", count: Math.floor(count / 2), attempts: last(shaped, count).map((one) => one.id) } : undefined;
}

/** 一轮轮地改，剩下的问题没有变少。 */
function noProgress(attempts: readonly Attempt[], limit: number): LoopFinding | undefined {
  const counted = attempts.filter((one) => one.open !== undefined), recent = last(counted, limit + 1);
  if (recent.length <= limit || recent[recent.length - 1]!.open === 0) return undefined;
  const least = Math.min(...recent.slice(1).map((one) => one.open!));
  return least >= recent[0]!.open! ? { kind: "no-progress", count: limit, attempts: recent.map((one) => one.id) } : undefined;
}

/** 三种打转里最确凿的一种；没有就是 undefined。limit 是连着几次才算。 */
export function findLoop(attempts: readonly Attempt[], { limit = 3 }: { limit?: number } = {}): LoopFinding | undefined {
  return backAndForth(attempts) ?? sameFailure(attempts, limit) ?? noProgress(attempts, limit);
}

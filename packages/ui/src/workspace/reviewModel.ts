import type { Person, TimeInput } from "./types.ts";

export type Verdict = "approve" | "changes" | "reject" | "abstain";

export interface Reviewer {
  person: Person;
  /** 必须由他表态；没有他的通过，整体不算通过。 */
  required?: boolean;
  verdict?: Verdict;
  comment?: string;
  at?: TimeInput;
  /** 表态之后内容又改过。过期的表态不再计入。 */
  stale?: boolean;
}

/** all：没有弃权的人都通过；count：至少几人通过；any：有一人通过即可。 */
export type ReviewPolicy = { kind: "all" } | { kind: "count"; count: number } | { kind: "any" };

export interface ReviewSummary {
  state: "waiting" | "approved" | "changes" | "rejected" | "unreachable";
  approvals: number;
  needed: number;
  /** 还没有有效表态的人。 */
  waiting: Reviewer[];
  /** 用一句话说清为什么是这个结论。 */
  reason: string;
}

/** 从各人的表态得出整体结论。否决优先于要求修改，要求修改优先于通过。 */
export function summarizeReview(reviewers: readonly Reviewer[], policy: ReviewPolicy = { kind: "all" }): ReviewSummary {
  const valid = reviewers.filter((reviewer) => reviewer.verdict && !reviewer.stale);
  const waiting = reviewers.filter((reviewer) => !reviewer.verdict || reviewer.stale);
  const names = (list: readonly Reviewer[]) => list.map((reviewer) => reviewer.person.name).join("、");
  const by = (verdict: Verdict) => valid.filter((reviewer) => reviewer.verdict === verdict);
  const approvals = by("approve").length;
  const needed = policy.kind === "count" ? Math.max(1, policy.count) : policy.kind === "any" ? 1 : Math.max(1, reviewers.length - by("abstain").length);
  const result = (state: ReviewSummary["state"], reason: string): ReviewSummary => ({ state, approvals, needed, waiting, reason });

  if (reviewers.length === 0) return result("waiting", "还没有指定审核人");
  if (by("reject").length > 0) return result("rejected", `${names(by("reject"))}否决`);
  if (by("changes").length > 0) return result("changes", `${names(by("changes"))}要求修改`);
  const requiredLeft = waiting.filter((reviewer) => reviewer.required);
  const requiredAbstained = by("abstain").filter((reviewer) => reviewer.required);
  if (requiredAbstained.length > 0) return result("unreachable", `必须表态的${names(requiredAbstained)}弃权了，需要换人`);
  if (approvals + waiting.length < needed) return result("unreachable", `还需要 ${needed - approvals} 人通过，但只剩 ${waiting.length} 人没表态`);
  if (approvals >= needed && requiredLeft.length === 0) return result("approved", `${approvals} 人通过`);
  if (requiredLeft.length > 0) return result("waiting", `等${names(requiredLeft)}表态`);
  return result("waiting", `还差 ${needed - approvals} 人通过`);
}

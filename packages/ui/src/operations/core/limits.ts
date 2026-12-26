// 一个账号的几个额度窗口。紧不紧、撑不撑得到重置由宿主说，这里只挑出该先说的那个。
import type { Moment } from "../../conversation/types.ts";
import { moment } from "./time.ts";

export interface LimitWindow {
  id: string;
  /** “5 小时”“每周”。 */
  label: string;
  /** 1 是用满，超过 1 照实写。读不到就不写，不要写成 0。 */
  used?: number;
  /** 来源不按百分比报时，它自己的写法，例如“使用率 0.89”。 */
  value?: string;
  /** 宿主的结论：宽裕、快用完、用完了。不给就只摆用量，不说紧不紧。 */
  level?: Exclude<LimitLevel, "unknown">;
  /** 来源怎么说现在的情况，写在名字旁边。不给就按 level 说。 */
  state?: string;
  resetsAt?: Moment;
  /** 时间走到窗口的几成，0 到 1。 */
  elapsed?: number;
  /** 照现在的用法，哪一刻用完。撑得到重置就不写。 */
  runsOutAt?: Moment;
  /** 只限某个型号时写上。 */
  scope?: string;
  /** 具体数字：“1,240 / 5,000 次”。 */
  figure?: string;
  /** 什么时候读到的。 */
  readAt?: Moment;
}

export interface AccountData {
  id: string;
  maker: string;
  /** 套餐或账号的叫法。不要放邮箱这类私人信息。 */
  plan?: string;
  windows: readonly LimitWindow[];
  state?: "ok" | "unknown" | "signed-out";
  checkedAt?: Moment;
  /** 额度用完后另外付费的部分。 */
  extra?: { on: boolean; figure?: string; used?: number; level?: Exclude<LimitLevel, "unknown"> };
  /** 正在用它的运行有几个。 */
  using?: number;
}

export type LimitLevel = "clear" | "close" | "spent" | "unknown";

/** 过了重置时刻的旧读数不能再当真。 */
export const isOver = (window: LimitWindow, now: number): boolean => {
  const at = moment(window.resetsAt);
  return at !== undefined && at <= now;
};

/** 有没有读到用量。真的报了零也算有。 */
export const isRead = (window: LimitWindow): window is LimitWindow & { used: number } => window.used !== undefined && Number.isFinite(window.used);

export const levelOf = (window: LimitWindow, now: number): LimitLevel => isOver(window, now) ? "unknown" : window.level ?? (isRead(window) ? "clear" : "unknown");

/** 一个账号里最紧的那个窗口，它决定现在还能不能用。 */
export function tightest(account: AccountData, now: number): LimitWindow | undefined {
  const order: Record<LimitLevel, number> = { unknown: 0, clear: 1, close: 2, spent: 3 };
  const weight = (window: LimitWindow) => order[levelOf(window, now)];
  // 先比结论，再比用量：来源说用完的那个，即使没报用量也排在前面。
  return account.windows
    .filter((window) => levelOf(window, now) !== "unknown")
    .reduce<LimitWindow | undefined>((most, window) => (!most || weight(window) > weight(most) || weight(window) === weight(most) && (window.used ?? 0) > (most.used ?? 0) ? window : most), undefined);
}

export function accountLevel(account: AccountData, now: number): LimitLevel {
  if (account.state === "signed-out" || account.state === "unknown") return "unknown";
  const window = tightest(account, now);
  return window ? levelOf(window, now) : "unknown";
}

/** 全部用完的窗口都重置之后才能再用，所以取最晚的那个。 */
export function freeAt(account: AccountData, now: number): number | undefined {
  const spent = account.windows.filter((window) => levelOf(window, now) === "spent").map((window) => moment(window.resetsAt));
  return spent.length && spent.every((at) => at !== undefined) ? Math.max(...(spent as number[])) : undefined;
}

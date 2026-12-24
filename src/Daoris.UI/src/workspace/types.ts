/** 回调可以同步返回，也可以返回 Promise；返回 Promise 时组件显示进行中，拒绝时显示失败并保留输入。 */
export type Awaitable<T = void> = T | Promise<T>;

/** ISO 字符串、毫秒数或 Date。只有日期的字符串（2026-12-25）按本地当天理解，不会因时区差一天。 */
export type TimeInput = string | number | Date;

/** foundation 的八个分类色，只用来区分，不表达好坏。 */
export type Hue = 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8;

export type PersonKind = "human" | "agent" | "team";
export type Presence = "online" | "busy" | "away" | "offline";

export interface Person {
  id: string;
  name: string;
  /** 职责或身份，例如「策展」「文案」。 */
  role?: string;
  /** 人为圆形头像，智能体与小组为圆角方形；默认 human。 */
  kind?: PersonKind;
  avatarUrl?: string;
  presence?: Presence;
  /** 不给时按 id 固定算出一个。 */
  hue?: Hue;
  /** 额外的可搜索词，例如拼音、别名。 */
  keywords?: readonly string[];
}

export type Tone = "neutral" | "accent" | "success" | "warning" | "danger" | "info";
export type Size = "sm" | "md" | "lg";

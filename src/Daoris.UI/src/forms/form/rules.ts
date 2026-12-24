import { countText } from "../core/base.ts";

export interface Issue {
  /** error 挡住提交；warning 只提醒 */
  level: "error" | "warning";
  message: string;
}

export interface RuleContext<T> {
  values: T;
  path: string;
  /** 又改了一次时会中止，异步检查应该把它传给请求 */
  signal: AbortSignal;
}

export type RuleResult = string | Issue | null | undefined | false;
export type Rule<V = unknown, T = unknown> = (value: V, context: RuleContext<T>) => RuleResult | Promise<RuleResult>;

export function isBlank(value: unknown): boolean {
  if (value === null || value === undefined || value === "" || value === false) return true;
  if (typeof value === "string") return value.trim() === "";
  if (typeof value === "number") return Number.isNaN(value);
  if (!Array.isArray(value)) return false;
  // 富文本的“空”是一段没有字的正文
  return value.every((item) => typeof item === "object" && item !== null && "pieces" in item && item.type !== "divider" && item.type !== "picture"
    && Array.isArray(item.pieces) && item.pieces.every((piece: { text?: string }) => piece.text !== undefined && piece.text.trim() === ""));
}

/** 除了 required，其余规则都放过空值：空不空是 required 一个人的事。 */
const filled = <V,>(test: (value: V) => RuleResult): Rule<any, any> => (value) => (isBlank(value) ? null : test(value as V));

export const required = (message = "请填写这一项"): Rule<any, any> => (value) => (isBlank(value) ? message : null);

export const minLength = (limit: number, message = `至少 ${limit} 个字`): Rule<any, any> =>
  filled<string>((value) => (countText(value) < limit ? message : null));

export const maxLength = (limit: number, message = `不超过 ${limit} 个字`): Rule<any, any> =>
  filled<string>((value) => (countText(value) > limit ? message : null));

export const minItems = (limit: number, message = `至少选 ${limit} 项`): Rule<any, any> =>
  (value) => (Array.isArray(value) && value.length < limit ? message : null);

export const maxItems = (limit: number, message = `最多选 ${limit} 项`): Rule<any, any> =>
  (value) => (Array.isArray(value) && value.length > limit ? message : null);

export const between = (low: number, high: number, message = `填写 ${low} 到 ${high} 之间的数`): Rule<any, any> =>
  filled<number>((value) => (value < low || value > high ? message : null));

export const pattern = (shape: RegExp, message = "格式不对"): Rule<any, any> =>
  filled<string>((value) => (new RegExp(shape.source, shape.flags.replace(/[gy]/g, "")).test(value) ? null : message));

export const email = (message = "邮箱地址不完整，例如 name@example.com"): Rule<any, any> =>
  pattern(/^[^\s@]+@[^\s@]+\.[^\s@.]{2,}$/, message);

export const webAddress = (message = "填写 http 或 https 开头的完整地址"): Rule<any, any> =>
  filled<string>((value) => {
    try {
      const { protocol, hostname } = new URL(value);
      return /^https?:$/.test(protocol) && hostname ? null : message;
    } catch {
      return message;
    }
  });

export const sameAs = <T,>(other: (values: T) => unknown, message = "两次填写不一致"): Rule<any, T> =>
  (value, { values }) => (isBlank(value) || Object.is(value, other(values)) ? null : message);

/** 把一条规则降为提醒：照样显示，但不挡提交。 */
export const advise = <V, T>(rule: Rule<V, T>): Rule<V, T> => (value, context) => {
  const soften = (found: RuleResult): RuleResult =>
    found ? { level: "warning", message: typeof found === "string" ? found : found.message } : null;
  const found = rule(value, context);
  return found instanceof Promise ? found.then(soften) : soften(found);
};

/** 满足条件才检查。 */
export const when = <V, T>(test: (values: T) => boolean, rule: Rule<V, T>): Rule<V, T> =>
  (value, context) => (test(context.values) ? rule(value, context) : null);

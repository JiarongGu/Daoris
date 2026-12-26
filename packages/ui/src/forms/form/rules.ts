import { countText } from "../core/base.ts";
import type { FormsWords } from "../core/words.tsx";

/** 自己写一句，或者从词表里取，跟着界面的语言走。 */
export type Message = string | ((words: FormsWords) => string);
export const messageIn = (message: Message, words: FormsWords): string => (typeof message === "string" ? message : message(words));

export interface Issue {
  /** error 挡住提交；warning 只提醒 */
  level: "error" | "warning";
  message: Message;
}

export interface RuleContext<T> {
  values: T;
  path: string;
  /** 又改了一次时会中止，异步检查应该把它传给请求 */
  signal: AbortSignal;
}

export type RuleResult = Message | Issue | null | undefined | false;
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

export const required = (message: Message = (w) => w.rules.required): Rule<any, any> => (value) => (isBlank(value) ? message : null);

export const minLength = (limit: number, message: Message = (w) => w.rules.minLength(limit)): Rule<any, any> =>
  filled<string>((value) => (countText(value) < limit ? message : null));

export const maxLength = (limit: number, message: Message = (w) => w.rules.maxLength(limit)): Rule<any, any> =>
  filled<string>((value) => (countText(value) > limit ? message : null));

export const minItems = (limit: number, message: Message = (w) => w.rules.minItems(limit)): Rule<any, any> =>
  (value) => (Array.isArray(value) && value.length < limit ? message : null);

export const maxItems = (limit: number, message: Message = (w) => w.rules.maxItems(limit)): Rule<any, any> =>
  (value) => (Array.isArray(value) && value.length > limit ? message : null);

export const between = (low: number, high: number, message: Message = (w) => w.rules.between(low, high)): Rule<any, any> =>
  filled<number>((value) => (value < low || value > high ? message : null));

export const pattern = (shape: RegExp, message: Message = (w) => w.rules.pattern): Rule<any, any> =>
  filled<string>((value) => (new RegExp(shape.source, shape.flags.replace(/[gy]/g, "")).test(value) ? null : message));

export const email = (message: Message = (w) => w.rules.email): Rule<any, any> =>
  pattern(/^[^\s@]+@[^\s@]+\.[^\s@.]{2,}$/, message);

export const webAddress = (message: Message = (w) => w.rules.webAddress): Rule<any, any> =>
  filled<string>((value) => {
    try {
      const { protocol, hostname } = new URL(value);
      return /^https?:$/.test(protocol) && hostname ? null : message;
    } catch {
      return message;
    }
  });

export const sameAs = <T,>(other: (values: T) => unknown, message: Message = (w) => w.rules.sameAs): Rule<any, T> =>
  (value, { values }) => (isBlank(value) || Object.is(value, other(values)) ? null : message);

/** 把一条规则降为提醒：照样显示，但不挡提交。 */
export const advise = <V, T>(rule: Rule<V, T>): Rule<V, T> => (value, context) => {
  const soften = (found: RuleResult): RuleResult =>
    found ? { level: "warning", message: typeof found === "object" && "message" in found ? found.message : found } : null;
  const found = rule(value, context);
  return found instanceof Promise ? found.then(soften) : soften(found);
};

/** 满足条件才检查。 */
export const when = <V, T>(test: (values: T) => boolean, rule: Rule<V, T>): Rule<V, T> =>
  (value, context) => (test(context.values) ? rule(value, context) : null);

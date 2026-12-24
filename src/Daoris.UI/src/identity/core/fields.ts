// 字段的初始值、显示条件和检查。不碰界面，宿主也可以拿去在提交前再查一遍。
import type { FieldSpec, FieldValues, Pair } from "./types.ts";

export interface FieldMessages {
  required: string;
  badUrl: string;
  badNumber: (min: number | undefined, max: number | undefined) => string;
  badPattern: string;
  pairNames: string;
}

export const isPairs = (value: unknown): value is readonly Pair[] => Array.isArray(value) && value.every((one) => typeof one === "object" && one !== null && "name" in one);

export function startingValues(fields: readonly FieldSpec[], values: FieldValues = {}): FieldValues {
  const out: Record<string, unknown> = { ...values };
  for (const field of fields) {
    if (out[field.id] !== undefined || field.saved !== undefined) continue;
    const initial = field.initial ?? (field.kind === "switch" ? false : field.kind === "pairs" || field.kind === "lines" ? [] : undefined);
    if (initial !== undefined) out[field.id] = initial;
  }
  return out;
}

export function shownFields(fields: readonly FieldSpec[], values: FieldValues): FieldSpec[] {
  const shown = new Set<string>(), known = new Set(fields.map((field) => field.id));
  // 条件可以一层套一层：上一层没出现，下一层也不出现。
  for (let more = true; more;) {
    more = false;
    for (const field of fields) {
      if (shown.has(field.id)) continue;
      const { when } = field;
      if (when && (known.has(when.field) && !shown.has(when.field) || values[when.field] !== when.is)) continue;
      shown.add(field.id);
      more = true;
    }
  }
  return fields.filter((field) => shown.has(field.id));
}

const blank = (value: unknown) => value === undefined || value === null || typeof value === "string" && value.trim() === "" || Array.isArray(value) && value.length === 0;

/** 只认带主机的 http 与 https 地址。 */
export function isWebAddress(text: string): boolean {
  try {
    const { protocol, hostname } = new URL(text.trim());
    return (protocol === "https:" || protocol === "http:") && hostname !== "";
  } catch {
    return false;
  }
}

export function checkField(field: FieldSpec, values: FieldValues, say: FieldMessages): string | undefined {
  const value = values[field.id];
  if (blank(value)) return field.required && !(field.saved !== undefined && value === undefined) ? say.required : field.check?.(value, values);
  if (field.kind === "url" && !isWebAddress(String(value))) return say.badUrl;
  if (field.kind === "number") {
    const number = Number(value);
    if (Number.isNaN(number) || number < (field.min ?? -Infinity) || number > (field.max ?? Infinity)) return say.badNumber(field.min, field.max);
  }
  if (field.kind === "pairs" && isPairs(value)) {
    const names = value.map((pair) => pair.name.trim());
    if (names.some((name) => !name) || new Set(names).size < names.length) return say.pairNames;
  }
  if (field.pattern && typeof value === "string" && !new RegExp(`^(?:${field.pattern})$`, "u").test(value.trim())) return field.patternHint ?? say.badPattern;
  return field.check?.(value, values);
}

export function checkFields(fields: readonly FieldSpec[], values: FieldValues, say: FieldMessages): Record<string, string> {
  const problems: Record<string, string> = {};
  for (const field of shownFields(fields, values)) {
    const problem = field.managed ? undefined : checkField(field, values, say);
    if (problem) problems[field.id] = problem;
  }
  return problems;
}

/** 交出去的值：没出现的不带，文字去掉首尾空白。 */
export function givenValues(fields: readonly FieldSpec[], values: FieldValues): FieldValues {
  return Object.fromEntries(shownFields(fields, values).filter((field) => values[field.id] !== undefined)
    .map((field) => { const value = values[field.id]; return [field.id, typeof value === "string" && field.kind !== "area" ? value.trim() : value]; }));
}

/** 存好之后把密钥从草稿里抹掉，只留“有一个存好的”。界面不必一直拿着原文。 */
export const forgetSecrets = (fields: readonly FieldSpec[], values: FieldValues): FieldValues => ({
  ...values,
  ...Object.fromEntries(fields.flatMap<[string, Pair[] | undefined]>((field) => {
    const value = values[field.id];
    if (field.kind === "secret") return [[field.id, undefined]];
    return field.kind === "pairs" && isPairs(value) ? [[field.id, value.map((pair) => (pair.secret ? { ...pair, value: undefined } : pair))]] : [];
  })),
});

import { useMemo } from "react";
import { startOfDay } from "../../foundation/format.ts";
import { type IconSource } from "../../foundation/icon.tsx";
import { newId } from "../../foundation/utils.ts";
import { addDays, dayKey, formatDate, formatNumber } from "../core/format.ts";
import type { DataColor } from "../core/palette.ts";
import type { DataWords } from "../core/words.tsx";

export type FilterKind = "text" | "number" | "choice" | "date" | "flag";
export type FilterOp = "contains" | "lacks" | "is" | "starts" | "min" | "max" | "between" | "any" | "not" | "within" | "since" | "until" | "empty" | "filled";
/** 日期存成 2026-12-22，区间存成 [从, 到]，缺一端写 null。整条规则可以直接存成 JSON。 */
export type FilterValue = string | number | boolean | null | readonly string[] | readonly [number | null, number | null] | readonly [string | null, string | null];

export interface FilterRule { id: string; field: string; op: FilterOp; value: FilterValue }
export interface FilterOption { value: string; label: string; color?: DataColor; icon?: IconSource }

export interface FilterField<Row = unknown> {
  key: string;
  label: string;
  kind: FilterKind;
  /** 一行里可以有多个取值，如标签；命中其中之一就算。 */
  value: (row: Row) => string | number | boolean | Date | null | undefined | readonly string[];
  /** 不给就从数据里收集。 */
  options?: readonly FilterOption[];
  format?: (value: number) => string;
  icon?: IconSource;
}

export const opsOf: Record<FilterKind, readonly FilterOp[]> = {
  text: ["contains", "lacks", "is", "starts", "empty", "filled"],
  number: ["between", "min", "max", "is", "empty", "filled"],
  choice: ["any", "not", "empty", "filled"],
  date: ["within", "between", "since", "until", "empty", "filled"],
  flag: ["is"],
};


export function newRule(field: Pick<FilterField, "key" | "kind">, op: FilterOp = opsOf[field.kind][0]!): FilterRule {
  return { id: newId("filter"), field: field.key, op, value: startValue(field.kind, op) };
}

export function startValue(kind: FilterKind, op: FilterOp): FilterValue {
  if (op === "empty" || op === "filled") return null;
  if (kind === "choice") return [];
  if (kind === "flag") return true;
  if (kind === "text") return "";
  if (op === "between") return [null, null];
  return op === "within" ? 7 : null;
}

/** 还没填完的规则不起作用，编辑到一半时结果不会闪成空。 */
export function isComplete(rule: FilterRule): boolean {
  if (rule.op === "empty" || rule.op === "filled") return true;
  if (Array.isArray(rule.value)) return rule.value.some((item) => item !== null && item !== "");
  return rule.value !== null && rule.value !== "";
}

type Test = (value: unknown) => boolean;
const missing = (value: unknown) => value === null || value === undefined || value === "" || (Array.isArray(value) && value.length === 0);

function dateTest(rule: FilterRule, now: number): (time: number) => boolean {
  if (rule.op === "within") { const from = addDays(startOfDay(now), 1 - Number(rule.value)); const to = addDays(startOfDay(now), 1); return (time) => time >= from && time < to; }
  const [a, b] = rule.op === "between" ? rule.value as [string | null, string | null] : rule.op === "since" ? [rule.value as string, null] : [null, rule.value as string];
  const from = a ? startOfDay(a) : -Infinity, to = b ? addDays(startOfDay(b), 1) : Infinity;
  return (time) => time >= from && time < to;
}

function testOf(field: FilterField<never>, rule: FilterRule, now: number): Test {
  if (rule.op === "empty") return missing;
  if (rule.op === "filled") return (value) => !missing(value);
  switch (field.kind) {
    case "choice": {
      const wanted = new Set(rule.value as readonly string[]);
      const hit = (value: unknown) => Array.isArray(value) ? value.some((item) => wanted.has(item)) : wanted.has(String(value));
      return rule.op === "not" ? (value) => !hit(value) : hit;
    }
    case "flag": return (value) => Boolean(value) === rule.value;
    case "number": {
      const [low, high] = rule.op === "between" ? rule.value as [number | null, number | null] : rule.op === "min" ? [Number(rule.value), null] : rule.op === "max" ? [null, Number(rule.value)] : [Number(rule.value), Number(rule.value)];
      return (value) => typeof value === "number" && value >= (low ?? -Infinity) && value <= (high ?? Infinity);
    }
    case "date": {
      const inside = dateTest(rule, now);
      return (value) => !missing(value) && inside(value instanceof Date ? value.getTime() : new Date(value as string | number).getTime());
    }
    default: {
      const wanted = String(rule.value).trim().toLowerCase();
      return (value) => {
        const text = String(value ?? "").toLowerCase();
        return rule.op === "contains" ? text.includes(wanted) : rule.op === "lacks" ? !text.includes(wanted) : rule.op === "starts" ? text.startsWith(wanted) : text === wanted;
      };
    }
  }
}

export interface FilterInput<Row> {
  rows: readonly Row[];
  fields: readonly FilterField<Row>[];
  rules: readonly FilterRule[];
  query?: string;
  /** 搜索看哪些字，默认所有文字与选项字段。空格隔开的几个词要都出现。 */
  searchText?: (row: Row) => string;
  now?: number;
}

export function filterRows<Row>({ rows, fields, rules, query = "", searchText, now = Date.now() }: FilterInput<Row>, except?: string): readonly Row[] {
  const steps = rules.filter((rule) => isComplete(rule) && rule.field !== except).flatMap((rule) => {
    const field = fields.find((item) => item.key === rule.field);
    if (!field) return [];
    const test = testOf(field as FilterField<never>, rule, now);
    return [(row: Row) => test(field.value(row))];
  });
  const terms = query.trim().toLowerCase().split(/\s+/u).filter(Boolean);
  if (terms.length) {
    const read = searchText ?? ((row: Row) => fields.filter((field) => field.kind === "text" || field.kind === "choice").map((field) => {
      const value = field.value(row);
      const names = (Array.isArray(value) ? value : [value]) as unknown[];
      return names.map((name) => field.options?.find((option) => option.value === name)?.label ?? String(name ?? "")).join(" ");
    }).join(" "));
    steps.push((row) => { const text = read(row).toLowerCase(); return terms.every((term) => text.includes(term)); });
  }
  return steps.length ? rows.filter((row) => steps.every((step) => step(row))) : rows;
}

export interface FacetValue extends FilterOption { count: number }

export interface FilterResult<Row> {
  rows: readonly Row[];
  /** 某个字段各取值还剩多少条。不计这个字段自己的条件，所以看得到换一个会怎样。 */
  facet: (field: string) => FacetValue[];
  /** 某个数字或日期字段在其他条件下的全部数值，给分布图用。 */
  values: (field: string) => number[];
  active: boolean;
}

export function useFilters<Row>(input: FilterInput<Row>): FilterResult<Row> {
  const { rows, fields, rules, query, searchText, now } = input;
  return useMemo(() => {
    const facets = new Map<string, FacetValue[]>();
    const others = (key: string) => rules.some((rule) => rule.field === key) ? filterRows(input, key) : result;
    const result = filterRows(input);
    return {
      rows: result,
      active: Boolean(query?.trim()) || rules.some(isComplete),
      facet(key) {
        const known = facets.get(key);
        if (known) return known;
        const field = fields.find((item) => item.key === key);
        if (!field) return [];
        const counts = new Map<string, number>(field.options?.map((option) => [option.value, 0]));
        // 数据里有、但当前条件下一条不剩的取值也留着，显示 0。
        if (!field.options) for (const row of rows) for (const value of [field.value(row)].flat()) if (!missing(value)) counts.set(String(value), 0);
        for (const row of others(key)) for (const value of [field.value(row)].flat()) if (!missing(value)) counts.set(String(value), (counts.get(String(value)) ?? 0) + 1);
        const list = [...counts].map(([value, count]) => ({ ...(field.options?.find((option) => option.value === value) ?? { value, label: value }), count }));
        if (!field.options) list.sort((a, b) => b.count - a.count || a.label.localeCompare(b.label));
        facets.set(key, list);
        return list;
      },
      values(key) {
        const field = fields.find((item) => item.key === key);
        return field ? others(key).flatMap((row) => { const value = field.value(row); return typeof value === "number" ? [value] : value instanceof Date ? [value.getTime()] : []; }) : [];
      },
    };
    // input 每次都是新对象，逐项比较它的内容。
  }, [rows, fields, rules, query, searchText, now]);
}

/** 一条规则说成人话，拆成名字和内容两段，方便分别着色。 */
export function describeRule(rule: FilterRule, field: FilterField<never> | undefined, w: DataWords & { locale: string }, options?: readonly FilterOption[]): { name: string; text: string } {
  const name = field?.label ?? rule.field, op = w.opsShort[rule.op] ?? "";
  if (rule.op === "empty" || rule.op === "filled") return { name, text: op };
  if (!isComplete(rule)) return { name, text: "…" };
  const number = (value: number) => field?.format?.(value) ?? formatNumber(value, {}, w.locale);
  const day = (value: string) => value === dayKey(Date.now()) ? w.today : formatDate(value, "day", w.locale);
  let text: string;
  if (field?.kind === "choice") {
    const labels = (rule.value as readonly string[]).map((value) => (field.options ?? options)?.find((option) => option.value === value)?.label ?? value);
    const join = w.locale.startsWith("zh") ? "、" : ", ";
    text = labels.length > 2 ? `${labels.slice(0, 2).join(join)} +${labels.length - 2}` : labels.join(join);
  } else if (field?.kind === "flag") text = rule.value ? w.yes : w.no;
  else if (rule.op === "within") text = Number(rule.value) === 1 ? w.today : w.lastDays(Number(rule.value));
  else if (rule.op === "between") {
    const [low, high] = rule.value as readonly [number | string | null, number | string | null];
    const say = (value: number | string) => typeof value === "number" ? number(value) : day(value);
    text = low === null ? `≤ ${say(high!)}` : high === null ? `≥ ${say(low)}` : `${say(low)} – ${say(high)}`;
  } else if (field?.kind === "number") text = number(Number(rule.value));
  else if (field?.kind === "date") text = day(String(rule.value));
  else text = `“${String(rule.value)}”`;
  return { name, text: op ? `${op} ${text}` : text };
}

/** 换一个字段的条件：有就改，没有就加，空了就去掉。图表和分面点选都用它。 */
export function setRule(rules: readonly FilterRule[], field: Pick<FilterField, "key" | "kind">, op: FilterOp, value: FilterValue): FilterRule[] {
  const old = rules.find((rule) => rule.field === field.key && (rule.op === op || rule.op === opsOf[field.kind][0]));
  const next: FilterRule = { id: old?.id ?? newId("filter"), field: field.key, op, value };
  if (!isComplete(next)) return rules.filter((rule) => rule !== old);
  return old ? rules.map((rule) => rule === old ? next : rule) : [...rules, next];
}

/** 选项字段里加上或去掉一个取值。 */
export function toggleChoice(rules: readonly FilterRule[], field: Pick<FilterField, "key" | "kind">, value: string): FilterRule[] {
  const now = choiceOf(rules, field.key);
  return setRule(rules, field, "any", now.includes(value) ? now.filter((item) => item !== value) : [...now, value]);
}

export const choiceOf = (rules: readonly FilterRule[], field: string): readonly string[] => {
  const rule = rules.find((item) => item.field === field && item.op === "any");
  return Array.isArray(rule?.value) ? rule.value as readonly string[] : [];
};

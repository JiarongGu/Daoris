/* 上百个模型怎么找、怎么排。只算，不画，也不认识任何厂家。 */
import { fold, joinRanges, pinyinInitials, type TextRange } from "../../foundation/search.ts";
import type { EffortOption, ModelMaker, ModelOption } from "../types.ts";

const separator = /[\s\-_/.:·]/;
const digit = /\d/;
/** 夹在两个数字之间的分隔。 */
const point = "\u0001";

interface Squashed {
  text: string;
  /** 每个字在原文里的位置。 */
  at: number[];
}

/**
 * 空格、横线、点和斜线写不写都一样，“gpt5”找得到“GPT-5”。两个数字之间留一个记号，
 * “4.5”找得到“4-5”，却不会把“5.1”接成“51”。
 */
function squash(text: string): Squashed {
  const folded = fold(text), at: number[] = [];
  let out = "";
  for (let i = 0; i < folded.length; i++) {
    const char = folded[i]!;
    if (!separator.test(char)) { out += char; at.push(i); continue; }
    let next = i + 1;
    while (next < folded.length && separator.test(folded[next]!)) next++;
    if (digit.test(out.at(-1) ?? "") && digit.test(folded[next] ?? "")) { out += point; at.push(i); }
    i = next - 1;
  }
  return { text: out, at };
}

interface Known { model: ModelOption; order: number; name: Squashed; initials: Squashed | undefined; id: string; maker: string[]; rest: string }

const known = new WeakMap<readonly ModelOption[], Known[]>();

/** 一份名单只整理一次，名单换了再重来。 */
function read(models: readonly ModelOption[]): Known[] {
  let kept = known.get(models);
  if (!kept) {
    kept = models.map((model, order) => ({
      model, order, name: squash(model.name), initials: /[\u4e00-\u9fff]/.test(model.name) ? squash(pinyinInitials(model.name)) : undefined, id: squash(model.code ?? model.id).text,
      maker: model.maker ? [squash(model.maker).text, squash(pinyinInitials(model.maker)).text] : [],
      rest: squash([model.description, ...model.tags ?? [], ...model.features ?? []].filter(Boolean).join("\n")).text,
    }));
    known.set(models, kept);
  }
  return kept;
}

function inName({ text, at }: Squashed, original: string, term: string): { score: number; range: TextRange } | undefined {
  // 同一个词出现几次时，取最好的那一次：词首的，再是小版本号的，再是词中间的。要“4”，4.1 在 5.4 前面。
  let best: { score: number; range: TextRange } | undefined;
  for (let from = text.indexOf(term); from >= 0; from = text.indexOf(term, from + 1)) {
    const start = at[from]!, place = text[from - 1] === point ? 80 : start === 0 || separator.test(original[start - 1]!) ? 100 : 70;
    const score = place + (term.length === text.length ? 30 : 0);
    if (!best || score > best.score) best = { score, range: [start, at[from + term.length - 1]! + 1] };
    if (place === 100) break;
  }
  return best;
}

/** “opus5”这样省着写的：前面是名字或厂家的开头，后面是大版本号，两处都要落在词首。 */
function abridged({ name, model, maker }: Known, term: string): TextRange[] | undefined {
  const [, word, version] = /^(\D{2,})(\d.*)$/.exec(term) ?? [];
  if (!word || !version) return undefined;
  const called = inName(name, model.name, word), numbered = inName(name, model.name, version);
  if (!numbered || numbered.score < 100) return undefined;
  return called && called.score >= 100 ? [called.range, numbered.range] : maker.some(one => one.startsWith(word)) ? [numbered.range] : undefined;
}

export interface ModelHit { model: ModelOption; ranges: readonly TextRange[] }

/** 每个词都要找到：先看名字，再看厂家的写法、厂家，最后是说明和能力。一样好的，能用的在前，不常用的在后，其余按原来的次序。 */
export function findModels(models: readonly ModelOption[], query: string): ModelHit[] {
  const terms = query.split(/\s+/).map(word => squash(word).text).filter(Boolean);
  if (!terms.length) return models.map(model => ({ model, ranges: [] }));
  const hits: (ModelHit & { score: number; order: number })[] = [];
  for (const one of read(models)) {
    const { model, order, name, initials, id, maker, rest } = one;
    let score = 0;
    const ranges: TextRange[] = [];
    const every = terms.every(term => {
      const named = inName(name, model.name, term);
      const spelt = named ? undefined : initials && /^[a-z]+$/.test(term) ? inName(initials, model.name, term) : undefined;
      const hit = named ?? spelt;
      if (hit) { score += hit.score - (spelt ? 20 : 0); ranges.push(hit.range); return true; }
      const plain = id.includes(term) ? 50 : maker.some(word => word.startsWith(term)) ? 45 : maker.some(word => word.includes(term)) ? 40 : rest.includes(term) ? 20 : 0;
      const short = plain ? undefined : abridged(one, term);
      if (short) ranges.push(...short);
      score += short ? short.length > 1 ? 60 : 45 : plain;
      return plain > 0 || !!short;
    });
    if (every) hits.push({ model, ranges: joinRanges(ranges), score: score / terms.length, order });
  }
  return hits
    .sort((a, b) => b.score - a.score || Number(!!a.model.unavailable) - Number(!!b.model.unavailable) || Number(!!a.model.minor) - Number(!!b.model.minor) || a.order - b.order)
    .map(({ model, ranges }) => ({ model, ranges }));
}

/**
 * “opus high”是名字后面跟着一档强度，用前面的去找，并记下这一档。名字或厂家里本来就有这个词的，照名字找，
 * 只在说明里碰上的不算。只写了这一档的开头时，要整句都找不到才算；一个字母说不清是哪一档，也不算。
 */
export function levelIn(models: readonly ModelOption[], efforts: readonly EffortOption[], query: string): { query: string; level: string } | undefined {
  const words = query.trim().split(/\s+/), last = fold(words.at(-1)!), rest = words.slice(0, -1).join(" ");
  if (!rest || last.length < (/^[\x00-\x7f]*$/.test(last) ? 2 : 1)) return undefined;
  const whole = findModels(models, query), term = squash(last).text;
  if (whole.some(({ model }) => [model.name, model.code ?? model.id, model.maker ?? ""].some(called => squash(called).text.includes(term)))) return undefined;
  const found = findModels(models, rest), levels = new Set(found.flatMap(({ model }) => model.efforts ?? []));
  const called = [...levels].map(id => ({ id, names: [id, efforts.find(effort => effort.id === id)?.name ?? id].map(name => fold(name)) }));
  const level = called.find(({ names }) => names.includes(last)) ?? (whole.length ? undefined : called.find(({ names }) => names.some(name => name.startsWith(last))));
  return level && { query: rest, level: level.id };
}

/** 各家按给出的次序，名单里有而没有列出来的接在后面。 */
export function makersOf(models: readonly ModelOption[], makers: readonly ModelMaker[] = []): ModelMaker[] {
  const names = new Set(makers.map(({ name }) => name)), out = [...makers];
  for (const { maker } of models) if (maker && !names.has(maker)) { names.add(maker); out.push({ name: maker }); }
  return out;
}

export interface CatalogueRow {
  /** 同一个模型可以既在“最近用过”又在它自己那一家，所以行有行的名字。 */
  key: string;
  model?: ModelOption;
  /** 照着写的名字，和它归哪一家。 */
  own?: { name: string; maker: string | undefined };
  ranges?: readonly TextRange[];
}
export interface CatalogueSection { key: string; kind: "recent" | "maker" | "minor" | "found" | "own"; maker?: string | undefined; rows: CatalogueRow[] }

export interface CatalogueQuestion {
  models: readonly ModelOption[];
  makers?: readonly ModelMaker[];
  recent?: readonly string[];
  query: string;
  /** 只看这一家。 */
  maker?: string | undefined;
  /** 能不能照着写名字。归哪一家看 `ModelMaker.named`，一家都没有列出时不归谁。 */
  own?: boolean;
}

/** 少于这么多个时一眼看得完，不必再把最近用过的抄在上面。 */
const few = 12;

/** 现在该列出什么，以及每一家各找到几个。 */
export function arrange({ models, makers = [], recent = [], query, maker, own }: CatalogueQuestion): { sections: CatalogueSection[]; counts: Map<string, number>; total: number } {
  const typed = query.trim(), hits = findModels(models, typed), counts = new Map<string, number>(), sections: CatalogueSection[] = [];
  for (const { model } of hits) counts.set(model.maker ?? "", (counts.get(model.maker ?? "") ?? 0) + 1);
  const shown = maker === undefined ? hits : hits.filter(({ model }) => model.maker === maker);
  const row = ({ model, ranges }: ModelHit): CatalogueRow => ({ key: model.id, model, ranges });
  if (typed) {
    if (shown.length) sections.push({ key: "found", kind: "found", maker, rows: shown.map(row) });
    if (own) {
      const wanted = squash(typed).text, taken = (name: string | undefined) => models.some(model => model.maker === name && [model.name, model.code ?? model.name].some(called => squash(called).text === wanted));
      const open = makers.length ? makers.flatMap(one => one.named && (maker === undefined || one.name === maker) ? [one.name] : []) : [undefined];
      const rows = open.filter(name => !taken(name)).map(name => ({ key: "own\u0000" + (name ?? ""), own: { name: typed, maker: name } }));
      if (rows.length) sections.push({ key: "own", kind: "own", rows });
    }
    return { sections, counts, total: hits.length };
  }
  if (maker === undefined && models.length > few) {
    const rows = recent.flatMap(id => { const model = models.find(item => item.id === id); return model ? [{ key: "recent\u0000" + id, model }] : []; });
    if (rows.length) sections.push({ key: "recent", kind: "recent", rows });
  }
  const groups = new Map<string, { main: CatalogueRow[]; minor: CatalogueRow[] }>(makersOf(models, makers).map(({ name }) => [name, { main: [], minor: [] }]));
  for (const hit of shown) {
    const name = hit.model.maker ?? "";
    let group = groups.get(name);
    if (!group) groups.set(name, group = { main: [], minor: [] });
    group[hit.model.minor ? "minor" : "main"].push(row(hit));
  }
  for (const [name, { main, minor }] of groups) {
    if (main.length) sections.push({ key: "maker\u0000" + name, kind: "maker", maker: name || undefined, rows: main });
    if (minor.length) sections.push({ key: "minor\u0000" + name, kind: "minor", maker: name || undefined, rows: minor });
  }
  return { sections, counts, total: hits.length };
}

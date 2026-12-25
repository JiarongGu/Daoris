/* 一行里怎么认出是哪一件：同名的各露一截文件夹，长名字留住结尾，说过的话露出要紧的一行，正指着的时候不换位置。都是算出来的，不碰界面。 */
import { fold } from "../../foundation/search.ts";

/** 从哪里交来的，后面跟着它在哪个文件夹。没有的那一半不写。 */
export const whereFrom = (from: string | undefined, place: string | undefined): string => [from, place].filter(Boolean).join(" · ");

/** 来源最后一节就是这件东西的名字时，名字已经说过，不再说一遍。 */
export const sourceBeside = (from: string | undefined, name: string): string | undefined =>
  from === name ? undefined : from?.endsWith(` · ${name}`) ? from.slice(0, -name.length - 3) : from;

/** 一段话露出来的那一行，去掉标题、列表的记号。平时是开头；正在找的时候是对上的那一行，离行首远的从它前面不远处写起，窄了也看得见。 */
export function spoken(text: string, query = ""): string | undefined {
  const words = fold(query).split(/\s+/u).filter(Boolean);
  for (const line of words.length ? lines(text) : []) {
    const plain = fold(line), at = words.map((word) => plain.indexOf(word)).filter((at) => at >= 0).sort((a, b) => a - b)[0];
    if (at !== undefined) return at > 24 ? `…${line.slice(at - 8)}` : line;
  }
  return opening(lines(text, 6));
}
function lines(text: string, most = Infinity): string[] {
  const out: string[] = [];
  for (const [raw] of text.matchAll(/[^\r\n]+/gu)) {
    const line = raw.replace(/^\s*(?:(?:[#>*+-]+|\d+[.)])\s+)*/u, "").trim();
    if (line && out.push(line) >= most) break;
  }
  return out;
}
const opening = (all: readonly string[]) => all.join(" ").slice(0, 160) || undefined;

/** 几段话开头一字不差时，各从第一处不同的那一行露起，不然露出来的还是分不清。开头不同的不在里面。 */
export function openApart(items: readonly { id: string; says?: string | undefined }[]): ReadonlyMap<string, string> {
  const out = new Map<string, string>();
  const settle = (alike: readonly { id: string; all: string[] }[], at: number) => {
    const by = new Map<string | undefined, { id: string; all: string[] }[]>();
    for (const one of alike) by.set(one.all[at], [...by.get(one.all[at]) ?? [], one]);
    for (const [line, same] of by) {
      if (line === undefined) continue;
      if (same.length > 1 && at < 5) settle(same, at + 1);
      else if (at > 0) for (const { id, all } of same) out.set(id, opening(all.slice(at))!);
    }
  };
  settle(items.flatMap(({ id, says }) => says ? [{ id, all: lines(says, 8) }] : []), 0);
  return out;
}

/**
 * 名字一样的几件，各用文件夹里最短的一截区分：从最里面往外加，分清了就停。名字不重的不在里面。
 * 别处交来的先说从哪里来，同一处又有两件同名的才再加文件夹。这里放在最外层的给空字符串。
 * 既没说文件夹、也不是别处来的（交来的资料、一段话）不参加，它们靠所在的组认。
 */
export function tellApart(items: readonly { id: string; name: string; place?: string | undefined; from?: string | undefined }[]): ReadonlyMap<string, string> {
  const named = new Map<string, Map<string, Map<string, string[]>>>(), told = new Map<string, string>();
  const taking = items.filter(({ place, from }) => place !== undefined || from !== undefined);
  for (const { name, place = "", from = "" } of taking) {
    const origins = named.get(name) ?? new Map<string, Map<string, string[]>>(), places = origins.get(from) ?? new Map<string, string[]>();
    named.set(name, origins.set(from, places.set(place, place.split(/[\\/]/).filter(Boolean))));
  }
  for (const { id, name, place = "", from = "" } of taking) {
    const origins = named.get(name)!, places = origins.get(from)!, own = places.get(place)!;
    if (origins.size < 2 && places.size < 2) continue;
    if (from && places.size < 2) { told.set(id, from); continue; }
    const others = [...places].filter(([other]) => other !== place).map(([, parts]) => parts);
    let deep = Math.min(1, own.length);
    const end = (parts: readonly string[]) => parts.slice(-deep).join("/");
    while (deep < own.length && others.some((parts) => end(parts) === end(own))) deep++;
    told.set(id, whereFrom(from, deep ? end(own) : ""));
  }
  return told;
}

const wide = /[\u1100-\u115f\u2e80-\ua4cf\uac00-\ud7a3\uf900-\ufaff\ufe30-\ufe6f\uff00-\uff60\uffe0-\uffe6]|\p{Extended_Pictographic}/u;

/** 长名字从哪里分成两截：前一截可以省略，后一截带着扩展名一直看得见，最多占一半。短的不分，后一截是空的。 */
export function splitName(name: string, end = 12): readonly [string, string] {
  const letters = [...name], width = letters.map((letter) => wide.test(letter) ? 2 : 1), whole = width.reduce((sum, one) => sum + one, 0);
  if (whole <= end) return [name, ""];
  const most = Math.min(end, whole / 2);
  let at = letters.length;
  for (let used = 0; at > 0 && used + width[at - 1]! <= most; at--) used += width[at - 1]!;
  return [letters.slice(0, at).join(""), letters.slice(at).join("")];
}

/** 已经在的几件不换位置，新来的排在后面。 */
export function inPlace<T extends { id: string }>(before: readonly string[] | undefined, items: readonly T[]): readonly T[] {
  if (!before) return items;
  const at = new Map(before.map((id, i) => [id, i]));
  return items.toSorted((a, b) => (at.get(a.id) ?? before.length) - (at.get(b.id) ?? before.length));
}

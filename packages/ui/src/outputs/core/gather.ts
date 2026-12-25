/* 怎么归类、怎么聚拢、怎么找。都是算出来的，不碰界面，宿主和测试也能用。 */
import { fold, pinyinInitials } from "../../foundation/search.ts";
import type { WorkState } from "../../foundation/words.tsx";
import type { OutputChange, OutputItem, OutputState, OutputsView, OutputTurn } from "../types.ts";

const steps = new Set<OutputItem["kind"]>(["command", "task", "tool"]);

/** 是不是要交到人手里的。其余是过程。 */
export const isDelivery = (item: Pick<OutputItem, "kind">): boolean => !steps.has(item.kind);
/** 回复下面要不要列它：交付，而且对话里还没有它的全文。 */
export const isShownInReply = (item: Pick<OutputItem, "kind" | "told">): boolean => isDelivery(item) && !item.told;
export const isLive = (item: Pick<OutputItem, "state">): boolean => item.state === "running" || item.state === "waiting";
export const isSettled = (item: Pick<OutputItem, "state">): boolean => !isLive(item) && item.state !== "queued";
export const isTrouble = (item: Pick<OutputItem, "state">): boolean => item.state === "failed" || item.state === "gone";

/** 画状态时借用共享的那一套记号。 */
export const workState: Record<OutputState, WorkState> = {
  queued: "queued", running: "running", waiting: "waiting", done: "done", failed: "failed", stopped: "cancelled", gone: "failed",
};

/** 全库唯一的名字：两个会话里编号相同的产出也不会认错。 */
export const outputKey = (item: Pick<OutputItem, "session" | "id">): string => `${item.session}\n${item.id}`;

/** 只留这个会话的。没有要去掉的就还给原来那个数组。 */
export function outputsOf<T extends { session: string }>(all: readonly T[], session: string): readonly T[] {
  return all.every((one) => one.session === session) ? all : all.filter((one) => one.session === session);
}

/** 对话里点了一次工具调用，对应哪一项产出。 */
export const outputOfCall = (items: readonly OutputItem[], call: string): OutputItem | undefined =>
  items.find((item) => typeof item.call === "string" ? item.call === call : item.call?.includes(call));

const began = ({ startedAt }: OutputItem) => startedAt === undefined ? Infinity : new Date(startedAt).getTime();

/** 几处来的产出按开始的先后合在一起。还没开始的排在最后，同时开始的保持原来的次序。 */
export const joinOutputs = (...lists: readonly (readonly OutputItem[])[]): OutputItem[] =>
  lists.flat().map((item) => ({ item, at: began(item) })).sort((a, b) => a.at === b.at ? 0 : a.at - b.at).map(({ item }) => item);

/** 最新的一项：不算后台的，也不算还没开始的。按数组先后，不猜时间。 */
export const latestOutput = (items: readonly OutputItem[]): OutputItem | undefined =>
  items.findLast((item) => !item.background && item.state !== "queued");

/** 某一项之后又有几项，后台的不算。 */
export function countAfter(items: readonly OutputItem[], mark: string | undefined): number {
  const at = mark === undefined ? -1 : items.findIndex((item) => item.id === mark);
  return at < 0 ? 0 : items.slice(at + 1).filter((item) => !item.background && item.state !== "queued").length;
}

/** 一样东西：最新的一份，它这次改了几行，和先前的几份。 */
export interface OutputBundle {
  /** 按下去打开的那一项。只有改动、没有交出文件本身时，就是写着改动的那一项。 */
  item: OutputItem;
  /** 这一次在这个文件里改了几行。 */
  change?: OutputChange;
  /** 去哪一项里审阅这几行。 */
  review?: OutputItem;
  /** 先前的几份，新的在前。 */
  earlier: readonly OutputBundle[];
}

type Held = Omit<OutputBundle, "earlier">;
const tidy = (path: string) => path.replaceAll("\\", "/").replace(/^(?:\.\/)+/u, "");
/** 只有改动，没有这份文件本身。 */
export const isChangeOnly = ({ item, review }: Held): boolean => item === review;
export const bundleKey = (one: Held): string => isChangeOnly(one) ? `${one.item.id}\n${one.change?.path}` : one.item.series ?? one.item.id;

/**
 * 同一样东西只占一行，位置跟着最新的一份。改动按文件拆开，同一次回复交出了那个文件，就并进它那一行。
 * 几份文件是不是同一样东西由宿主用 series 说明，只是位置相同不算。别处交来的文件和这里的改动，路径一样也各是各的。
 */
export function bundle(items: readonly OutputItem[]): OutputBundle[] {
  const lines: Held[][] = [], known = new Map<string, Held[]>();
  const put = (item: OutputItem, change?: OutputChange) => {
    const place = change ? change.path : isDelivery(item) ? item.place : undefined;
    const series = change || item.series === undefined ? undefined : `series\n${item.series}`, path = place === undefined ? undefined : `path\n${item.from ?? ""}\n${tidy(place)}`;
    const there = path === undefined ? undefined : known.get(path);
    let line = (series === undefined ? undefined : known.get(series)) ?? (change || there?.every(isChangeOnly) ? there : undefined);
    const near = line?.find((one) => one.item.turn === item.turn && (change ? !one.change : isChangeOnly(one)));
    if (near) Object.assign(near, change ? { change, review: item } : { item });
    else {
      const own: Held = change ? { item, change, review: item } : { item };
      if (line) line.push(own); else lines.push(line = [own]);
    }
    for (const name of [series, path]) if (name !== undefined && !known.has(name)) known.set(name, line!);
  };
  for (const item of items.toReversed()) {
    if (item.kind === "change" && item.changes?.length) for (const change of item.changes.toReversed()) put(item, change);
    else put(item);
  }
  return lines.map(([newest, ...earlier]) => ({ ...newest!, earlier: earlier.map((one) => ({ ...one, earlier: [] })) })).reverse();
}

const hasNewer = (item: OutputItem, items: readonly OutputItem[]) => item.series !== undefined && items.findLast((other) => other.series === item.series)?.id !== item.id;
/** 已经不是该用的那一份：后来又做了新的，或者宿主说它对不上了。 */
export const isOutdated = (item: OutputItem, items: readonly OutputItem[]): boolean => item.outdated !== undefined || hasNewer(item, items);
/** 为什么不是，一句话。`newer` 是有了新的一份时说的。 */
export const whyOutdated = (item: OutputItem, items: readonly OutputItem[], newer: string): string | undefined => hasNewer(item, items) ? newer : item.outdated;

/** 同一样东西的每一份，旧的在前。 */
export const seriesOf = (item: OutputItem, items: readonly OutputItem[]): readonly OutputItem[] =>
  item.series === undefined ? [item] : items.filter((other) => other.series === item.series);

/** 一次回复：交出了什么，做了哪些事。live 和 failed 数的是做的事。 */
export interface OutputGroup {
  id: string;
  turn?: OutputTurn;
  deliveries: OutputBundle[];
  process: OutputBundle[];
  live: number;
  failed: number;
}

export function groupOf(id: string, items: readonly OutputItem[], turn?: OutputTurn): OutputGroup {
  const process = bundle(items.filter((item) => !isDelivery(item)));
  return {
    id, deliveries: bundle(items.filter(isDelivery)), process, ...(turn ? { turn } : {}),
    live: process.filter(({ item }) => isLive(item)).length,
    failed: process.filter(({ item }) => isTrouble(item)).length,
  };
}

export function byTurn(items: readonly OutputItem[]) {
  const groups = new Map<string, OutputItem[]>();
  for (const item of items) {
    const known = groups.get(item.turn);
    if (known) known.push(item); else groups.set(item.turn, [item]);
  }
  return groups;
}

/** 按回复分组，最近的一次在最前。没有对应回复的也不丢，归在自己的编号下。 */
export function groupByTurn(items: readonly OutputItem[], turns: readonly OutputTurn[]): OutputGroup[] {
  const groups = byTurn(items);
  const place = new Map(turns.map((turn, at) => [turn.id, at] as const));
  const first = new Map([...groups.keys()].map((id, at) => [id, at] as const));
  return [...groups]
    .map(([id, own]) => groupOf(id, own, turns[place.get(id) ?? -1]))
    .sort((a, b) => (place.get(b.id) ?? -1) - (place.get(a.id) ?? -1) || first.get(b.id)! - first.get(a.id)!);
}

export const outputText = (item: OutputItem, ask?: string) =>
  [item.title, item.command, item.from, item.place, item.note, item.problem, ask, ...(item.changes ?? []).map(change => change.path)].filter(Boolean).join("\n");

/** 每个空格隔开的词都要在文字里，或者在名字的拼音首字母里。没有要找的词就没有它。 */
export function textFinder(query: string): ((text: string, name: string) => boolean) | undefined {
  const words = fold(query).split(/\s+/u).filter(Boolean);
  if (!words.length) return undefined;
  return (text, name) => {
    const plain = fold(text), letters = pinyinInitials(name);
    return words.every((word) => plain.includes(word) || letters.includes(word));
  };
}
function finder(query: string): ((item: OutputItem, ask?: string) => boolean) | undefined {
  const fits = textFinder(query);
  // 手上已有的话也找得到：一批名字一样的答复，要靠里面写了什么才分得出。
  return fits && ((item, ask) => fits(outputText(item, ask) + (item.content?.type === "markdown" ? `\n${item.content.text}` : ""), item.title));
}
const asks = (turns: readonly OutputTurn[]) => new Map(turns.map((turn) => [turn.id, turn.ask] as const));

/** 每个空格隔开的词都要找到。认名字、命令、位置、原因、改动的文件和当时说的话，也认拼音首字母。 */
export function searchOutputs(items: readonly OutputItem[], query: string, turns: readonly OutputTurn[] = []): readonly OutputItem[] {
  const fits = finder(query), asked = asks(turns);
  return fits ? items.filter((item) => fits(item, asked.get(item.turn))) : items;
}

/** 面板里从上到下有什么：还在后台的，交付（新的在前），每次回复做的事（最近的在前）。找东西时只有找到的，合在 found 里。 */
export interface OutputOutline {
  background: readonly OutputBundle[];
  deliveries: readonly OutputBundle[];
  replies: readonly OutputGroup[];
  found?: readonly OutputBundle[];
}

export function outlineOf(items: readonly OutputItem[], turns: readonly OutputTurn[], { query, turn }: Pick<OutputsView, "query" | "turn">): OutputOutline {
  const fits = finder(query), asked = asks(turns);
  // 改动按文件找：只对上其中一个文件时，不把同一次改的别的文件也列出来。
  if (fits) return { background: [], deliveries: [], replies: [],
    found: bundle(searchOutputs(items, query, turns)).filter((one) => !one.change || !isChangeOnly(one) || fits({ ...one.item, changes: [one.change] }, asked.get(one.item.turn))).reverse() };
  const chosen = turn === undefined ? items : items.filter((item) => item.turn === turn);
  const behind = (item: OutputItem) => !!item.background && isLive(item), rest = chosen.filter((item) => !behind(item));
  return { background: bundle(chosen.filter(behind)), deliveries: bundle(rest.filter(isDelivery)).reverse(), replies: groupByTurn(rest.filter((item) => !isDelivery(item)), turns) };
}

/** 前后翻一项时停的地方。改动停在其中一个文件上。 */
export interface OutputStop { id: string; file?: string }

/**
 * 前后翻时照着走的几串，各翻各的，数目和清单上写的一致：找到的、后台的、交付、文件这次的改动、做过的事。
 * `leads` 说哪几样排在最前，和清单里先看得到的那几张卡片一致。
 */
export function outputOrder(items: readonly OutputItem[], turns: readonly OutputTurn[], view: Pick<OutputsView, "query" | "turn">, leads: (rows: readonly OutputBundle[]) => readonly OutputBundle[] = (rows) => rows): OutputStop[][] {
  const { background, deliveries, replies, found = [] } = outlineOf(items, turns, view), handed = leads(deliveries);
  const row = (one: OutputBundle): OutputStop => isChangeOnly(one) && one.change ? { id: one.item.id, file: one.change.path } : { id: one.item.id };
  const change = ({ review, change }: OutputBundle): OutputStop[] => review && change ? [{ id: review.id, file: change.path }] : [];
  return [found.map(row), background.map(row), handed.map(row), [...found, ...handed].flatMap(change), replies.flatMap((group) => group.process.map(row))].filter((run) => run.length > 0);
}

/** 清单里各占一行的那几项。改动的每个文件都已经交出来时，它自己不另占一行，也不另算一项没看过的。 */
export const standing = (made: readonly OutputBundle[]): ReadonlySet<string> => new Set(made.flatMap((one) => [one, ...one.earlier]).map(({ item }) => item.id));

/** 这一项此刻的样子。看过之后又变了，就算没看过。 */
export const stampOf = (item: OutputItem): string => [item.state, item.version ?? "", item.revision ?? ""].join(":");

/** 值得提醒的：做好了的交付，和没成的。平常的过程不打扰人。 */
export const isNews = (item: OutputItem, seen: Readonly<Record<string, string>>): boolean =>
  isSettled(item) && (isDelivery(item) || isTrouble(item)) && seen[item.id] !== stampOf(item);

/*
  建议书怎么写成的。知道什么就写什么：费用没到就写明没到，闭馆时间没定就写明没定。
  每个来源的编号就是它的位置，例如“访谈/07”“客流/汇总@1”，点编号就按这个位置去另一段对话。
*/
import { parseRuns, type Report, type ReportBlock, type ReportClaim, type ResearchSource } from "../../../src/context/index.ts";
import { costOf, eveningsOf, endsReaders, flowFacts, percent, readerName, readers, tenth, voiceOf, wayOf, whole, type FlowVersion } from "./material.ts";

/* ---------- 位置 ---------- */
export interface Place {
  talk: string;
  name: string;
  /** 停在哪一条。 */
  entry?: string;
  /** 打开哪一份产出：它自己的编号，或同一份东西的名字。 */
  output?: string;
  version?: number;
}
const places: Record<string, Place> = {
  "建议书": { talk: "proposal", name: "延时开放建议书", output: "proposal" },
  "建议书/闭馆": { talk: "proposal", name: "闭馆时间的问题", entry: "p-q" },
  "客流/汇总": { talk: "flow", name: "客流汇总", output: "flow", entry: "f-w" },
  "客流/补录": { talk: "flow", name: "东门第六周补录", output: "f-east", entry: "f-w" },
  "访谈/原话": { talk: "voices", name: "原话摘录", output: "voices" },
  "访谈/名单": { talk: "voices", name: "受访读者一览", output: "readers" },
  "费用/值守": { talk: "cost", name: "由谁值守的问题", entry: "c-q" },
  "费用/测算": { talk: "cost", name: "费用测算", output: "cost", entry: "c-q" },
};
/** 认得“客流/汇总@1”，也认得写给人看的“客流/汇总 第 1 版”。不认识的返回 undefined。 */
export function placeOf(path: string): Place | undefined {
  const [, base = path, version] = /^(.*?)(?:@| 第 )(\d+)(?: 版)?$/u.exec(path) ?? [];
  const voice = /^访谈\/(\d\d)$/u.exec(base)?.[1];
  if (voice) return { talk: "voices", name: `读者 ${voice} 的原话`, entry: `v-${voice}` };
  const place = places[base];
  return place && (version ? { ...place, name: `${place.name}第 ${version} 版`, version: Number(version) } : place);
}
/** 反过来：面板里的一项产出，写成它的位置。读文件这类过程没有位置。 */
export function pathOf({ id, series, version }: { id: string; series?: string; version?: number }): string | undefined {
  const base = Object.keys(places).find(path => places[path]!.output === (series ?? id));
  return base && (version ? `${base}@${version}` : base);
}
export const baseOf = (path: string): string => path.replace(/@\d+$/u, "");

/* ---------- 写这一版时知道的事 ---------- */
export interface Facts {
  flow: FlowVersion;
  /** 直接引用原话，还是只转述。 */
  quoted: boolean;
  closing?: string;
  cost?: { way: string; flow: FlowVersion; version: number };
  /** 写进不同意见。 */
  dissent?: boolean;
}

type Raw =
  | { id: string; kind: "h2" | "p" | "quote" | "note" | "warn"; text: string }
  | { id: string; kind: "list"; items: string[] }
  | { id: string; kind: "table"; head: string[]; rows: string[][] };

const flowAt = ({ flow }: Facts) => `客流/汇总@${flow}`;
const costAt = (cost: NonNullable<Facts["cost"]>) => `费用/测算@${cost.version}`;

function rawOf(facts: Facts): Raw[] {
  const { flow, quoted, closing, cost, dissent } = facts, { average, share, least, most } = flowFacts(flow), at = flowAt(facts), money = cost && costOf(cost.way, cost.flow);
  return [
    { id: "when", kind: "h2", text: "人什么时候来" },
    { id: "when-p", kind: "p", text: `二十一点到二十二点，平均每晚有 ${whole(average)} 人在馆，但几晚差得很远：周六 ${most} 人，周二只有 ${least} 人。周五、周六合起来占 **${percent(share)}**[^${at}#share]。` },
    { id: "when-t", kind: "table", head: ["晚上", "20–21 点", "21–22 点"], rows: eveningsOf(flow).map(({ day, early, late }) => [day, `${early} 人`, `${late} 人`]) },
    flow === 1 ? { id: "when-n", kind: "warn", text: "第六周东门闸机离线，那一周的周五、周六偏低，缺的记录正在补[^客流/补录#east]。" }
      : { id: "when-n", kind: "note", text: `第六周东门缺的记录已经按保安手记补上，周六的平均数由 ${flowFacts(1).most} 人升到 ${most} 人[^客流/补录#east]。` },
    { id: "why", kind: "h2", text: "他们为什么来" },
    ...quoted ? [
      { id: "why-p", kind: "p", text: `访谈的 ${readers.length} 位夜间读者里，有 ${endsReaders} 位常在周五或周六来[^访谈/名单#nights]。上班的人要等下班：` },
      { id: "why-07", kind: "quote", text: `“${voiceOf("07").text}”[^访谈/07]` },
      { id: "why-m", kind: "p", text: "带孩子的家长只有周末晚上走得开：" },
      { id: "why-03", kind: "quote", text: `“${voiceOf("03").text}”[^访谈/03]` },
    ] satisfies Raw[] : [{ id: "why-p", kind: "p", text: "来得晚的，大多是刚下班的人[^访谈/07]和周末带孩子来的家长[^访谈/03]。" } satisfies Raw],
    ...dissent ? [
      { id: "why-d", kind: "p", text: "也有人不同意只留两晚：" },
      { id: "why-05", kind: "quote", text: `“${voiceOf("05").text}”[^访谈/05]` },
      { id: "why-r", kind: "p", text: "为这部分读者，建议周二、周三在九点以前把三楼留作安静区，不排活动。" },
    ] satisfies Raw[] : [],
    ...quoted ? [
      { id: "home", kind: "h2", text: "怎么回家" },
      { id: "home-p", kind: "p", text: `读者提醒，21 路末班车是 22:05，从馆门口走到车站要八分钟[^访谈/11]。${closing ? `闭馆时间按你定的写：**${closing}**。` : "十点整关门就赶不上，闭馆时间还没有定。"}` },
    ] satisfies Raw[] : [],
    { id: "cost", kind: "h2", text: "一年要花多少" },
    ...cost && money ? [
      { id: "cost-p", kind: "p", text: `按${wayOf(cost.way).label}值守，每晚 ${whole(money.night)} 元。五晚全开，一年 ${whole(money.five)} 元；只开周五、周六，一年 **${whole(money.two)} 元**，是前者的四成[^${costAt(cost)}#year]。` },
      { id: "cost-e", kind: "p", text: `摊到每位读者每来一次，从 ${tenth(money.eachFive)} 元降到 ${tenth(money.eachTwo)} 元[^${costAt(cost)}#each]。` },
    ] satisfies Raw[] : [{ id: "cost-p", kind: "warn", text: "这一节还空着。算筹在等一个决定：九点以后由谁值守。" } satisfies Raw],
    { id: "ask", kind: "h2", text: "请馆长决定" },
    { id: "ask-l", kind: "list", items: [
      `从下个月起，周五、周六开到二十二点${closing ? `，${closing}` : ""}。`, "周二至周四恢复二十一点闭馆，提前两周张贴通知。", "三个月后再看一次。这两晚九点后平均不到 50 人，就重新讨论。",
    ] },
  ];
}

const sizeOf = (raw: Raw): number => raw.kind === "list" ? raw.items.join("").length : raw.kind === "table" ? 60 : raw.text.length;
export const lengthOf = (facts: Facts): number => rawOf(facts).reduce((all, raw) => all + sizeOf(raw), 0);

/** 只写到第几个字。写了一半的引用和粗体先不露出来。 */
export function upTo(text: string, length: number): string {
  if (length >= text.length) return text;
  const part = text.slice(0, Math.max(0, length)).replace(/\[[^\]]*(?:\](?:\([^)]*)?)?$/u, "").replace(/\*+$/u, "");
  return part.split("**").length % 2 ? part : `${part}**`;
}

function blockOf(raw: Raw, room: number): ReportBlock | undefined {
  if (room <= 0) return undefined;
  switch (raw.kind) {
    case "h2": return { id: raw.id, kind: "heading", level: 2, text: upTo(raw.text, room) };
    case "p": return { id: raw.id, kind: "paragraph", runs: parseRuns(upTo(raw.text, room)) };
    case "quote": return { id: raw.id, kind: "quote", runs: parseRuns(upTo(raw.text, room)) };
    case "note": case "warn": return { id: raw.id, kind: "note", tone: raw.kind === "warn" ? "warning" : "info", runs: parseRuns(upTo(raw.text, room)) };
    case "table": return { id: raw.id, kind: "table", head: raw.head, rows: raw.rows.map(row => row.map(cell => [cell])) };
    case "list": {
      let left = room;
      const items = raw.items.flatMap(item => { const text = left > 0 ? upTo(item, left) : ""; left -= item.length; return text ? [parseRuns(text)] : []; });
      return items.length ? { id: raw.id, kind: "list", ordered: true, items } : undefined;
    }
  }
}

function sourcesOf(facts: Facts): ResearchSource[] {
  const { flow, cost } = facts, { share, average, endsAverage } = flowFacts(flow), money = cost && costOf(cost.way, cost.flow);
  const voice = (id: string): ResearchSource => ({ id: `访谈/${id}`, kind: "conversation", title: readerName(id), site: "夜间读者访谈 · 听澜", trust: "primary", quotes: [{ id: "said", text: voiceOf(id).text, locator: voiceOf(id).when }] });
  return [
    { id: flowAt(facts), kind: "data", title: `客流汇总，第 ${flow} 版`, site: "闸机客流核对 · 小衡", trust: "primary", quotes: [{ id: "share", text: `九点后平均每晚在馆 ${tenth(average)} 人；周五、周六两晚平均 ${whole(endsAverage)} 人，占全部的 ${tenth(share * 100)}%。`, locator: "55 晚，21–22 点" }] },
    { id: "客流/补录", kind: "file", title: "东门第六周补录", site: "闸机客流核对 · 小衡", trust: "secondary", quotes: [{ id: "east", text: "周五 21–22 点，东门少记 22 人；周六 21–22 点，东门少记 44 人。", locator: "保安手记第 2 页" }] },
    { id: "访谈/名单", kind: "data", title: "受访读者一览", site: "夜间读者访谈 · 听澜", trust: "primary", quotes: [{ id: "nights", text: `${readers.length} 位受访读者，常来的晚上含周五或周六的有 ${endsReaders} 位。`, locator: "“常来的晚上”一列" }] },
    voice("07"), voice("03"), voice("05"), voice("11"),
    ...cost && money ? [{ id: costAt(cost), kind: "data", title: `费用测算，第 ${cost.version} 版`, site: "值班成本测算 · 算筹", trust: "primary", quotes: [
      { id: "year", text: `五晚 ${whole(money.five)} 元，两晚 ${whole(money.two)} 元，按一年开馆 50 周。`, locator: wayOf(cost.way).label },
      { id: "each", text: `每人次 ${tenth(money.eachFive)} 元与 ${tenth(money.eachTwo)} 元，客流用汇总第 ${cost.flow} 版。`, locator: "每人次一列" },
    ] } satisfies ResearchSource] : [],
  ];
}

function claimsOf(facts: Facts): ReportClaim[] {
  const { flow, quoted, cost } = facts, at = flowAt(facts);
  return [
    { id: "share", text: `周五、周六占九点后在馆人数的 ${percent(flowFacts(flow).share)}`, status: "verified", support: [{ source: at, quote: "share" }], block: "when-p", note: flow === 1 ? "第六周东门的数还没补上，补完再核对一次。" : "补录前后都核对过，结论没有变。" },
    { id: "rest", text: "平日恢复九点闭馆，影响不大", status: "disputed", support: [{ source: at, quote: "share" }], oppose: facts.dissent ? [{ source: "访谈/05" }] : [], block: "ask-l", note: facts.dissent ? "不同意见已经写进正文。" : "有一位常客专挑周二、周三来，正文里还没有写。" },
    ...quoted ? [{ id: "bus", text: "十点整关门，赶不上 21 路末班车", status: "single", support: [{ source: "访谈/11" }], block: "home-p", note: "只有一位读者提到，时刻表还没有核对。" } satisfies ReportClaim] : [],
    cost ? { id: "cost", text: "两晚的费用是五晚的四成", status: "verified", support: [{ source: costAt(cost), quote: "year" }], block: "cost-p" } : { id: "cost", text: "一年要花多少", status: "unsupported", block: "cost-p", note: "费用还没有算完。" },
  ];
}

export interface Written { report: Report; sources: ResearchSource[]; claims: ReportClaim[] }

/** 写到第 written 个字的样子。不给就是整份。 */
export function proposalOf(facts: Facts, written = Infinity): Written {
  const { share } = flowFacts(facts.flow);
  let left = written;
  const blocks = rawOf(facts).flatMap(raw => { const block = blockOf(raw, left); left -= sizeOf(raw); return block ? [block] : []; });
  return {
    report: { title: "延时开放试点：周五、周六继续开到十点", summary: parseRuns(`试点十一周，共 55 晚。建议**保留周五、周六两晚**，其余三晚恢复二十一点闭馆。${facts.cost ? "用四成的钱，留住" : "这两晚留住了"}九点以后 ${percent(share)} 的读者。`), blocks },
    sources: sourcesOf(facts), claims: claimsOf(facts),
  };
}

/** 这一版引用了哪些位置，不带版本。 */
export const citedIn = (facts: Facts): Set<string> => new Set([...JSON.stringify(rawOf(facts)).matchAll(/\[\^([^\]#]+)/gu)].map(([, path = ""]) => baseOf(path)));
export const sameFacts = (a: Facts, b: Facts): boolean => JSON.stringify([a.flow, a.quoted, a.closing, a.cost, a.dissent]) === JSON.stringify([b.flow, b.quoted, b.closing, b.cost, b.dissent]);

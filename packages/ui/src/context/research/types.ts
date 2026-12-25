import type { Hue, TimeInput } from "../core/types.ts";

export type ResearchDepth = "quick" | "standard" | "deep";
export type SourceKind = "web" | "paper" | "file" | "conversation" | "data";
export type SourceState = "found" | "reading" | "read" | "rejected" | "failed";
/** 是原始出处、转述，还是可靠性存疑。由宿主判断。 */
export type SourceTrust = "primary" | "secondary" | "weak";

export interface SourceQuote { id: string; text: string; locator?: string }

export interface ResearchSource {
  id: string;
  kind: SourceKind;
  title: string;
  /** 站点或出处，例如“气象数据中心”。 */
  site?: string;
  url?: string;
  author?: string;
  publishedAt?: TimeInput;
  readAt?: TimeInput;
  state?: SourceState;
  trust?: SourceTrust;
  quotes?: readonly SourceQuote[];
  /** 没采用或打不开的原因。 */
  reason?: string;
  hue?: Hue;
}

/** 正文里的一小段：文字，或一处引用。quote 指向具体是哪一段原文。 */
export type ReportRun = string | { strong: string } | { em: string } | { code: string } | { cite: readonly { source: string; quote?: string }[] };

export type ReportBlock =
  | { id: string; kind: "heading"; level: 2 | 3; text: string }
  | { id: string; kind: "paragraph"; runs: readonly ReportRun[] }
  | { id: string; kind: "list"; ordered?: boolean; items: readonly (readonly ReportRun[])[] }
  | { id: string; kind: "quote"; runs: readonly ReportRun[] }
  | { id: string; kind: "note"; tone?: "info" | "warning"; runs: readonly ReportRun[] }
  | { id: string; kind: "table"; caption?: string; head: readonly string[]; rows: readonly (readonly (readonly ReportRun[])[])[] };

export interface Report {
  title: string;
  /** 一两句话的结论。 */
  summary?: readonly ReportRun[];
  blocks: readonly ReportBlock[];
  finishedAt?: TimeInput;
  /** 用时，毫秒。 */
  took?: number;
}

export type StepState = "waiting" | "working" | "done" | "skipped" | "failed";
export interface ResearchStep {
  id: string;
  title: string;
  state: StepState;
  /** 这一步得到了什么，或者为什么没做成。 */
  note?: string;
  queries?: readonly string[];
  /** 这一步找到的来源 id。 */
  sources?: readonly string[];
}

export type ResearchPhase = "planning" | "searching" | "reading" | "checking" | "writing" | "paused" | "interrupted" | "done" | "failed";

export type ClaimStatus = "verified" | "single" | "disputed" | "unsupported";
export interface ReportClaim {
  id: string;
  text: string;
  status: ClaimStatus;
  support?: readonly { source: string; quote?: string }[];
  oppose?: readonly { source: string; quote?: string }[];
  note?: string;
  /** 在报告的哪一块。 */
  block?: string;
}

/**
 * 把带标记的文字拆成正文片段。**粗**、`代码`，引用写作 [^来源] 或 [^来源#原文]，紧挨着的几个合成一处。
 */
export function parseRuns(text: string): ReportRun[] {
  const runs: ReportRun[] = [];
  const mark = /((?:\[\^[^\]\s]+\])+)|\*\*([^*]+)\*\*|`([^`]+)`/gu;
  let from = 0;
  for (const match of text.matchAll(mark)) {
    if (match.index > from) runs.push(text.slice(from, match.index));
    if (match[1]) {
      runs.push({ cite: [...match[1].matchAll(/\[\^([^\]#\s]+)(?:#([^\]\s]+))?\]/gu)].map(([, source = "", quote]) => ({ source, ...(quote ? { quote } : {}) })) });
    } else if (match[2]) runs.push({ strong: match[2] });
    else if (match[3]) runs.push({ code: match[3] });
    from = match.index + match[0].length;
  }
  if (from < text.length) runs.push(text.slice(from));
  return runs;
}

const citesIn = (block: ReportBlock): string[] => {
  const runs = block.kind === "heading" ? [] : block.kind === "list" ? block.items.flat() : block.kind === "table" ? block.rows.flat(2) : block.runs;
  return runs.flatMap((run) => (typeof run === "object" && "cite" in run ? [...new Set(run.cite.map((each) => each.source))] : []));
};

/** 来源按第一次出现的次序编号，正文、列表和导出用同一套号码。 */
export function numberSources(report: Report): { numbers: Map<string, number>; counts: Map<string, number> } {
  const numbers = new Map<string, number>();
  const counts = new Map<string, number>();
  const all = [...(report.summary ? citesIn({ id: "", kind: "paragraph", runs: report.summary }) : []), ...report.blocks.flatMap(citesIn)];
  for (const id of all) {
    if (!numbers.has(id)) numbers.set(id, numbers.size + 1);
    counts.set(id, (counts.get(id) ?? 0) + 1);
  }
  return { numbers, counts };
}

/** 导出为 Markdown，引用变成脚注，来源列在最后。 */
export function reportMarkdown(report: Report, sources: readonly ResearchSource[]): string {
  const { numbers } = numberSources(report);
  const say = (runs: readonly ReportRun[]) => runs.map((run) => typeof run === "string" ? run : "strong" in run ? `**${run.strong}**` : "em" in run ? `*${run.em}*` : "code" in run ? `\`${run.code}\`` : [...new Set(run.cite.map((each) => numbers.get(each.source)))].map((number) => `[^${number}]`).join("")).join("");
  const cell = (runs: readonly ReportRun[]) => say(runs).replaceAll("|", "\\|").replaceAll("\n", " ");
  const body = report.blocks.map((block) => {
    switch (block.kind) {
      case "heading": return `${"#".repeat(block.level)} ${block.text}`;
      case "list": return block.items.map((item, at) => `${block.ordered ? `${at + 1}.` : "-"} ${say(item)}`).join("\n");
      case "quote": case "note": return say(block.runs).split("\n").map((line) => `> ${line}`).join("\n");
      case "table": return [`| ${block.head.join(" | ")} |`, `|${block.head.map(() => " --- |").join("")}`, ...block.rows.map((row) => `| ${row.map(cell).join(" | ")} |`)].join("\n");
      default: return say(block.runs);
    }
  });
  const known = new Map(sources.map((source) => [source.id, source]));
  const notes = [...numbers].map(([id, number]) => { const source = known.get(id); return `[^${number}]: ${source ? [source.author, source.title, source.site, source.url].filter(Boolean).join("，") : id}`; });
  return [`# ${report.title}`, ...(report.summary ? [say(report.summary)] : []), ...body, ...(notes.length ? [notes.join("\n")] : [])].join("\n\n") + "\n";
}

import { formatTime } from "./time.ts";
import type { Cue } from "./types.ts";

export interface CaptionProblem {
  /** 从 1 数起的行号。 */
  line: number;
  /** unreadable：时间读不懂；backwards：结束不晚于开始。 */
  reason: "unreadable" | "backwards";
}

const clock = /^(?:(\d+):)?(\d{1,2}):(\d{2})[.,](\d{1,3})$/;

function seconds(text: string): number | null {
  const found = clock.exec(text.trim());
  if (!found) return null;
  const [, hours = "0", minutes, whole, part] = found;
  if (Number(minutes) > 59 || Number(whole) > 59) return null;
  return Number(hours) * 3600 + Number(minutes) * 60 + Number(whole) + Number(part.padEnd(3, "0")) / 1000;
}

const entities: Record<string, string> = { amp: "&", lt: "<", gt: ">", quot: "\"", nbsp: " ", lrm: "", rlm: "" };

const plain = (text: string) =>
  text.replace(/<[^>]*>/g, "").replace(/&(amp|lt|gt|quot|nbsp|lrm|rlm);/g, (_, name: string) => entities[name] ?? "");

/** 读 SRT 或 WebVTT，两种自动分辨。坏掉的句子跳过并记在 problems 里，其余照常读出。 */
export function parseCaptions(source: string): { cues: Cue[]; problems: CaptionProblem[] } {
  const lines = source.replace(/^\uFEFF/, "").split(/\r\n|\r|\n/);
  const cues: Cue[] = [];
  const problems: CaptionProblem[] = [];
  for (let index = 0; index < lines.length; index += 1) {
    if (!lines[index].includes("-->")) {
      // 注释和样式块里可能出现任何字，整块跳过
      if (/^(NOTE|STYLE|REGION)\b/.test(lines[index])) {
        while (index + 1 < lines.length && lines[index + 1].trim()) index += 1;
      }
      continue;
    }
    const line = index + 1;
    const [left, right = ""] = lines[index].split("-->");
    const start = seconds(left);
    const end = seconds(right.trim().split(/\s+/)[0] ?? "");
    const body: string[] = [];
    while (index + 1 < lines.length && lines[index + 1].trim()) {
      index += 1;
      body.push(lines[index]);
    }
    if (start === null || end === null) {
      problems.push({ line, reason: "unreadable" });
      continue;
    }
    if (end <= start) {
      problems.push({ line, reason: "backwards" });
      continue;
    }
    const raw = body.join("\n");
    const speaker = /<v(?:\.[^\s>]*)?\s+([^>]+)>/.exec(raw)?.[1]?.trim();
    const text = plain(raw).trim();
    if (text) cues.push({ id: `cue-${line}`, start, end, text, ...(speaker ? { speaker } : {}) });
  }
  cues.sort((a, b) => a.start - b.start || a.end - b.end);
  return { cues, problems };
}

const escape = (text: string) => text.replaceAll("&", "&amp;").replaceAll("<", "&lt;").replaceAll(">", "&gt;");
// 空行会把一句拆成两句
const joined = (text: string) => text.split(/\r\n|\r|\n/).filter((line) => line.trim()).join("\n");

/** 写回字幕文件。SRT 没有说话人字段，写成“姓名：内容”。 */
export function formatCaptions(cues: readonly Cue[], format: "vtt" | "srt" = "vtt"): string {
  const stamp = (time: number) => {
    const text = formatTime(time, { hours: true, digits: 3 }).padStart(12, "0");
    return format === "srt" ? text.replace(".", ",") : text;
  };
  const blocks = [...cues].sort((a, b) => a.start - b.start).map((cue, index) => {
    const head = `${stamp(cue.start)} --> ${stamp(cue.end)}`;
    if (format === "srt") return `${index + 1}\n${head}\n${cue.speaker ? cue.speaker + "：" : ""}${joined(cue.text)}`;
    return `${head}\n${cue.speaker ? `<v ${escape(cue.speaker)}>` : ""}${escape(joined(cue.text))}`;
  });
  return (format === "vtt" ? ["WEBVTT", ...blocks] : blocks).join("\n\n") + "\n";
}

/** 此刻该显示的句子，可能同时有两句。 */
export const cuesAt = (cues: readonly Cue[], time: number): Cue[] =>
  cues.filter((cue) => cue.start <= time && time < cue.end);

/** 此刻说到第几句；在两句之间时停在前一句，还没开口时是 -1。cues 须按开始时间排好。 */
export function cueIndexAt(cues: readonly Cue[], time: number): number {
  let low = 0;
  let high = cues.length;
  while (low < high) {
    const middle = (low + high) >> 1;
    if (cues[middle].start <= time) low = middle + 1;
    else high = middle;
  }
  return low - 1;
}

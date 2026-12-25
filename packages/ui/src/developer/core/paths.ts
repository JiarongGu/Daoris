/** 从文字里认出网址与文件位置，好让它们能点。 */

export interface FilePlace { path: string; line?: number; column?: number }

export type TextLink =
  | { kind: "url"; from: number; to: number; url: string }
  | { kind: "file"; from: number; to: number; place: FilePlace };

const URL_TEXT = /\bhttps?:\/\/[^\s<>"'`\u3000-\u303f\uff00-\uffef]+/g;
const FILE_TEXT =
  /(?<![\w@+/\\.-])(?:[A-Za-z]:[\\/]|~?\/|\.{1,2}[\\/])?(?:[\w@+.-]+[\\/]){0,24}[\w@+-][\w@+.-]*\.[A-Za-z][A-Za-z0-9]{0,9}(?::(\d+)(?::(\d+))?|\((\d+)(?:,(\d+))?\))?/g;

/** 太长的行不找文件位置：多半是数据，找了也慢。网址好找，放宽一些。 */
const MOST = 2000;
const MOST_URL = 20_000;

export function findLinks(text: string): TextLink[] {
  if (text.length > MOST_URL || !/[/\\.]/.test(text)) return [];
  const links: TextLink[] = [];
  if (text.includes("://")) for (const found of text.matchAll(URL_TEXT)) {
    const url = trimUrl(found[0]);
    links.push({ kind: "url", from: found.index, to: found.index + url.length, url });
  }
  if (text.length > MOST) return links;
  for (const found of text.matchAll(FILE_TEXT)) {
    const from = found.index;
    const to = from + found[0].length;
    if (links.some((link) => link.kind === "url" && from < link.to && to > link.from)) continue;
    const line = found[1] ?? found[3];
    const column = found[2] ?? found[4];
    const path = found[0].replace(/(?::\d+){1,2}$|\(\d+(?:,\d+)?\)$/, "");
    // 光有「a.b」不算路径：版本号、域名、方法名都长这样。得有目录或行号。
    if (!line && !/[\\/]/.test(path)) continue;
    links.push({
      kind: "file", from, to,
      place: { path, line: line ? Number(line) : undefined, column: column ? Number(column) : undefined },
    });
  }
  return links.sort((a, b) => a.from - b.from);
}

function trimUrl(url: string): string {
  let end = url.length;
  while (end > 0) {
    const last = url[end - 1];
    if (/[.,;:!?*]/.test(last)) { end--; continue; }
    const open = last === ")" ? "(" : last === "]" ? "[" : last === "}" ? "{" : "";
    if (open && url.slice(0, end).split(open).length < url.slice(0, end).split(last).length) { end--; continue; }
    break;
  }
  return url.slice(0, end);
}

export type Severity = "error" | "warning" | "info";

const ERROR = /\b(?:error|fatal|panic|exception|failed|failure|ERR!|unhandled)\b|错误|失败|异常|✗|✘|❌|\[FAIL\]/i;
const WARNING = /\b(?:warn(?:ing)?|deprecated)\b|警告|注意|⚠/i;
const HARMLESS = /\b(?:0|no|without)\s+(?:errors?|failures?|failed|warnings?|exceptions?)\b|\b(?:errors?|failed|failures?|warnings?)\s*[:=]\s*0\b|0\s*个?(?:错误|失败|警告|异常)|没有(?:错误|失败|警告|异常)/gi;

/** 粗略判断一行输出是不是在说出了错。「0 errors」这类不算。 */
export function severityOf(text: string): Severity | null {
  const line = text.length > MOST ? text.slice(0, MOST) : text;
  if (!ERROR.test(line) && !WARNING.test(line)) return null;
  const rest = line.replace(HARMLESS, "");
  return ERROR.test(rest) ? "error" : WARNING.test(rest) ? "warning" : null;
}

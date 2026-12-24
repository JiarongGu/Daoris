/** 读写统一格式的补丁（`git diff` 与普通 `diff -u`）。 */
import { countLines, type ChangeStatus, type DiffLine, type FileChange, type Hunk } from "./diff.ts";

const HUNK = /^@@+ -(\d+)(?:,(\d+))? \+(\d+)(?:,(\d+))? @@+ ?(.*)$/;

/** 有的助手不写 `---` 与 `+++`，只说动了哪份文件。 */
const TOLD = /^\*\*\* (Add|Update|Delete) File: (.+)$/;

/** git 会把含非 ASCII 字符的路径写成带八进制转义的引号串。 */
function unquote(path: string): string {
  if (!path.startsWith('"') || !path.endsWith('"')) return path;
  const bytes: number[] = [];
  const encoder = new TextEncoder();
  const body = path.slice(1, -1);
  const named: Record<string, number> = { n: 10, t: 9, r: 13, '"': 34, "\\": 92, a: 7, b: 8, f: 12, v: 11 };
  for (let index = 0; index < body.length; index++) {
    if (body[index] !== "\\") {
      const point = String.fromCodePoint(body.codePointAt(index)!);
      bytes.push(...encoder.encode(point));
      index += point.length - 1;
      continue;
    }
    const octal = /^[0-7]{1,3}/.exec(body.slice(index + 1, index + 4))?.[0];
    if (octal) {
      bytes.push(parseInt(octal, 8) & 255);
      index += octal.length;
    } else {
      index++;
      bytes.push(named[body[index]] ?? body.charCodeAt(index));
    }
  }
  return new TextDecoder().decode(new Uint8Array(bytes));
}

function sidePath(raw: string): string | undefined {
  // `--- a/path<制表符>时间`：时间只在普通 diff 里出现。
  const path = unquote(raw.split("\t")[0].trim());
  return path === "/dev/null" ? undefined : path.replace(/^[abciow]\//, "");
}

function headerPaths(rest: string): { old?: string; new?: string } {
  const quoted = /^("(?:[^"\\]|\\.)*"|\S+) ("(?:[^"\\]|\\.)*"|\S+)$/.exec(rest);
  if (quoted) return { old: sidePath(quoted[1]), new: sidePath(quoted[2]) };
  // 路径里有空格又没加引号：两边同名，从正中间分开。
  const middle = (rest.length - 1) / 2;
  return { old: sidePath(rest.slice(0, middle)), new: sidePath(rest.slice(middle + 1)) };
}

interface Draft {
  /** 只说了文件名，没有行号。 */
  told?: boolean;
  old?: string;
  new?: string;
  status?: ChangeStatus;
  hunks: Hunk[];
  binary?: boolean;
  oldMode?: string;
  newMode?: string;
  similarity?: number;
}

/** 这一行是不是一份文件的开头。 */
function startsFile(lines: readonly string[], at: number): boolean {
  return lines[at].startsWith("diff --git ") || TOLD.test(lines[at]) || (lines[at].startsWith("--- ") && !!lines[at + 1]?.startsWith("+++ "));
}

/** `path` 给没写文件名的补丁用：有的助手只交出 `@@` 段，或者光是带加减号的几行。 */
export function parsePatch(text: string, path?: string): FileChange[] {
  const lines = text.split(/\r?\n/);
  const files: FileChange[] = [];
  const used = new Map<string, number>();
  // 先写了文件名就照它读，这样 `git log -p` 的说明文字不会被当成改动。
  const named = lines.findIndex((_, at) => startsFile(lines, at));
  const first = lines.findIndex((line) => HUNK.test(line));
  const bare = path !== undefined && (named < 0 || (first >= 0 && first < named));
  let draft: Draft | null = bare ? { old: path, new: path, hunks: [] } : null;
  let index = 0;

  const close = () => {
    if (!draft) return;
    const { hunks, status, told: _, ...rest } = draft;
    const path = rest.new ?? rest.old;
    draft = null;
    if (path === undefined || (bare ? !hunks.length && !rest.binary : !path)) return;
    const copies = used.get(path) ?? 0;
    used.set(path, copies + 1);
    const moved = rest.old !== undefined && rest.new !== undefined && rest.old !== rest.new;
    files.push({
      id: copies ? `${path}#${copies}` : path,
      path,
      oldPath: moved ? rest.old : undefined,
      status: status ?? (rest.old === undefined ? "added" : rest.new === undefined ? "deleted" : moved ? "renamed"
        : !hunks.length && rest.newMode ? "mode" : "modified"),
      hunks,
      ...countLines(hunks),
      binary: rest.binary,
      oldMode: rest.oldMode,
      newMode: rest.newMode,
      similarity: rest.similarity,
    });
  };

  /**
   * 收下这一段的各行。先按行数收，不靠前缀猜哪里结束：被删的那行可能自己就以 `-- ` 开头。
   * 助手写的行数常常不准，数满以后紧跟着的加减行也算这一段。
   */
  const take = (oldFrom: number, newFrom: number, oldCount: number, newCount: number, heading?: string, unnumbered?: true): Hunk => {
    const body: DiffLine[] = [];
    let oldAt = oldFrom;
    let newAt = newFrom;
    const oldEnd = oldFrom + oldCount;
    const newEnd = newFrom + newCount;
    for (; index + 1 < lines.length; index++) {
      const next = lines[index + 1];
      const mark = next[0];
      if (mark === "\\") { markEnd(body); continue; }
      if (next === "" && index + 2 >= lines.length) break;
      // 行数写多了，下一份文件已经开头。真是删一行 `-- a` 加一行 `++ b` 的话，行数会正好收在这里。
      if (startsFile(lines, index + 1) && HUNK.test(lines[index + 3] ?? "") && (oldAt + 1 !== oldEnd || newAt + 1 !== newEnd)) break;
      if (oldAt >= oldEnd && newAt >= newEnd) {
        if (next === "-- " || startsFile(lines, index + 1)) break;
        if (next === "" && !((bare || unnumbered) && /^[ +-]/.test(lines[index + 2] ?? ""))) break;
      }
      if (mark === "+") body.push({ kind: "add", text: next.slice(1), newLine: newAt++ });
      else if (mark === "-") body.push({ kind: "del", text: next.slice(1), oldLine: oldAt++ });
      else if (mark === " " || next === "") body.push({ kind: "context", text: next.slice(1), oldLine: oldAt++, newLine: newAt++ });
      else break;
    }
    const olds = oldAt - oldFrom;
    const news = newAt - newFrom;
    const oldStart = olds ? oldFrom : oldFrom - 1;
    const newStart = news ? newFrom : newFrom - 1;
    return { id: `${oldStart},${olds}:${newStart},${news}`, oldStart, oldCount: olds, newStart, newCount: news, heading: heading || undefined, unnumbered, lines: body };
  };

  for (; index < lines.length; index++) {
    const line = lines[index];
    if (line.startsWith("diff --git ")) {
      close();
      draft = { ...headerPaths(line.slice(11)), hunks: [] };
      continue;
    }
    const told = TOLD.exec(line);
    if (told) {
      close();
      const name = told[2].trim();
      draft = { told: true, old: told[1] === "Add" ? undefined : name, new: told[1] === "Delete" ? undefined : name, hunks: [] };
      continue;
    }
    if (line.startsWith("--- ") && lines[index + 1]?.startsWith("+++ ")) {
      const current: Draft | null = draft;
      if (!current || (current as Draft).hunks.length) { close(); draft = { hunks: [] }; }
      const target = draft as unknown as Draft;
      target.old = sidePath(line.slice(4));
      target.new = sidePath(lines[++index].slice(4));
      continue;
    }
    if (!draft) continue;
    const open = draft as Draft;
    const hunk = HUNK.exec(line);
    if (hunk) {
      const oldCount = hunk[2] === undefined ? 1 : Number(hunk[2]);
      const newCount = hunk[4] === undefined ? 1 : Number(hunk[4]);
      const oldFrom = Number(hunk[1]) + (oldCount ? 0 : 1);
      const read = take(oldFrom, Number(hunk[3]) + (newCount ? 0 : 1), oldCount, newCount, hunk[5]);
      if (bare && !open.hunks.length && oldFrom === 1 && !read.oldCount) open.old = undefined;
      open.hunks.push(read);
      continue;
    }
    if (open.told && line.startsWith("*** Move to: ")) { open.new = line.slice(13).trim(); continue; }
    if ((bare || open.told) && /^(?:@@|[ +-])/.test(line)) {
      // 没写行号，只好接着上一段往下数。
      const last = open.hunks.at(-1);
      const titled = line.startsWith("@@");
      if (!titled) index--;
      const read = take(last ? last.oldStart + last.oldCount : 1, last ? last.newStart + last.newCount : 1, 0, 0,
        titled ? line.replace(/^@@+\s*|\s*@@+$/g, "") : undefined, true);
      if (read.lines.some((item) => item.kind !== "context")) open.hunks.push(read);
      continue;
    }
    if (line.startsWith("new file mode ")) { open.status = "added"; open.newMode = line.slice(14); open.old = undefined; }
    else if (line.startsWith("deleted file mode ")) { open.status = "deleted"; open.oldMode = line.slice(18); }
    else if (line.startsWith("old mode ")) open.oldMode = line.slice(9);
    else if (line.startsWith("new mode ")) open.newMode = line.slice(9);
    else if (line.startsWith("similarity index ")) open.similarity = parseInt(line.slice(17), 10);
    else if (line.startsWith("rename from ")) { open.status = "renamed"; open.old = unquote(line.slice(12)); }
    else if (line.startsWith("rename to ")) open.new = unquote(line.slice(10));
    else if (line.startsWith("copy from ")) { open.status = "copied"; open.old = unquote(line.slice(10)); }
    else if (line.startsWith("copy to ")) open.new = unquote(line.slice(8));
    else if (line.startsWith("Binary files ") || line === "GIT binary patch") open.binary = true;
  }
  close();
  return files;
}

function markEnd(body: DiffLine[]): void {
  const last = body.pop();
  if (last) body.push({ ...last, noNewline: true });
}

const MARKS = { context: " ", add: "+", del: "-" } as const;

/** 一行在补丁里的样子。 */
export const signed = (line: DiffLine): string => MARKS[line.kind] + line.text;

function range(start: number, count: number): string {
  return count === 1 ? String(start) : `${start},${count}`;
}

export function formatHunk(hunk: Hunk): string {
  const head = hunk.unnumbered ? "@@" : `@@ -${range(hunk.oldStart, hunk.oldCount)} +${range(hunk.newStart, hunk.newCount)} @@`;
  const body = hunk.lines.map((line) => `${signed(line)}${line.noNewline ? "\n\\ No newline at end of file" : ""}`);
  return [hunk.heading ? `${head} ${hunk.heading}` : head, ...body].join("\n");
}

/** 写成能直接交给 `git apply` 的补丁；可以只带其中几块。 */
export function formatPatch(file: FileChange, hunks: readonly Hunk[] = file.hunks): string {
  const old = file.oldPath ?? file.path;
  const head = [`diff --git a/${old} b/${file.path}`];
  if (file.status === "added") head.push(`new file mode ${file.newMode ?? "100644"}`);
  if (file.status === "deleted") head.push(`deleted file mode ${file.oldMode ?? "100644"}`);
  if (file.status === "renamed") head.push(`rename from ${old}`, `rename to ${file.path}`);
  if (file.status === "copied") head.push(`copy from ${old}`, `copy to ${file.path}`);
  if (hunks.length) {
    head.push(file.status === "added" ? "--- /dev/null" : `--- a/${old}`);
    head.push(file.status === "deleted" ? "+++ /dev/null" : `+++ b/${file.path}`);
  }
  return `${[...head, ...hunks.map(formatHunk)].join("\n")}\n`;
}

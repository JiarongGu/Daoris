/** 读调用栈：JavaScript、C#、Java、Python。 */
import type { FilePlace } from "./paths.ts";

export interface StackFrame {
  raw: string;
  name: string;
  place?: FilePlace;
  /** 不是自己的代码：依赖、运行时、标准库。 */
  external: boolean;
}

export interface StackSection { title: string; detail: string[]; frames: StackFrame[] }

const EXTERNAL = /node_modules|node:|^internal\/|site-packages|\blib\/python|\/usr\/lib|\.nuget|\/_\/src\/|[\\/]dist-packages[\\/]/;
const EXTERNAL_NAME = /^(?:System|Microsoft|java|javax|jdk|sun|kotlin|kotlinx|scala|org\.junit|Xunit|NUnit)\./;

function frameOf(line: string, next: string | undefined): { frame: StackFrame; used: number } | null {
  const text = line.trim();
  let found = /^File "(.+)", line (\d+)(?:, in (.+))?$/.exec(text);
  if (found) {
    const code = next !== undefined && /^\s{4,}\S/.test(next) && !/^\s*File "/.test(next);
    const place = { path: found[1], line: Number(found[2]) };
    return {
      frame: { raw: code ? `${line}\n${next}` : line, name: found[3] ?? "<module>", place, external: EXTERNAL.test(place.path) },
      used: code ? 2 : 1,
    };
  }
  // C#：`at Name(args) in path:line 12`
  found = /^(?:at|在) (.+?)(?: (?:in|位置) (.+?):(?:line|行号) (\d+))?$/.exec(text);
  if (!found) return null;
  if (found[2]) {
    return {
      frame: { raw: line, name: found[1], place: { path: found[2], line: Number(found[3]) }, external: EXTERNAL_NAME.test(found[1]) || EXTERNAL.test(found[2]) },
      used: 1,
    };
  }
  // JavaScript：`at name (path:12:3)` 或 `at path:12:3`
  const script = /^(?:(.*?) \()?(https?:\/\/[^()\s]+?|node:[^()\s]+?|(?:file:\/\/\/?)?(?:[A-Za-z]:[\\/])?[^():]+):(\d+):(\d+)\)?$/
    .exec(found[1].replace(/^async (?!.*\()/, ""));
  if (script) {
    const path = script[2].replace(/^file:\/\/(?:\/(?=[A-Za-z]:))?/, "");
    return {
      frame: { raw: line, name: script[1] || "<anonymous>", place: { path, line: Number(script[3]), column: Number(script[4]) }, external: EXTERNAL.test(path) },
      used: 1,
    };
  }
  // Java：`at a.b.C.method(File.java:12)`
  const java = /^(?:[\w.@-]+\/)?([\w.$<>]+)\(([\w$]+\.\w+):(\d+)\)$/.exec(found[1]);
  if (java) {
    return {
      frame: { raw: line, name: java[1], place: { path: java[2], line: Number(java[3]) }, external: EXTERNAL_NAME.test(java[1]) },
      used: 1,
    };
  }
  return { frame: { raw: line, name: found[1], external: EXTERNAL_NAME.test(found[1]) || !/[\\/]/.test(found[1]) }, used: 1 };
}

/** 一段文字里可能有几层原因，每层一节。读不出一帧时返回空数组。 */
export function parseStack(value: string): StackSection[] {
  const lines = value.split(/\r?\n/);
  const sections: StackSection[] = [];
  let title: string[] = [];
  let current: StackSection | null = null;
  for (let index = 0; index < lines.length;) {
    const line = lines[index];
    const read = frameOf(line, lines[index + 1]);
    if (read) {
      if (!current) {
        const said = title.filter((text) => text.trim());
        current = { title: said[0]?.trim() ?? "", detail: said.slice(1), frames: [] };
        sections.push(current);
        title = [];
      }
      current.frames.push(read.frame);
      index += read.used;
      continue;
    }
    index++;
    // Python 的 `~~~^^^` 标记与 C# 的「上一段调用栈结束」都不打断这一节。
    if (/^[\s~^]*$/.test(line) || /^\s*---\s.*---\s*$/.test(line)) continue;
    // Python 把错误写在帧的后面；此时还没有标题，就归给这一节。
    if (current && (!current.title || /^Traceback /.test(current.title))) {
      current.title = line.trim();
      current = null;
      continue;
    }
    current = null;
    title.push(line);
  }
  if (sections.length && title.length) sections[sections.length - 1].detail.push(...title.filter((text) => text.trim()));
  return sections;
}

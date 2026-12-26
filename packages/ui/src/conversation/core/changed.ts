// Which files a stretch of work changed, and by how much. Changed again and again, a file has changed by what lies between how it was and how it is.
import { diffText, netChange, type FileChange } from "../../developer/core/diff.ts";
import { parsePatch } from "../../developer/core/patch.ts";
import type { ToolCallData, ToolOutput } from "../types";

const outputsIn = ({ output }: ToolCallData): readonly ToolOutput[] => output === undefined ? [] : Array.isArray(output) ? output : [output];

/** 一次调用改了哪些文件，照它自己说的。 */
export function filesOf(call: ToolCallData): FileChange[] {
  return outputsIn(call).flatMap((output): FileChange[] => {
    if (output.type !== "diff") return [];
    const path = output.path ?? call.target ?? call.id;
    return output.patch !== undefined ? parsePatch(output.patch, path) : [diffText(output.before ?? null, output.after ?? null, { path })];
  });
}

export interface JoinedFiles { files: FileChange[]; changes: { path: string; added: number; removed: number }[]; missing: number }

/** 同一个文件改了几次，合成一份，按先后排。知道它原来的全文时，算的是最后和最初差多少；不知道时，几处改动接着放。 */
export function joinFiles(calls: readonly ToolCallData[]): JoinedFiles {
  const files = new Map<string, FileChange>(), told = new Map<string, JoinedFiles["changes"][number]>(), missing = new Set<string>();
  for (const call of calls) {
    const own = filesOf(call);
    if (!own.length) {
      const path = call.target ?? call.id, was = told.get(path);
      missing.add(path);
      told.set(path, { path, added: (was?.added ?? 0) + (call.delta?.added ?? 0), removed: (was?.removed ?? 0) + (call.delta?.removed ?? 0) });
    }
    for (const file of own) {
      const was = files.get(file.path);
      if (!was) { files.set(file.path, file); continue; }
      const hunks = file.hunks.map(hunk => ({ ...hunk, id: `${call.id}:${hunk.id}` })), { before: _, after: __, ...rest } = was;
      // 接着放的几处没有唯一的“改前全文”，去掉它，免得展开出对不上的行。
      files.set(file.path, netChange(was, file) ?? { ...rest, status: was.status === "added" ? "added" : file.status, hunks: [...was.hunks, ...hunks], additions: was.additions + file.additions, deletions: was.deletions + file.deletions });
    }
  }
  const paths = new Set([...files.keys(), ...told.keys()]);
  return {
    files: [...files.values()], missing: [...missing].filter(path => !files.has(path)).length,
    changes: [...paths].map(path => { const file = files.get(path), more = told.get(path); return { path, added: (file?.additions ?? 0) + (more?.added ?? 0), removed: (file?.deletions ?? 0) + (more?.removed ?? 0) }; }),
  };
}

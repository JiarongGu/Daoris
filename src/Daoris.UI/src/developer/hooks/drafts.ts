/**
 * 没发出去的文字放在这里。写评论的框会随滚动离开画面，也会随换文件消失，字不能跟着没。
 * 放在外层（`ChangeReview`）就跨文件都留着。
 */
import { createContext, use, useState } from "react";
import type { DiffAnchor } from "../core/review.ts";
import type { DiffSide } from "../core/diff.ts";

export type DraftStore = Map<string, string>;

export const DraftContext = createContext<DraftStore | null>(null);

export function useDraftStore(): DraftStore {
  const outer = use(DraftContext);
  const [own] = useState<DraftStore>(() => new Map());
  return outer ?? own;
}

const PREFIX = "new";

export function draftKey(file: string, anchor: DiffAnchor): string {
  return [PREFIX, anchor.side, anchor.startLine ?? anchor.line, anchor.line, file].join("|");
}

/** 某个文件里还没写完的新评论落在哪些行。 */
export function draftAnchors(store: DraftStore, file: string): DiffAnchor[] {
  const anchors: DiffAnchor[] = [];
  for (const key of store.keys()) {
    const [prefix, side, start, line, ...rest] = key.split("|");
    if (prefix !== PREFIX || rest.join("|") !== file) continue;
    anchors.push({ side: side as DiffSide, line: Number(line), startLine: start === line ? undefined : Number(start) });
  }
  return anchors;
}

import { isToken } from "../core/draft.ts";
import { cx, type RootProps } from "../../foundation/utils.ts";
import type { PromptDraft } from "../types.ts";
import { TokenChip } from "./TokenChip.tsx";
import "../styles/editor.css";

export interface DraftViewProps extends RootProps<HTMLSpanElement> {
  draft: string | PromptDraft;
  /** 最多几行，多了用省略号。 */
  lines?: number;
}

/** 只读地画出一份草稿。 */
export function DraftView({ draft, lines, className, style, ref }: DraftViewProps) {
  const parts = typeof draft === "string" ? [draft] : draft;
  return (
    <span ref={ref} className={cx("du-prompt-draft", lines !== undefined && "du-prompt-draft-clamp", className)} style={{ ...(lines === undefined ? undefined : { WebkitLineClamp: lines }), ...style }}>
      {parts.map((part, i) => isToken(part) ? <TokenChip key={i} token={part} plain /> : <span key={i}>{part}</span>)}
    </span>
  );
}

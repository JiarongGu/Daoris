import { useMemo } from "react";
import { cx, type RootProps } from "../../foundation/utils.ts";
import { compareText } from "../core/revise.ts";
import "./text-diff.css";

export interface TextDiffProps extends RootProps<HTMLSpanElement> { before: string; after: string }

/** 改动前后的字，删的划掉，加的标出。写成 ins 与 del，读屏也分得出。 */
export function TextDiff({ before, after, className, style, ref }: TextDiffProps) {
  const changes = useMemo(() => compareText(before, after), [before, after]);
  return (
    <span style={style} ref={ref} className={cx("du-documents-diff", className)}>
      {changes.map((change, at) => (change.type === "same" ? <span key={at}>{change.text}</span> : change.type === "added" ? <ins key={at}>{change.text}</ins> : <del key={at}>{change.text}</del>))}
    </span>
  );
}

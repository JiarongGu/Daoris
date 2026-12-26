/** 增减行数与文件的变更种类，几处共用。 */
import { cx, type RootProps } from "../../foundation/utils.ts";
import type { ChangeStatus } from "../core/diff.ts";
import { useWords } from "../words.ts";
import "../styles/base.css";
import "../styles/diff.css";

/** `+12 −3`；`bar` 加一条五格的比例。 */
export function DiffStat({ additions, deletions, bar, className, style, ref }: { additions: number; deletions: number; bar?: boolean } & RootProps<HTMLSpanElement>) {
  const words = useWords();
  const total = additions + deletions;
  // 哪怕只有一行，也至少占一格，不让少的那边消失。
  let green = total ? Math.round((additions / total) * 5) : 0;
  if (additions && !green) green = 1;
  if (deletions && green === 5) green = 4;
  const cells = Array.from({ length: 5 }, (_, index) => !total ? "none" : index < green ? "add" : "del");
  return (
    <span style={style} ref={ref} className={cx("du-developer-stat", className)} role="img" aria-label={words.stat(additions, deletions)} title={words.stat(additions, deletions)}>
      {(additions > 0 || !deletions) && <b data-kind="add">+{additions}</b>}
      {deletions > 0 && <b data-kind="del">−{deletions}</b>}
      {bar && <span className="du-developer-stat-bar">{cells.map((kind, index) => <i key={index} data-kind={kind} />)}</span>}
    </span>
  );
}

const LETTERS: Record<ChangeStatus, string> = { added: "增", deleted: "删", modified: "改", renamed: "名", copied: "复", mode: "权" };
const LATIN: Record<ChangeStatus, string> = { added: "A", deleted: "D", modified: "M", renamed: "R", copied: "C", mode: "T" };

export function StatusMark({ status, latin, className, style, ref }: { status: ChangeStatus; latin?: boolean } & RootProps<HTMLSpanElement>) {
  const words = useWords();
  return <span style={style} ref={ref} className={cx("du-developer-status", className)} data-status={status} title={words.changeStatus[status]} aria-label={words.changeStatus[status]} role="img">{(latin ?? words.latinMarks ? LATIN : LETTERS)[status]}</span>;
}

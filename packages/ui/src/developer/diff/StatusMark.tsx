/** 文件的变更种类，几处共用。 */
import { cx, type RootProps } from "../../foundation/utils.ts";
import type { ChangeStatus } from "../core/diff.ts";
import { useWords } from "../words.ts";
import "../styles/base.css";
import "../styles/diff.css";

const LETTERS: Record<ChangeStatus, string> = { added: "增", deleted: "删", modified: "改", renamed: "名", copied: "复", mode: "权" };
const LATIN: Record<ChangeStatus, string> = { added: "A", deleted: "D", modified: "M", renamed: "R", copied: "C", mode: "T" };

export function StatusMark({ status, latin, className, style, ref }: { status: ChangeStatus; latin?: boolean } & RootProps<HTMLSpanElement>) {
  const words = useWords();
  return <span style={style} ref={ref} className={cx("du-developer-status", className)} data-status={status} title={words.changeStatus[status]} aria-label={words.changeStatus[status]} role="img">{(latin ?? words.latinMarks ? LATIN : LETTERS)[status]}</span>;
}

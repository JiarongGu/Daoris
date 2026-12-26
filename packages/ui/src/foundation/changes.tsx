import { cx, type RootProps } from "./utils.ts";
import { useWords } from "./words.tsx";
import "./changes.css";

export interface ChangeCountProps extends RootProps<HTMLSpanElement> {
  added: number;
  removed: number;
  /** 后面加一条五格的比例。 */
  bar?: boolean;
}

/** 增减了几行：`+12 −3`。颜色之外还有正负号。没有增减就不画。 */
export function ChangeCount({ added, removed, bar, className, style, ref }: ChangeCountProps) {
  const said = useWords().linesChanged(added, removed), total = added + removed;
  if (!total) return null;
  // 哪怕只有一行，也至少占一格，不让少的那边消失。
  const cells = Math.min(Math.max(Math.round((added / total) * 5), added ? 1 : 0), removed ? 4 : 5);
  return (
    <span style={style} ref={ref} className={cx("du-foundation-changes", className)} role="img" aria-label={said} title={said}>
      {added > 0 && <b data-kind="added">+{added}</b>}
      {removed > 0 && <b data-kind="removed">−{removed}</b>}
      {bar && <span className="du-foundation-changes-bar">{Array.from({ length: 5 }, (_, at) => <i key={at} data-kind={at < cells ? "added" : "removed"} />)}</span>}
    </span>
  );
}

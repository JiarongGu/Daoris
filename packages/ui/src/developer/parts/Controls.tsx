/** 本目录内部用的几个紧凑控件，不对外导出。按钮直接用 foundation 的。 */
import { cx } from "../../foundation/utils.ts";
import { useWords } from "../words.ts";
import "../styles/base.css";

const WIDTHS = [42, 68, 55, 80, 34, 61, 74, 28, 50, 66, 38, 72];
const STEPS = [0, 2, 4, 4, 2];

/** 代码还没来时的占位：几条长短不一的灰条。 */
export function CodeSkeleton({ rows = 9, label, className }: { rows?: number; label?: string; className?: string }) {
  const words = useWords();
  return (
    <div className={cx("du-developer-skeleton", className)} role="status" aria-busy="true">
      <span className="du-foundation-hidden">{label ?? words.loading}</span>
      {Array.from({ length: rows }, (_, index) => (
        <span key={index} aria-hidden="true" style={{ width: `${WIDTHS[index % WIDTHS.length]}%`, marginInlineStart: `${STEPS[index % STEPS.length]}ch` }} />
      ))}
    </div>
  );
}

/** 概览标尺：在滚动条旁标出结果、问题与改动在全文的什么位置，点一下就到。 */
import { memo, useMemo } from "react";
import "../styles/base.css";

export type RulerTone = "found" | "error" | "warning" | "info" | "added" | "removed" | "changed" | "comment" | "selected";

export interface RulerMark { row: number; tone: RulerTone }

const SLOTS = 240;
const ORDER: Record<RulerTone, number> = { selected: 0, added: 1, removed: 2, changed: 3, info: 4, comment: 5, warning: 6, error: 7, found: 8 };

export const Ruler = memo(function Ruler({ count, marks, onJump }: {
  count: number; marks: readonly RulerMark[]; onJump: (row: number) => void;
}) {
  // 几千处结果压成两百多格，相邻同色的连成一段。
  const bars = useMemo(() => {
    const slots = new Map<number, RulerMark>();
    for (const mark of marks) {
      const slot = Math.min(SLOTS - 1, Math.floor((mark.row / Math.max(1, count)) * SLOTS));
      const known = slots.get(slot);
      if (!known || ORDER[mark.tone] > ORDER[known.tone]) slots.set(slot, mark);
    }
    const result: { from: number; to: number; row: number; tone: RulerTone }[] = [];
    for (const [slot, mark] of [...slots].sort((a, b) => a[0] - b[0])) {
      const last = result[result.length - 1];
      if (last && last.tone === mark.tone && last.to === slot) last.to = slot + 1;
      else result.push({ from: slot, to: slot + 1, row: mark.row, tone: mark.tone });
    }
    return result;
  }, [count, marks]);
  if (!bars.length) return null;
  return (
    <div className="du-developer-ruler" aria-hidden="true">
      {bars.map((bar) => (
        <span
          key={bar.from} data-tone={bar.tone}
          style={{ top: `${(bar.from / SLOTS) * 100}%`, height: `max(3px, ${((bar.to - bar.from) / SLOTS) * 100}%)` }}
          onClick={() => onJump(bar.row)}
        />
      ))}
    </div>
  );
});

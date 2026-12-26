// 截短了就说清楚：看到的是哪一段，一共多少，完整的在哪里，怎么拿到。
import { cx } from "../../foundation/utils.ts";
import type { RootProps } from "../../foundation/utils.ts";
import { Button, CopyButton, TextButton } from "../../foundation/Button.tsx";
import { InlineMessage } from "../../foundation/Feedback.tsx";
import { Truncate } from "../../foundation/Text.tsx";
import { isCut } from "../core/facts.ts";
import type { OutputExtent } from "../types.ts";
import { useWords } from "../words.ts";
import "../styles/parts.css";

export interface ExtentNoteProps extends RootProps {
  extent?: OutputExtent | undefined;
  /** 完整结果在哪里。 */
  place?: string | undefined;
  onOpenPlace?: (() => unknown) | undefined;
  /** 给了就能当场载入全部。 */
  onWhole?: (() => unknown) | undefined;
  busy?: boolean;
  /** 还在写。 */
  live?: boolean;
  /** 载入全部没成的原因。 */
  error?: string | undefined;
}

/** 一行说明：已展示多少、总共多少、完整结果在哪里。前面的小刻度画出看到的是哪一段。 */
export function ExtentNote({ extent, place, onOpenPlace, onWhole, busy, live, error, className, style, ref }: ExtentNoteProps) {
  const words = useWords();
  const cut = isCut(extent);
  if (!extent && !place && !error) return null;
  const share = extent?.total ? Math.max(0.06, Math.min(1, extent.shown / extent.total)) : undefined;
  const tail = extent?.part === "tail";
  return (
    <div style={style} ref={ref} className={cx("du-outputs-extent", className)} data-cut={cut || undefined}>
      {extent && (
        <span className="du-outputs-extent-count">
          {cut && share !== undefined && <span aria-hidden="true" className="du-outputs-extent-scale"><i style={{ width: `${share * 100}%`, marginInlineStart: tail ? "auto" : undefined }} /></span>}
          <span>{!cut ? live ? words.growing(extent.shown, extent.unit) : words.all(extent.shown, extent.unit)
            : <><b>{(tail ? words.shownTail : words.shownHead)(extent.shown, extent.unit)}</b>{extent.total === undefined ? `（${words.unknownTotal}）` : ` / ${words.ofTotal(extent.total, extent.unit)}`}</>}</span>
          {cut && (extent.dropped || extent.tooLarge) && <span className="du-outputs-quiet">{extent.tooLarge ? words.tooLarge : tail ? words.dropped : words.droppedTail}</span>}
        </span>
      )}
      {place && (
        <span className="du-outputs-extent-place">
          <span className="du-outputs-quiet">{words.wholeAt}</span>
          {onOpenPlace ? <TextButton tone="neutral" action={onOpenPlace} hint={words.openPlace}><span className="du-outputs-path">{place}</span></TextButton> : <Truncate at="middle" className="du-outputs-path">{place}</Truncate>}
          <CopyButton value={place} size="xs" label={words.copyPlace} />
        </span>
      )}
      {error && <InlineMessage tone="danger">{error}</InlineMessage>}
      {cut && !extent?.dropped && !extent?.tooLarge && (onWhole ? <Button size="xs" variant="soft" icon="unfold" busy={busy} onClick={() => void onWhole()}>{error ? words.retry : busy ? words.wholeBusy : words.whole}</Button> : live && <span className="du-outputs-quiet">{words.wholeAfter}</span>)}
    </div>
  );
}

// 放在对话里的几行摘录：先看个大概，要细看就到旁边去。
import { cx } from "../../foundation/utils.ts";
import type { RootProps } from "../../foundation/utils.ts";
import { useWords as useSharedWords } from "../../foundation/words.tsx";
import { Button } from "../../foundation/Button.tsx";
import { useReading } from "../core/content.ts";
import { describe, useExtent } from "../core/facts.ts";
import { isLive } from "../core/gather.ts";
import { ActProblem, OutputActs, useOutputActs } from "../parts/Acts.tsx";
import { ExtentNote } from "../parts/ExtentNote.tsx";
import { OutputMark } from "../parts/Mark.tsx";
import { useOutputParts, useOutputs } from "../OutputsProvider.tsx";
import type { OutputItem } from "../types.ts";
import { useWords } from "../words.ts";
import { OutputBody } from "./OutputBody.tsx";
import "../styles/parts.css";
import "../styles/reader.css";

export interface OutputExcerptProps extends RootProps<HTMLElement> {
  item: OutputItem;
  /** 最多几行高。 */
  lines?: number;
  /** 外面已经写了它是什么时关掉标题。 */
  head?: boolean;
}

/** 摘录。截短了会写明看到多少、一共多少、完整的在哪里。 */
export function OutputExcerpt({ item, lines = 10, head = true, className, style, ref }: OutputExcerptProps) {
  const words = useWords();
  const { locale } = useSharedWords();
  const { store, handlers } = useOutputParts();
  const { items, current, shown, open } = useOutputs();
  const acting = useOutputActs(item);
  const reading = useReading(store, item, handlers.onLoad, words.failed);
  const extent = useExtent(reading.piece?.content, reading.piece?.extent);
  return (
    <section style={style} ref={ref} className={cx("du-outputs-excerpt", className)} data-active={shown && current?.id === item.id || undefined} aria-label={item.title}>
      {head && <header><OutputMark item={item} /><strong className="du-outputs-ellipsis">{item.title}</strong><span className="du-outputs-quiet">{describe(item, words, locale, items)}</span><OutputActs acting={acting} size="xs" reveal={false} /></header>}
      <div className="du-outputs-excerpt-body"><OutputBody item={item} reading={reading} acting={acting} variant="excerpt" lines={lines} /></div>
      <footer>
        <ExtentNote extent={extent} place={item.place} live={isLive(item)} busy={reading.refreshing} error={reading.piece ? reading.error : undefined} onOpenPlace={acting.can.place ? acting.run.place : undefined} onWhole={reading.canWhole ? () => reading.load("whole") : undefined} />
        <Button size="xs" variant="ghost" icon="panelRight" onClick={() => open(item.id)}>{words.open}</Button>
      </footer>
      <ActProblem acting={acting} />
    </section>
  );
}

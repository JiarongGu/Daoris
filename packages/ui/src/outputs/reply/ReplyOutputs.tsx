/*
  挂在一次回复下面：交出了什么，一样一行，改了几行、从哪里来、怎么处理都在这一行里。
  只先列几样，其余在原处展开，或者去旁边只看这一次的。对话里已经有全文的不再列一遍，做过的事也不重复，从每项的菜单可打开这一轮的过程。
  什么都没交出时整块不出现。
*/
import { cx } from "../../foundation/utils.ts";
import type { RootProps } from "../../foundation/utils.ts";
import { useMemo } from "react";
import { TextButton } from "../../foundation/Button.tsx";
import { Icon } from "../../foundation/Icon.tsx";
import { bundleKey, groupOf, isChangeOnly, isLive, isTrouble } from "../core/gather.ts";
import { useLeads } from "../list/List.tsx";
import { OutputRow, useApart } from "../list/OutputRow.tsx";
import { ReviewableChanges } from "../parts/Changes.tsx";
import { Few } from "../parts/Few.tsx";
import { useOutputs } from "../OutputsProvider.tsx";
import { useWords } from "../words.ts";
import "../styles/parts.css";
import "../styles/reply.css";

export interface ReplyOutputsProps extends RootProps<HTMLElement> {
  /** 哪一次回复，对应 OutputTurn 的 id。 */
  turn: string;
  /** 先列几样，其余在原处展开。默认 4。 */
  most?: number;
}

/** 这次回复交出的东西。放进会话流的 custom 条目里就行。 */
export function ReplyOutputs({ turn, most = 4, className, style, ref }: ReplyOutputsProps) {
  const words = useWords();
  const { items, open, list } = useOutputs();
  const leads = useLeads();
  // 做好的东西在前，次序和面板里一样，收起来的才不会正好是最该看的；只是改过的文件跟在后面，照审阅时的次序。
  const { lines, steps } = useMemo(() => {
    const { deliveries, process } = groupOf(turn, items.filter((item) => item.turn === turn && !item.told));
    const { cards, rows } = leads(deliveries.filter((one) => !isChangeOnly(one)).reverse());
    return { lines: [...[...cards, ...rows].map(({ one }) => one), ...deliveries.filter(isChangeOnly)], steps: process.length > 0 };
  }, [items, turn, leads]);
  const apart = useApart(lines);
  if (!lines.length) return null;
  const changed = lines.flatMap(({ change }) => change ?? []), review = lines.find((one) => one.review)?.review;
  return (
    <section style={style} ref={ref} className={cx("du-outputs-reply", className)} aria-label={words.replyOutputs}>
      <div className="du-outputs-made">
        {changed.length > 1 && review && (
          <header><Icon name="diff" size="md" /><span className="du-outputs-ellipsis">{review.title}</span>
            <ReviewableChanges named added={changed.reduce((sum, { added }) => sum + added, 0)} removed={changed.reduce((sum, { removed }) => sum + removed, 0)} onReview={() => open(review.id)} /></header>
        )}
        <ul><Few all={lines} most={most} keep={({ item }) => isLive(item) || isTrouble(item)} beside={<TextButton tone="neutral" icon="panelRight" onClick={() => list({ turn, section: "delivery" })}>{words.allBeside(lines.length)}</TextButton>}>
          {(one) => <OutputRow key={bundleKey(one)} of={one} variant="reply" apart={apart.get(bundleKey(one))} onSteps={steps ? () => list({ turn, section: "process" }) : undefined} />}
        </Few></ul>
      </div>
    </section>
  );
}

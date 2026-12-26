/*
  一样东西占的一行。对话里、面板里、不靠会话的清单和别的窄栏里都是它，差别只在各处填进来的话。
  名字在前，说明让位给名字；右边是改了几行，行尾是时间和能做的事。有得看时同一个元素变成一张卡片，焦点和滚动都不丢。
*/
import { useRef, type ReactNode } from "react";
import { PeekView, usePeek, type ShelfPeekSource } from "../shelf/PeekView.tsx";
import { useReadingShelf } from "../shelf/ShelfSplit.tsx";
import { RowTold, type RowToldProps } from "./RowTold.tsx";
import "../styles/parts.css";
import "../styles/shelf.css";

export interface LineProps extends RowToldProps {
  id: string;
  variant: "delivery" | "process";
  state?: string | undefined;
  /** 正开着的，和刚读过的。 */
  current?: boolean | undefined;
  last?: boolean | undefined;
  /** 跟着上一件来的，缩进一级。 */
  under?: boolean | undefined;
  /** 给了就在有得看时画成卡片。 */
  peek?: ShelfPeekSource | undefined;
  /** 卡片上已经有画面，图标只说是哪一类。 */
  icon: (card: boolean) => ReactNode;
  name: ReactNode;
  /** 跟在名字后面的小记号。 */
  badge?: ReactNode;
  /** 名字下面另起的一行。 */
  second?: ReactNode;
  /** 放不下时悬停看到的全文。 */
  title?: string | undefined;
  /** 行尾的一小句，写在时间前面。 */
  description?: string | undefined;
  time?: ReactNode;
  /** 改了几行、先前有几份。 */
  marks?: ReactNode;
  actions?: ReactNode;
  /** 能做的事一直露着，不和时间换位置。 */
  still?: boolean | undefined;
  onOpen: () => void;
  /** 这一行下面的。 */
  children?: ReactNode;
}

export function Line({ id, variant, state, current, last, under, peek: source, icon, name, badge, second, title, description, time, marks, actions, still, onOpen, children, told, says, below, ...rest }: LineProps) {
  const spot = useRef<HTMLLIElement>(null), reading = useReadingShelf(), here = current || undefined;
  const { peek, waiting, onBroken } = usePeek(source, spot, reading !== undefined);
  const card = reading !== "beside" && (peek !== undefined || waiting);
  const end = !card && (description || time) && <span className="du-outputs-row-time">{description}{description && time && " · "}{time}</span>;
  return (
    <li ref={spot} className="du-outputs-row" data-variant={variant} data-state={state} data-current={here} data-last={last || undefined} data-card={card || undefined} data-under={under && !card || undefined}>
      <div className="du-outputs-row-line">
        {card && <PeekView peek={peek} onBroken={onBroken} />}
        <button type="button" className="du-outputs-row-open" data-outputs-stop data-outputs-item={id} aria-current={here} title={title} onClick={onOpen}>
          <span className="du-outputs-row-icon">{icon(card)}</span>
          <span className="du-outputs-row-words">
            <span className="du-outputs-row-title">
              {name}{badge}
              <RowTold {...rest} told={card && !rest.trouble ? [told, description].filter(Boolean).join(" · ") : told} says={card ? undefined : says} below={below && !card} />
              {card && time && <small>{time}</small>}
            </span>
            {second}
          </span>
        </button>
        {marks}
        {still ? <>{end}{actions}</> : <span className="du-outputs-shelf-end">{end}{actions}</span>}
      </div>
      {children}
    </li>
  );
}

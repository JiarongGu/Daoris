import type { RootProps } from "../../foundation/utils.ts";
import { useState } from "react";
import { groupBy } from "../core/group.ts";
import { toTime } from "../core/time.ts";
import type { AccessRecord } from "../core/types.ts";
import { useAccessClock, useAccessWords } from "../settings.tsx";
import { useReport } from "../parts/act.ts";
import { Item, Panel, Trouble } from "../parts/bits.tsx";
import { Button, Chips, Empty, Timestamp, renderIcon } from "../parts/shared.ts";
import "../styles/base.css";

export interface AccessHistoryProps extends RootProps<HTMLElement> {
  records: readonly AccessRecord[];
  /** 不像平时的那条，人认了没有。说不是我时由宿主去收回。 */
  onAnswer?: (record: string, mine: boolean) => unknown;
  /** 还有更早的。 */
  onLoadMore?: () => unknown;
}

/** 登录、授权、换密钥、撤销，按天排。不像平时的那条请人认一下，说“不是我”时由宿主去收回。 */
export function AccessHistory({ records, onAnswer, onLoadMore, className, style, ref }: AccessHistoryProps) {
  const words = useAccessWords(), w = words.history, report = useReport({ onAnswer }), now = useAccessClock(), [picked, pick] = useState<readonly string[]>([]);
  const kinds = [...new Set(records.map((one) => one.kind).filter((kind): kind is string => !!kind))], live = picked.filter((kind) => kinds.includes(kind));
  const shown = records.filter((one) => !live.length || one.kind && live.includes(one.kind)).toSorted((a, b) => (toTime(b.at) ?? 0) - (toTime(a.at) ?? 0));
  const day = (at: number) => {
    const date = new Date(at), today = new Date(now), back = Math.round((new Date(today.getFullYear(), today.getMonth(), today.getDate()).getTime() - new Date(date.getFullYear(), date.getMonth(), date.getDate()).getTime()) / 86_400_000);
    return back === 0 ? w.today : back === 1 ? w.yesterday : new Intl.DateTimeFormat(words.locale, { month: "long", day: "numeric", weekday: "short", ...(date.getFullYear() === today.getFullYear() ? {} : { year: "numeric" }) }).format(date);
  };
  return (
    <Panel className={className} style={style} ref={ref} title={w.title} description={w.detail}>
      {kinds.length > 1 && <Chips size="sm" aria-label={w.filter} value={live} onChange={pick} options={kinds.map((kind) => ({ value: kind, label: kind }))} />}
      {shown.length === 0 && <Empty layout="line" title={w.empty} />}
      {groupBy(shown, (one) => day(toTime(one.at) ?? 0)).map(([name, list]) => (
        <section key={name} className="du-identity-group" aria-label={name}>
          <header><h4>{name}</h4></header>
          <ul className="du-identity-list">
            {list.map((one) => (
              <Item key={one.id} data-unusual={one.unusual || undefined} mark={<span className="du-identity-glyph" data-tone={one.unusual ? "warning" : one.tone}>{renderIcon(one.icon ?? (one.unusual ? "warning" : "key"), "md")}</span>} title={<span>{one.title}</span>}
                description={[<Timestamp key="at" at={one.at} format="time" />, one.by, one.device, one.place, one.description]}
                below={<>{one.unusual && <span className="du-identity-note" data-tone="warning">{w.unusual}</span>}<Trouble of={report} at={one.id} /></>}
                side={one.unusual && onAnswer && <><Button size="sm" disabled={report.busy(one.id)} onClick={() => report.send("onAnswer", [one.id, true], one.id)}>{w.mine}</Button><Button size="sm" tone="danger" busy={report.busy(one.id)} onClick={() => report.send("onAnswer", [one.id, false], one.id)}>{w.notMine}</Button></>} />
            ))}
          </ul>
        </section>
      ))}
      {onLoadMore && <Button size="sm" variant="ghost" action={onLoadMore}>{w.more}</Button>}
    </Panel>
  );
}

import { useState } from "react";
import type { ReactNode } from "react";
import { Empty } from "../foundation/empty.tsx";
import { Icon } from "../foundation/icon.tsx";
import { Button } from "../foundation/button.tsx";
import type { Awaitable, Person, TimeInput, Tone } from "./types.ts";
import { Avatar } from "./People.tsx";
import { useAction, useNow } from "./internal/hooks.ts";
import { dayHeading, fullTime, relativeTime, toTime } from "./internal/time.ts";
import "./styles/base.css";
import "./styles/review.css";
import { SkeletonRows } from "../foundation/loading.tsx";
import { Callout } from "../foundation/feedback.tsx";
import "./styles/people.css";

export interface ActivityChange {
  field: string;
  from?: string;
  to?: string;
}

export interface ActivityEvent {
  id: string;
  /** 不给表示系统自动发生。 */
  actor?: Person;
  /** 接在名字后面的话，例如「把场地改到二楼」。 */
  text: ReactNode;
  at: TimeInput;
  tone?: Tone;
  icon?: ReactNode;
  changes?: readonly ActivityChange[];
  detail?: ReactNode;
}

export interface TimelineProps {
  events: readonly ActivityEvent[];
  label?: string;
  order?: "newest" | "oldest";
  /** 先显示几条；其余点开再看。 */
  initialCount?: number;
  /** 还有更早的记录没取回来。 */
  onLoadEarlier?: () => Awaitable<unknown>;
  loading?: boolean;
  emptyText?: string;
  now?: TimeInput;
}

/** 一件事从头到尾发生过什么。按天分段，改动写成「原来 → 现在」。 */
export function Timeline({ events, label = "活动记录", order = "newest", initialCount, onLoadEarlier, loading = false, emptyText = "还没有活动", now }: TimelineProps) {
  const at = useNow(now);
  const [all, setAll] = useState(false);
  const action = useAction();
  const sorted = [...events].sort((a, b) => (toTime(b.at) - toTime(a.at)) * (order === "newest" ? 1 : -1));
  const cut = !all && initialCount !== undefined && sorted.length > initialCount;
  const shown = !cut ? sorted : order === "newest" ? sorted.slice(0, initialCount) : sorted.slice(sorted.length - (initialCount ?? 0));

  const days: Array<{ heading: string; events: ActivityEvent[] }> = [];
  for (const event of shown) {
    const heading = dayHeading(event.at, at);
    const last = days[days.length - 1];
    if (last?.heading === heading) last.events.push(event);
    else days.push({ heading, events: [event] });
  }

  const more = (
    <>
      {cut && <Button size="sm" variant="ghost" className="du-workspace-start" onClick={() => setAll(true)}>再看 {sorted.length - shown.length} 条</Button>}
      {!cut && onLoadEarlier && <Button size="sm" variant="ghost" className="du-workspace-start" busy={action.pending !== null} onClick={() => void action.run("earlier", onLoadEarlier)}>载入更早的</Button>}
      {action.error && <Callout size="sm" tone="danger" live onRetry={onLoadEarlier && (() => void action.run("earlier", onLoadEarlier))}>{action.error}</Callout>}
    </>
  );

  return (
    <section className="du-workspace-root du-workspace-timeline" aria-label={label}>
      {loading ? <SkeletonRows rows={4} label="正在载入活动" /> : events.length === 0 ? <Empty art={<Icon name="clock" size="lg" />} title={emptyText} /> : (
        <>
          {order === "oldest" && more}
          {days.map((day) => (
            <div key={day.heading}>
              <h4 className="du-workspace-day">{day.heading}</h4>
              <ol>
                {day.events.map((event) => (
                  <li key={event.id} className="du-workspace-event" data-tone={event.tone ?? "neutral"}>
                    <span className="du-workspace-event-mark">
                      {event.icon ?? (event.actor ? <Avatar person={event.actor} size="sm" decorative /> : <span className="du-workspace-dot" data-tone={event.tone ?? "neutral"} />)}
                    </span>
                    <div className="du-workspace-event-main">
                      <p>
                        {event.actor && <b>{event.actor.name}</b>}
                        <span>{event.text}</span>
                        <time title={fullTime(event.at)}>{relativeTime(event.at, at)}</time>
                      </p>
                      {event.changes && event.changes.length > 0 && (
                        <dl className="du-workspace-changes">
                          {event.changes.map((change) => (
                            <div key={change.field}>
                              <dt>{change.field}</dt>
                              <dd>
                                {change.from !== undefined && <><del>{change.from}</del><Icon name="arrowRight" size="xs" label="改为" /></>}
                                {change.to !== undefined ? <ins>{change.to}</ins> : <span className="du-workspace-hint">清空</span>}
                              </dd>
                            </div>
                          ))}
                        </dl>
                      )}
                      {event.detail && <div className="du-workspace-event-detail">{event.detail}</div>}
                    </div>
                  </li>
                ))}
              </ol>
            </div>
          ))}
          {order === "newest" && more}
        </>
      )}
    </section>
  );
}

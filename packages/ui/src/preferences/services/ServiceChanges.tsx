import { cx } from "../../foundation/utils.ts";
import type { RootProps } from "../../foundation/utils.ts";
import { useMemo, useState, type ReactNode } from "react";
import { Button, ToggleButton } from "../../foundation/Button.tsx";
import { dateFormat, toTime, type Moment } from "../../foundation/format.ts";
import { Badge } from "../../foundation/Status.tsx";
import type { Tone } from "../../foundation/utils.ts";
import { useWords } from "../../foundation/words.tsx";
import { arrangeChanges } from "./changes.ts";
import { titleOfKey } from "./Standing.tsx";
import type { ServiceChange, ServiceTarget } from "./types.ts";
import { useServiceWords, type ServiceWords } from "./words.tsx";
import "../preferences.css";
import "./services.css";

const clock = (at: Moment, locale: string) => dateFormat(locale, { hour: "2-digit", minute: "2-digit", second: "2-digit", hourCycle: "h23" }).format(toTime(at));

/** 一处变化用什么话说。只说前后两份读数的差别，不猜中间发生了什么。 */
function describe(words: ServiceWords, change: ServiceChange): { title: ReactNode; note?: ReactNode; tone?: Tone } {
  const said = words.change;
  const kinds = (list: readonly string[]) => list.map((kind) => <code key={kind} className="du-preferences-kind">{kind}</code>);
  switch (change.what) {
    case "record": return change;
    case "listed": return { title: said.listed, note: words.phases[change.phase] };
    case "unlisted": return { title: said.unlisted };
    case "phase": return { title: words.phases[change.to], note: change.text, tone: change.to === "failed" ? "danger" : change.to === "running" ? "success" : "warning" };
    case "attached": return { title: said.attached, tone: "success" };
    case "detached": return { title: said.detached, tone: "danger" };
    case "stood": return { title: <>{said.stood}{words.stances[change.does]} {kinds(change.kinds)}</>, tone: "accent" };
    case "left": return { title: <>{said.left}{words.stances[change.does]} {kinds(change.kinds)}</>, tone: "warning" };
    case "turns": return { title: said.turns(change.from, change.to), tone: change.to > change.from ? "accent" : undefined };
    case "said": return { title: change.text };
    case "recounted": return { title: said.recounted, note: said.recountedNote };
    case "watched": return { title: said.watched };
    case "unwatched": return { title: said.unwatched, note: said.unwatchedNote };
    case "moved": {
      const { had, inHand: [held, holds], waiting: [queued, queues], looks } = change, stance = words.stances[change.does];
      const numbers = [held !== holds && `${words.inHand} ${held} → ${holds}`, queued !== queues && `${words.waiting} ${queued} → ${queues}`].filter(Boolean).join(" · ");
      const notes = [numbers && `${numbers}。`, had > 0 && looks === 1 && !held && !holds && said.passed, holds < held && said.outcome, looks > 1 && said.looks(looks)].filter(Boolean).join("");
      return { title: <>{had > 0 ? said.received(stance, had) : holds < held ? said.settled(stance, held - holds) : said.queued(stance)} {kinds(change.kinds)}</>, note: notes, tone: "accent" };
    }
  }
}

export interface ServiceChangesProps extends RootProps<HTMLElement> {
  /** 宿主比出来的变化，也可以并进运行记录里的事。先后不限。 */
  changes: readonly ServiceChange[];
  since?: Moment;
  onMark?: () => void;
  /** 正在看哪个插件。给了就能只看它的。 */
  plugin?: string;
  onLocate?: (target: ServiceTarget) => void;
  /** 先显示几条，默认 30。 */
  initial?: number;
}

/** 从起点以来看到的变化，新的在上。停住之后新来的只计数，正在读的一行不会被推走。 */
export function ServiceChanges({ changes, since = 0, onMark, plugin, onLocate, initial = 30, className, style, ref }: ServiceChangesProps) {
  const words = useServiceWords(), { locale } = useWords();
  const [held, hold] = useState<readonly ServiceChange[]>(), [only, setOnly] = useState(true), [all, setAll] = useState(false);
  const fresh = useMemo(() => { const known = new Set(held?.map(({ id }) => id)); return held ? changes.filter(({ id }) => !known.has(id)).length : 0; }, [held, changes]);
  const [recent, older] = useMemo(() => {
    const mine = (held ?? changes).filter(({ target }) => !only || !plugin || !target || target.plugin === plugin), from = toTime(since);
    return [arrangeChanges(mine.filter(({ at }) => toTime(at) >= from)), arrangeChanges(mine.filter(({ at }) => toTime(at) < from))];
  }, [held, changes, only, plugin, since]);
  const lines = [...recent, ...older], shown = all ? lines : recent.slice(0, initial);
  return <section style={style} ref={ref} className={cx("du-preferences-changes", className)} aria-label={words.changes}>
    <header>
      <div><h3>{words.changes}</h3><p>{words.changesNote}{toTime(since) > 0 && ` ${words.since} ${clock(since, locale)}`}</p></div>
      <div className="du-preferences-changes-actions">
        {plugin && <ToggleButton size="xs" variant="ghost" pressed={only} onPressedChange={setOnly}>{words.only}</ToggleButton>}
        <Button size="xs" variant={held ? "soft" : "ghost"} icon={held ? "play" : "pause"} onClick={() => hold(held ? undefined : changes)}>{held ? words.release(fresh) : words.hold}</Button>
        {onMark && <Button size="xs" variant="ghost" icon="flag" onClick={() => { hold(undefined); setAll(false); onMark(); }}>{words.mark}</Button>}
      </div>
    </header>
    {!shown.length && <p className="du-preferences-note">{words.noChanges}</p>}
    <ol>{shown.map((change) => {
      const { title, note, tone } = describe(words, change), { target } = change;
      const where = target && [(!only || !plugin) && target.plugin, target.layer && titleOfKey(words, target.layer)].filter(Boolean).join(" · ");
      const text = <>
        <time dateTime={new Date(toTime(change.at)).toISOString()}>{clock(change.at, locale)}</time>
        <span className="du-preferences-change-words"><span>{where && <b>{where}</b>}{title}</span>{note && <small>{note}</small>}</span>
        {change.what === "record" && <Badge size="sm" variant="outline">{words.record}</Badge>}
      </>;
      return <li key={change.id} data-tone={tone}>{target && onLocate ? <button type="button" onClick={() => onLocate(target)}>{text}</button> : <div>{text}</div>}</li>;
    })}</ol>
    {lines.length > shown.length && <Button size="xs" variant="ghost" icon="history" onClick={() => setAll(true)}>{words.earlier(lines.length - shown.length)}</Button>}
  </section>;
}

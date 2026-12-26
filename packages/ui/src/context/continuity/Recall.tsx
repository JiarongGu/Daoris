import { useEffect, useId, useMemo, useRef, useState } from "react";
import { Empty } from "../../foundation/Empty.tsx";
import { Badge } from "../../foundation/Status.tsx";
import { Button, IconButton } from "../../foundation/Button.tsx";
import { useLatest } from "../../foundation/hooks.ts";
import { Icon, type IconName } from "../../foundation/Icon.tsx";
import { cx, isComposing, reasonOf, type RootProps } from "../../foundation/utils.ts";
import { useWords } from "../../foundation/words.tsx";
import { useTask } from "../core/hooks.ts";
import { groupBy } from "../core/text.ts";
import { daysApart, monthLabel, toTime } from "../core/time.ts";
import type { Awaitable } from "../core/types.ts";
import { useContextWords } from "../core/words.tsx";
import { ActorName, Meta, Section } from "../parts/Basics.tsx";
import type { BriefItem, Milestone, MilestoneKind, RecallHit, RecallKind } from "./types.ts";
import "../../foundation/input.css";
import "../parts/parts.css";
import "../parts/history.css";
import "./continuity.css";
import { Segments } from "../../foundation/Segments.tsx";
import { SkeletonRows } from "../../foundation/Loading.tsx";
import { Callout } from "../../foundation/Feedback.tsx";
import { Timestamp } from "../../foundation/Time.tsx";
import { Highlight } from "../../foundation/Text.tsx";
import "../rail/rail.css";

export interface ContinuityBriefProps extends RootProps<HTMLElement> {
  /** 离开了多少毫秒。 */
  away?: number;
  /** 一两句话的总述。 */
  text?: string;
  /** 只有人能决定的。 */
  needs?: readonly BriefItem[];
  done?: readonly BriefItem[];
  /** 决定、资料或做法的变化。 */
  changed?: readonly BriefItem[];
  moving?: readonly BriefItem[];
  /** 每组先显示几项。 */
  limit?: number;
  onOpen?: (item: BriefItem) => void;
  onResume?: () => Awaitable;
  onSeen?: () => void;
}

/** 隔了一阵回来先看这个：什么等你定、做完了什么、什么变了、接下来是什么。 */
export function ContinuityBrief({ away, text, needs = [], done = [], changed = [], moving = [], limit = 3, onOpen, onResume, onSeen, className, style, ref }: ContinuityBriefProps) {
  const { brief: w } = useContextWords();
  const [wide, setWide] = useState<ReadonlySet<string>>(new Set());
  const task = useTask();
  const minutes = Math.round((away ?? 0) / 60_000);
  const gone = minutes >= 2880 ? w.days(Math.round(minutes / 1440)) : minutes >= 60 ? w.hours(Math.round(minutes / 60)) : w.minutes(Math.max(1, minutes));
  const groups = ([["needs", w.needs, "help", needs], ["done", w.done, "success", done], ["changed", w.changed, "refresh", changed], ["moving", w.moving, "circleHalf", moving]] as [string, string, IconName, readonly BriefItem[]][]).filter(([, , , items]) => items.length > 0);
  return (
    <section style={style} ref={ref} aria-label={w.title} className={cx("du-context", "du-context-panel", "du-context-brief", className)}>
      <header className="du-context-row du-context-wrap">
        <div className="du-context-grow"><h2>{w.title}</h2>{away !== undefined && <p className="du-context-note">{w.away(gone)}</p>}</div>
        {onSeen && <Button size="sm" variant="ghost" onClick={onSeen}>{w.seen}</Button>}
        {onResume && <Button size="sm" variant="solid" end="arrowRight" action={() => task.run(onResume)}>{w.resume}</Button>}
      </header>
      {text && <p className="du-context-brief-text">{text}</p>}
      {task.error && <Callout size="sm" tone="danger" live>{task.error}</Callout>}
      {groups.length === 0 && <p className="du-context-note">{w.nothing}</p>}
      <div className="du-context-brief-groups">
        {groups.map(([key, title, icon, items]) => {
          const all = wide.has(key) || items.length <= limit + 1;
          return (
            <div key={key} data-kind={key}>
              <h3><Icon name={icon} size="md" />{title}<span className="du-context-count">{items.length}</span></h3>
              <ul>
                {(all ? items : items.slice(0, limit)).map((item) => (
                  <li key={item.id}>
                    {onOpen ? <button type="button" className="du-context-brief-item" onClick={() => onOpen(item)}>{item.title}</button> : <span>{item.title}</span>}
                    {item.from !== undefined && item.to !== undefined && <span className="du-context-shift"><s>{item.from}</s><Icon name="arrowRight" size="sm" /><span>{item.to}</span></span>}
                    <Meta>{item.note && <span>{item.note}</span>}{item.by && <ActorName actor={item.by} mark={false} />}{item.at !== undefined && <Timestamp at={item.at} />}</Meta>
                  </li>
                ))}
              </ul>
              {!all && <Button size="xs" variant="ghost" onClick={() => setWide(new Set([...wide, key]))}>{w.more(items.length - limit)}</Button>}
            </div>
          );
        })}
      </div>
    </section>
  );
}

const milestoneIcon: Record<MilestoneKind, IconName> = { decision: "flag", milestone: "star", handover: "agent", correction: "edit", learned: "bulb", started: "play" };

export interface ContinuityTimelineProps extends RootProps {
  milestones: readonly Milestone[];
  onOpen?: (milestone: Milestone) => void;
  /** 中间停了多少天以上要标出来。 */
  gapDays?: number;
}

/** 几个月的来路，按月排。停了很久的地方会标出来，接手的人一眼看出断在哪里。 */
export function ContinuityTimeline({ milestones, onOpen, gapDays = 10, className,  }: ContinuityTimelineProps) {
  const { timeline: w, common } = useContextWords();
  const { locale } = useWords();
  const [kind, setKind] = useState<MilestoneKind | "all">("all");
  const sorted = useMemo(() => [...milestones].sort((a, b) => toTime(b.at) - toTime(a.at)), [milestones]);
  const shown = sorted.filter((each) => kind === "all" || each.kind === kind);
  const kinds = [...new Set(sorted.map((each) => each.kind))];
  const gaps = new Map<string, number>();
  sorted.forEach((each, at) => { const next = sorted[at + 1]; if (next) { const days = daysApart(toTime(next.at), toTime(each.at)); if (days >= gapDays) gaps.set(each.id, days); } });
  if (milestones.length === 0) return <Section className={className} title={w.title}><Empty art={<Icon name="history" size="xl" />} title={w.empty} /></Section>;
  return (
    <Section className={className} title={w.title} description={w.hint}>
      {kinds.length > 1 && <Segments label={common.filter} value={kind} onChange={setKind} options={[{ value: "all", label: common.all }, ...kinds.map((value) => ({ value, label: w.kinds[value] }))]} />}
      {groupBy(shown, (each) => monthLabel(each.at, locale)).map(([month, items]) => (
        <div key={month} className="du-context-month">
          <h3 className="du-context-label">{month}</h3>
          <ol className="du-context-course">
            {items.map((each) => (
              <li key={each.id}>
                <span className="du-context-course-dot" data-kind={each.kind}><Icon name={milestoneIcon[each.kind]} size="sm" label={w.kinds[each.kind]} /></span>
                {onOpen ? <button type="button" className="du-context-brief-item" onClick={() => onOpen(each)}>{each.title}</button> : <span>{each.title}</span>}
                {each.note && <p className="du-context-note">{each.note}</p>}
                <Meta>{each.by && <ActorName actor={each.by} />}<Timestamp at={each.at} /></Meta>
                {kind === "all" && gaps.has(each.id) && <p className="du-context-gap">{w.gap(gaps.get(each.id)!)}</p>}
              </li>
            ))}
          </ol>
        </div>
      ))}
    </Section>
  );
}

export interface RecallSearchProps extends RootProps {
  /** 宿主的查找。signal 在有了更新的查询时取消。 */
  onSearch: (query: string, options: { everywhere: boolean; signal: AbortSignal }) => Promise<readonly RecallHit[]>;
  onOpen: (hit: RecallHit) => void;
  /** 带进这次对话。 */
  onUse?: (hit: RecallHit) => Awaitable;
  /** 允许跨项目查找。 */
  acrossProjects?: boolean;
  defaultQuery?: string;
}

const recallIcon: Record<RecallKind, IconName> = { conversation: "chat", memory: "bookmark", decision: "flag", knowledge: "book", work: "layers" };

/** 找以前说过、定过、做过的。边打边找，每条都带出处；方向键选，回车打开，Ctrl+回车带进对话。 */
export function RecallSearch({ onSearch, onOpen, onUse, acrossProjects, defaultQuery = "", className,  }: RecallSearchProps) {
  const { recall: w, common } = useContextWords();
  const [query, setQuery] = useState(defaultQuery);
  const [everywhere, setEverywhere] = useState(false);
  const [kind, setKind] = useState<RecallKind | "all">("all");
  const [found, setFound] = useState<{ query: string; hits: readonly RecallHit[] }>();
  const [state, setState] = useState<{ busy: boolean; error?: string }>({ busy: false });
  const [at, setAt] = useState(0);
  const [again, setAgain] = useState(0);
  const list = useId();
  const search = useLatest(onSearch);
  const task = useTask();
  const rows = useRef<HTMLDivElement>(null);

  useEffect(() => {
    const text = query.trim();
    if (!text) { setFound(undefined); setState({ busy: false }); return; }
    const control = new AbortController();
    setState({ busy: true });
    const timer = setTimeout(() => {
      Promise.resolve(search(text, { everywhere, signal: control.signal })).then((hits) => {
        if (control.signal.aborted) return;
        setFound({ query: text, hits: hits ?? [] });
        setAt(0);
        setState({ busy: false });
      }, (error: unknown) => { if (!control.signal.aborted) setState({ busy: false, error: reasonOf(error, common.notDone) }); });
    }, 220);
    return () => { clearTimeout(timer); control.abort(); };
  }, [query, everywhere, again, search, common.notDone]);

  const hits = found?.hits ?? [];
  const kinds = [...new Set(hits.map((hit) => hit.kind))];
  const only = kind !== "all" && kinds.includes(kind) ? kind : "all";
  const shown = hits.filter((hit) => only === "all" || hit.kind === only);
  const active = Math.min(at, Math.max(0, shown.length - 1));
  useEffect(() => { rows.current?.querySelector("[data-active]")?.scrollIntoView({ block: "nearest" }); }, [active]);
  const use = (hit: RecallHit) => { if (onUse && !hit.used) void task.run(() => onUse(hit)); };
  return (
    <Section className={className} title={w.title}>
      <div className="du-foundation-field">
        <Icon name="search" size="md" />
        <input role="combobox" aria-expanded={shown.length > 0} aria-controls={list} aria-activedescendant={shown.length ? `${list}-${active}` : undefined} aria-label={w.label} aria-busy={state.busy || undefined} placeholder={w.placeholder} autoComplete="off" spellCheck={false} value={query} onChange={(event) => setQuery(event.target.value)}
          onKeyDown={(event) => {
            if (isComposing(event)) return;
            const hit = shown[active];
            if (event.key === "ArrowDown" || event.key === "ArrowUp") { event.preventDefault(); if (shown.length) setAt((active + (event.key === "ArrowDown" ? 1 : -1) + shown.length) % shown.length); }
            else if (event.key === "Enter" && hit) { event.preventDefault(); if (event.ctrlKey || event.metaKey) use(hit); else onOpen(hit); }
            else if (event.key === "Escape" && query) { event.preventDefault(); event.stopPropagation(); setQuery(""); }
          }} />
        {query && <IconButton size="xs" round icon="close" label={common.clearSearch} hint={false} onClick={() => setQuery("")} />}
      </div>
      {(acrossProjects || kinds.length > 1) && (
        <div className="du-context-row du-context-wrap">
          {kinds.length > 1 && <Segments label={common.filter} value={only} onChange={(value) => { setKind(value); setAt(0); }} options={[{ value: "all", label: common.all, count: hits.length }, ...kinds.map((value) => ({ value, label: w.kinds[value], count: hits.filter((hit) => hit.kind === value).length }))]} />}
          <span className="du-context-grow" />
          {acrossProjects && <Segments label={w.scope} value={everywhere ? "all" : "here"} onChange={(value) => setEverywhere(value === "all")} options={[{ value: "here", label: w.here }, { value: "all", label: w.everywhere }]} />}
        </div>
      )}
      {state.error && <Callout size="sm" tone="danger" live actions={<Button size="sm" onClick={() => setAgain(again + 1)}>{common.retry}</Button>}>{state.error}</Callout>}
      {task.error && <Callout size="sm" tone="danger" live>{task.error}</Callout>}
      <span role="status" className="du-foundation-hidden">{state.busy ? w.searching : found && w.found(hits.length)}</span>
      {!query.trim() ? <p className="du-context-note">{w.start}</p> : !found && state.busy ? <SkeletonRows rows={3} /> : found && hits.length === 0 && !state.busy ? <Empty art={<Icon name="search" size="xl" />} title={w.none} description={w.noneHint} /> : shown.length > 0 && (
        <div ref={rows} role="listbox" id={list} aria-label={w.title} className="du-context-lines" data-busy={state.busy || undefined}>
          {shown.map((hit, index) => (
            <div key={hit.id} role="option" id={`${list}-${index}`} aria-selected={index === active} data-active={index === active || undefined} className="du-context-recall" onPointerMove={() => { if (index !== active) setAt(index); }} onClick={() => onOpen(hit)}>
              <Icon name={recallIcon[hit.kind]} size="md" className="du-context-faint" />
              <div className="du-context-grow">
                <div className="du-context-row"><span className="du-context-strong du-context-clip"><Highlight query={found?.query}>{hit.title}</Highlight></span></div>
                <p className="du-context-recall-text"><Highlight query={found?.query}>{hit.text}</Highlight></p>
                <Meta><span>{w.kinds[hit.kind]}</span>{hit.place && <span>{hit.place}</span>}{hit.locator && <span>{hit.locator}</span>}{hit.by && <ActorName actor={hit.by} mark={false} />}{hit.at !== undefined && <Timestamp at={hit.at} />}</Meta>
              </div>
              {hit.used ? <Badge tone="success" icon="check">{w.using}</Badge> : onUse && <Button size="xs" tabIndex={-1} onClick={(event) => { event.stopPropagation(); use(hit); }}>{w.use}</Button>}
            </div>
          ))}
        </div>
      )}
    </Section>
  );
}

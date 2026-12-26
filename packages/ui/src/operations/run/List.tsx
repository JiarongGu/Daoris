// 所有正在跑、在等、跑完的事。需要人的排最前；上下键在行之间走，空格选中，几个一起处理。
import type { RootProps } from "../../foundation/utils.ts";
import { useEffect, useMemo, useRef, useState, type KeyboardEvent, type MouseEvent, type ReactNode } from "react";
import { MeterTrack } from "../../foundation/MeterTrack.tsx";
import { groupOf, groupRuns, isLive, phaseGroups } from "../core/lifecycle.ts";
import { useWords } from "../Settings.tsx";
import type { PhaseGroup, RunAct, RunData, RunHandlers } from "../types.ts";
import { useAct } from "../parts/act.ts";
import { CountdownText, Elapsed, Problem, When } from "../parts/Bits.tsx";
import { Button, Checkbox, Collapse, cx, Hint, Icon, ParticipantMark, SearchField, Truncate, useControlled, useRoving, Empty } from "../parts/shared.ts";
import { RunControls } from "./RunControls.tsx";
import { PhaseMark } from "./Phase.tsx";
import "../base.css";
import "./run.css";

interface RowProps extends RunHandlers, RootProps<HTMLLIElement> {
  run: RunData;
  current?: boolean;
  tab?: boolean;
  selected?: boolean;
  selectable?: boolean;
  onSelect?: (how: "one" | "range") => void;
  onFocus?: () => void;
}

/** 列表里的一行，也可以单独放在别处。 */
export function RunRow({ run, current, tab = true, selected = false, selectable, onSelect, onFocus, className, style, ref, ...on }: RowProps) {
  const words = useWords(), act = useAct(), live = isLive(run.phase), { progress, hold } = run;
  const press = (event: MouseEvent) => {
    if (selectable && (event.ctrlKey || event.metaKey || event.shiftKey)) onSelect?.(event.shiftKey ? "range" : "one");
    else on.onOpen?.(run.id);
  };
  const key = (event: KeyboardEvent) => {
    if (selectable && event.key === " ") { event.preventDefault(); onSelect?.(event.shiftKey ? "range" : "one"); }
  };
  return (
    <li style={style} ref={ref} className={cx("du-operations-run", className)} data-group={groupOf(run.phase)} data-current={current || undefined} data-picked={selected || undefined}>
      {selectable && <span className="du-operations-run-pick"><Checkbox aria-label={words.pick(run.title)} checked={selected} onChange={() => onSelect?.("one")} /></span>}
      <button type="button" className="du-operations-run-open" tabIndex={tab ? 0 : -1} aria-current={current || undefined} onClick={press} onKeyDown={key} onFocus={onFocus}>
        <PhaseMark phase={run.phase} label />
        <span className="du-operations-run-words">
          <span className="du-operations-run-title">
            <Truncate>{run.title}</Truncate>
            {run.unread && <i className="du-operations-dot" role="img" aria-label={words.unread} />}
          </span>
          <span className="du-operations-run-now" data-bad={run.phase === "failed" || undefined}>
            {run.error ?? hold?.text ?? run.now ?? run.project ?? words.phases[run.phase]}
            {!run.error && hold?.until !== undefined && <> · <CountdownText to={hold.until} prefix={words.goesOnIn} /></>}
          </span>
        </span>
        <span className="du-operations-run-side">
          {!!run.background && <span className="du-operations-run-count" title={words.background.count(run.background)}><Icon name="layers" size="sm" />{run.background}</span>}
          {progress && progress.total > 0 && !(run.phase === "done") && (
            <span className="du-operations-run-progress">
              <MeterTrack share={progress.done / progress.total} label={words.progress} text={words.of(progress.done, progress.total)} tone={live ? "accent" : "neutral"} /><span aria-hidden="true">{progress.total > 999 ? `${Math.floor((progress.done / progress.total) * 100)}%` : `${progress.done}/${progress.total}`}</span>
            </span>
          )}
          <span className="du-operations-run-time">{live ? <Elapsed from={run.startedAt} live /> : <When at={run.endedAt ?? run.startedAt} />}</span>
          <Hint content={[run.who.name, run.who.maker, run.who.model].filter(Boolean).join(" · ")}><span><ParticipantMark who={run.who} size="xs" label /></span></Hint>
        </span>
      </button>
      <div className="du-operations-run-acts"><RunControls run={run} variant="compact" acting={act} {...on} /></div>
      {act.error && <div className="du-operations-run-problem"><Problem onClose={act.clear}>{act.error}</Problem></div>}
    </li>
  );
}

export interface RunListProps extends RunHandlers, RootProps {
  runs: readonly RunData[];
  /** 正在看的那一次。 */
  current?: string;
  /** 列表的名字，给读屏。 */
  label?: string;
  /** 按处境分组。关掉就是一条平的列表。 */
  grouped?: boolean;
  /** 收起的组。默认收起已结束的。 */
  closed?: readonly PhaseGroup[];
  onClosedChange?: (folded: PhaseGroup[]) => void;
  /** 能不能几个一起选。 */
  selectable?: boolean;
  selected?: readonly string[];
  onSelectedChange?: (picked: string[]) => void;
  /** 带一个搜索框，找标题、项目和正在做的事。 */
  searchable?: boolean;
  loading?: boolean;
  /** 没有运行时显示什么。 */
  empty?: ReactNode;
}

const batch: readonly RunAct[] = ["resume", "pause", "stop", "archive"];
const defaultFolded: readonly PhaseGroup[] = ["finished"];

export function RunList({ runs, current, label, grouped = true, closed: folded, onClosedChange, selectable, selected, onSelectedChange, searchable, loading, empty, className, style, ref, ...on }: RunListProps) {
  const words = useWords(), act = useAct();
  const [query, setQuery] = useState(""), [here, setHere] = useState<string>();
  const [closed, setClosed] = useControlled<readonly PhaseGroup[]>(folded, defaultFolded, (next) => onClosedChange?.([...next]));
  const [chosen, setChosen] = useControlled<readonly string[]>(selected, [], (next) => onSelectedChange?.([...next]));
  const from = useRef<string>(undefined);
  const move = useRoving({ selector: ".du-operations-run-open", orientation: "vertical", loop: false });

  const terms = query.trim().toLowerCase().split(/\s+/u).filter(Boolean), searching = terms.length > 0;
  const found = searching ? runs.filter((run) => {
    const text = [run.title, run.project, run.branch, run.now, run.who.name, run.who.maker, words.phases[run.phase]].join(" ").toLowerCase();
    return terms.every((term) => text.includes(term));
  }) : runs;
  const parts: { group?: PhaseGroup; runs: readonly RunData[] }[] = grouped ? groupRuns(found) : found.length ? [{ runs: found }] : [];
  const isClosed = (group: PhaseGroup | undefined) => !searching && group !== undefined && closed.includes(group);
  const shown = parts.flatMap((part) => (isClosed(part.group) ? [] : part.runs));
  // Tab 只停一次：上次走到的那一行，否则正在看的，否则第一行。
  const stop = [here, current].find((id) => shown.some((run) => run.id === id)) ?? shown[0]?.id;
  const live = useMemo(() => chosen.filter((id) => runs.some((run) => run.id === id)), [chosen, runs]);

  const pick = (id: string, how: "one" | "range") => {
    const order = shown.map((run) => run.id), start = order.indexOf(from.current ?? ""), end = order.indexOf(id);
    if (how === "range" && start >= 0) setChosen([...new Set([...live, ...order.slice(Math.min(start, end), Math.max(start, end) + 1)])]);
    else setChosen(live.includes(id) ? live.filter((one) => one !== id) : [...live, id]);
    if (how === "one") from.current = id;
  };
  const handler: Partial<Record<RunAct, ((id: string) => unknown) | undefined>> = {
    resume: on.onResume, pause: on.onPause && ((id) => on.onPause!(id, "step")), stop: on.onStop, archive: on.onArchive,
  };
  const together = (one: RunAct, ids: string[]) => act.run(one, async () => {
    const answers = await Promise.allSettled(ids.map(async (id) => handler[one]!(id)));
    const bad = answers.filter((answer) => answer.status === "rejected").length;
    if (bad) throw new Error(words.someFailed(bad, ids.length));
  });

  return (
    <div style={style} ref={ref} className={cx("du-operations du-operations-runs", className)} data-picking={live.length > 0 || undefined} role="group" aria-label={label ?? words.runs}
      onKeyDown={(event) => { if (event.key === "Escape" && live.length) { event.stopPropagation(); setChosen([]); } }}>
      {searchable && <div className="du-operations-runs-find"><SearchField size="sm" label={words.findRun} value={query} onChange={setQuery} /></div>}
      {loading && !runs.length ? (
        <div className="du-operations-skeleton" role="status" aria-label={words.loading}>{[72, 54, 63, 48].map((width) => <span key={width}><i /><i style={{ inlineSize: `${width}%` }} /></span>)}</div>
      ) : !runs.length ? (empty ?? <Empty art={<Icon name="play" size="xl" />} title={words.noRuns} description={words.noRunsDetail} />)
        : !shown.length && searching ? <Empty art={<Icon name="search" size="xl" />} title={words.noMatch(query.trim())} actions={<Button size="sm" onClick={() => setQuery("")}>{words.clearSearch}</Button>} /> : (
          <div onKeyDown={move}>
            {parts.map(({ group, runs: own }) => {
              const rows = (
                <ul aria-label={group ? words.groups[group] : undefined}>
                  {own.map((run) => <RunRow key={run.id} run={run} current={run.id === current} tab={run.id === stop} onFocus={() => setHere(run.id)}
                    {...(selectable ? { selectable, selected: live.includes(run.id), onSelect: (how: "one" | "range") => pick(run.id, how) } : {})} {...on} />)}
                </ul>
              );
              if (!group) return <div key="all">{rows}</div>;
              const open = !isClosed(group);
              return (
                <section key={group} className="du-operations-runs-group">
                  <h4><button type="button" aria-expanded={open} disabled={searching} onClick={() => setClosed(open ? [...closed, group] : closed.filter((one) => one !== group))}>
                    <Icon name="chevronRight" size="sm" className={cx("du-operations-chevron", open && "is-open")} />{words.groups[group]}<span>{own.length}</span>
                  </button></h4>
                  <Collapse open={open} lazy>{rows}</Collapse>
                </section>
              );
            })}
          </div>
        )}
      {live.length > 0 && (
        <div className="du-operations-batch" role="toolbar" aria-label={words.batch}>
          <strong>{words.picked(live.length)}</strong>
          {batch.map((one) => {
            const ids = live.filter((id) => handler[one] && (runs.find((run) => run.id === id)!.actions?.includes(one) ?? true));
            return ids.length > 0 && <Button key={one} size="sm" tone={one === "stop" ? "danger" : "neutral"} busy={act.busy === one} disabled={!!act.busy && act.busy !== one} onClick={() => together(one, ids)}>{words.acts[one]}{ids.length < live.length && ` ${ids.length}`}</Button>;
          })}
          <Button size="sm" variant="ghost" shortcut="esc" onClick={() => setChosen([])}>{words.unpick}</Button>
          {act.error && <Problem onClose={act.clear}>{act.error}</Problem>}
        </div>
      )}
    </div>
  );
}

export interface RunCountsProps extends RootProps {
  counts: Record<PhaseGroup, number>;
  value?: PhaseGroup;
  /** 再按一次同一个就取消筛选。 */
  onChange?: (group: PhaseGroup | undefined) => void;
}

/** 一行总数，按下去只看那一类。数字变了读屏会听到。 */
export function RunCounts({ counts, value, onChange, className, style, ref }: RunCountsProps) {
  const words = useWords(), [told, setTold] = useState(""), first = useRef(true);
  const attention = counts.attention;
  useEffect(() => { if (first.current) first.current = false; else setTold(attention ? words.attentionNow(attention) : ""); }, [attention, words]);
  return (
    <div style={style} ref={ref} className={cx("du-operations du-operations-counts", className)} role="group" aria-label={words.overview}>
      {phaseGroups.map((group) => {
        const body = <><strong>{counts[group]}</strong><span>{words.groups[group]}</span></>;
        const props = { "data-group": group, "data-some": counts[group] > 0 || undefined };
        return onChange ? <button key={group} type="button" {...props} aria-pressed={value === group} onClick={() => onChange(value === group ? undefined : group)}>{body}</button> : <div key={group} {...props}>{body}</div>;
      })}
      <span className="du-foundation-hidden" role="status">{told}</span>
    </div>
  );
}

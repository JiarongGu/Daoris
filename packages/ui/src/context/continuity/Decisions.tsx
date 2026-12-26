import { useMemo, useState } from "react";
import { Empty } from "../../foundation/Empty.tsx";
import { Badge } from "../../foundation/Status.tsx";
import { Button } from "../../foundation/Button.tsx";
import { useNow } from "../../foundation/hooks.ts";
import { Icon } from "../../foundation/Icon.tsx";
import { cx, type Tone, type RootProps } from "../../foundation/utils.ts";
import { useWords } from "../../foundation/words.tsx";
import { useTask } from "../core/hooks.ts";
import { groupBy, matches } from "../core/text.ts";
import { monthLabel, relativeTime, toTime } from "../core/time.ts";
import type { Awaitable, Origin } from "../core/types.ts";
import { useContextWords } from "../core/words.tsx";
import { ActorName, Fold, Load, Meta, originIcon, ScopeTag, Section } from "../parts/Basics.tsx";
import type { Decision, DecisionStatus } from "./types.ts";
import "../parts/parts.css";
import "../parts/history.css";
import "./continuity.css";
import "../rail/rail.css";
import { ChoiceMenu, MenuButton } from "../../navigation/overlay/MenuButton.tsx";
import { Segments } from "../../foundation/Segments.tsx";
import { SearchField } from "../../forms/inputs/Text.tsx";
import { ConfirmDialog } from "../../navigation/overlay/Dialog.tsx";
import { Callout } from "../../foundation/Feedback.tsx";
import { Timestamp } from "../../foundation/Time.tsx";
import { Highlight } from "../../foundation/Text.tsx";
import "../window/window.css";

const statusTone: Record<DecisionStatus, Tone> = { standing: "success", proposed: "accent", questioned: "warning", superseded: "neutral", withdrawn: "neutral" };

export interface DecisionActions {
  onChange?: (decision: Decision) => void;
  onQuestion?: (decision: Decision) => void;
  onConfirm?: (decision: Decision) => Awaitable;
  onWithdraw?: (decision: Decision) => Awaitable;
  onOpenOrigin?: (origin: Origin, decision: Decision) => void;
}

export interface DecisionCardProps extends DecisionActions, RootProps<HTMLElement> {
  decision: Decision;
  /** 同一议题更早的几条，新的在前。 */
  earlier?: readonly Decision[];
  query?: string;
}

/** 一个决定：定了什么、为什么、谁定的、当时没选什么、影响到哪里。 */
export function DecisionCard({ decision, earlier = [], query, onChange, onQuestion, onConfirm, onWithdraw, onOpenOrigin, className, style, ref }: DecisionCardProps) {
  const { list: listed } = useWords();
  const { decisions: w, common } = useContextWords();
  const [asking, setAsking] = useState(false);
  const task = useTask();
  const status = decision.status ?? "standing";
  const live = status !== "superseded" && status !== "withdrawn";
  return (
    <article style={style} ref={ref} className={cx("du-context", "du-context-decision", className)} data-status={status}>
      <header className="du-context-row du-context-wrap">
        <span className="du-context-label"><Highlight query={query}>{decision.topic}</Highlight></span>
        {status !== "standing" && <Badge tone={statusTone[status]}>{w.states[status]}</Badge>}
        <span className="du-context-grow" />
        <MenuButton size="xs" label={`${decision.statement}，${common.more}`} entries={[
          onOpenOrigin && decision.origin && !decision.origin.missing && { id: "origin", label: w.source, icon: originIcon[decision.origin.kind], onSelect: () => onOpenOrigin(decision.origin!, decision) },
          onChange && live && { id: "change", label: w.change, icon: "edit", onSelect: () => onChange(decision) },
          onQuestion && status === "standing" && { id: "question", label: w.question, icon: "help", onSelect: () => onQuestion(decision) },
          onWithdraw && live && { type: "separator" },
          onWithdraw && live && { id: "withdraw", label: w.withdraw, icon: "ban", danger: true, onSelect: () => setAsking(true) },
        ]} />
      </header>
      <p className="du-context-decision-text"><Highlight query={query}>{decision.statement}</Highlight></p>
      {decision.reason && <p className="du-context-note">{w.because}：<Highlight query={query}>{decision.reason}</Highlight></p>}
      {status === "questioned" && <Callout size="sm" tone="warning" actions={<>{onConfirm && <Button size="xs" action={() => task.run(() => onConfirm(decision))}>{w.confirm}</Button>}{onChange && <Button size="xs" variant="ghost" onClick={() => onChange(decision)}>{w.change}</Button>}</>}>{decision.question ?? w.states.questioned}</Callout>}
      {task.error && <Callout size="sm" tone="danger" live>{task.error}</Callout>}
      <Meta>
        {decision.by && <ActorName actor={decision.by} />}
        <Timestamp at={decision.at} />
        {decision.scope && <ScopeTag scope={decision.scope} />}
        {decision.affects && decision.affects.length > 0 && <span>{w.affects} {listed(decision.affects.map((each) => each.title))}</span>}
      </Meta>
      {((decision.rejected?.length ?? 0) > 0 || earlier.length > 0) && (
        <div className="du-context-row du-context-wrap du-context-decision-folds">
          {decision.rejected && decision.rejected.length > 0 && <Fold summary={`${w.options}（${decision.rejected.length}）`}><ul className="du-context-stack du-context-stack-tight">{decision.rejected.map((each) => <li key={each.text} className="du-context-small">{each.text}{each.reason && <span className="du-context-faint">　{each.reason}</span>}</li>)}</ul></Fold>}
          {earlier.length > 0 && (
            <Fold summary={w.history(earlier.length)}>
              <ol className="du-context-course">
                {earlier.map((each) => <li key={each.id}><span className="du-context-course-dot" /><div className="du-context-small"><span className="du-context-faint">{each.statement}</span><Meta>{each.by && <ActorName actor={each.by} mark={false} />}<Timestamp at={each.at} />{each.reason && <span>{each.reason}</span>}</Meta></div></li>)}
              </ol>
            </Fold>
          )}
        </div>
      )}
      {asking && <ConfirmDialog open title={w.withdrawAsk} confirmLabel={w.withdraw} tone="danger" onOpenChange={() => setAsking(false)} onConfirm={() => onWithdraw?.(decision)}><blockquote className="du-context-quote">{decision.statement}</blockquote><p>{w.withdrawNote}</p></ConfirmDialog>}
    </article>
  );
}

export interface DecisionLogProps extends RootProps, DecisionActions {
  decisions: readonly Decision[];
  loading?: boolean;
  error?: string;
  onRetry?: () => void;
  onAdd?: () => void;
}

/** 长期项目的决定簿。默认只看现在有效的；同一议题的旧决定收在新的下面，不会当成两件事。 */
export function DecisionLog({ decisions, loading, error, onRetry, onAdd, className, ...actions }: DecisionLogProps) {
  const { decisions: w, common } = useContextWords();
  const { locale } = useWords();
  const [query, setQuery] = useState("");
  const [filter, setFilter] = useState<"standing" | "open" | "all">("standing");
  const [group, setGroup] = useState<"topic" | "time">("time");
  const known = useMemo(() => new Map(decisions.map((each) => [each.id, each])), [decisions]);
  const open = (each: Decision) => each.status === "proposed" || each.status === "questioned";
  const shown = decisions.filter((each) => (filter === "all" || (filter === "open" ? open(each) : (each.status ?? "standing") === "standing" || each.status === "questioned")) && matches(query, each.topic, each.statement, each.reason))
    .sort((a, b) => toTime(b.at) - toTime(a.at));
  const groups = groupBy(shown, (each) => (group === "topic" ? each.topic : monthLabel(each.at, locale)));
  const past = (decision: Decision) => {
    const chain: Decision[] = [];
    for (let at = decision.replaces ? known.get(decision.replaces) : undefined; at && !chain.includes(at); at = at.replaces ? known.get(at.replaces) : undefined) chain.push(at);
    return chain;
  };
  const waiting = decisions.filter(open).length;
  return (
    <Section className={className} title={w.title} description={w.hint} actions={onAdd && <Button size="sm" icon="plus" onClick={onAdd}>{w.add}</Button>}>
      {decisions.length > 0 && (
        <div className="du-context-toolbar">
          <SearchField label={w.search} value={query} onChange={setQuery} />
          <Segments label={common.filter} value={filter} onChange={setFilter} options={[{ value: "standing", label: w.filter.standing }, { value: "open", label: w.filter.open, count: waiting || undefined }, { value: "all", label: w.filter.all }]} />
          <ChoiceMenu label={common.sort} size="md" align="end" value={group} onChange={setGroup} options={[{ value: "time", label: w.byTime }, { value: "topic", label: w.byTopic }]} />
        </div>
      )}
      <Load loading={loading} filled={decisions.length > 0} error={error} onRetry={onRetry}>
        {groups.map(([title, items]) => (
          <div key={title} className="du-context-stack du-context-stack-tight">
            <h3 className="du-context-label">{title}</h3>
            <ul className="du-context-lines">{items.map((each) => <li key={each.id}><DecisionCard {...actions} decision={each} earlier={past(each)} query={query} /></li>)}</ul>
          </div>
        ))}
        {shown.length === 0 && (decisions.length > 0
          ? <Empty art={<Icon name="search" size="xl" />} title={common.nothingFound(query)} actions={<Button size="sm" onClick={() => { setQuery(""); setFilter("all"); }}>{common.clearFilters}</Button>} />
          : <Empty art={<Icon name="flag" size="xl" />} title={w.empty} description={w.emptyHint} />)}
      </Load>
    </Section>
  );
}

export interface DecisionNoticeProps extends RootProps<HTMLElement> {
  decision: Decision;
  /** 现在正要做的、与它不一致的事。 */
  proposal: string;
  onFollow: () => Awaitable;
  onChange?: () => Awaitable;
  onOnce?: () => Awaitable;
  onOpen?: () => void;
}

/** 正要做的事和以前定的不一样，动手之前拦一下。三种答法都只要按一下。 */
export function DecisionNotice({ decision, proposal, onFollow, onChange, onOnce, onOpen, className, style, ref }: DecisionNoticeProps) {
  const { decisions: w } = useContextWords();
  const { locale, justNow } = useWords();
  const now = useNow(60_000);
  const task = useTask();
  return (
    <section style={style} ref={ref} role="group" aria-label={w.noticeTitle} className={cx("du-context", "du-context-panel", "du-context-pad", "du-context-stack", className)}>
      <div className="du-context-row"><Icon name="flag" size="md" className="du-context-warn" /><h3 className="du-context-strong">{w.noticeTitle}</h3></div>
      <dl className="du-context-versus">
        <div><dt>{w.noticeNow}</dt><dd>{proposal}</dd></div>
        <div><dt>{w.noticeThen}<span className="du-context-faint">　{decision.by && `${decision.by.name}，`}{relativeTime(decision.at, now, locale, justNow)}</span></dt><dd>{onOpen ? <button type="button" className="du-context-link" onClick={onOpen}>{decision.statement}</button> : decision.statement}{decision.reason && <p className="du-context-note">{decision.reason}</p>}</dd></div>
      </dl>
      {task.error && <Callout size="sm" tone="danger" live>{task.error}</Callout>}
      <div className="du-context-actions du-context-end">
        {onOnce && <Button size="sm" variant="ghost" action={() => task.run(onOnce)}>{w.noticeOnce}</Button>}
        {onChange && <Button size="sm" action={() => task.run(onChange)}>{w.noticeChange}</Button>}
        <Button size="sm" variant="solid" action={() => task.run(onFollow)}>{w.noticeFollow}</Button>
      </div>
    </section>
  );
}

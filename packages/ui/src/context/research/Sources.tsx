import { useMemo, useState, type ReactNode } from "react";
import { Empty } from "../../foundation/Empty.tsx";
import { Badge } from "../../foundation/Status.tsx";
import { announce } from "../../foundation/announce.ts";
import { Button } from "../../foundation/Button.tsx";
import { useCopy } from "../../foundation/hooks.ts";
import { Icon, type IconName } from "../../foundation/Icon.tsx";
import { cx, hueOf, type Tone, type RootProps } from "../../foundation/utils.ts";
import { useWords } from "../../foundation/words.tsx";
import { useTask } from "../core/hooks.ts";
import { matches } from "../core/text.ts";
import { fullTime } from "../core/time.ts";
import type { Awaitable } from "../core/types.ts";
import { Avatar, type AvatarSize } from "../../foundation/Avatar.tsx";
import { useContextWords } from "../core/words.tsx";
import { Fold, Meta, Section } from "../parts/Basics.tsx";
import type { ReportClaim, ClaimStatus, ResearchSource, SourceKind, SourceTrust } from "./types.ts";
import "../parts/parts.css";
import "../knowledge/knowledge.css";
import "../projects/projects.css";
import { MenuButton } from "../../navigation/overlay/MenuButton.tsx";
import { Segments } from "../../foundation/Segments.tsx";
import { SearchField } from "../../forms/inputs/Text.tsx";
import { Callout } from "../../foundation/Feedback.tsx";
import { Timestamp } from "../../foundation/Time.tsx";
import { Highlight } from "../../foundation/Text.tsx";
import "./research.css";

const kindIcon: Record<SourceKind, IconName> = { web: "globe", paper: "book", file: "fileText", conversation: "chat", data: "table" };
const trustTone: Record<SourceTrust, Tone> = { primary: "success", secondary: "neutral", weak: "warning" };

/** 来源的小方块。用站点名的首字和固定颜色，不去外面取图标。 */
export function SourceMark({ source, size = "xs", className, style, ref }: { source: ResearchSource; size?: AvatarSize } & RootProps<HTMLSpanElement>) {
  const from = source.site ?? source.title;
  return <Avatar ref={ref} className={className} style={style} decorative shape="square" name={from} hue={source.hue ?? hueOf(from)} size={size} icon={source.kind === "web" || source.kind === "paper" ? undefined : kindIcon[source.kind]} />;
}

export interface ResearchSourceCardProps extends RootProps<HTMLElement> {
  source: ResearchSource;
  /** 报告里的编号。 */
  number?: number;
  cited?: number;
  query?: string;
  /** 突出显示，例如从正文跳过来时。 */
  lit?: boolean;
  onOpen?: (source: ResearchSource) => void;
  onExclude?: (source: ResearchSource, excluded: boolean) => Awaitable;
}

/** 一个来源：谁写的、什么时候、可不可靠、引的是哪几句。没采用的说明为什么。 */
export function ResearchSourceCard({ source, number, cited, query, lit, onOpen, onExclude, className, style, ref }: ResearchSourceCardProps) {
  const { sources: w, common } = useContextWords();
  const { locale } = useWords();
  const { copy } = useCopy();
  const task = useTask();
  const state = source.state ?? "read";
  const off = state === "rejected" || state === "failed";
  const title = <Highlight query={query}>{source.title}</Highlight>;
  return (
    <article style={style} ref={ref} className={cx("du-context", "du-context-source", className)} data-lit={lit || undefined} data-off={off || undefined}>
      {number !== undefined ? <span className="du-context-source-no">{number}</span> : <SourceMark source={source} size="xs" />}
      <div className="du-context-grow du-context-stack du-context-stack-tight">
        <div className="du-context-source-title">
          {onOpen ? <button type="button" className="du-context-link" onClick={() => onOpen(source)}>{title}</button> : source.url ? <a href={source.url} target="_blank" rel="noreferrer">{title}</a> : <span>{title}</span>}
        </div>
        <Meta>
          {source.site && <span><Highlight query={query}>{source.site}</Highlight></span>}
          {source.author && <span>{source.author}</span>}
          {source.publishedAt !== undefined && <Timestamp at={source.publishedAt} prefix={`${w.published} `} />}
          {source.trust && <Badge tone={trustTone[source.trust]}>{w.trust[source.trust]}</Badge>}
          {state !== "read" && <Badge tone={state === "failed" ? "danger" : "neutral"}>{w.states[state]}</Badge>}
          {cited ? <span>{w.cited(cited)}</span> : null}
        </Meta>
        {off && source.reason && <p className="du-context-note">{source.reason}</p>}
        {source.quotes && source.quotes.length > 0 && (
          <Fold summary={w.quotes(source.quotes.length)} open={lit || undefined}>
            <div className="du-context-stack du-context-stack-tight">{source.quotes.map((quote) => <blockquote key={quote.id} className="du-context-quote">{quote.text}{quote.locator && <span className="du-context-faint du-context-block">{quote.locator}</span>}</blockquote>)}</div>
          </Fold>
        )}
        {task.error && <Callout size="sm" tone="danger" live>{task.error}</Callout>}
      </div>
      <MenuButton size="xs" label={`${source.title}，${common.more}`} entries={[
        { id: "copy", label: w.copy, icon: "copy", onSelect: () => void copy([source.author, source.title, source.site, source.publishedAt !== undefined && fullTime(source.publishedAt, locale), source.url].filter(Boolean).join("，")).then((done) => { if (done) announce(common.copy); }) },
        onExclude && (state === "rejected"
          ? { id: "include", label: w.include, icon: "undo" as const, onSelect: () => void task.run(() => onExclude(source, false)) }
          : { id: "exclude", label: w.exclude, description: w.excludeHint, icon: "ban" as const, onSelect: () => void task.run(() => onExclude(source, true)) }),
      ]} />
    </article>
  );
}

export interface ResearchSourceListProps extends RootProps {
  sources: readonly ResearchSource[];
  /** 正文里的编号与引用次数，用 numberSources 算。 */
  numbers?: ReadonlyMap<string, number>;
  counts?: ReadonlyMap<string, number>;
  litId?: string;
  onOpen?: (source: ResearchSource) => void;
  onExclude?: (source: ResearchSource, excluded: boolean) => Awaitable;
  actions?: ReactNode;
}

/** 全部来源。先看引用过的；读过但没采用的也查得到，并写着原因。 */
export function ResearchSourceList({ sources, numbers, counts, litId, onOpen, onExclude, actions, className,  }: ResearchSourceListProps) {
  const { sources: w, common } = useContextWords();
  const [query, setQuery] = useState("");
  const [filter, setFilter] = useState<"cited" | "all" | "rejected">(numbers?.size ? "cited" : "all");
  const inside = (source: ResearchSource, which: typeof filter) => which === "all" || (which === "cited" ? Boolean(numbers?.has(source.id)) : source.state === "rejected" || source.state === "failed");
  const lit = sources.find((source) => source.id === litId);
  // 从正文跳过来的那一条一定要看得见
  const which = lit && !inside(lit, filter) ? "all" : filter;
  const shown = useMemo(() => sources.filter((source) => inside(source, which) && (source.id === litId || matches(query, source.title, source.site, source.author, ...(source.quotes ?? []).map((quote) => quote.text))))
    .sort((a, b) => (numbers?.get(a.id) ?? Infinity) - (numbers?.get(b.id) ?? Infinity) || 0), [sources, which, query, numbers, litId]);
  return (
    <Section className={className} level={3} title={w.title} actions={actions}>
      <div className="du-context-toolbar">
        {sources.length > 5 && <SearchField label={w.search} value={query} onChange={setQuery} />}
        {sources.length > 0 && <Segments label={common.filter} value={which} onChange={setFilter} options={(["cited", "all", "rejected"] as const).filter((each) => each !== "cited" || numbers?.size).map((each) => ({ value: each, label: w.filters[each], count: sources.filter((source) => inside(source, each)).length }))} />}
      </div>
      {shown.length === 0 ? <Empty art={<Icon name="globe" size="xl" />} title={sources.length ? common.nothingFound(query) : w.empty} /> : (
        <ol className="du-context-lines">{shown.map((source) => <li key={source.id} data-source={source.id}><ResearchSourceCard source={source} number={numbers?.get(source.id)} cited={counts?.get(source.id)} query={query} lit={source.id === litId} onOpen={onOpen} onExclude={onExclude} /></li>)}</ol>
      )}
    </Section>
  );
}

const claimTone: Record<ClaimStatus, Tone> = { verified: "success", single: "info", disputed: "warning", unsupported: "danger" };
const claimIcon: Record<ClaimStatus, IconName> = { verified: "checkAll", single: "check", disputed: "warning", unsupported: "help" };

export interface ClaimListProps extends RootProps {
  claims: readonly ReportClaim[];
  sources: readonly ResearchSource[];
  numbers?: ReadonlyMap<string, number>;
  onOpenSource?: (source: ResearchSource) => void;
  onShow?: (claim: ReportClaim) => void;
  onRecheck?: (claim: ReportClaim) => Awaitable;
}

/** 报告里的说法一条条对依据。没找到依据和说法不一的排在前面，不会被埋在多数里。 */
export function ClaimList({ claims, sources, numbers, onOpenSource, onShow, onRecheck, className,  }: ClaimListProps) {
  const { claims: w } = useContextWords();
  const [filter, setFilter] = useState<ClaimStatus | "all">("all");
  const task = useTask();
  const order: ClaimStatus[] = ["unsupported", "disputed", "single", "verified"];
  const known = new Map(sources.map((source) => [source.id, source]));
  const shown = claims.filter((claim) => filter === "all" || claim.status === filter).sort((a, b) => order.indexOf(a.status) - order.indexOf(b.status));
  const side = (label: string, links: ReportClaim["support"], tone: "good" | "bad") => links && links.length > 0 && (
    <div className="du-context-evidence" data-tone={tone}>
      <span className="du-context-label">{label}</span>
      <ul>{links.map((link) => {
        const source = known.get(link.source);
        const quote = source?.quotes?.find((each) => each.id === link.quote);
        return <li key={`${link.source}${link.quote ?? ""}`}>{source ? <button type="button" disabled={!onOpenSource} className={onOpenSource && "du-context-link"} onClick={() => onOpenSource?.(source)}>{numbers?.has(source.id) && `[${numbers.get(source.id)}] `}{source.site ?? source.title}</button> : link.source}{quote && <span className="du-context-faint">　“{quote.text}”</span>}</li>;
      })}</ul>
    </div>
  );
  return (
    <Section className={className} level={3} title={w.title} description={claims.length > 0 ? w.summary(claims.filter((claim) => claim.status === "verified").length, claims.length) : w.hint}>
      {claims.length > 0 && <Segments label={w.title} value={filter} onChange={setFilter} options={[{ value: "all", label: w.all, count: claims.length }, ...order.filter((status) => claims.some((claim) => claim.status === status)).map((status) => ({ value: status, label: w.states[status], count: claims.filter((claim) => claim.status === status).length }))]} />}
      {task.error && <Callout size="sm" tone="danger" live>{task.error}</Callout>}
      {claims.length === 0 ? <Empty art={<Icon name="shieldCheck" size="xl" />} title={w.empty} /> : (
        <ul className="du-context-lines">
          {shown.map((claim) => (
            <li key={claim.id} className="du-context-claimed">
              <div className="du-context-row du-context-wrap"><Badge tone={claimTone[claim.status]} icon={claimIcon[claim.status]}>{w.states[claim.status]}</Badge><span className="du-context-grow" />{onShow && claim.block && <Button size="xs" variant="ghost" onClick={() => onShow(claim)}>{w.show}</Button>}{onRecheck && claim.status !== "verified" && <Button size="xs" action={() => task.run(() => onRecheck(claim))}>{w.recheck}</Button>}</div>
              <p>{claim.text}</p>
              {side(w.support, claim.support, "good")}
              {side(w.oppose, claim.oppose, "bad")}
              {claim.note && <p className="du-context-note">{claim.note}</p>}
            </li>
          ))}
        </ul>
      )}
    </Section>
  );
}

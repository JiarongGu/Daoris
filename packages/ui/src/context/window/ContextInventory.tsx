import type { RootProps } from "../../foundation/utils.ts";
import { useMemo, useState, type ReactNode } from "react";
import { Empty } from "../../foundation/Empty.tsx";
import { Badge } from "../../foundation/Status.tsx";
import { Button, IconButton } from "../../foundation/Button.tsx";
import { Icon, type IconName } from "../../foundation/Icon.tsx";
import type { Tone } from "../../foundation/utils.ts";
import { useSelection, useTask } from "../core/hooks.ts";
import { compactNumber, matches } from "../core/text.ts";
import type { Awaitable, Origin } from "../core/types.ts";
import { useContextWords } from "../core/words.tsx";
import { ActorName, Fold, Load, Meta, originIcon, Section } from "../parts/Basics.tsx";
import type { ContextEntry, ContextPart, EntryState } from "./types.ts";
import "../parts/parts.css";
import { ChoiceMenu, MenuButton } from "../../navigation/overlay/MenuButton.tsx";
import { Checkbox } from "../../forms/choice/Choice.tsx";
import { SearchField } from "../../forms/inputs/Text.tsx";
import { Callout } from "../../foundation/Feedback.tsx";
import { Timestamp } from "../../foundation/Time.tsx";
import { Highlight } from "../../foundation/Text.tsx";
import "./window.css";

const stateIcon: Record<EntryState, IconName> = { in: "circleDot", summarized: "circleHalf", dropped: "circleDashed", queued: "clock" };
const stateTone: Record<EntryState, Tone> = { in: "neutral", summarized: "info", dropped: "neutral", queued: "accent" };

export interface ContextInventoryProps extends RootProps {
  /** 几段，按人会问的次序排。 */
  parts: readonly ContextPart[];
  entries: readonly ContextEntry[];
  loading?: boolean;
  error?: string;
  onRetry?: () => void;
  onPin?: (entries: ContextEntry[], pinned: boolean) => Awaitable;
  /** 移出或放回来。锁住的不会出现在里面。 */
  onExclude?: (entries: ContextEntry[], excluded: boolean) => Awaitable;
  /** 源头变了，换成最新的。 */
  onUpdate?: (entry: ContextEntry) => Awaitable;
  /** 去源头：任务、设置、那次对话。 */
  onOpen?: (origin: Origin, entry: ContextEntry) => void;
  /** 每一段末尾追加的内容，例如“补充一句”。 */
  renderAfter?: (part: ContextPart) => ReactNode;
  children?: ReactNode;
}

/** 智能体面前到底有什么：要做的事、做事的规矩、学过的、说过的、做到哪里。每一条都知道为什么在、从哪来、去哪改。 */
export function ContextInventory({ parts, entries, loading, error, onRetry, onPin, onExclude, onUpdate, onOpen, renderAfter, children, className,  }: ContextInventoryProps) {
  const { inventory: w, common } = useContextWords();
  const [query, setQuery] = useState("");
  const [state, setState] = useState<EntryState | "all">("all");
  const task = useTask();
  const shown = useMemo(() => entries.filter((entry) => (state === "all" || (entry.state ?? "in") === state) && matches(query, entry.title, entry.text, entry.why)), [entries, state, query]);
  const selection = useSelection(useMemo(() => shown.filter((entry) => !entry.locked).map((entry) => entry.id), [shown]));
  const chosen = shown.filter((entry) => selection.has(entry.id));
  const states = [...new Set(entries.map((entry) => entry.state ?? "in"))];
  const canSelect = Boolean(onPin || onExclude);
  const sum = (list: readonly ContextEntry[]) => list.reduce((total, entry) => total + ((entry.state ?? "in") === "dropped" ? 0 : entry.tokens), 0);
  return (
    <Section className={className} title={w.title} description={w.hint}>
      {children}
      {entries.length > 0 && (
        <div className="du-context-toolbar">
          <SearchField label={w.search} value={query} onChange={setQuery} />
          {states.length > 1 && <ChoiceMenu label={w.filterState} size="md" align="end" value={state} onChange={setState} options={[{ value: "all", label: common.all }, ...states.map((value) => ({ value, label: w.states[value], description: w.stateHints[value], icon: stateIcon[value] }))]} />}
        </div>
      )}
      {task.error && <Callout size="sm" tone="danger" live>{task.error}</Callout>}
      {chosen.length > 0 && (
        <div className="du-context-bulk" role="toolbar" aria-label={common.selected(chosen.length)}>
          <span>{common.selected(chosen.length)}，{w.selectedTokens(common.tokens(compactNumber(sum(chosen))))}</span>
          <span className="du-context-grow" />
          {onPin && <Button size="sm" variant="ghost" icon="pin" action={() => task.run(() => onPin(chosen, true))}>{w.pinned}</Button>}
          {onExclude && <Button size="sm" variant="ghost" icon="logout" action={() => task.run(() => onExclude(chosen, true)).then((done) => { if (done) selection.clear(); })}>{w.exclude}</Button>}
          <Button size="sm" variant="ghost" onClick={selection.clear}>{common.selectNone}</Button>
        </div>
      )}
      <Load loading={loading} filled={entries.length > 0} error={error} onRetry={onRetry}>
        {parts.map((part, at) => {
          const own = shown.filter((entry) => entry.part === part.id);
          const after = !query && renderAfter?.(part);
          if (own.length === 0 && !after) return null;
          return (
            <div key={part.id} className="du-context-part">
              <header><span className="du-context-part-no" aria-hidden="true">{at + 1}</span><h3>{part.label}</h3>{part.description && <span className="du-context-note">{part.description}</span>}<span className="du-context-num du-context-faint du-context-small">{common.tokens(compactNumber(sum(own)))}</span></header>
              {own.length > 0 && (
                <ul className="du-context-lines">
                  {own.map((entry) => {
                    const now = entry.state ?? "in";
                    return (
                      <li key={entry.id} className="du-context-entry" data-state={now} data-picked={selection.has(entry.id) || undefined}>
                        {canSelect && <Checkbox aria-label={common.select(entry.title)} disabled={Boolean(entry.locked)} checked={selection.has(entry.id)} onChange={(_, { shift }) => selection.toggle(entry.id, shift)} />}
                        <div className="du-context-grow du-context-stack du-context-stack-tight">
                          <div className="du-context-row du-context-wrap">
                            <span className="du-context-entry-title"><Highlight query={query}>{entry.title}</Highlight></span>
                            {entry.pinned && <Badge tone="accent" icon="pin">{w.pinned}</Badge>}
                            {now !== "in" && <Badge tone={stateTone[now]} icon={stateIcon[now]} title={w.stateHints[now]}>{w.states[now]}</Badge>}
                            {entry.stale && <Badge tone="warning" icon="warning" title={entry.stale}>{w.stale}</Badge>}
                          </div>
                          <Meta>
                            {entry.why && <span>{entry.why}</span>}
                            {entry.by && <ActorName actor={entry.by} mark={false} />}
                            {entry.at !== undefined && <Timestamp at={entry.at} />}
                          </Meta>
                          {entry.stale && <p className="du-context-note">{entry.stale}</p>}
                          {entry.text && <Fold summary={w.showText} open={Boolean(query) && matches(query, entry.text) || undefined}><div className="du-context-revision-text du-context-text"><Highlight query={query}>{entry.text}</Highlight></div></Fold>}
                        </div>
                        <span className="du-context-num du-context-faint du-context-small">{compactNumber(entry.tokens)}</span>
                        <div className="du-context-row">
                          {entry.stale && onUpdate && <Button size="xs" action={() => task.run(() => onUpdate(entry))}>{w.update}</Button>}
                          {entry.locked ? <Icon name="lock" size="md" label={entry.locked} className="du-context-faint" /> : onPin && <IconButton size="xs" icon="pin" label={entry.pinned ? w.unpin : w.pin} pressed={Boolean(entry.pinned)} action={() => task.run(() => onPin([entry], !entry.pinned))} />}
                          <MenuButton size="xs" label={`${entry.title}，${common.more}`} entries={[
                            onOpen && entry.origin && { id: "open", label: w.open, description: entry.origin.title, icon: originIcon[entry.origin.kind], onSelect: () => onOpen(entry.origin!, entry) },
                            onExclude && !entry.locked && { id: "exclude", label: now === "dropped" ? w.restore : w.exclude, icon: now === "dropped" ? "undo" : "logout", disabledReason: entry.pinned && now !== "dropped" ? w.pinned : undefined, onSelect: () => void task.run(() => onExclude([entry], now !== "dropped")) },
                          ]} />
                        </div>
                      </li>
                    );
                  })}
                </ul>
              )}
              {after}
            </div>
          );
        })}
        {shown.length === 0 && (entries.length > 0
          ? <Empty art={<Icon name="search" size="xl" />} title={common.nothingFound(query)} actions={<Button size="sm" onClick={() => { setQuery(""); setState("all"); }}>{common.clearFilters}</Button>} />
          : <Empty art={<Icon name="layers" size="xl" />} title={w.none} />)}
      </Load>
    </Section>
  );
}

// One conversation in the list, and the places in it where the searched words were said.
import { CheckMark } from "../../foundation/Check.tsx";
import { InlineField } from "../../forms/inputs/Inline.tsx";
import { memo, useEffect, useRef, type MouseEvent, type PointerEvent, type ReactNode } from "react";
import { previewText } from "@daoris/documents";
import { Button, IconButton } from "../../foundation/Button.tsx";
import { Icon } from "../../foundation/Icon.tsx";
import { escapePattern } from "../../foundation/utils.ts";
import { clockTime, moment, when } from "../core/clock";
import { busy, type ConversationListItem } from "../core/groups";
import { useAction } from "../core/hooks";
import type { ConversationListWords } from "../core/list-words";
import { Problem } from "../parts/Bar";
import { StateMark } from "../parts/StateMark";
import { ParticipantMark, ParticipantStack } from "../parts/Person";
import { useConversationSettings, useWords } from "../ConversationProvider";
import type { ConversationHit, Handled } from "../types";
import { LineActs } from "./LineActs";
import "../base.css";
import "../conversation-list.css";

export function Marked({ text, query }: { text: string; query: string }): ReactNode {
  const words = query.trim().split(/\s+/).filter(Boolean).map(escapePattern);
  if (!words.length) return text;
  return text.split(new RegExp(`(${words.join("|")})`, "gi")).map((part, n) => n % 2 ? <mark key={n}>{part}</mark> : part);
}

/** 第一处匹配前后的几个字，让人看出为什么搜到它。 */
export function around(text: string, query: string): string {
  const plain = previewText(text, 600), word = query.trim().toLowerCase().split(/\s+/)[0] ?? "", at = word ? plain.toLowerCase().indexOf(word) : -1;
  return at > 24 ? `…${plain.slice(at - 16)}` : plain;
}

/** 命中的一处写成一行：谁的、是什么、在哪里，和那几个字。 */
export function HitLine({ hit: { who, source = "said", about, text, place }, query }: { hit: ConversationHit; query: string }) {
  const kind = useWords().find.sources[source], where = about ? about.split(/[\\/]/).at(-1) : undefined;
  // What is said of a file is told by the file; its own name found is not told twice.
  return <span>{(who || kind) && <b>{[who, kind].filter(Boolean).join(" · ")}</b>}{where && !text.includes(where) && <i>{where}</i>}<Marked text={place ? text : around(text, query)} query={query} /></span>;
}

export interface RowActs {
  press: (event: MouseEvent, id: string) => void;
  aside: (id: string, hit?: ConversationHit) => void;
  hit: (hit: ConversationHit) => void;
  hits: (id: string) => void;
  menu: (event: MouseEvent, id: string) => void;
  more: (button: HTMLElement, id: string, keyed: boolean) => void;
  /** Puts it away, or takes it out again, in one press. */
  archive?: (id: string, archived: boolean) => void;
  grab?: (event: PointerEvent, id: string) => void;
  name: (id: string) => void;
  /** `byKey` is false when a press elsewhere ended it, and the focus stays there. */
  named: (id: string, byKey: boolean) => void;
  rename?: (id: string, title: string) => Handled;
  remove: (id: string) => Handled;
  keep: (id: string) => void;
}

export interface RowProps {
  item: ConversationListItem;
  /** What its project is called on screen. */
  project?: string;
  /** It does not stand under its project, so the row says which one that is. */
  apart?: boolean;
  now: number;
  say: ConversationListWords;
  actions: RowActs;
  current: boolean;
  picking: boolean;
  selected: boolean;
  naming: boolean;
  removing: boolean;
  carried: boolean;
  /** Where a carried conversation would land beside this one. */
  landing?: "before" | "after";
  menuOpen: boolean;
  /** Its heading already says the day, so the row says the hour. */
  dated?: boolean;
  query: string;
  preview: boolean | "active";
  end?: ReactNode;
  hits?: ConversationHit[];
  hitsOpen?: boolean;
}

const few = 3, minute = 60_000;

export const Row = memo(function Row({ item, project, apart, now, say: own, actions, current, picking, selected, naming, removing, carried, landing, menuOpen, dated, query, preview, end, hits, hitsOpen }: RowProps) {
  const words = useWords(), { locale } = useConversationSettings(), say = words.conversations, { id, title, state, unread = 0, draft, participants = [], background = 0, origin } = item;
  const at = moment(item.at), remove = useAction(actions.remove), keep = useRef<HTMLButtonElement>(null), shown = title || say.untitled;
  const live = state === "needs-you" || state === "running" || state === "failed" || state === "waiting" || state === "queued", doing = live && item.now ? previewText(item.now, 120) : undefined;
  useEffect(() => { if (removing) keep.current?.focus(); }, [removing]);

  if (removing) return <li className="du-conversation-row" data-removing role="alertdialog" aria-label={say.confirmRemove(1)} onKeyDown={event => { event.stopPropagation(); if (event.key === "Escape") { event.preventDefault(); actions.keep(id); } }}>
    <p>{say.confirmRemove(1)}</p><Problem>{remove.error}</Problem><div className="du-conversation-acts"><Button size="xs" tone="danger" busy={remove.busy} onClick={() => void remove.run(id)}>{say.remove}</Button><Button size="xs" variant="ghost" ref={keep} disabled={remove.busy} onClick={() => actions.keep(id)}>{words.cancel}</Button></div></li>;
  if (naming && actions.rename) return <li className="du-conversation-row" data-naming><InlineField value={title} label={words.header.renameLabel} onCommit={next => actions.rename!(id, next)} onClose={byKey => actions.named(id, byKey)} /></li>;

  const said = item.preview ? query ? around(item.preview, query) : previewText(item.preview, 120) : undefined, draftText = draft && item.draftText ? previewText(item.draftText, 120) : undefined;
  // One line under the title at the most: where it belongs when nothing around it says so, then what matters now, which is what it does or waits for, then the
  // words not sent, then the last ones said. What came from elsewhere says so after that, and by a mark once there is nothing else to say of it.
  const place = apart && project && <span data-place>{project}</span>;
  const second = query ? (item.archived || project || said) && <small>{item.archived && <span>{own.archivedTag}</span>}{project && <span><Marked text={project} query={query} /></span>}{said && !hits?.length && <span><Marked text={said} query={query} /></span>}</small>
    : doing && preview ? <small data-state={state} data-placed={!!place || undefined}>{place}<span>{doing}</span>{origin && <span>{origin}</span>}</small>
    : preview === true && (draft || said) ? <small data-placed={!!place || undefined}>{place}{draft && <b>{say.draft}</b>}{(draftText ?? said) && <span>{draftText ?? said}</span>}</small>
    : place && <small>{place}</small>;
  const trailing = background > 0 && state !== "running";
  return <li className="du-conversation-row" data-id={id} data-picked={selected || undefined} data-current={current || undefined} data-unread={unread > 0 || undefined} data-carried={carried || undefined} data-landing={landing}>
    <div className="du-conversation-row-line">
      <button type="button" className="du-conversation-row-open" data-row={id} tabIndex={-1} aria-current={current ? "page" : undefined} aria-pressed={picking ? selected : undefined} title={[shown, (item.project || apart) && project, doing ?? (live && words.states[state!]), origin].filter(Boolean).join("\n")}
        onPointerDown={event => actions.grab?.(event, id)} onClick={event => actions.press(event, id)} onDoubleClick={() => { if (actions.rename && !picking && !item.fixed) actions.name(id); }} onContextMenu={event => actions.menu(event, id)}
        onAuxClick={event => { if (event.button === 1) { event.preventDefault(); actions.aside(id); } }}>
        <span className="du-conversation-row-mark">{picking ? <CheckMark checked={selected} /> : live ? <StateMark state={state!} label /> : unread > 0 ? <i aria-hidden="true" /> : origin ? <Icon name="reply" size="sm" label={origin} /> : null}</span>
        <span className="du-conversation-row-words"><span className="du-conversation-row-title"><Marked text={shown} query={query} /></span>{second}</span>
        <span className="du-conversation-row-end">
          {unread > 0 && <span className="du-foundation-hidden">{say.unread(unread)}</span>}
          {end}
          {draft && (preview !== true || !!doing) && !query && <span title={draftText ? `${say.draft}：${draftText}` : say.draft}><Icon name="edit" size="sm" label={say.draft} /></span>}
          {trailing && <span className="du-conversation-row-background" title={own.background(background)}><Icon name="layers" size="sm" label={own.background(background)} /><span aria-hidden="true">{background}</span></span>}
          {participants.length > 1 ? <ParticipantStack people={participants} most={3} size="xs" /> : participants[0]?.face !== undefined && <ParticipantMark who={participants[0]} size="xs" />}
          {at !== undefined && <time dateTime={new Date(at).toISOString()}>{dated ? clockTime(at, locale) : now - at >= minute && now - at < 60 * minute ? own.minutes(Math.floor((now - at) / minute)) : when(at, now, words, locale)}</time>}
        </span>
      </button>
      {!picking && !item.fixed && <LineActs>
        {actions.archive && !busy(item) && <IconButton size="xs" icon={item.archived ? "unarchive" : "archive"} label={item.archived ? say.unarchive : say.archive} tabIndex={-1} onClick={() => actions.archive!(id, !item.archived)} />}
        <IconButton size="xs" icon="more" hint={false} label={say.actions(shown)} tabIndex={-1} aria-haspopup="menu" aria-expanded={menuOpen} onClick={event => actions.more(event.currentTarget, id, event.detail === 0)} />
      </LineActs>}
    </div>
    {!!hits?.length && <ul className="du-conversation-hits">
      {(hitsOpen ? hits : hits.slice(0, few)).map(hit => <li key={hit.id}><button type="button" data-hit={hit.id} tabIndex={-1} onClick={() => actions.hit(hit)} onAuxClick={event => { if (event.button === 1) { event.preventDefault(); actions.aside(id, hit); } }}>
        <HitLine hit={hit} query={query} /></button></li>)}
      {hits.length > few && <li><button type="button" data-hit={`${id}/more`} tabIndex={-1} data-more aria-expanded={!!hitsOpen} onClick={() => actions.hits(id)}>{hitsOpen ? own.fewerHits : own.moreHits(hits.length - few)}</button></li>}
    </ul>}
  </li>;
});

// The heading of a group. A project or a role is a line of its own that the conversations hang under; the rest are only words over them. A project that was
// looked for has the same line among what was found.
import type { MouseEvent } from "react";
import { IconButton } from "../../foundation/Button.tsx";
import { Icon, type IconName } from "../../foundation/Icon.tsx";
import { signalOf, type ConversationGroup, type ConversationListItem, type ConversationProject } from "../core/groups";
import type { ConversationListWords } from "../core/list-words";
import { StateMark } from "../parts/StateMark";
import { LineActs } from "./LineActs";
import { Marked } from "./Row";
import "../base.css";
import "../conversation-list.css";

const signOf = ({ kind, of, icon }: Pick<ConversationGroup, "kind" | "of" | "icon">, closed: boolean): IconName | undefined =>
  icon ?? (kind === "project" ? !of ? "chats" : closed ? "folder" : "folderOpen" : kind === "role" ? "person" : undefined);

/** The strongest thing in what cannot be seen. */
function Told({ holds, say }: { holds: ConversationListItem[]; say: ConversationListWords }) {
  const signal = signalOf(holds);
  return signal && <span className="du-conversation-list-signal" data-signal={signal}>{signal === "unread" ? <i role="img" aria-label={say.shows.unread} /> : <StateMark state={signal} label size="sm" />}</span>;
}

export interface HeadingProps {
  group: ConversationGroup;
  /** Everything under it, its rooms included. */
  holds: ConversationListItem[];
  /** What it is called away from the line it stands under. */
  name: string;
  closed: boolean;
  say: ConversationListWords;
  menuOpen: boolean;
  onFold: () => void;
  onMenu?: (event: MouseEvent) => void;
  onMore?: (button: HTMLElement, keyed: boolean) => void;
  onCreate?: () => void;
}

export function Heading({ group, holds, name, closed, say, menuOpen, onFold, onMenu, onMore, onCreate }: HeadingProps) {
  const { id, title, description, within } = group, sign = signOf(group, closed);
  const turning = <span className="du-conversation-turning"><Icon name="chevronRight" size="xs" /></span>;
  return <h3 className="du-conversation-list-heading" data-sign={sign && true} aria-level={within === undefined ? undefined : 4}>
    <button type="button" data-heading={id} tabIndex={-1} aria-expanded={!closed} title={sign && [name, description].filter(Boolean).join("\n")} onClick={onFold} onContextMenu={onMenu}>
      {sign && <span className="du-conversation-row-mark" aria-hidden="true"><Icon name={sign} size="md" />{turning}</span>}
      <span>{title}</span>{closed && holds.length > 0 && <small>{holds.length}</small>}{!sign && turning}
    </button>
    {closed && <Told holds={holds} say={say} />}
    {(onMore || onCreate) && <LineActs>
      {onMore && <IconButton size="xs" icon="more" hint={false} label={say.groupActions(name)} aria-haspopup="menu" aria-expanded={menuOpen} tabIndex={-1} onClick={event => onMore(event.currentTarget, event.detail === 0)} />}
      {onCreate && <IconButton size="xs" icon="plus" label={say.createIn(name)} tabIndex={-1} onClick={onCreate} />}
    </LineActs>}
  </h3>;
}

/** A project or a room that was looked for. It says the whole name, since nothing around it does, and leads to its own line in the list. */
export function PlaceLine({ place: { id, description, icon }, name, holds, query, say, onNavigate, onCreate }: Pick<HeadingProps, "name" | "holds" | "say" | "onCreate"> & { place: ConversationProject; query: string; onNavigate: () => void }) {
  return <li className="du-conversation-list-heading du-conversation-list-place" data-sign>
    <button type="button" data-heading={`project/${id}`} tabIndex={-1} title={[name, description].filter(Boolean).join("\n")} onClick={onNavigate}>
      <span className="du-conversation-row-mark" aria-hidden="true"><Icon name={signOf({ kind: "project", of: id, icon }, true)!} size="md" /></span>
      <span><Marked text={name} query={query} /></span>{holds.length > 0 && <small>{holds.length}</small>}
    </button>
    <Told holds={holds} say={say} />
    {onCreate && <LineActs><IconButton size="xs" icon="plus" label={say.createIn(name)} tabIndex={-1} onClick={onCreate} /></LineActs>}
  </li>;
}

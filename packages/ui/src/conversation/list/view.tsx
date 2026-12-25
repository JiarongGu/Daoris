// How the list is looked at: one button that holds every choice, and under it only the conditions that are in force.
import { IconButton } from "../../foundation/button.tsx";
import { Icon } from "../../foundation/icon.tsx";
import { Tag } from "../../foundation/status.tsx";
import { Menu, MenuCheckItem, MenuItem, MenuRadioGroup, MenuRadioItem, MenuSeparator, MenuSub } from "../../navigation/overlay/Menu.tsx";
import { showsConversation, type ConversationGrouping, type ConversationListItem, type ConversationListView, type ConversationShow } from "../core/groups";
import type { ConversationListWords } from "../core/list-words";
import { StateMark } from "../parts/mark";
import "../base.css";
import "../conversation-list.css";

export const plainGroupings: ConversationGrouping[] = ["time", "project", "state", "none"];
const shows: ConversationShow[] = ["all", "needs-you", "active", "unread", "draft", "failed", "finished", "archived"];

export const filtered = ({ show, projects }: ConversationListView) => show !== "all" || projects.length > 0;
/** Without the project it stands, with it when it was not. */
const flip = (projects: string[], project: string) => projects.includes(project) ? projects.filter(one => one !== project) : [...projects, project];

export interface ViewMenuProps { items: ConversationListItem[]; view: ConversationListView; groupings: ConversationGrouping[]; say: ConversationListWords; /** What a project is called on screen. */ called: (project: string) => string; /** The project a room is in. */ above: (project: string) => string | undefined; onChange: (view: ConversationListView) => void; onSection?: () => void;
  /** Folds every group, or opens them all when none is open. */
  onFold?: () => void; folded?: boolean }

export function ViewMenu({ items, view, groupings, say, called, above, onChange, onSection, onFold, folded }: ViewMenuProps) {
  const on = filtered(view), projects = [...new Set(items.filter(({ archived }) => !archived).flatMap(({ project = "" }) => [above(project) ?? [], project].flat()))].sort((a, b) => Number(!a) - Number(!b));
  const count = (show: ConversationShow) => items.filter(item => showsConversation(item, show)).length;
  return <Menu align="end" label={say.view} trigger={<IconButton size="xs" icon="sliders" label={on ? say.viewOn : say.view} badge={on} />}>
    <MenuRadioGroup label={say.show} value={view.show} onValueChange={show => onChange({ ...view, show: show as ConversationShow })}>
      {shows.map(show => {
        const n = show === "all" ? 0 : count(show);
        // What nothing fits is left out, unless it is the one in force.
        return show === "all" || n > 0 || view.show === show ? <MenuRadioItem key={show} value={show} trailing={n > 0 ? <span className="du-conversation-list-count">{n}</span> : undefined}>{say.shows[show]}</MenuRadioItem> : null;
      })}
    </MenuRadioGroup>
    <MenuSeparator />
    {projects.length > 1 && <MenuSub label={say.projects}>{projects.map(project => <MenuCheckItem key={project} keepOpen checked={view.projects.includes(project)} onCheckedChange={() => onChange({ ...view, projects: flip(view.projects, project) })}>{called(project)}</MenuCheckItem>)}</MenuSub>}
    <MenuSub label={say.groupBy}><MenuRadioGroup value={view.groupBy} onValueChange={groupBy => onChange({ ...view, groupBy: groupBy as ConversationGrouping })}>{groupings.map(by => <MenuRadioItem key={by} value={by}>{say.groupings[by]}</MenuRadioItem>)}</MenuRadioGroup></MenuSub>
    <MenuSub label={say.sort}><MenuRadioGroup value={view.sort} onValueChange={sort => onChange({ ...view, sort: sort as ConversationListView["sort"] })}><MenuRadioItem value="recent">{say.sorts.recent}</MenuRadioItem><MenuRadioItem value="title">{say.sorts.title}</MenuRadioItem></MenuRadioGroup></MenuSub>
    {(onFold || onSection) && <MenuSeparator />}
    {onFold && <MenuItem icon={folded ? "unfold" : "fold"} onSelect={onFold}>{folded ? say.unfoldAll : say.foldAll}</MenuItem>}
    {onSection && <MenuItem icon="folderPlus" onSelect={onSection}>{say.newSection}</MenuItem>}
  </Menu>;
}

/** The states worth a count over the list. Where the groups already gather what goes on, only what was not read is counted. */
type Glance = "active" | "unread";
export const glanced = (items: ConversationListItem[], { show, groupBy }: ConversationListView, current?: string): Glance[] => (["active", "unread"] as const).filter(one =>
  show === one || !(one === "active" && (groupBy === "time" || groupBy === "state")) && items.some(item => item.id !== current && showsConversation(item, one)));

/** What waits, what goes on and what was not read, wherever in the list it stands. The first leads there. Each of the others narrows the list to itself, and lets go again. */
export function GlanceBar({ items, view, shown, waiting, say, onWaiting, onChange }: Pick<ViewMenuProps, "items" | "view" | "say" | "onChange"> & { shown: Glance[]; waiting: number; onWaiting: () => void }) {
  if (!shown.length && !waiting) return null;
  return <div className="du-conversation-list-glance" role="group" aria-label={say.glance}>
    {waiting > 0 && <button type="button" data-glance="needs-you" aria-label={`${say.waiting(waiting)} · ${say.goWaiting}`} title={`${say.waiting(waiting)} · ${say.goWaiting}`} onClick={onWaiting}><StateMark state="needs-you" size="xs" /><b>{waiting}</b><span>{say.glances["needs-you"]}</span></button>}
    {shown.map(one => {
      const on = view.show === one, n = items.filter(item => showsConversation(item, one)).length;
      return <button key={one} type="button" data-glance={one} aria-pressed={on} title={on ? say.reset : say.onlyShow(say.shows[one])} onClick={() => onChange({ ...view, show: on ? "all" : one })}>
        {/* In force, its mark is the way out, so nothing beside it moves. */}
        <span className="du-conversation-list-glance-mark">{on ? <Icon name="close" size="xs" /> : one === "active" ? <StateMark state="running" size="xs" /> : <i aria-hidden="true" />}</span><b>{n}</b><span>{say.glances[one]}</span></button>;
    })}
  </div>;
}

export function ViewStrip({ view, say, called, counted, onChange }: Pick<ViewMenuProps, "view" | "say" | "called" | "onChange"> & { /** The state in force already stands over the list, pressed. */ counted?: boolean }) {
  const state = view.show !== "all" && !counted;
  if (!state && !view.projects.length) return null;
  return <div className="du-conversation-list-strip" role="group" aria-label={say.viewOn}>
    {state && <Tag size="sm" removeLabel={say.without(say.shows[view.show])} onRemove={() => onChange({ ...view, show: "all" })}>{say.shows[view.show]}</Tag>}
    {view.projects.map(project => <Tag key={project} size="sm" removeLabel={say.without(called(project))} onRemove={() => onChange({ ...view, projects: flip(view.projects, project) })}>{called(project)}</Tag>)}
  </div>;
}

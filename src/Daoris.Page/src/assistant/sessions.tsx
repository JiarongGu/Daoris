import { useState, type Ref } from "react";
import { ConversationList, type ConversationHit, type ConversationListHandle, type ConversationShow } from "@daoris/ui/conversation";
import { Button, Callout, Icon } from "@daoris/ui/foundation";
import { canName } from "../core/handing.ts";
import { recalled, type Result, type Visit } from "../core/navigation.ts";
import { closeRoom, enter, openRoom, siteAt } from "../core/opening.ts";
import { useRecall } from "../core/recall.ts";
import type { Store } from "../core/store.ts";
import { pressLabel, say, toldOf, ui } from "../core/translate.ts";
import { part } from "../core/view.ts";
import { keyOf } from "../core/where.ts";
import { arrange, currentOf, groupedBy, groupingOf, listOf, offered } from "./list.ts";
import { edit, press } from "../core/pressing.ts";

/// How a text begins, as plain words, for a list with one line for it.
export { previewText as gist } from "@daoris/ui/documents";

type SessionsProps = { store: Store; visit: Visit; handle?: Ref<ConversationListHandle> };

/// Reads where new work begins apart from the list, which would be drawn again with every letter of the draft that says so.
export const Sessions = part(function Sessions({ store, visit, handle }: SessionsProps) {
  const { place, section } = store.read();
  return <Listed store={store} visit={visit} handle={handle} begins={place === "home" && (!section || section === "compose") ? keyOf(siteAt(store)) : undefined} />;
});

/// Every task and conversation. What is looked for from the line above it is looked for in the titles here and, through the host, in everything that was said and
/// done. How it is grouped, pinned and divided is kept with the record, so every window shows the same list.
const Listed = part(function Listed({ store, visit, handle, begins }: SessionsProps & { begins?: string }) {
  const screen = store.read(), { rows, place, refusal } = screen, { items, sections, projects: places, sites } = listOf(store, begins), { actions } = store;
  const list = rows.get("sessions"), { folded, sort, show, projects } = store.look();
  const [query, look] = useState(""), { found, more } = useRecall(store, query), stopped = query.trim() ? found?.refusal : undefined;
  // What has an entry of its own is found there, even where another one holds it.
  const listed = (place: string) => items.some(({ id }) => id === place) ? place : items.find(({ id }) => rows.get(id)?.sessions?.includes(place) || rows.get(id)?.children.includes(place))?.id ?? place;
  const results = new Map<string, Result>(recalled(found?.places ?? [], rows).flatMap(({ results }) => results).map(result => [result.hit!.row, result]));
  const hits = [...results].map(([entry, { place, hit }]): ConversationHit =>
    ({ id: place + "@" + entry, conversation: listed(place), entry, text: hit!.before + hit!.match + hit!.after, who: say(hit!.words), at: hit!.at }));
  const each = (ids: string[], verb: string) => Promise.all(ids.flatMap(id => { const row = rows.get(id); return row?.navigation ? [edit(store, row, verb)] : []; }));
  const unsent = place === "home" ? undefined : actions.unsent("home");
  /// Begins under a heading, or in a project or with the assistant when their own plus was pressed. The words that wait at the start stay.
  const begin = ({ section, project }: { section?: string; project?: string }) => {
    if (project !== undefined) enter(store, sites.get(project) ?? { kind: "none" });
    else actions.edit("home", { group: section });
    visit("home", "compose");
  };
  const grouping = groupingOf(list?.groupBy);
  return <ConversationList ref={handle} items={items} sections={sections} projects={places} current={currentOf(store, items)} preview="active" label={ui("views.list")}
    view={{ groupBy: grouping, sort, show: show as ConversationShow, projects: projects.filter(id => places.some(place => place.id === id)) }} groupings={offered}
    onOpenProject={() => visit("home", "chooseProject")}
    onCreateRoom={(project, name) => {
      if (!canName(name)) throw new Error(ui("where.room.name"));
      openRoom(store, sites.get(project)!, name);
      visit("home", "compose");
    }}
    onRemoveRoom={room => closeRoom(store, sites.get(room)!)}
    onViewChange={({ groupBy, ...next }) => {
      store.arrange(next);
      const text = groupedBy(groupBy);
      if (list && text && groupBy !== grouping) void press(actions, { row: "sessions", version: list.version, verb: "groupBy", payload: { text } }).catch(() => {});
    }}
    folded={folded} onFoldedChange={folded => store.arrange({ folded })} onArrange={change => arrange(store, change)} ordered={false}
    status={list ? "ready" : refusal ? "failed" : "loading"} problem={refusal && toldOf(refusal)} onReload={() => store.retry()}
    query={query} onQueryChange={look} hits={hits} searching={found?.reading} hasMore={!!found && !found.reading && (!!stopped || found.next !== undefined)} onLoadMore={more}
    onCreate={begin} showCreateButton={false} footer={(stopped || unsent) && <>
      {stopped && <Callout tone="warning" live>{ui("recall.failed")} {toldOf(stopped)}</Callout>}
      {unsent && <Button block size="sm" variant="ghost" icon="edit" onClick={() => visit("home", "compose")}>{ui("editor.draft")} · {unsent}</Button>}
    </>}
    onOpen={(id, { entry }) => {
      const hit = entry === undefined ? undefined : results.get(entry);
      visit(hit?.place ?? id, undefined, hit && { row: hit.hit!.row, inside: hit.hit!.inside });
    }}
    onRename={(id, title) => edit(store, rows.get(id)!, "rename", title)} onPin={(id, pinned) => each([id], pinned ? "pin" : "unpin")}
    onUnread={(ids, unread) => each(ids, unread ? "unread" : "seen")} onArchive={(ids, archived) => each(ids, archived ? "archive" : "unarchive")}
    extra={({ id }) => rows.get(id)?.navigation?.muted && <Icon name="bellOff" size={13} label={ui("muted")} />}
    menu={({ id }) => {
      const nav = rows.get(id)?.navigation, verb = nav?.muted ? "unmute" : "mute";
      return nav ? [{ id: verb, label: pressLabel(verb), icon: nav.muted ? "bell" : "bellOff", onSelect: () => void edit(store, rows.get(id)!, verb).catch(() => {}) }] : [];
    }} />;
});

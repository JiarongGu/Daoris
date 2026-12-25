// Every conversation, and what can be done with one or several of them from the pointer or the keyboard alone: finding, telling apart, putting in place and putting away.
// What stands beside an open conversation, its details and its minimised panels, is exported from here too, so a desk is put together from one place.
import { useDeferredValue, useEffect, useImperativeHandle, useLayoutEffect, useMemo, useRef, useState, type KeyboardEvent, type MouseEvent, type ReactNode, type Ref } from "react";
import { announce } from "../foundation/announce.ts";
import { Icon } from "../foundation/icon.tsx";
import { Button, IconButton } from "../foundation/button.tsx";
import { Spinner } from "../foundation/spinner.tsx";
import { newId, prefersStill } from "../foundation/utils.ts";
import { Ghost } from "../navigation/core/ghost.tsx";
import type { Box } from "../navigation/core/position.ts";
import { MenuAt, menuPlace, type MenuEntry as Entry } from "../navigation/overlay/Menu.tsx";
import { daysBetween, moment, useNow } from "./core/clock";
import { arrive, conversationProjectNames, glance, group, narrow, plainListView, seek, seekPlaces, type ConversationArrangement, type ConversationGroup, type ConversationGrouping, type ConversationListItem, type ConversationListView, type ConversationProject, type ConversationSection } from "./core/groups";
import { composing, stride, useAction, useControlled, useLatest, useSize, useStable } from "./core/hooks";
import type { ConversationListWords } from "./core/list-words";
import { NameField } from "./conversation";
import { intoActs } from "./list/acts";
import { useCarry, type Landing } from "./list/drag";
import { Heading, PlaceLine } from "./list/heading";
import { Row, type RowActs } from "./list/row";
import { useListWords } from "./list/use-words";
import { filtered, glanced, GlanceBar, plainGroupings, ViewMenu, ViewStrip } from "./list/view";
import { useWhereabouts } from "./list/whereabouts";
import { Problem } from "./parts/bar";
import { Fold } from "./parts/fold";
import { StateMark } from "./parts/mark";
import type { MenuEntry } from "./parts/menu";
import { useConversationSettings, useWords } from "./provider";
import type { ConversationHit, ConversationSize, Handled } from "./types";
import "./base.css";
import "./asking.css";
import "./conversation-list.css";

export { arrangeConversations, plainListView, type ConversationArrangement, type ConversationGrouping, type ConversationListItem, type ConversationListView, type ConversationPlacement, type ConversationProject, type ConversationSection, type ConversationShow } from "./core/groups";
export { seekEntries } from "./core/hits";
export { useConversationDrafts, useReadingPlace, type ConversationDrafts, type ConversationDraftsOptions, type ReadingPlace, type ReadingPlaceOptions } from "./core/memory";
export { listEn as conversationListWordsEn, listZh as conversationListWordsZh, type ConversationListWords } from "./core/list-words";
export {
  BackgroundCard, ChangesCard, ConversationDetails, ConversationDetailsButton, DetailCard, EnvironmentCard,
  type BackgroundCardProps, type ChangesCardProps, type ConversationChange, type ConversationChanges, type ConversationCheck, type ConversationDetailsButtonProps, type ConversationDetailsProps, type ConversationEnvironment, type ConversationFact, type ConversationWork, type DetailCardProps, type DetailHandlers, type EnvironmentCardProps,
} from "./details/details";
export { MinimizedPanels, type ConversationCorner, type ConversationPanel, type MinimizedPanelsProps } from "./details/panels";

/** 怎样打开一个对话。 */
export interface ConversationOpening {
  /** 用鼠标中键点的，应当在旁边打开。 */
  aside: boolean;
  /** 从搜索命中的那一条打开时，停在这一条。 */
  entry?: string;
  /** 点的是哪一处。有 `place` 时交给 `toPlace`，就停在那几个字上。 */
  hit?: ConversationHit;
}

export interface ConversationListHandle {
  /** 焦点移到当前的对话，没有就是第一个。 */
  focus: () => void;
  /** 焦点移到搜索框，并选中里面的字。 */
  search: () => void;
  /** 让某个对话出现在眼前：展开它的分组，去掉挡住它的筛选。 */
  reveal: (id: string) => void;
  /** 把一个项目的标题移到最上面，空字符串是不归项目的那一组。没有按项目分组时什么也不做。 */
  showProject: (project: string) => void;
  /** 照列表里看到的先后，打开上一个或下一个。收起的分组跳过。 */
  step: (by: 1 | -1) => void;
  /** 打开下一个在等人的对话。没有时返回 false。 */
  nextWaiting: () => boolean;
}

export interface ConversationListProps {
  items: ConversationListItem[];
  current?: string;
  /** 打开一个对话。`aside` 为真表示用鼠标中键点的，应当在旁边打开；`entry` 是要停在的那一条。 */
  onOpen: (id: string, options: ConversationOpening) => void;
  /** 新建对话。从某个分区或项目的加号新建时，写明是哪一个。`project` 为空字符串，说的是不归项目的那一组。 */
  showCreateButton?: boolean;
  onCreate?: (where: { section?: string; project?: string }) => void;
  onRename?: (id: string, title: string) => Handled;
  onPin?: (id: string, pinned: boolean) => Handled;
  /** 标为未读或已读，可以一次多个。 */
  onUnread?: (ids: string[], unread: boolean) => Handled;
  /** 归档或取消归档，可以一次多个。 */
  onArchive?: (ids: string[], archived: boolean) => Handled;
  /** 删除，先在原处确认，可以一次多个。 */
  onDelete?: (ids: string[]) => Handled;
  /** 自建的分区，照给的先后显示在置顶之后。 */
  sections?: ConversationSection[];
  /** 全部项目。按项目分组时，还没有对话的也有自己的一行；不给就只有对话里写到的那些。 */
  projects?: ConversationProject[];
  /** 从“项目”旁边的加号新建或打开一个项目。一个项目都没有时，这件事自成一行。 */
  onOpenProject?: () => void;
  /** 在一个项目里开一个房间。写了 `rooms` 的项目，标题的菜单里会多一项，名字就在那个项目下面填。名字不能用时抛出 `Error`，说明显示在原处。 */
  onCreateRoom?: (project: string, name: string) => Handled;
  /** 把一个还没有对话的房间从列表拿掉。只对写了 `removable` 的房间出现。 */
  onRemoveRoom?: (room: string) => Handled;
  /** 人拖动、排序，或者增改分区。给了才能拖。可以交给 `arrangeConversations` 算出结果。 */
  onArrange?: (change: ConversationArrangement) => Handled;
  /** 宿主记不记得人排的先后。记不得时关掉：仍能拖进分区和置顶，但不显示落在哪两行之间，也不提供上移和下移。 */
  ordered?: boolean;
  menu?: (item: ConversationListItem) => MenuEntry[];
  /** 加在一行末尾的内容，例如改动的行数。 */
  extra?: (item: ConversationListItem) => ReactNode;
  /** 按时间或项目分组。置顶和分区总在最前；按时间分组时，接着是等你的和进行中的。写了 `view` 就以它为准。 */
  groupBy?: "time" | "project";
  /** 怎么分组、排序和筛选。给了它、`defaultView` 或 `onViewChange` 之一，列表有内容时，上面那一行就有整理的按钮。 */
  view?: ConversationListView;
  defaultView?: ConversationListView;
  onViewChange?: (view: ConversationListView) => void;
  /** 整理的菜单里给出哪几种分组。`role` 要每一项都写了 `role` 才有意义，所以默认没有它。 */
  groupings?: ConversationGrouping[];
  /** 多显示一行最近说的话。`active` 时只给还没停下的显示它在做什么、等什么。 */
  preview?: boolean | "active";
  status?: "ready" | "loading" | "failed";
  problem?: string;
  onReload?: () => Handled;
  /** 由外面控制搜索文字时填写。 */
  query?: string;
  onQueryChange?: (query: string) => void;
  /** 搜索放在别处时关掉。对话和项目多过一眼看得完时，列表上面那一行才有搜索的按钮，按了就在那一行里输入。`/` 和 `ref` 上的 `search` 随时可用。 */
  search?: boolean;
  /** 搜索由外面完成时打开，列表按给的结果原样显示。 */
  searched?: boolean;
  /** 命中的地方，显示在各自的对话下面，点了就跳到那一处。`seekEntries` 能从载入的内容里找出来。 */
  hits?: ConversationHit[];
  /** 还在找。已经找到的照常显示。 */
  searching?: boolean;
  /** 后面还有没载入的对话。搜索时给了 `hits`，说的是后面还有没找过的地方。 */
  hasMore?: boolean;
  onLoadMore?: () => Handled;
  /** 每组先显示几条，其余点开再看。不写时，按项目或角色分组的显示 6 条，别的 30 条；好几个项目都在动时，每个项目显示这两天动过的，3 到 6 条。等人的、在做的、没看过的和打开着的总会显示。 */
  most?: number;
  /** 哪些分组收起、哪些展开，按分组的编号记。给了就能跨重启留着。 */
  folded?: Record<string, boolean>;
  onFoldedChange?: (folded: Record<string, boolean>) => void;
  footer?: ReactNode;
  size?: ConversationSize;
  label?: string;
  words?: Partial<ConversationListWords>;
  ref?: Ref<ConversationListHandle>;
}

/** How many of the projects and rooms that were found stand over the conversations, and what a heading that stays on top covers. */
const placesFirst = 4, headed = 34;
/** So many conversations and projects are taken in at a glance. With more there is something to search and to count, and projects at rest beyond them wait behind one line. */
const handful = 8;
const undoable = 7000, nowhere: ConversationSection[] = [], unlisted: ConversationProject[] = [];
type Asked = { at: Box | Element; keyed: boolean } & ({ of: "row"; id: string } | { of: "group"; id: string } | { of: "picked" });

/** The menus of a row and of a heading are written the way every conversation menu is; this puts them the way the shared menu reads them. */
const shared = (entries: MenuEntry[]): Entry[] => entries.flatMap(({ id, label, icon, keys, danger, disabled, checked, apart, onSelect }): Entry[] => [
  ...apart ? [{ type: "separator" as const }] : [], { id, label, icon, shortcut: keys, danger, disabled: !!disabled, description: disabled, checked, onSelect },
]);

export function ConversationList({
  items, current, onOpen, onCreate, showCreateButton = true, onRename, onPin, onUnread, onArchive, onDelete, sections = nowhere, projects = unlisted, onOpenProject, onCreateRoom, onRemoveRoom, onArrange, ordered = true, menu, extra, groupBy = "time", groupings = plainGroupings, view: givenView, defaultView, onViewChange, preview = false,
  status = "ready", problem, onReload, query: held, onQueryChange, search = true, searched, hits, searching, hasMore, onLoadMore, most: given, folded, onFoldedChange, footer, size, label, words: changes, ref,
}: ConversationListProps) {
  const words = useWords(), own = useListWords(changes), { locale } = useConversationSettings(), scale = useSize(size), say = words.conversations, now = useNow(true, "minute");
  const [query, setQuery] = useControlled(held, "", onQueryChange), wanted = useDeferredValue(query), asking = !!wanted.trim();
  /** The line over the list is the field while somebody is in it or there are words in it. */
  const [seeking, setSeeking] = useState(false), fielded = search && (seeking || !!query);
  const [chosen, setView] = useControlled(givenView, defaultView ?? { ...plainListView, groupBy }, onViewChange), looks = !!(givenView || defaultView || onViewChange), view = looks ? chosen : { ...plainListView, groupBy }, most = given ?? 30;
  const [shut, setShut] = useControlled<Record<string, boolean>>(folded, {}, onFoldedChange), [longer, setLonger] = useState<Record<string, number>>({}), [naming, setNaming] = useState<string>(), [removing, setRemoving] = useState<string>(), [picked, setPicked] = useState<ReadonlySet<string>>(new Set()), [sure, setSure] = useState(false);
  /** The conversation that was opened from a filtered list stays in it. */
  const [stays, setStays] = useState<string>(), [asked, setAsked] = useState<Asked>(), [spread, setSpread] = useState<ReadonlySet<string>>(new Set());
  /** A section that is being named: a new one with what goes into it, or one that is there already. */
  const [titling, setTitling] = useState<{ id?: string; ids: string[] }>();
  /** The project a room is being named in. */
  const [rooming, setRooming] = useState<string>();
  const [undo, setUndo] = useState<{ ids: string[]; title: string }>(), [resting, setResting] = useState(false), room = useRef<HTMLDivElement>(null), field = useRef<HTMLInputElement>(null), top = useRef<HTMLDivElement>(null), leaving = useRef(false), active = useRef<string>(undefined), from = useRef<string>(undefined), refocus = useRef<string>(undefined), sought = useRef<string>(undefined), arrivals = useRef(new Map<string, number>());
  const archive = useAction(onArchive), remove = useAction(onDelete), pin = useAction(onPin), read = useAction(onUnread), place = useAction(onArrange), more = useAction(onLoadMore), latest = useLatest({ items });

  const titles = useMemo(() => conversationProjectNames(projects), [projects]), above = (project: string) => projects.find(({ id }) => id === project)?.within, called = (project: string) => titles.get(project) ?? (project || say.noProject);
  const sift = (items: ConversationListItem[]) => seek(items, wanted, called);
  const seen = useMemo(() => narrow(items, view, stays, projects), [items, view.show, view.projects, stays, projects]);
  const byTalk = useMemo(() => { const map = new Map<string, ConversationHit[]>(); if (asking) for (const hit of hits ?? []) map.set(hit.conversation, [...map.get(hit.conversation) ?? [], hit]); return map; }, [hits, asking]);
  const found = useMemo(() => {
    if (!asking) return [];
    const named = searched ? seen : sift(seen), there = new Set(named.map(({ id }) => id));
    return [...named, ...seen.filter(({ id }) => byTalk.has(id) && !there.has(id))];
  }, [seen, wanted, asking, searched, byTalk, titles]);
  // A place can be gone to where the list has a line for each, or can be narrowed to one.
  const spots = useMemo(() => asking && projects !== unlisted && (looks || view.groupBy === "project") ? seekPlaces(projects, items, wanted) : [], [projects, items, wanted, asking, looks, view.groupBy]), toSpot = spots.length > 0 && (spots[0]!.exact || !found.length);
  const groups = useMemo(() => asking ? [] : group(seen, view.groupBy, now, words, locale, { sections: filtered(view) ? sections.filter(({ id }) => seen.some(item => item.section === id && !item.pinned && !item.archived)) : sections, projects, sort: view.sort, arrivals: arrive(arrivals.current, items), say: own })
    // A list that is narrowed shows what fits, not every place something could stand.
    .filter(({ kind, items, id }, _, all) => kind !== "project" || items.length > 0 || !filtered(view) || all.some(room => room.within === id && room.items.length > 0)), [seen, items, view.groupBy, view.sort, view.show, view.projects, sections, projects, now, words, locale, asking, own]), picking = picked.size > 0;
  /** The rooms that stand inside a project, and everything under its line. */
  const roomsOf = ({ id }: ConversationGroup) => groups.filter(({ within }) => within === id), holdsOf = (one: ConversationGroup) => [one, ...roomsOf(one)].flatMap(({ items }) => items);
  /** What starts folded is open while the open conversation is in it, and where the list was narrowed to what it holds. */
  const isShut = (one: ConversationGroup) => shut[one.id] ?? (!!one.quiet && !(one.kind === "archived" ? view.show === "archived" : filtered(view)) && !holdsOf(one).some(item => item.id === current));
  const outOf = ({ within }: ConversationGroup) => within === undefined ? undefined : groups.find(({ id }) => id === within);
  const away = (one: ConversationGroup) => { const out = outOf(one); return isShut(one) || !!out && isShut(out); };

  const fold = ({ id }: ConversationGroup, closed: boolean) => setShut(shut => ({ ...shut, [id]: closed }));
  /** Whatever can be folded at once. The archive is put away already. */
  const foldable = groups.filter(({ kind }) => kind !== "archived"), allShut = foldable.length > 0 && foldable.every(isShut);

  // A conversation that is gone cannot stay chosen.
  const known = useMemo(() => new Set(items.map(({ id }) => id)), [items]);
  if (picking && [...picked].some(id => !known.has(id))) setPicked(new Set([...picked].filter(id => known.has(id))));
  if (!picking && sure) setSure(false);

  useEffect(() => {
    if (!undo || resting) return;
    const timer = setTimeout(() => setUndo(undefined), undoable);
    return () => clearTimeout(timer);
  }, [undo, resting]);

  const reach = (selector: string) => [...room.current?.querySelectorAll<HTMLButtonElement>(selector) ?? []].filter(node => !node.closest("[inert]"));
  const all = () => reach("[data-row]"), stops = () => reach("[data-heading], [data-row], [data-hit]"), keyOf = (node: HTMLElement) => node.dataset.row ?? node.dataset.hit ?? (node.dataset.heading === undefined ? undefined : `heading/${node.dataset.heading}`);
  const tabbed = () => {
    const nodes = stops(), stop = nodes.find(node => keyOf(node) === active.current) ?? nodes.find(node => node.dataset.row === current) ?? nodes.find(node => node.dataset.row) ?? nodes[0];
    for (const node of nodes) node.tabIndex = node === stop ? 0 : -1;
  };
  useLayoutEffect(() => {
    tabbed();
    if (!refocus.current) return;
    const node = all().find(row => row.dataset.row === refocus.current);
    refocus.current = undefined;
    node?.focus();
  });
  const finder = () => top.current?.querySelector<HTMLElement>("[data-tool=search]");
  const toField = () => { if (field.current) { field.current.focus(); field.current.select(); } else setSeeking(true); };
  const endSearch = () => { setQuery(""); setSeeking(false); };
  /** Put away from the keyboard, the field leaves the focus where it was opened, or on the list where there is no button for it. */
  useLayoutEffect(() => {
    if (fielded || !leaving.current) return;
    leaving.current = false;
    (finder() ?? stops().find(node => node.tabIndex === 0))?.focus();
  }, [fielded]);
  /** 这一行离开列表后，焦点落到哪一行。 */
  const beside = (id: string) => { const rows = all(), at = rows.findIndex(row => row.dataset.row === id); return (rows[at + 1] ?? rows[at - 1])?.dataset.row; };
  const nodeOf = (id: string) => room.current?.querySelector<HTMLElement>(`[data-row="${CSS.escape(id)}"]`) ?? undefined;

  // The open conversation: brought into view when it is changed from elsewhere, and a way back to it when the reader has gone on.
  const where = useWhereabouts(room, current, status === "ready" && !asking && !!current && known.has(current), groups);
  /** How far the list was scrolled when a search began, and what was open then; or the line a search leads to. */
  const left = useRef<{ top: number; current?: string; looking?: boolean }>({ top: 0, current }), heading = useRef<string>(undefined);
  /** Only the list itself moves. The page around it stays where it is. */
  const bring = (id: string, middle?: boolean) => bringNode(nodeOf(id), middle);
  const bringNode = (node: HTMLElement | null | undefined, middle?: boolean) => {
    const box = room.current;
    if (!box || !node || node.closest("[inert]")) return;
    const at = node.getBoundingClientRect(), view = box.getBoundingClientRect(), over = node.closest("section section") ? headed * 2 : headed, foot = 10;
    const by = middle ? at.top - view.top - (view.height - at.height) / 2 : at.top < view.top + over ? at.top - view.top - over : at.bottom > view.bottom - foot ? at.bottom - view.bottom + foot : 0;
    if (by) box.scrollBy({ top: by, behavior: middle && !prefersStill() ? "smooth" : "auto" });
  };
  useLayoutEffect(() => { if (current && !asking) bring(current); }, [current]);
  /** Brings the heading of a group to the top. One inside another stops under it. */
  const lift = (group: string, smooth?: boolean) => {
    const box = room.current, line = box?.querySelector<HTMLElement>(`[data-group="${CSS.escape(group)}"]`);
    if (!box || !line) return;
    box.scrollBy({ top: line.getBoundingClientRect().top - box.getBoundingClientRect().top - (line.parentElement?.closest("section")?.querySelector("h3")?.offsetHeight ?? 0), behavior: smooth && !prefersStill() ? "smooth" : "auto" });
    return line.querySelector<HTMLElement>("[data-heading]") ?? undefined;
  };
  // What is found is read from the top. When the search ends the list is where it was left, unless another conversation was opened from it or it led to a line.
  useLayoutEffect(() => {
    const box = room.current, to = heading.current;
    if (!box) return;
    if (asking) { left.current.looking = true; box.scrollTop = 0; return; }
    if (!left.current.looking) return;
    left.current.looking = false;
    heading.current = undefined;
    if (to !== undefined) {
      lift(to)?.focus({ preventScroll: true });
      // A group that opens takes a moment to have its height.
      const timer = setTimeout(() => lift(to), 260);
      return () => clearTimeout(timer);
    }
    if (sought.current !== undefined) return;
    box.scrollTop = left.current.top;
    if (current && current !== left.current.current) bring(current);
  }, [wanted]);
  useLayoutEffect(() => { if (rooming !== undefined) bringNode(room.current?.querySelector<HTMLElement>("[data-rooming]")); }, [rooming]);
  const change = (next: ConversationListView) => { setStays(undefined); setView(next); };
  const reveal = (id: string) => {
    const item = items.find(item => item.id === id);
    if (!item) return;
    endSearch();
    if (!seen.includes(item)) change({ ...view, show: "all", projects: [] });
    sought.current = id;
    const holds = groups.find(({ items }) => items.includes(item)) ?? group([item], view.groupBy, now, words, locale, { sections, projects, say: own }).find(({ items }) => items.length);
    if (holds) setShut(shut => ({ ...shut, [holds.id]: false, ...holds.within !== undefined && { [holds.within]: false } }));
    // A group that opens takes a moment to have its height.
    requestAnimationFrame(() => bring(id, true));
    setTimeout(() => { if (sought.current === id) { sought.current = undefined; bring(id, true); } }, 260);
  };

  /** Leads to the line of a project or a room. Where the list is not told by project it shows that one alone. */
  const goTo = (project: string) => {
    const out = above(project), line = (id: string) => `project/${id}`;
    endSearch();
    if (view.groupBy !== "project") return change({ ...view, show: "all", projects: [project] });
    if (filtered(view)) change({ ...view, show: "all", projects: [] });
    setShut(shut => ({ ...shut, [line(project)]: false, ...out !== undefined && { [line(out)]: false } }));
    heading.current = line(project);
  };

  const waiting = useMemo(() => {
    const plain = new Set(groups.filter(({ id }) => id === "needs").flatMap(({ items }) => items.map(({ id }) => id)));
    return items.filter(({ id, state, archived }) => state === "needs-you" && !archived && id !== current && !plain.has(id));
  }, [items, groups, current]);
  const nextWaiting = () => {
    const all = groups.flatMap(({ items }) => items).concat(items.filter(item => !seen.includes(item))).filter(({ state, archived }) => state === "needs-you" && !archived), at = all.findIndex(({ id }) => id === current), next = all.length > 1 || at < 0 ? all[(at + 1) % all.length] : undefined;
    if (next) open(next.id, { aside: false });
    return !!next;
  };
  useImperativeHandle(ref, () => ({
    focus: () => { (all().find(row => row.dataset.row === current) ?? all()[0])?.focus(); },
    search: () => { if (search) toField(); },
    reveal, nextWaiting,
    showProject: project => {
      const id = `project/${project}`;
      if (!tucked.has(id)) return void lift(id, true);
      setLonger({ ...longer, projects: 1 });
      requestAnimationFrame(() => lift(id, true));
    },
    step: by => {
      const order = asking ? found : groups.flatMap(one => away(one) ? [] : one.items), at = order.findIndex(({ id }) => id === current), next = order[at < 0 ? by > 0 ? 0 : order.length - 1 : at + by];
      if (next) open(next.id, { aside: false });
    },
  }));

  const putAway = async (ids: string[], archived: boolean) => {
    const next = ids.length === 1 ? beside(ids[0]!) : undefined, title = latest.current.items.find(({ id }) => id === ids[0])?.title || say.untitled;
    if (!await archive.run(ids, archived)) return;
    refocus.current = next;
    setPicked(new Set());
    setUndo(archived ? { ids, title: ids.length > 1 ? say.archivedMany(ids.length) : say.archivedOne(title) } : undefined);
  };
  const drop = async (ids: string[]) => {
    const next = ids.length === 1 ? beside(ids[0]!) : undefined;
    if (!onDelete) return;
    await onDelete(ids);
    setRemoving(undefined);
    refocus.current = next;
  };
  const unread = async (ids: string[], next: boolean) => { if (await read.run(ids, next)) setPicked(new Set()); };
  const titleOf = (id: string) => items.find(item => item.id === id)?.title || say.untitled;
  const arrange = async (change: ConversationArrangement, said?: string) => {
    if (!await place.run(change)) return;
    if (change.type === "place") { refocus.current = change.ids[0]; setPicked(new Set()); }
    if (said) announce(said);
  };
  /** Puts them somewhere, and says so for whoever does not see the row move. */
  const put = (ids: string[], to: Extract<ConversationArrangement, { type: "place" }>["to"]) => {
    const name = to.to === "pinned" ? say.pinned : to.to === "section" ? `「${sections.find(({ id }) => id === to.section)?.title ?? own.section}」` : own.back;
    return arrange({ type: "place", ids, to }, ids.length > 1 ? own.placedMany(ids.length, name) : own.placed(titleOf(ids[0]!), name));
  };
  const land = (ids: string[], landing: Landing) => {
    if (landing.on === "new") setTitling({ ids });
    else if (landing.on === "archive") void putAway(ids, true);
    else void put(ids, landing.to);
  };
  const { carrying, grab } = useCarry({ room, groups, loose: ids => items.some(item => ids.includes(item.id) && (item.pinned || item.section !== undefined || item.archived)), archive: !!onArchive, onRest: id => { if (groups.some(one => one.id === id && (one.kind === "pinned" || one.kind === "section"))) setShut(shut => ({ ...shut, [id]: false })); }, onLand: land });

  const toggle = (id: string) => { const next = new Set(picked); if (!next.delete(id)) next.add(id); setPicked(next); from.current = id; };
  const many = !!(onArchive || onDelete || onUnread || onArrange), fixed = new Set(items.flatMap(item => item.fixed ? item.id : []));
  const open = (id: string, opening: ConversationOpening) => { if (filtered(view)) setStays(id); onOpen(id, opening); };
  const press = (event: MouseEvent, id: string) => {
    if (many && event.shiftKey) {
      const rows = all().map(row => row.dataset.row!), a = rows.indexOf(from.current ?? current ?? id), b = rows.indexOf(id);
      event.preventDefault();
      document.getSelection()?.removeAllRanges();
      setPicked(new Set([...picked, ...rows.slice(Math.min(a < 0 ? b : a, b), Math.max(a, b) + 1).filter(id => !fixed.has(id))]));
    } else if ((picking || many && (event.ctrlKey || event.metaKey)) && !fixed.has(id)) toggle(id);
    else open(id, { aside: false });
  };

  const topOf = (id: string) => groups.find(({ of, kind }) => kind === "section" && of === id)?.items[0]?.id;
  /** Where these can be put, as the entries of a menu. */
  const places = (ids: string[], section?: string): Entry[] => !onArrange ? [] : [{ id: "place", label: own.moveTo, icon: "folder", entries: [
    ...sections.map(({ id, title }): Entry => ({ id: `section/${id}`, label: title, checked: section === id, onSelect: () => { if (section !== id) void put(ids, { to: "section", section: id, before: topOf(id) }); } })),
    ...sections.length ? [{ type: "separator" as const }] : [], { id: "new", label: own.newSection, icon: "plus", onSelect: () => setTitling({ ids }) },
    ...section !== undefined ? [{ id: "leave", label: own.leaveSection, icon: "undo" as const, onSelect: () => void put(ids, { to: "rest" }) }] : [],
  ] }];
  const entriesOf = (item: ConversationListItem): Entry[] => item.fixed ? [] : [
    ...shared([
      ...onPin && !item.archived ? [{ id: "pin", label: item.pinned ? say.unpin : say.pin, icon: "pin" as const, keys: "P", onSelect: () => void pin.run(item.id, !item.pinned) }] : [],
      ...onUnread ? [{ id: "unread", label: item.unread ? own.markRead : own.markUnread, icon: item.unread ? "check" as const : "circleDot" as const, keys: "U", onSelect: () => void unread([item.id], !item.unread) }] : [],
      ...onRename ? [{ id: "rename", label: say.rename, icon: "edit" as const, keys: "F2", onSelect: () => setNaming(item.id) }] : [],
    ]),
    ...item.archived ? [] : places([item.id], sections.some(({ id }) => id === item.section) ? item.section : undefined),
    ...shared([
      ...menu?.(item) ?? [],
      ...onArchive ? [{ id: "archive", label: item.archived ? say.unarchive : say.archive, icon: item.archived ? "unarchive" as const : "archive" as const, keys: "E", apart: true, onSelect: () => void putAway([item.id], !item.archived) }] : [],
      ...onDelete ? [{ id: "delete", label: say.remove, icon: "trash" as const, danger: true, keys: "Del", apart: !onArchive, onSelect: () => setRemoving(item.id) }] : [],
    ]),
  ];
  const headingOf = (one: ConversationGroup): Entry[] => {
    const { kind, of } = one, inside = holdsOf(one), project = kind === "project" ? projects.find(({ id }) => id === of) : undefined;
    const at = kind === "section" ? sections.findIndex(({ id }) => id === of) : -1, unseen = inside.filter(({ unread }) => unread).map(({ id }) => id), theirs = inside.filter(({ fixed }) => !fixed).map(({ id }) => id), mine = at >= 0 && !!onArrange;
    return [
      ...onCreateRoom && project?.rooms ? [{ id: "room", label: own.newRoom, icon: "hash" as const, onSelect: () => { setShut(shut => ({ ...shut, [one.id]: false })); setRooming(of); } }] : [],
      ...onRemoveRoom && project?.removable ? [{ id: "unroom", label: own.removeRoom, icon: "minus" as const, onSelect: () => void onRemoveRoom(of!) }] : [],
      ...mine ? [{ id: "rename", label: own.renameSection, icon: "edit" as const, onSelect: () => setTitling({ id: of, ids: [] }) },
        ...ordered && at > 0 ? [{ id: "raise", label: own.raise, icon: "arrowUp" as const, onSelect: () => void arrange({ type: "move", id: of!, at: at - 1 }) }] : [],
        ...ordered && at < sections.length - 1 ? [{ id: "lower", label: own.lower, icon: "arrowDown" as const, onSelect: () => void arrange({ type: "move", id: of!, at: at + 1 }) }] : [], { type: "separator" as const }] : [],
      ...onUnread && unseen.length ? [{ id: "read", label: own.readAll, icon: "checkAll" as const, onSelect: () => void unread(unseen, false) }] : [],
      ...onArchive && (kind === "time" || kind === "project" || kind === "role" || kind === "section") && theirs.length ? [{ id: "archive", label: own.archiveAll, icon: "archive" as const, onSelect: () => void putAway(theirs, true) }] : [],
      ...mine ? [{ type: "separator" as const }, { id: "dissolve", label: own.dissolve, icon: "minus" as const, description: own.dissolveDetail, onSelect: () => void arrange({ type: "remove", id: of! }) }] : [],
    ];
  };

  const keyed = (event: KeyboardEvent) => {
    const target = event.target as HTMLElement, id = target.dataset.row, heading = target.dataset.heading, item = items.find(item => item.id === id);
    // Choosing several goes from row to row; anything else stops at the headings too.
    const nodes = event.shiftKey && id ? all() : stops();
    if (event.key === "Escape" && picking) { event.preventDefault(); event.stopPropagation(); setPicked(new Set()); return; }
    if (!keyOf(target)) return;
    const act = (run?: () => void) => { if (run) { event.preventDefault(); event.stopPropagation(); run(); } };
    if (event.altKey && item && (event.key === "ArrowUp" || event.key === "ArrowDown")) {
      // With Alt the row itself goes up or down, where the order is the person's own.
      const home = groups.find(({ items, kind }) => (kind === "pinned" || kind === "section") && items.includes(item)), at = home?.items.indexOf(item) ?? -1, to = at + (event.key === "ArrowUp" ? -1 : 1);
      act(onArrange && ordered && home && to >= 0 && to < home.items.length ? () => void arrange({ type: "place", ids: [item.id], to: { to: home.kind === "pinned" ? "pinned" : "section", section: home.of, before: home.items[event.key === "ArrowUp" ? to : to + 1]?.id } }, own.reordered(titleOf(item.id), to + 1, home.items.length)) : undefined);
      return;
    }
    const to = stride(event.key, nodes.indexOf(target as HTMLButtonElement), nodes.length);
    if (to !== undefined) {
      event.preventDefault();
      if (event.key === "ArrowUp" && nodes[0] === target) { (field.current ?? finder())?.focus(); return; }
      if (event.shiftKey && many && id && nodes[to]?.dataset.row) setPicked(new Set([...picked, id, nodes[to].dataset.row].filter(id => !fixed.has(id))));
      nodes[to]?.focus();
      return;
    }
    if ((event.key === "ArrowLeft" || event.key === "ArrowRight") && !event.altKey && !event.ctrlKey && !event.metaKey) {
      // As in a tree: right goes further in, left goes back out to what holds it.
      const place = target.closest("section"), holds = place?.querySelector<HTMLElement>("[data-heading]"), outer = place?.parentElement?.closest("section")?.querySelector<HTMLElement>("[data-heading]"), under = groups.find(one => one.id === heading);
      if (event.key === "ArrowRight") act(under && isShut(under) ? () => fold(under, false) : id || heading !== undefined ? () => intoActs(target) : undefined);
      else act(under ? isShut(under) ? outer ? () => outer.focus() : undefined : () => fold(under, true) : id ? holds ? () => holds.focus() : undefined : () => target.closest("[data-id]")?.querySelector<HTMLElement>("[data-row]")?.focus());
      return;
    }
    if (event.key === "/") { act(search ? toField : undefined); return; }
    if (!id || !item) return;
    const key = event.key.toLowerCase();
    if ((event.ctrlKey || event.metaKey) && key === "a") act(many ? () => setPicked(new Set(all().map(row => row.dataset.row!).filter(id => !fixed.has(id)))) : undefined);
    else if (item.fixed) return;
    else if (event.key === " " && (event.ctrlKey || picking)) act(many ? () => toggle(id) : undefined);
    else if (event.ctrlKey || event.metaKey || event.altKey) return;
    else if (event.key === "F2") act(onRename && (() => setNaming(id)));
    else if (event.key === "Delete") act(onDelete && (() => picking ? setSure(true) : setRemoving(id)));
    else if (key === "e") act(onArchive && (() => void putAway(picking ? [...picked] : [id], !item.archived)));
    else if (key === "u") act(onUnread && (() => void unread(picking ? [...picked] : [id], !item.unread)));
    else if (key === "p") act(onPin && !picking && !item.archived ? () => { refocus.current = id; void pin.run(id, !item.pinned); } : undefined);
  };

  // The press that closes a menu is also a press on the button it came from, which must not open it again.
  const pressed = useRef<string>(undefined);
  const ask = (next: Asked & { id: string }) => { if (pressed.current !== next.id) setAsked(next); };
  const unask = (reason: string) => {
    setAsked(undefined);
    if (reason !== "outside" || !asked || !("id" in asked)) return;
    pressed.current = asked.id;
    window.addEventListener("pointerup", () => setTimeout(() => { pressed.current = undefined; }), { capture: true, once: true });
  };
  const acts = useStable<RowActs>({
    press, grab: onArrange ? (event, id) => { const item = items.find(item => item.id === id); if (item && !item.fixed) grab(event, picked.has(id) ? all().map(row => row.dataset.row!).filter(id => picked.has(id)) : [id], item.title || say.untitled); } : undefined,
    aside: (id, hit) => onOpen(id, { aside: true, entry: hit?.entry, hit }), hit: hit => open(hit.conversation, { aside: false, entry: hit.entry, hit }), hits: id => setSpread(spread => { const next = new Set(spread); if (!next.delete(id)) next.add(id); return next; }),
    menu: (event, id) => { const item = items.find(item => item.id === id); if (!item || !entriesOf(item).length) return; event.preventDefault(); setAsked({ of: picked.size > 1 && picked.has(id) ? "picked" : "row", id, ...menuPlace(event) }); },
    more: (button, id, keyed) => ask({ of: "row", id, at: button, keyed }), archive: onArchive && ((id, archived) => void putAway([id], archived)),
    name: setNaming, named: id => { refocus.current = id; setNaming(undefined); }, rename: onRename, remove: id => drop([id]), keep: id => { refocus.current = id; setRemoving(undefined); },
  });
  // The box says it finds projects where the list was told them.
  const finds = projects === unlisted ? say.search : own.search;
  // What can be done with the list stands over it once it holds something to do it with.
  const plenty = items.length + projects.filter(({ id, archived }) => id && !archived).length > handful, findable = search && plenty, arranging = looks && (items.length > 0 || sections.length > 0 || filtered(view)), creating = !!onCreate && showCreateButton;
  const glances = looks && plenty && status === "ready" && !asking ? glanced(items, view, current) : [];
  const landing = carrying?.landing, over = landing && "group" in landing ? landing.group : undefined;
  const row = (item: ConversationListItem, apart?: boolean, dated?: boolean) => <Row key={item.id} item={item} project={titles.get(item.project ?? "") ?? item.project} apart={apart} dated={dated} now={now} say={own} acts={acts} current={item.id === current} picking={picking} picked={picked.has(item.id)} naming={naming === item.id} removing={removing === item.id} carried={!!carrying?.ids.includes(item.id)}
    landing={ordered && landing?.on === "place" && landing.row === item.id ? landing.after ? "after" : "before" : undefined} menuOpen={asked?.of === "row" && asked.id === item.id} query={asking ? wanted : ""} preview={preview} extra={extra?.(item)} hits={byTalk.get(item.id)} hitsOpen={spread.has(item.id)} />;
  const failure = archive.problem ?? pin.problem ?? read.problem ?? place.problem ?? more.problem, picks = items.filter(({ id }) => picked.has(id)), back = picks.length > 0 && picks.every(({ archived }) => archived), unseen = picks.some(({ unread }) => unread);
  const wantedMenu = asked?.of === "row" ? items.find(({ id }) => id === asked.id) : undefined, wantedGroup = asked?.of === "group" ? groups.find(({ id }) => id === asked.id) : undefined, together: Entry[] = asked?.of !== "picked" ? [] : [
    ...onUnread ? [{ id: "unread", label: unseen ? own.markRead : own.markUnread, icon: unseen ? "check" as const : "circleDot" as const, onSelect: () => void unread([...picked], !unseen) }] : [], ...places([...picked]),
    ...onArchive ? [{ type: "separator" as const }, { id: "archive", label: back ? say.unarchive : say.archive, icon: back ? "unarchive" as const : "archive" as const, onSelect: () => void putAway([...picked], !back) }] : [],
    ...onDelete ? [{ id: "delete", label: say.remove, icon: "trash" as const, danger: true, onSelect: () => setSure(true) }] : [],
  ];
  const titled = (ids: string[], id?: string) => <NameField name={sections.find(one => one.id === id)?.title ?? ""} label={own.sectionName} onClose={() => { if (ids[0]) refocus.current = ids[0]; setTitling(undefined); }}
    onSave={async title => { if (!onArrange) return; const next: ConversationArrangement = id ? { type: "rename", id, title } : { type: "create", id: newId("section"), title, ids }; await onArrange(next); if (!id && ids.length) { setPicked(new Set()); announce(ids.length > 1 ? own.placedMany(ids.length, `「${title}」`) : own.placed(titleOf(ids[0]!), `「${title}」`)); } }} />;
  const tops = groups.filter(({ within }) => within === undefined), shelf = projects !== unlisted && view.groupBy === "project" && !filtered(view) ? tops.findIndex(({ kind }) => kind === "project" || kind === "archived") : undefined;
  const lines = tops.filter(({ kind, of }) => kind === "project" && of), keeps = new Set(projects.flatMap(({ id, kept }) => kept ? id : []));
  // The word over the projects is the one over the list where nothing stands before them. It stays when there is no project yet, and what makes the first one is
  // a line of its own then. Later it is a button beside the word.
  const leads = shelf !== undefined && (shelf === 0 || !tops.length), opener = onOpenProject && lines.length > 0 && <IconButton size="xs" icon="folderPlus" label={own.openProject} onClick={onOpenProject} />;
  const head = shelf !== undefined && [!leads && <h3 key="projects" className="du-conversation-list-label"><span>{own.projects}</span>{opener}</h3>,
    !lines.length && (onOpenProject ? <button key="none" type="button" className="du-conversation-list-open" onClick={onOpenProject}><span className="du-conversation-row-mark" aria-hidden="true"><Icon name="folderPlus" size="md" /></span><span>{own.openProject}</span></button>
      : <p key="none" className="du-conversation-list-hollow">{own.noProjects}</p>)];
  const blank = onCreate && showCreateButton ? <div className="du-conversation-list-none"><b>{say.empty}</b><Button size="sm" icon="plus" onClick={() => onCreate({})}>{say.create}</Button></div> : <p className="du-conversation-list-hollow">{say.empty}</p>;
  // Projects at rest have nothing to say, and there can be dozens. One alone would take the same room as the line for it.
  const asleep = lines.filter((one, n) => n >= handful && one.quiet && isShut(one) && ![one, ...roomsOf(one)].some(({ of }) => keeps.has(of!))), tucked = new Set(asleep.length > 1 && !longer.projects ? asleep.map(({ id }) => id) : []);
  /** With several projects under way the next heading matters more than the fourth old title. */
  const several = lines.filter(({ quiet }) => !quiet).length > 3 && view.sort === "recent";
  const lately = (items: ConversationListItem[]) => Math.min(6, Math.max(3, items.filter(item => daysBetween(moment(item.at) ?? 0, now) <= 1).length));
  const lastOwn = tops.findLastIndex(({ kind }) => kind === "pinned" || kind === "section"), making = titling && !titling.id && <section key="making" className="du-conversation-list-making">{titled(titling.ids)}</section>;

  const drawn = (one: ConversationGroup): ReactNode => {
    const { id, items, kind, of } = one, closed = isShut(one), entries = headingOf(one), rooms = roomsOf(one), onto = over === id || over === "rest" && kind !== "pinned" && kind !== "section" && kind !== "archived";
    // Under projects the next heading matters as much as the seventh row. Where there is no project no heading follows. One opened by hand is being looked at.
    // The line that shows one more would take the room of that one.
    const first = given ?? (kind === "role" || kind === "project" && lines.length ? kind === "project" && several && shut[id] !== false ? lately(items) : 6 : most), extra = longer[id] ?? 0, some = glance(items, first + extra, current), shown = items.length - some.length === 1 ? items : some, rest = items.length - shown.length, naming = kind === "project" && rooming === of;
    return <section key={id} data-group={id} data-kind={kind} data-over={onto || undefined}>
      {titling?.id && titling.id === of && kind === "section" ? <div className="du-conversation-list-making">{titled([], of)}</div>
        : <Heading group={one} holds={holdsOf(one)} name={kind === "project" ? called(of ?? "") : one.title} closed={closed} say={own} menuOpen={asked?.of === "group" && asked.id === id} onFold={() => fold(one, !closed)}
          onMenu={entries.length ? event => { event.preventDefault(); setAsked({ of: "group", id, ...menuPlace(event) }); } : undefined} onMore={entries.length ? (at, keyed) => ask({ of: "group", id, at, keyed }) : undefined}
          onCreate={onCreate && (kind === "section" || kind === "project" && (of || titles.has(""))) ? () => onCreate(kind === "section" ? { section: of } : { project: of }) : undefined} />}
      <Fold open={!closed}>
        {naming && <div className="du-conversation-list-making" data-rooming><NameField name="" label={own.roomName} onClose={() => setRooming(undefined)} onSave={name => onCreateRoom?.(of!, name)} /></div>}
        {items.length ? <ul>{shown.map(item => row(item, kind !== "project", id === "yesterday"))}</ul>
          : kind === "project" ? !rooms.length && !naming && <p className="du-conversation-list-hollow">{own.hollow}{onCreate && <button type="button" className="du-conversation-list-more" onClick={() => onCreate({ project: of })}>{own.begin}</button>}</p>
          : <p className="du-conversation-list-hollow">{own.dropHere}</p>}
        {(rest > 0 || extra > 0) && <div className="du-conversation-list-rest">
          {rest > 0 && <button type="button" className="du-conversation-list-more" onClick={() => setLonger({ ...longer, [id]: extra + most })}>{words.showMore(Math.min(most, rest))}</button>}
          {extra > 0 && <button type="button" className="du-conversation-list-more" onClick={() => setLonger({ ...longer, [id]: 0 })}>{own.showLess}</button>}
        </div>}
        {rooms.map(drawn)}</Fold></section>;
  };

  return <nav className="du-conversation du-conversation-list" data-size={scale} data-picking={picking || undefined} data-carrying={carrying ? true : undefined} aria-label={label ?? say.label}>
    {(fielded || leads || findable || arranging || creating) && <div ref={top} className="du-conversation-list-top">
      {!fielded && <><h3>{leads ? own.projects : say.label}</h3>{leads && opener}{findable && <IconButton size="xs" icon="search" label={finds} data-tool="search" onClick={toField} onKeyDown={event => { if (event.key === "ArrowDown") { event.preventDefault(); (all()[0] ?? stops()[0])?.focus(); } }} />}</>}
      {fielded && <div className="du-conversation-list-search" onBlur={event => { if (!query && document.activeElement !== field.current && !event.currentTarget.contains(event.relatedTarget)) setSeeking(false); }}><Icon name="search" size="md" /><input ref={field} autoFocus={seeking} onFocus={() => setSeeking(true)} type="text" role="searchbox" value={query} placeholder={finds} aria-label={finds} onChange={event => setQuery(event.target.value)} onKeyDown={event => {
        if (composing(event)) return;
        if (event.key === "Escape") { event.preventDefault(); event.stopPropagation(); if (query) setQuery(""); else { leaving.current = true; setSeeking(false); } }
        if (event.key === "ArrowDown") { event.preventDefault(); ((asking ? undefined : all()[0]) ?? stops()[0])?.focus(); }
        if (event.key === "Enter" && toSpot) { event.preventDefault(); goTo(spots[0]!.place.id); }
        else if (event.key === "Enter" && asking && found[0]) {
          // Where only what was said fits, Enter goes to the words themselves.
          const first = found[0], hit = sift([first]).length || searched ? undefined : byTalk.get(first.id)?.[0];
          event.preventDefault();
          open(first.id, { aside: false, entry: hit?.entry, hit });
        }
      }} /><IconButton size="xs" icon="close" label={query ? say.clear : words.close} onClick={() => { if (query) { setQuery(""); field.current?.focus(); } else { leaving.current = true; setSeeking(false); } }} /></div>}
      {arranging && <ViewMenu items={items} view={view} groupings={groupings} say={own} called={called} above={above} onChange={change} onSection={onArrange ? () => { endSearch(); setTitling({ ids: [] }); } : undefined}
        folded={allShut} onFold={!asking && foldable.length > 1 ? () => setShut(shut => ({ ...shut, ...Object.fromEntries(foldable.map(({ id }) => [id, !allShut])) })) : undefined} />}
      {creating && <IconButton size="xs" icon="plus" label={say.create} onClick={() => onCreate?.({})} />}
    </div>}
    {status === "ready" && !asking && <GlanceBar items={items} view={view} shown={glances} waiting={plenty ? waiting.length : 0} say={own} onWaiting={nextWaiting} onChange={change} />}
    {looks && <ViewStrip view={view} say={own} called={called} counted={glances.some(one => one === view.show)} onChange={change} />}
    <div className="du-conversation-list-body">
      <div ref={room} className="du-conversation-list-room" onKeyDown={keyed} onScroll={event => { if (!asking) left.current = { top: event.currentTarget.scrollTop, current }; }} onFocus={event => { const id = keyOf(event.target as HTMLElement); if (id) { active.current = id; tabbed(); } }}>
        {status === "loading" ? <div className="du-conversation-list-wait" role="status" aria-label={say.loading}>{Array.from({ length: 8 }, (_, n) => <i key={n} style={{ width: `${[78, 54, 88, 66, 72, 47, 83, 60][n]}%` }} />)}</div>
          : status === "failed" ? <div className="du-conversation-list-none" role="alert"><b>{say.failed}</b>{problem && <p>{problem}</p>}{onReload && <Button size="sm" onClick={() => void onReload()}>{words.retry}</Button>}</div>
          : asking ? <>
            {spots.length > 0 && <section data-places data-enter={toSpot || undefined}><h3><span>{own.projects}</span></h3><ul>{spots.slice(0, placesFirst + (longer.places ?? 0)).map(({ place, holds }) =>
              <PlaceLine key={place.id} place={place} name={called(place.id)} holds={holds} query={wanted} say={own} onGo={() => goTo(place.id)} onCreate={onCreate && (() => onCreate({ project: place.id }))} />)}</ul>
              {spots.length > placesFirst + (longer.places ?? 0) && <div className="du-conversation-list-rest"><button type="button" className="du-conversation-list-more" onClick={() => setLonger({ ...longer, places: most })}>{words.showMore(Math.min(most, spots.length - placesFirst))}</button></div>}</section>}
            {found.length > 0 && <section data-found data-enter={!toSpot || undefined}><h3><span>{say.results(found.length)}</span></h3><ul>{found.slice(0, (longer.found ?? 0) + most * 2).map(item => row(item))}</ul>{found.length > (longer.found ?? 0) + most * 2 && <div className="du-conversation-list-rest"><button type="button" className="du-conversation-list-more" onClick={() => setLonger({ ...longer, found: (longer.found ?? 0) + most * 2 })}>{words.showMore(Math.min(most * 2, found.length - (longer.found ?? 0) - most * 2))}</button></div>}</section>}
            {searching ? <p className="du-conversation-list-searching" role="status"><Spinner size="sm" />{own.searching}</p>
              : !found.length && !spots.length && !(hits && hasMore) && <div className="du-conversation-list-none" role="status"><b>{say.noResults(wanted.trim())}</b><p>{say.noResultsDetail}</p>{filtered(view) && <Button size="sm" onClick={() => change({ ...view, show: "all", projects: [] })}>{own.reset}</Button>}</div>}</>
          : !items.length && !sections.length && !head ? <>{making}{blank}</>
          : <>
            {filtered(view) && !seen.length && <div className="du-conversation-list-none" role="status"><b>{own.nothing}</b><p>{own.nothingDetail}</p><Button size="sm" onClick={() => change({ ...view, show: "all", projects: [] })}>{own.reset}</Button></div>}
            {lastOwn < 0 && making}
            {tops.flatMap((one, n) => [n === shelf && head, !tucked.has(one.id) && drawn(one), making && n === lastOwn && making,
              one === lines.at(-1) && asleep.length > 1 && <button key="asleep" type="button" className="du-conversation-list-open" onClick={() => setLonger({ ...longer, projects: tucked.size && 1 })}><span className="du-conversation-row-mark" aria-hidden="true"><Icon name={tucked.size ? "chevronDown" : "chevronUp"} size="sm" /></span><span>{tucked.size ? own.moreProjects(tucked.size) : own.fewerProjects}</span></button>])}
            {shelf === -1 && head}
          </>}
        {status === "ready" && (asking ? !!hits && !searching : true) && hasMore && onLoadMore && <Button size="sm" variant="ghost" className="du-conversation-list-load" busy={more.busy} onClick={() => void more.run()}>{say.loadMore}</Button>}
      </div>
      {where && !carrying && <button type="button" className="du-conversation-list-locate" data-side={where} onClick={() => { if (current) { refocus.current = current; reveal(current); } }}><Icon name={where === "above" ? "arrowUp" : where === "below" ? "arrowDown" : "target"} size="sm" />{own.locate}</button>}
      {/* Laid over the list, so that nothing moves under the pointer as a drag begins. */}
      {carrying && !groups.some(({ kind }) => kind === "pinned") && <div className="du-conversation-list-zone" data-drop="pinned" data-over={over === "pinned" || undefined}><Icon name="pin" size="sm" />{own.dropPin}</div>}
      {carrying && <div className="du-conversation-list-zone" data-drop="new" data-over={landing?.on === "new" || undefined}><Icon name="folderPlus" size="sm" />{own.dropNew}</div>}
    </div>
    {failure && <div className="du-conversation-list-note"><Problem>{failure}</Problem></div>}
    {picking ? <div className="du-conversation-list-note" role="group" aria-label={say.selected(picked.size)}>{sure ? <><span>{say.confirmRemove(picked.size)}</span><Problem>{remove.problem}</Problem><div className="du-conversation-acts"><Button size="xs" tone="danger" busy={remove.busy} onClick={() => void remove.run([...picked]).then(done => { if (done) setPicked(new Set()); })}>{say.remove}</Button><Button size="xs" variant="ghost" autoFocus onClick={() => setSure(false)}>{words.cancel}</Button></div></>
      : <><span>{say.selected(picked.size)}</span><div className="du-conversation-acts">{onUnread && <IconButton size="xs" icon={unseen ? "check" : "circleDot"} label={unseen ? own.markRead : own.markUnread} busy={read.busy} onClick={() => void unread([...picked], !unseen)} />}{onArrange && <IconButton size="xs" icon="folder" label={own.moveTo} aria-haspopup="menu" onClick={event => { const at = event.currentTarget, keyed = event.detail === 0; setAsked({ of: "picked", at, keyed }); }} />}{onArchive && <IconButton size="xs" icon={back ? "unarchive" : "archive"} label={back ? say.unarchive : say.archive} busy={archive.busy} onClick={() => void putAway([...picked], !back)} />}{onDelete && <IconButton size="xs" tone="danger" icon="trash" label={say.remove} onClick={() => setSure(true)} />}<IconButton size="xs" icon="close" label={words.cancel} shortcut="Esc" onClick={() => setPicked(new Set())} /></div></>}</div>
      : undo && <div className="du-conversation-list-note" role="status" onPointerEnter={() => setResting(true)} onPointerLeave={() => setResting(false)} onFocus={() => setResting(true)} onBlur={() => setResting(false)}><span title={undo.title}>{undo.title}</span><Button size="xs" variant="ghost" busy={archive.busy} onClick={() => { const { ids } = undo; refocus.current = ids[0]; void archive.run(ids, false).then(done => { if (done) setUndo(undefined); }); }}>{words.undo}</Button></div>}
    {footer && <div className="du-conversation-list-foot">{footer}</div>}
    <MenuAt at={asked?.at ?? null} keyed={asked?.keyed} label={wantedMenu ? say.actions(wantedMenu.title || say.untitled) : wantedGroup ? own.groupActions(wantedGroup.kind === "project" ? called(wantedGroup.of ?? "") : wantedGroup.title) : say.selected(picked.size)} from={() => room.current} onClose={unask} entries={wantedMenu ? entriesOf(wantedMenu) : wantedGroup ? headingOf(wantedGroup) : together} />
    {carrying && <Ghost at={carrying} from={() => room.current} count={carrying.ids.length}><Icon name="chat" /><span>{carrying.title}</span></Ghost>}
  </nav>;
}

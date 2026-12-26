// How a list of conversations is put in order: what is pinned, the person's own sections, what waits for them, what is under way, then the rest by the days it last moved in.
import type { IconName } from "../../foundation/Icon.tsx";
import type { ConversationSummary, RunState } from "../types";
import type { ConversationWords } from "../words";
import { daysBetween, moment } from "./clock";
import { listZh, type ConversationListWords } from "./list-words";

/** 列表里的一个对话。在 `ConversationSummary` 之外，还能说清它此刻在做什么、归在哪一区。都可以不写。 */
export interface ConversationListItem extends ConversationSummary {
  /** 放在哪个自建分区里。置顶的先显示在置顶里，取消置顶后回到这个分区。 */
  section?: string;
  /** 由哪个角色来做。按角色分组时用。 */
  role?: string;
  /** 在置顶或分区里排第几。由 `arrangeConversations` 写，没有的排在最前。 */
  rank?: number;
  /** 此刻在做什么，或者在等什么，一行说清。 */
  now?: string;
  /** 草稿里写了什么。给了就代替最近说的话。 */
  draftText?: string;
  /** 这一轮已经结束，后台还有几件事在跑。 */
  background?: number;
  /** 从别处交到这里来的，写一句它的来处。还在做时跟在状态后面，做完以后是标题前的一个记号，停在上面能读到。 */
  origin?: string;
  /** 归别处管的一条，例如别的项目托来的事：只能打开，不能改名、置顶、归档或挪动。 */
  fixed?: boolean;
}

/** 对话可以归进去的项目。`ConversationListItem.project` 写的是它的 `id`，所以两个同名的项目不会合到一起。`id` 为空的一项，说的是不归项目的那些叫什么。 */
export interface ConversationProject {
  id: string;
  title: string;
  /** 停在名字上时补一句，例如完整路径。 */
  description?: string;
  /** 不写就是文件夹。 */
  icon?: IconName;
  /** 这是某个项目里的房间，写那个项目的 `id`，`title` 只写房间自己的名字。它缩进一层，排在那个项目自己的对话后面。只有这一层。 */
  within?: string;
  /** 可以在里面开房间。 */
  rooms?: boolean;
  /** 刚开、还没有对话的房间，可以从列表拿掉。 */
  removable?: boolean;
  /** 里面的都归档了：名字还认得，自己的一行不再出现。 */
  archived?: boolean;
  /** 总是看得见，例如正要在这里开始新的对话。不写时，项目多了，久未动静的会收在一行后面。 */
  kept?: boolean;
}

/** 每个项目离开自己那一行时叫什么。房间前面写上所在的项目，两个项目里的同名房间因此分得清。 */
export function conversationProjectNames(projects: readonly ConversationProject[]): Map<string, string> {
  const titles = new Map(projects.map(({ id, title }) => [id, title]));
  return new Map(projects.map(({ id, title, within }) => [id, within === undefined ? title : [titles.get(within) ?? within, title].filter(Boolean).join(" / ")]));
}

/** 人自己建的分区。显示的先后就是数组的先后。 */
export interface ConversationSection { id: string; title: string }

export type ConversationGrouping = "time" | "project" | "role" | "state" | "none";
export type ConversationShow = "all" | "needs-you" | "active" | "unread" | "draft" | "failed" | "finished" | "archived";

/** 列表现在怎么看：怎么分组、怎么排、只看哪些。能直接存成 JSON。 */
export interface ConversationListView {
  groupBy: ConversationGrouping;
  sort: "recent" | "title";
  show: ConversationShow;
  /** 只看这几个项目，空的就是全部。空字符串代表没有归到项目的。 */
  projects: string[];
}

export const plainListView: ConversationListView = { groupBy: "time", sort: "recent", show: "all", projects: [] };

export interface ConversationGroup {
  id: string;
  title: string;
  kind: "pinned" | "section" | "state" | "time" | "project" | "role" | "all" | "archived";
  items: ConversationListItem[];
  /** Starts folded. */
  quiet?: boolean;
  /** The section or the project it stands for. */
  of?: string;
  description?: string;
  icon?: IconName;
  /** The group this one stands inside, as a room does in its project. */
  within?: string;
}

/** What a folded group still has to say: the strongest thing in it. */
export type GroupSignal = "needs-you" | "failed" | "running" | "unread";

const newest = (a: ConversationSummary, b: ConversationSummary) => (moment(b.at) ?? 0) - (moment(a.at) ?? 0);
/** What has just been put in place without a rank stands first; the rest keep the order the person gave them. */
const ranked = (a: ConversationListItem, b: ConversationListItem) => (a.rank ?? -1) - (b.rank ?? -1) || newest(a, b);
const live = (state: RunState | undefined) => state === "running" || state === "queued";

/** Every word must stand somewhere in it. A title that holds them comes before words that only the preview holds. A project is known by the name on screen. */
export function seek<T extends ConversationSummary>(items: T[], query: string, called = (project: string) => project): T[] {
  const words = query.trim().toLowerCase().split(/\s+/).filter(Boolean);
  if (!words.length) return items;
  const holds = (text: string | undefined) => { const low = text?.toLowerCase() ?? ""; return words.every(word => low.includes(word)); };
  return items.filter(item => holds([item.title, item.preview, item.project && called(item.project)].join("\n"))).sort((a, b) => Number(holds(b.title)) - Number(holds(a.title)) || newest(a, b));
}

/** The projects and rooms whose own name holds what is typed, each with everything under it. The other words may be in the name of the project a room is in. One
 *  called just that comes first, then one that begins so, then whichever moved last. What is all put away has no line to lead to. */
export function seekPlaces(projects: readonly ConversationProject[], items: readonly ConversationListItem[], query: string): { place: ConversationProject; exact: boolean; holds: ConversationListItem[] }[] {
  // A room is called by both names, with the slash between them or without.
  const plain = (name: string) => name.toLowerCase().split(/[\s/]+/).filter(Boolean).join(" "), typed = plain(query), words = query.trim().toLowerCase().split(/\s+/).filter(Boolean), names = conversationProjectNames(projects);
  if (!words.length) return [];
  return projects.flatMap(place => {
    const own = place.title.toLowerCase(), whole = names.get(place.id)!.toLowerCase();
    if (place.archived || !words.some(word => own.includes(word)) || !words.every(word => whole.includes(word))) return [];
    const inside = new Set([place.id, ...projects.filter(({ within }) => within === place.id).map(({ id }) => id)]), holds = items.filter(({ project = "", archived }) => !archived && inside.has(project));
    return [{ found: { place, exact: [own, whole].some(name => plain(name) === typed), holds }, near: Number(plain(own).startsWith(typed)), moved: Math.max(0, ...holds.map(({ at }) => moment(at) ?? 0)) }];
  }).sort((a, b) => Number(b.found.exact) - Number(a.found.exact) || b.near - a.near || b.moved - a.moved).map(({ found }) => found);
}

/** 一个对话属不属于「只看」的这一类。归档的只在看归档和看全部时出现。 */
export function showsConversation(item: ConversationListItem, show: ConversationShow): boolean {
  if (show === "all") return true;
  if (show === "archived" || item.archived) return show === "archived" && !!item.archived;
  switch (show) {
    case "needs-you": return item.state === "needs-you";
    case "active": return live(item.state) || item.state === "waiting" || !!item.background;
    case "unread": return !!item.unread;
    case "draft": return !!item.draft;
    case "failed": return item.state === "failed";
    default: return item.state === "done" || item.state === "stopped";
  }
}

/** `held` stays although it no longer fits: opening an unread conversation must not take it from under the pointer. A project brings its rooms along. */
export function narrow<T extends ConversationListItem>(items: T[], { show, projects }: ConversationListView, held?: string, all: readonly ConversationProject[] = []): T[] {
  if (show === "all" && !projects.length) return items;
  const above = new Map(all.map(({ id, within }) => [id, within]));
  return items.filter(({ id, project = "" }, n) => id === held || showsConversation(items[n]!, show) && (!projects.length || projects.includes(project) || projects.includes(above.get(project) ?? project)));
}

/** What is under way keeps the place it came in at. Sorted by its last word, two that both write would change places all the time. */
export function arrive(arrivals: Map<string, number>, items: ConversationListItem[]): Map<string, number> {
  let next = Math.max(0, ...arrivals.values());
  const now = new Map(items.map(item => [item.id, item]));
  for (const id of arrivals.keys()) if (!live(now.get(id)?.state) && now.get(id)?.state !== "needs-you") arrivals.delete(id);
  for (const item of [...items].sort((a, b) => newest(b, a))) if ((live(item.state) || item.state === "needs-you") && !arrivals.has(item.id)) arrivals.set(item.id, ++next);
  return arrivals;
}

/** After this many days without a move a project starts folded. */
const resting = 14;

export interface GroupOptions { sections?: ConversationSection[]; projects?: ConversationProject[]; sort?: ConversationListView["sort"]; arrivals?: Map<string, number>; say?: ConversationListWords }

export function group(items: ConversationListItem[], by: ConversationGrouping, now: number, words: ConversationWords, locale: string, { sections = [], projects = [], sort = "recent", arrivals, say: own = listZh }: GroupOptions = {}): ConversationGroup[] {
  const say = words.conversations, places = new Map(projects.map(project => [project.id, project])), groups = new Map<string, ConversationGroup>(), known = new Set(sections.map(({ id }) => id));
  const put = (kind: ConversationGroup["kind"], id: string, title: string, item: ConversationListItem, more?: Partial<ConversationGroup>) => {
    let found = groups.get(id);
    if (!found) groups.set(id, found = { id, title, kind, items: [], ...more });
    found.items.push(item);
  };
  // A room is made with its project before it, so the two stand where the latest work in either puts them.
  const lineOf = (of: string): ConversationGroup => {
    const { title = of || say.noProject, description, icon, within } = places.get(of) ?? {}, id = `project/${of}`;
    if (within !== undefined) lineOf(within);
    let found = groups.get(id);
    if (!found) groups.set(id, found = { id, title, kind: "project", items: [], of, description, icon, within: within === undefined ? undefined : `project/${within}` });
    return found;
  };
  // A section stands there while it is empty too: it is a place to put things.
  for (const { id, title } of sections) groups.set(`section/${id}`, { id: `section/${id}`, title, kind: "section", items: [], of: id });
  const month = new Intl.DateTimeFormat(locale, { year: "numeric", month: "long" }), named = new Intl.Collator(locale, { numeric: true });
  const titled = (a: ConversationListItem, b: ConversationListItem) => named.compare(a.title || say.untitled, b.title || say.untitled);
  for (const item of [...items].sort(sort === "title" ? titled : newest)) {
    const at = moment(item.at) ?? 0, days = daysBetween(at, now), { state } = item;
    if (item.archived) put("archived", "archived", say.archived, item, { quiet: true });
    else if (item.pinned) put("pinned", "pinned", say.pinned, item);
    else if (item.section !== undefined && known.has(item.section)) put("section", `section/${item.section}`, "", item);
    else if (by === "project") lineOf(item.project ?? "").items.push(item);
    else if (by === "role") put("role", `role/${item.role ?? ""}`, item.role ?? own.noRole, item);
    else if (by === "none") put("all", "all", own.everything, item);
    else if (state === "needs-you") put("state", "needs", say.needs, item);
    else if (live(state)) put("state", "running", say.running, item);
    else if (by === "state") {
      if (state === "waiting") put("state", "waiting", own.waitingGroup, item);
      else if (state === "failed") put("state", "failed", own.shows.failed, item);
      else if (state === "done" || state === "stopped") put("state", "finished", own.shows.finished, item);
      else put("state", "idle", own.idleGroup, item);
    }
    else if (days <= 0) put("time", "today", say.today, item);
    else if (days === 1) put("time", "yesterday", say.yesterday, item);
    else if (days < 7) put("time", "week", say.week, item);
    else if (days < 30) put("time", "month", say.month, item);
    else put("time", `month/${month.format(at)}`, month.format(at), item);
  }
  // So does a project. Those with something in them come first, in the order it moved.
  if (by === "project") {
    for (const { id: of, archived } of projects) if (of && !archived) lineOf(of);
    const holding = new Set([...groups.values()].map(({ within }) => within));
    for (const found of groups.values()) if (found.kind === "project" && !found.items.length && !holding.has(found.id)) found.quiet = true;
    // One nobody has touched for a while is a line with a number. A project goes by everything in it, its rooms included.
    const still = (item: ConversationListItem) => { const at = moment(item.at); return at !== undefined && daysBetween(at, now) >= resting && !busy(item) && !item.unread && !item.draft; };
    for (const found of groups.values()) if (found.kind === "project") {
      const inside = [found, ...[...groups.values()].filter(({ within }) => within === found.id)].flatMap(({ items }) => items);
      if (inside.length && inside.every(still)) found.quiet = true;
    }
  }
  for (const found of groups.values()) {
    if (found.kind === "pinned" || found.kind === "section") found.items.sort(ranked);
    else if (arrivals && sort === "recent" && (found.id === "needs" || found.id === "running")) found.items.sort((a, b) => (arrivals.get(b.id) ?? 0) - (arrivals.get(a.id) ?? 0));
  }
  const first = ["pinned", "needs", "running", "waiting", "failed", "today", "yesterday", "week", "month"];
  const place = ({ id, kind }: ConversationGroup) => id === "archived" ? 1000 : id === "project/" || id === "role/" ? 900 : id === "pinned" ? 0 : kind === "section" ? 1 : first.includes(id) ? first.indexOf(id) + 1 : id === "idle" ? 101 : 100;
  const all = [...groups.values()].sort((a, b) => place(a) - place(b));
  return all.filter(({ within }) => within === undefined).flatMap(top => [top, ...all.filter(({ within }) => within === top.id)]);
}

/** Whether something goes on in it that putting it away would hide. */
export const busy = ({ state }: ConversationListItem) => state === "needs-you" || live(state);

/** The first few of a long group, and further down whatever still has something to say: what waits, what runs, what was not read or not sent, and the one that is open. */
export const glance = (items: ConversationListItem[], room: number, current?: string) => items.filter((item, n) => n < room || item.id === current || busy(item) || !!item.unread || !!item.draft);

export function signalOf(items: ConversationListItem[]): GroupSignal | undefined {
  if (items.some(({ state }) => state === "needs-you")) return "needs-you";
  if (items.some(({ state, unread }) => state === "failed" && unread)) return "failed";
  if (items.some(({ state }) => live(state))) return "running";
  return items.some(({ unread }) => unread) ? "unread" : undefined;
}

/** 放到哪里：置顶、某个分区，或者放回去由时间和项目来排。 */
export interface ConversationPlacement {
  to: "pinned" | "section" | "rest";
  section?: string;
  /** 放在哪个对话前面。不写就放在最后。 */
  before?: string;
}

/** 人整理列表时做的一件事。新分区的编号已经起好，宿主可以直接用。 */
export type ConversationArrangement =
  | { type: "place"; ids: string[]; to: ConversationPlacement }
  | { type: "create"; id: string; title: string; ids: string[] }
  | { type: "rename"; id: string; title: string }
  | { type: "remove"; id: string }
  /** `at` 是移动以后在分区里排第几，从 0 数起。 */
  | { type: "move"; id: string; at: number };

function placed<T extends ConversationListItem>(items: T[], ids: string[], { to, section, before }: ConversationPlacement): T[] {
  const moved = new Set(ids), change = new Map<string, Partial<ConversationListItem>>();
  if (to === "rest") for (const id of ids) change.set(id, { pinned: false, archived: false, section: undefined, rank: undefined });
  else {
    const here = (item: T) => !item.archived && (to === "pinned" ? !!item.pinned : !item.pinned && item.section === section);
    const order = items.filter(item => !moved.has(item.id) && here(item)).sort(ranked).map(({ id }) => id), at = before === undefined ? -1 : order.indexOf(before);
    order.splice(at < 0 ? order.length : at, 0, ...ids.filter(id => items.some(item => item.id === id)));
    order.forEach((id, rank) => change.set(id, moved.has(id) ? { rank, archived: false, ...to === "pinned" ? { pinned: true } : { pinned: false, section } } : { rank }));
  }
  return items.map(item => { const next = change.get(item.id); return next ? { ...item, ...next } : item; });
}

/** 把整理的结果算出来。宿主可以直接用它更新自己的数据，也可以只看 `change` 自己存。 */
export function arrangeConversations<T extends ConversationListItem>(items: T[], sections: ConversationSection[], change: ConversationArrangement): { items: T[]; sections: ConversationSection[] } {
  switch (change.type) {
    case "place": return { items: placed(items, change.ids, change.to), sections };
    case "create": return { items: change.ids.length ? placed(items, change.ids, { to: "section", section: change.id }) : items, sections: [...sections, { id: change.id, title: change.title }] };
    case "rename": return { items, sections: sections.map(one => one.id === change.id ? { ...one, title: change.title } : one) };
    case "remove": return { items: items.map(item => item.section === change.id ? { ...item, section: undefined, rank: item.pinned ? item.rank : undefined } : item), sections: sections.filter(({ id }) => id !== change.id) };
    case "move": {
      const own = sections.find(({ id }) => id === change.id), rest = sections.filter(({ id }) => id !== change.id);
      return { items, sections: own ? rest.toSpliced(Math.max(0, change.at), 0, own) : sections };
    }
  }
}

import type { BoardLesson, Brought, Cast, CompactionView, ContextCategory, ContextEntry, ContextPart, ContextReply, ContextRun, Lesson, Permission, PressReply, Quote, Row, SettingsView } from "../gen/views.ts";
import { calledIn, present } from "./circle.ts";
import type { Visit } from "./navigation.ts";
import { handed } from "./materials.ts";
import { controls, unavailable, unworded, worded, type Cite, type Draft, type Material, type Operation } from "./press.ts";
import { companionName, settingsRows, setupParts } from "./settings.ts";
import type { Rows, Store } from "./store.ts";
import { steering } from "./tasks.ts";
import { dutyOf } from "./team.ts";
import { amount, lang, ui } from "./translate.ts";
import { countOf, type RunReading } from "./usage.ts";

/// The lessons a conversation goes by, each as it stands now, and those in force since that only the next one will get. It goes by what it was
/// opened with, unless its window has been read and tells what came later.
/// Work gives a role's own practice to its writers alone, so a reader is never told that one is on its way. A conversation without a task is told by the host
/// what was `learned` for whoever works there.
export function lessonsOf({ evidence: { request } }: Row, task?: Row, told?: Lesson[], learned: BoardLesson[] = []) {
  const given = told ?? request?.lessons ?? [], ids = new Set(given.map(lesson => lesson.id));
  const all = task?.task?.lessons ?? learned, known = new Set(all.map(lesson => lesson.id));
  const mine = (lesson: BoardLesson) => (!lesson.companion || lesson.companion === request?.companion) && (!lesson.role || lesson.role === request?.role && !request?.readOnly);
  return {
    carried: all.filter(lesson => ids.has(lesson.id)),
    later: all.filter(lesson => inForce(lesson) && !ids.has(lesson.id) && mine(lesson)),
    // What they thought before and what they let go. The page of a task has its own list of these.
    past: task ? [] : all.filter(lesson => !inForce(lesson) && !ids.has(lesson.id) && lesson.text),
    // The task they came with is not on the screen. Their words still are.
    unplaced: given.filter(lesson => !known.has(lesson.id)),
  };
}
export const inForce = (lesson: BoardLesson) => lesson.state.key === "views.lesson.inForce";

/// Whose words a quotation is, by the name they had when they said it.
export const whoSaid = ({ author, named, companion }: Quote, settings?: SettingsView) => author === "person" ? ui("views.entry.message")
  : named ?? companionName(settings, companion) ?? ui("ask.someone");
/// Where the lines of a session are read: in the chat it is part of, or on its own page.
export const chatOf = (rows: Rows, session: string) => rows.get(session)?.circle ?? session;
/// Goes back to the very line a quotation was taken from.
export const goTo = (rows: Rows, { session, entry, round }: Quote, visit: Visit) =>
  visit(chatOf(rows, "session/" + session), undefined, { row: `session/${session}/entry/${entry}`, round });

export const partOf = (reply: ContextReply | undefined, ...parts: ContextPart[]) =>
  [...reply?.entries ?? [], ...reply?.waiting ?? []].filter(entry => parts.includes(entry.part));

function byKind(entries: ContextEntry[], keyOf: (entry: ContextEntry) => string) {
  const groups = new Map<string, ContextEntry[]>();
  for (const entry of entries) {
    const key = keyOf(entry), list = groups.get(key);
    if (list) list.push(entry); else groups.set(key, [entry]);
  }
  return groups;
}

/// What the agent itself did, by what each entry is, the kind it did most first.
export function workOf(reply?: ContextReply) {
  return [...byKind(partOf(reply, "work"), entry => entry.source).values()].sort((a, b) => b.length - a.length);
}

export const weight = (entries: ContextEntry[]) => entries.reduce((sum, entry) => sum + entry.size, 0);

/// What stands in an agent's window now. One that can't be asked is told as a refusal, so nothing waits for it.
export const contextOf = (store: Store, session: string): Promise<ContextReply> => store.context(session)
  .catch(() => ({ entries: [], waiting: [], runs: [], cuts: [], fill: 0, refusal: unavailable }));

const kinds = ["setting", "request", "said", "text", "result", "thought", "summary", "runtime"];
const kindOf = ({ part, source }: ContextEntry) => part === "person" || part === "team" || part === "handover" ? "said"
  : part !== "work" ? part : source === "partial" ? "text" : source;

/// One part of a window by the maker's count, under the name the maker gives it. `place` is where it stood in the report, which stays while its size changes.
export type Counted = { id: string; name: string; tokens: number; place: number };

export type Filling = Pick<ContextReply, "ran" | "expects" | "windowSource"> & {
  /// Absent where all that is known is how much the window holds.
  total?: number;
  /// Nobody counted, so the total is Daoris's own estimate.
  estimated: boolean;
  /// The maker told the parts and no total.
  summed: boolean;
  /// The whole window, and what of it is kept for the answer.
  limit?: number; reserved?: number; compactAt?: number;
  /// What the maker counted in there, and what it has at hand and loads only when needed, which fills nothing now. The largest first.
  parts: Counted[]; later: Counted[];
  /// The conversation's own contents by kind, each by Daoris's estimate. It is another way to look at the same room, so it is never added to the parts and
  /// need not come to what the maker counted.
  groups: { kind: string; entries: ContextEntry[]; size: number }[];
};

/// A report can name two parts alike, so each is known by its name and by which of that name it is.
function counted(categories: readonly ContextCategory[] = [], later: boolean): Counted[] {
  const seen = new Map<string, number>();
  return categories.flatMap(({ id, name, tokens, deferred }, place) => {
    if (!!deferred !== later || !(tokens > 0)) return [];
    const key = id ?? name, again = seen.get(key) ?? 0;
    seen.set(key, again + 1);
    return { id: ["part", again, key].join("/"), name, tokens, place };
  }).sort((a, b) => b.tokens - a.tokens);
}

/// How full an agent's window is and with what. The maker's own count goes before the estimate and is never made to agree with it.
/// The first is what the conversation's own lines carry, which stays once it has ended. `reply` is what the runtime tells when asked. Right after the
/// person had the conversation compacted nobody has counted it again, so `made` stands in with Daoris's estimate until the agent's next reading.
///
/// A reading is taken whole, from one place. The panel keeps the last reply while the next is on its way, and by then another run may hold the window:
/// such a reply still tells what the conversation holds, and nothing of a count, a size or a threshold.
export function fillingOf({ run, live }: RunReading = {}, reply?: ContextReply, made?: CompactionView): Filling | undefined {
  const last = reply?.runs.at(-1)?.run, now = run === undefined || last === undefined || last >= run ? reply : undefined;
  const read = live ?? (now && { tokens: now.measured, window: now.window, categories: now.categories });
  // What was compacted is gone from it, so an older reply no longer tells even the contents.
  const entries = now || made?.after === undefined ? reply?.entries ?? [] : [];
  const count = read && countOf(read), total = count ?? (entries.length ? reply!.fill : made?.after), limit = read?.window ?? made?.window;
  if (total === undefined && limit === undefined) return undefined;
  const same = now?.window !== undefined && now.window === limit ? now : undefined;
  const found = byKind(entries, kindOf);
  const place = (kind: string) => (kinds.indexOf(kind) + 1) || kinds.length;
  return {
    total, limit, estimated: count === undefined, summed: count !== undefined && read?.tokens == null,
    ran: now?.ran, expects: now?.expects, windowSource: same?.windowSource,
    reserved: same?.limit != null ? same.window! - same.limit : undefined, compactAt: same?.compactAt,
    parts: counted(read?.categories, false), later: counted(read?.categories, true),
    groups: [...found].map(([kind, entries]) => ({ kind, entries, size: weight(entries) })).sort((a, b) => place(a.kind) - place(b.kind)),
  };
}

/// Where the compacting of a conversation stands, for the controls that ask for it. One that began by itself has no result here: its own line tells it.
export function compactingOf({ compaction, detail }: Row): CompactionView | undefined {
  const itself = detail?.key === "views.compact.running" && compaction?.stage !== "running";
  return itself ? { stage: "running", state: detail } : compaction;
}

/// How much smaller the context became, where it did.
export const wentOf = ({ before, after }: CompactionView) => before !== undefined && after !== undefined && after < before
  ? ui("context.compact.went", { before: amount(before), after: amount(after) }) : undefined;

/// The first line of an entry that says anything, for a list of many.
export const firstLine = (text: string) => text.split("\n").find(line => line.trim())?.trim() ?? "";

/// The agents that worked here in order. One that was only started again is still the same one.
/// The efforts one was put on follow each other. A program that changed its effort in place opened no run for it, so what is at work `now` tells the last.
export function carriers(runs: ContextRun[] = [], now?: Cast) {
  const agents: { cast: Cast; first: ContextRun; again: number; efforts: string[] }[] = [];
  const goesOn = (cast: Cast) => { const last = agents.at(-1); return last && last.cast.provider === cast.provider && last.cast.model === cast.model ? last : undefined; };
  const put = ({ efforts }: typeof agents[number], { effort }: Cast) => { const name = effort ?? (efforts.length ? ui("effort.usual") : undefined); if (name && name !== efforts.at(-1)) efforts.push(name); };
  for (const run of runs) {
    let agent = goesOn(run.cast);
    if (agent) agent.again++;
    else agents.push(agent = { cast: run.cast, first: run, again: 0, efforts: run.cast.effort ? [run.cast.effort] : [] });
    put(agent, run.cast);
  }
  const last = now && goesOn(now);
  if (last) put(last, now);
  return agents;
}

const has = ({ state = "here" }: Brought) => state === "here" || state === "always";
const without = (items: Brought[], others: Brought[]) => {
  const spelled = ({ part, from, name }: Brought) => JSON.stringify([part, from, name]), known = new Set(others.map(spelled));
  return items.filter(item => !known.has(spelled(item)));
};

/// What the agent here has of the setup that was already on this computer, what it had to go without, and how that differs from the agent of
/// another maker that worked here before it.
export function setupOf(runs: ContextRun[] = []) {
  const last = runs.at(-1), before = runs.findLast(run => run.cast.provider !== last?.cast.provider), brought = last?.brought ?? [];
  const now = brought.filter(has), then = before?.brought.filter(has) ?? [];
  const left = (item: Brought) => item.state === "unchosen" || item.state === "role";
  return {
    here: setupParts.map(part => ({ part, items: now.filter(item => item.part === part) })).filter(group => group.items.length > 0),
    wrong: brought.filter(item => !has(item) && !left(item)), left: brought.filter(left),
    before: before?.cast, gained: before ? without(now, then) : [], lost: without(then, now),
  };
}

/// Where a conversation's settings are read: the narrowest place it works in.
export function scopeOf({ evidence: { request } }: Row) {
  return { scope: request?.place.names.at(-1) ?? "machine", workspace: request?.place.workspace };
}

/// A role's setting as the place resolves it today: its own, or what every role starts from.
export function settingOf(view: SettingsView, role: string, leaf: string) {
  const items = settingsRows(view).filter(item => item.leaf === leaf && item.current.value && item.row.effective.value != null);
  return items.find(item => item.group === "roles." + role) ?? items.find(item => item.group === "defaults");
}

/// Whether the instructions a role has today are others than the ones this agent was given. Daoris may add to the setting's text, never change it.
export function rewritten(own: string | undefined, now: string | undefined) {
  return own !== undefined && now !== undefined && !own.startsWith(now.trimEnd());
}

/// How far a word added here goes: this conversation, everyone who takes the task up, every later assignment, or wherever the companion at work goes next.
export type Reach = "now" | "task" | "project" | "role" | "companion";
/// Everyone in a chat shares one of these, so what was begun for one of them can still become another's.
export const noteOf = (session: Row) => "context/" + (session.circle ?? session.id);

/// Whose context the column beside a chat of several shows: whoever the person chose there, and before that the one it began with.
const lookKey = (chat: Row) => "look/" + chat.id;
export const lookAt = ({ actions }: Store, chat: Row, seat: string) => actions.edit(lookKey(chat), { to: [seat] });
export function lookedAt(store: Store, chat: Row): Row {
  const chosen = chat.seats && store.actions.draft(lookKey(chat)).to?.[0];
  return chosen && present(chat).some(({ row }) => row === chosen) && store.read().rows.get(chosen) || chat;
}

/// What somebody said, as a line a lesson can come from. The passages the person answered stand above their words and are not theirs.
export function citeOf(said: Row | undefined, chat: Row, settings?: SettingsView): Cite | undefined {
  const { text } = said ?? {}, kind = said?.evidence.entry?.kind;
  if (!said || !text?.trim() || !(said.voice === "person" ? kind === "brief" || kind === "message" : said.voice === "agent" && kind === "text")) return;
  const seat = chat.seats?.find(({ row }) => row === said.seat), own = said.voice === "person" ? unworded(text)?.text ?? text : text;
  const name = seat ? calledIn(seat, settings) : chat.named ?? companionName(settings, chat.evidence.request?.companion) ?? chat.groups?.role ?? "";
  return { line: said.id, who: said.voice === "person" ? { key: "views.entry.message" } : { key: "views.who", args: { name } }, said: own, text: own };
}

/// Takes a line into what is being noted, or out of it again. The first one begins it, for the companion whose context is open.
export function cite(store: Store, chat: Row, line: Cite, task?: Row) {
  const { actions } = store, key = noteOf(chat), { cites = [], kind } = actions.draft(key), rest = cites.filter(other => other.line !== line.line);
  const next = rest.length < cites.length ? rest : [...cites, line], seat = lookedAt(store, chat);
  actions.edit(key, { cites: next.length ? next : undefined, kind: kind && lasting(kind as Reach) ? kind : companionAt(seat, task) ? "companion" : "role" });
}


/// A conversation opened directly has no task, so what is settled there is recorded from the conversation itself.
export const onItsOwn = ({ evidence: { request } }: Row) => !!request && !request.task && !request.lease && !request.parent;

/// Who is at work there. A reader of the work is somebody else, so the task says who writes it.
export const companionAt = (session: Row, task?: Row) => task ? task.task!.companion : session.evidence.request?.companion;

export function reachesOf(session: Row, task?: Row, asks?: Permission[]): Reach[] {
  const can = (act: string) => task ? task.acts.includes(act) : act === "learn" && onItsOwn(session);
  return [
    ...controls(session, asks).composer.includes("send") ? ["now" as const] : [],
    ...can("redirect") ? ["task" as const] : [],
    ...can("learn") ? ["project" as const, "role" as const, ...companionAt(session, task) ? ["companion" as const] : []] : [],
  ];
}

const verbs: Record<Reach, string> = { now: "send", task: "redirect", project: "learn", role: "learn", companion: "learn" };
export const verbOf = (reach: Reach) => verbs[reach];
/// Kept for later work, not only for what is under way.
export const lasting = (reach: Reach) => verbs[reach] === "learn";

// Where a lesson holds: the project and the repository together, as Guidance.HistoryAt reads it. Work with neither belongs to no project.
const groundOf = (session: Row, task?: Row): { repository?: string; workspace?: string } => task?.task ?? session.evidence.request?.place ?? {};
const heldAt = (session: Row, task?: Row) => { const { repository, workspace } = groundOf(session, task); return [...new Set([repository, workspace])].filter(Boolean).join(" · ") || undefined; };
const names = (store: Store, session: Row, task?: Row) => ({ place: heldAt(session, task) ?? ui("context.everywhere"), role: task?.task?.role ?? session.evidence.request?.role ?? "",
  agent: session.named ?? session.who ?? session.groups?.role ?? ui("agent"), companion: companionName(store.read().settings, companionAt(session, task)) ?? ui("companion") });
const nowhere = (reach: Reach, session: Row, task?: Row) => reach === "project" && !heldAt(session, task);
// A project that was chosen without a repository does not stand for those in it.
const alone = (reach: Reach, session: Row, task?: Row) => { const { repository, workspace } = groundOf(session, task); return (reach === "project" || reach === "role") && !!workspace && !repository; };

/// What words are there, as the person would call it.
export const reachName = (store: Store, session: Row, task: Row | undefined, reach: Reach) =>
  nowhere(reach, session, task) ? ui("context.reach.everywhere") : ui(`context.reach.${reach}`, reach === "companion" ? names(store, session, task) : {});

/// Whom something kept for later work reaches, and whom it leaves out though the name of the place could be taken to hold them.
export function whomOf(store: Store, session: Row, task: Row | undefined, reach: Exclude<Reach, "now" | "task">): string[] {
  const known = names(store, session, task);
  return [nowhere(reach, session, task) ? ui("context.reach.everywhere.help") : ui(`context.reach.${reach}.help`, known), ...alone(reach, session, task) ? [ui("context.reach.alone", known)] : []];
}

/// Whom words there reach, then from when, as Work and the runtime do it. What is said to whoever has a task goes on the task with them. A direct conversation is
/// told of a lesson with the person's next words. Whoever is on a task keeps what they were assigned with, so the way to reach them now is named.
export function effectOf(store: Store, session: Row, task: Row | undefined, reach: Reach): string[] {
  const { rows, status } = store.read(), offered = reachesOf(session, task, status?.asks);
  if (reach === "task") return [ui("tasks.effect.redirect")];
  if (reach === "now") return [ui(!task ? "context.reach.now.help" : dutyOf(rows, session) === "holder" ? "context.reach.now.kept" : "context.reach.now.apart", names(store, session, task))];
  return [...whomOf(store, session, task, reach), ...offered.includes("task") ? [ui("context.from.later", { task: ui("context.reach.task") })] : !task && offered.includes("now") ? [ui("context.from.next")] : []];
}

// A conversation opened directly takes the lessons that hold with the person's next words, as long as it can hear them.
const hears = (row: Row) => !row.task && controls(row).composer.includes("send");
/// From when those who already go by a lesson follow what became of it: a direct conversation with the person's next message, an agent on a task not at all.
export const changedFrom = (row: Row) => [ui(hears(row) ? "context.from.change" : "context.from.chats"), ui("context.from.tasks")];
/// How a conversation or a task says that some of what its agent was given no longer holds.
export const endedAt = (row: Row, number: string) => ui(hears(row) ? "context.lessons.endedHere" : "context.lessons.ended", { number });
/// What came of a press that kept something, put it right or let it go. Any other press is told in the host's words.
export function keptAs(row: Row, { request: { verb, payload } }: Operation): string | undefined {
  if (verb !== "learn") return;
  const { replaces, withdraw } = (payload ?? {}) as { replaces?: string; withdraw?: boolean };
  return replaces ? [ui(withdraw ? "tasks.done.forget" : "tasks.done.correct"), ...changedFrom(row)].join(lang === "zh-Hans" ? "" : " ") : ui("tasks.done.learn");
}

/// Begins the form that adds here, with what already stands in the conversation's box, so nothing is written twice. The box keeps it until it was added, and its
/// files stay there to go along. What was written in the form before stays, and only goes somewhere else.
export function addTo(store: Store, session: Row, kind: Reach) {
  const { actions } = store, key = noteOf(session), own = actions.draft(key), { text, quotes } = actions.draft(boxOf(session)), fresh = !own.text.trim() && !!text.trim();
  actions.edit(key, { kind, ...kind !== "now" && (fresh ? { text: worded({ text, quotes }), brought: { text, quotes } } : { brought: own.brought ?? { text: "" } }) });
  store.choosePane({ tab: "context" });
}
/// The names of every file that waits in a box, also of one that is still being read or could not be.
export const waitingIn = ({ materials, reading, unreadable }: Draft) => [...materials?.map(({ name }) => name) ?? [], ...reading?.keys() ?? [], ...unreadable?.keys() ?? []];
/// The files of the box that go with a form begun from it, where its act takes files, whether one is still being read, and the names of those that stay behind.
export function filesOf({ actions }: Pick<Store, "actions">, session: Row, reach: Reach): { along?: Material[]; reading: boolean; left: string[] } {
  const box = actions.draft(boxOf(session));
  return lasting(reach) || !actions.draft(noteOf(session)).brought ? { along: undefined, reading: false, left: waitingIn(box) } : { along: handed(box), reading: !!box.reading, left: [...box.unreadable?.keys() ?? []] };
}
export const boxOf = (session: Row) => session.circle ?? session.id;

/// Where words can go from the box of a conversation or a task besides whoever hears them there, each in the form that already takes them.
export function destinations(store: Store, row: Row): { id: Reach; label: string; detail: string; begin: () => void }[] {
  const { rows, status } = store.read(), session = row.task ? row : lookedAt(store, row), within = session.within && rows.get(session.within);
  const task = row.task ? row : within && within.task ? within : undefined, known = names(store, session, task);
  const offered = !row.task ? reachesOf(session, task, status?.asks).filter(reach => reach !== "now")
    : row.acts.includes("learn") ? ["project" as const, "role" as const, ...row.task.companion ? ["companion" as const] : []] : [];
  return offered.map(id => ({ id, label: reachName(store, session, task, id),
    detail: ui(nowhere(id, session, task) ? "context.reach.everywhere.brief" : `context.reach.${id}.brief`, known) + (alone(id, session, task) ? " · " + ui("context.reach.alone.brief") : ""), begin() {
    if (!row.task) return addTo(store, session, id);
    store.tasks.begin(row, "learn", id as Draft["audience"]);
    store.choosePane({ tab: "work" });
  } }));
}

/// Adds what the person wrote. Each reach is an act the window already has, so the words arrive as they would from its own control.
export function carry(store: Store, session: Row, task: Row | undefined, reach: Reach) {
  const { actions, tasks } = store, key = noteOf(session), draft = actions.draft(key), verb = verbOf(reach), { along: materials } = filesOf(store, session, reach);
  const settled = (reply: PressReply) => {
    if (reply.refusal) return;
    if (draft.brought) actions.taken(boxOf(session), { ...draft.brought, materials });
    if (draft === actions.draft(key)) actions.edit(key);
  };
  if (reach === "now") return actions.run(session.id, session.version, verb, { text: draft.text, materials }, settled, undefined, { box: key });
  const kept = { text: draft.text, why: draft.why, audience: reach === "task" ? undefined : reach, cites: lasting(reach) ? draft.cites : undefined, materials };
  if (!task) return actions.run(session.id, session.version, verb, steering(verb, kept), settled);
  const { revision, steering: offers } = task.task!, offer = offers.find(steer => steer.action === verb);
  return tasks.run(task.id, revision, verb, steering(verb, { ...kept, subtree: offer && !offer.single }), settled);
}

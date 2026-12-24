import type { Cast, Row, SettingsView, WindowStatus, Words } from "../gen/views.ts";
import { agents, type Agent } from "./branches.ts";
import { givenBy } from "./exchange.ts";
import { linesOf } from "./navigation.ts";
import { delegateLabel, type Delegate } from "./settings.ts";
import type { Rows } from "./store.ts";
import { family } from "./tasks.ts";

/// Where an agent stands for someone who looks at the whole team: it waits for them, it works, something else holds it, or it is through.
export type Turn = "you" | "busy" | "held" | "back";
export const turns: readonly Turn[] = ["you", "busy", "held", "back"];
/// `task` is the part it works on, when that is not the request the team is read for.
export type Member = { row: Row; turn: Turn; task?: Row };

// The row's own mark and section, in the four words a team is read by. Nothing here is worked out again.
export const turnOf = ({ section, signal }: Row): Turn =>
  section === "needsYou" || signal === "you" ? "you" : section === "earlier" ? "back" : signal === "live" ? "busy" : "held";

/// Whoever has a task, or had it last: its holder, then the writer of what came back, then the last one on it. A question is with whoever was asked. A
/// conversation is its own.
export const bearerOf = (rows: Rows, row: Row): Row | undefined => row.kind === "session" ? row : row.exchange ? rows.get(row.exchange.to ?? "")
  : [row.task?.holder, row.task?.result && "session/" + row.task.result.writer, row.sessions?.at(-1)].flatMap(id => id && rows.get(id) || [])[0];

/// How work stands for whoever handed it out, wherever that is read: as its row says, and apart from that `open` while nobody has it and `lost` once it ended
/// without a result.
export type Stand = Turn | "open" | "lost";
export function standOf(rows: Rows, part: Row): Stand {
  const turn = turnOf(part);
  return part.signal === "fail" || turn === "back" && (part.task || part.exchange) && part.signal !== "ok" ? "lost" : turn === "held" && !bearerOf(rows, part) ? "open" : turn;
}
export const isOut = (stand: Stand) => stand !== "back" && stand !== "lost";

/// The agents of a request and of all its parts, or a conversation of its own with the helpers it called and whoever works on what it handed on: who waits
/// for the person first, then who works, then who is held, and last who is through, the latest of them first.
export function team(rows: Rows, id: string): Member[] {
  const entry = rows.get(id);
  if (!entry) return [];
  const members = [...family(rows, id)].flatMap(agent => {
    const row = rows.get(agent);
    return row?.kind === "session" ? [{ row, turn: turnOf(row), task: row.within && row.within !== id ? rows.get(row.within) : undefined }] : [];
  });
  return turns.flatMap(turn => {
    const group = members.filter(member => member.turn === turn);
    return turn === "back" ? group.reverse() : group;
  });
}

export const count = (members: readonly Member[], turn: Turn) => members.filter(member => member.turn === turn).length;

export type Crew = { entry: Row; members: Member[] };

/// Everyone who is not through yet, under the request they work for, in the order the list keeps.
export function crews(rows: Rows): Crew[] {
  return rows.get("sessions")?.children.flatMap(id => {
    const entry = rows.get(id), members = team(rows, id).filter(member => member.turn !== "back");
    return entry && members.length ? [{ entry, members }] : [];
  }) ?? [];
}

/// Whether an account here can run one of these agents. A maker nothing is known of is not called unready.
export function canRun(known: readonly Agent[], casts: readonly Cast[]) {
  const makers = known.filter(({ provider }) => casts.some(cast => cast.provider === provider));
  return !makers.length || makers.some(({ ready }) => ready);
}

/// One member of the team: a role, the makers that take it in turn, and what it has in hand. `runs` is the first of them an account here can run. With
/// nothing in hand it is free, or off where none of them can run. A role that only the record names, and no setting, is not `known`.
export type Standing = { role: string; known: boolean; duty?: string; reaches: string[]; cast?: Cast; next: Cast[]; runs?: Cast;
  turn: Exclude<Turn, "back"> | "free" | "off"; members: Member[]; back: Member[]; waiting: Row[] };

// What the settings of a role say of it, in one of its own rows.
export const saidOf = (settings: Pick<SettingsView, "settings"> | undefined, role: string, leaf: string) =>
  settings?.settings.find(({ path }) => path?.length === 3 && path[0] === "roles" && path[1] === role && path[2] === leaf)?.effective.value;

/// What a role is for, as the person described it.
export const purposeOf = (settings: Pick<SettingsView, "settings"> | undefined, role: string) => saidOf(settings, role, "description") || undefined;

/// The whole team, those who are set up first and in that order, then every other role the record shows at work.
export function roster(rows: Rows, settings?: Pick<SettingsView, "casts" | "settings">): Standing[] {
  const listed = rows.get("sessions")?.children.flatMap(id => rows.get(id) ?? []) ?? [];
  const everyone = [...new Map(listed.flatMap(entry => team(rows, entry.id).filter(({ turn }) => turn !== "back" || !entry.navigation?.archived))
    .map(member => [member.row.id, member])).values()];
  // Work nobody has taken up yet. What moves already is in other hands, and what the person decides does not wait for an agent.
  const waiting = [...rows.values()].filter(({ id, task, section, signal }) => task && !task.holder && section !== "earlier" && signal !== "you" && signal !== "live"
    && !team(rows, id).some(({ row, turn }) => row.within === id && turn !== "back"));
  const roles = [...everyone.map(({ row }) => row), ...waiting].flatMap(({ groups }) => groups?.role || []);
  const casts = settings?.casts ?? [], usual = casts.find(({ role }) => !role), known = agents(rows);
  return [...new Set([...casts.flatMap(({ role }) => role || []), ...roles])].map(role => {
    const own = casts.find(cast => cast.role === role), { cast, next = [] } = own ?? usual ?? {}, line = [...cast?.provider ? [cast] : [], ...next];
    const mine = everyone.filter(({ row }) => row.groups?.role === role), members = mine.filter(({ turn }) => turn !== "back");
    const turn = (["you", "busy", "held"] as const).find(turn => count(members, turn)) ?? (canRun(known, line) ? "free" : "off");
    return { role, known: !!own, duty: purposeOf(settings, role), reaches: (JSON.parse(saidOf(settings, role, "delegates") ?? "[]") as Delegate[]).map(delegateLabel),
      cast, next, runs: line.find(cast => canRun(known, [cast])), turn, members, back: mine.filter(({ turn }) => turn === "back"),
      waiting: waiting.filter(({ groups }) => groups?.role === role) };
  });
}

/// What an agent is on its task for: it has the work, it reads what another made, or another called it to help. One that had the work before has none of them.
export type Duty = "holder" | "reader" | "helper";
export function dutyOf(rows: Rows, { id, within, evidence: { request } }: Row): Duty | undefined {
  if (request?.parent) return "helper";
  const task = within ? rows.get(within)?.task : undefined;
  return !task ? undefined : task.holder === id ? "holder" : request?.readOnly || "session/" + task.result?.reader?.session === id ? "reader" : undefined;
}

/// A helper names its caller. For a new writer, the task already orders the sessions it has had.
export function handedBy(rows: Rows, member: Row): { id: string; how: "called" | "took" } | undefined {
  const { id, within, evidence: { request } } = member;
  if (request?.parent) return { id: "session/" + request.parent.session, how: "called" };
  if (!within || dutyOf(rows, member) === "reader") return;
  const sessions = rows.get(within)?.sessions ?? [];
  for (let i = sessions.indexOf(id) - 1; i >= 0; --i) {
    const earlier = rows.get(sessions[i]!);
    if (earlier?.within !== within) continue;
    const duty = dutyOf(rows, earlier);
    if (duty !== "helper" && duty !== "reader") return { id: earlier.id, how: "took" };
  }
  return;
}

/// Who has the work that was in a conversation once, or finished it, whoever had it in between. Whoever only read or helped never had it, and until somebody takes
/// the work up again there is nobody to name, nor is there once the request has moved past what came back.
export function successor(rows: Rows, { id, within, evidence: { request } }: Row): { row: Row; done: boolean } | undefined {
  const task = within && !request?.parent && !request?.readOnly ? rows.get(within)?.task : undefined;
  const next = task?.holder ?? (task?.result && !task.result.overtaken && "session/" + task.result.writer), row = next && next !== id ? rows.get(next) : undefined;
  return row && { row, done: !task!.holder };
}

/// One stretch of a task in one agent's hands. The last may have no agent yet, only the role it waits for.
export type Leg = { row?: Row; role?: string; state: "done" | "now" | "next" | "returned" | "failed"; words?: Words; moved?: Words; helpers?: string[] };

/// How a task went from hand to hand, in the order its own agents began. A helper works inside another's turn and a part has a way of its own.
export function relay(rows: Rows, id: string): Leg[] {
  const job = rows.get(id);
  if (!job?.task) return [];
  const { holder, result } = job.task, own: Row[] = [], help = new Map<string, Set<string>>(), moves = new Map<string, Words>();
  for (const key of job.sessions ?? []) {
    const member = rows.get(key);
    if (member?.within !== id) continue;
    const parent = member.evidence.request?.parent;
    if (!parent) { own.push(member); continue; }
    const caller = "session/" + parent.session, names = help.get(caller) ?? new Set<string>();
    names.add(member.groups?.role || nameOf(member));
    help.set(caller, names);
  }
  // One conversation can outlive its maker. Keep the latest change in the host's words, including a return to the first maker.
  const passed = new Map<string, Words>();
  for (const { step, words, detail } of linesOf(rows, job)) {
    if (!step?.target) continue;
    if (detail?.key.startsWith("views.move.")) moves.set(step.target, detail);
    if (words.key === "views.story.reassign") passed.set(step.target, { key: "team.passed", args: words.args });
  }
  const legs = own.map((row): Leg => {
    const verdict = "session/" + result?.reader?.session === row.id ? result?.verdict : undefined;
    const transfer = turnOf(row) === "back" && passed.get(row.id);
    return { row, role: row.groups?.role, moved: moves.get(row.id), helpers: [...help.get(row.id) ?? []],
      words: transfer || verdict || row.detail, state: transfer ? "done" : turnOf(row) !== "back" ? "now" : row.signal === "fail" ? "failed"
      : verdict?.key === "views.review.fix" ? "returned" : "done" };
  });
  const open = !holder && job.section !== "earlier" && job.signal !== "you" && !legs.some(({ state }) => state === "now");
  return open && legs.length ? [...legs, { role: job.groups?.role, words: job.detail, state: "next" }] : legs;
}

/// The task a part was handed out from.
export const whole = (rows: Rows, id: string) =>
  [...rows.values()].find(row => row.kind === "task" && row.children.includes(id));

/// Whether all there is to say of a conversation is how what it gave to others stands: it waits for that, or one of those speaks for it.
export const onlyAwaits = (rows: Rows, lead: Row) => givenBy(rows, lead).some(part => {
  const turn = turnOf(part), { detail } = lead;
  return turn !== "back" && (detail?.key === "views.state.WaitingOnTeam" || turn === "you" && (part.exchange ? detail?.key.startsWith("views.now.") : detail?.key === part.detail?.key));
});

/// How much of what was given away came back and how much ended without a result: the parts of the work, and what others were asked.
export function progress(rows: Rows, lead: Row) {
  const all = givenBy(rows, lead).map(part => ({ part, stand: standOf(rows, part) }));
  const of = (kind: typeof all, stand?: Stand) => stand ? kind.filter(each => each.stand === stand).length : kind.length;
  const parts = all.filter(({ part }) => part.task), asked = all.filter(({ part }) => part.exchange);
  return { total: of(parts), back: of(parts, "back"), lost: of(all, "lost"), asked: of(asked), answered: of(asked, "back"), waits: asked.filter(({ stand }) => isOut(stand)).length };
}

/// What waits for the person and nobody else, everywhere or within one request: live permissions, and whatever stands still until they decide. `own` is
/// the request itself: its decision stands in its heading, and a question its own box takes the answer to is not asked beside it again.
export function waiting({ rows, status }: { rows: Rows; status?: WindowStatus }, within?: ReadonlySet<string>, own?: string) {
  const here = (id: string) => !within || within.has(id), entry = own ? rows.get(own) : undefined, told = new Set([own, entry && asking(entry)]);
  return {
    asks: status?.asks.filter(card => here("session/" + card.session)) ?? [],
    waits: rows.get("attention")?.children.filter(id => !told.has(id) && here(id)).flatMap(id => rows.get(id) ?? []) ?? [],
  };
}

/// The tasks a part waits for before it can go on, when they are not its own parts.
export const after = (rows: Rows, { task, children, section }: Row) => section === "earlier" ? [] :
  task?.blockers.flatMap(({ target }) => target?.startsWith("task/") && !children.includes(target) ? rows.get(target) ?? [] : []) ?? [];

/// What keeps a task from moving while nobody asks the person anything: whom or what it waits for, why, and until when. What holds one of its parts stands
/// on the line of that part. What Daoris tries again by itself says when (`next`), also while the person could clear its way.
export type Hold = { words: Words; who?: string; text?: string; until?: string; next?: string; target?: string };

export function holds(rows: Rows, id: string): Hold[] {
  const row = rows.get(id), inside = family(rows, id);
  if (!row?.task) return [];
  return row.task.blockers.flatMap(({ words, target, text, next }): Hold[] => {
    if (words.key === "tasks.wait.retry") return [{ words, text, next }];
    if (row.section === "earlier") return [];
    const at = target ? rows.get(target) : undefined;
    // The order of its own parts is told beside the parts, and what waits for the person stands where it can be answered.
    const told = target?.startsWith("task/") ? inside.has(target) : row.signal === "you" || at?.signal === "you" || target?.startsWith("ask/");
    return told ? [] : [{ words, who: at?.kind === "task" ? at.text : at?.who, text, until: next, target }];
  });
}

/// The agents an act on a task reaches at once. A change goes to whoever has the work. A pause or a stop ends the reading and the helpers too.
export function reach(rows: Rows, row: Row, action: string, tree = false): Row[] {
  const scope = tree ? family(rows, row.id) : new Set([row.id]);
  const holders = new Set([...scope].map(id => rows.get(id)?.task?.holder));
  return team(rows, row.id).filter(({ row: agent, turn }) => turn !== "back" && scope.has(agent.within ?? "") &&
    (action !== "redirect" || holders.has(agent.id))).map(member => member.row);
}

/// The conversation whose question has the task's words for now, if there is one.
export const asking = ({ task }: Row) => task?.talk?.verb === "send" ? task.talk.row : undefined;

/// Whether an agent can be started on a part from where its request is read. One that waits for a decision is settled there first.
export const canStart = (row: Row) => row.signal !== "you" && row.section !== "earlier" && row.acts.includes("claim");

export const nameOf = (row: Row) => row.named ?? row.who ?? row.text ?? row.id;

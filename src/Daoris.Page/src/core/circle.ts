import type { ChatSeat, Row } from "../gen/views.ts";
import { linesOf } from "./navigation.ts";
import { joins, type Actions, type Called } from "./press.ts";
import { matesAt, type Named } from "./regulars.ts";
import { companionName } from "./settings.ts";
import type { Rows, Screen, Store } from "./store.ts";
import { nameOf } from "./team.ts";
import { label, ui } from "./translate.ts";

/// Several companions in one chat with the person (note 152). Each has a session of their own, and the chat's row tells of all of them. What the person writes
/// goes to whoever they name, and nobody else is asked anything.

type Settings = Named;
/// What one of them is called: the name they joined under, before that the one in the settings, and for nobody in particular their role.
export const calledIn = ({ named, companion, role }: Pick<ChatSeat, "named" | "companion" | "role">, settings?: Settings) => named ?? companionName(settings, companion) ?? role;

/// The companion a conversation is with, by name. Nothing where nobody in particular is there.
export const companionAt = (row?: Row, settings?: Settings) => row && (row.named ?? companionName(settings, row.evidence.request?.companion));
/// What whoever is at work in a conversation is called: that companion, or the agent by what it runs on.
export const callsOf = (row: Row, settings?: Settings) => companionAt(row, settings) ?? nameOf(row);

/// Who speaks for a row: in a chat of several the one its state is about.
export const leadOf = ({ seats, section }: Row) => seats && (seats.find(seat => seat.section === "needsYou") ?? (section === "active" ? seats.find(seat => seat.section === "active") : undefined));
export function speakerOf(row: Row, settings?: Settings) {
  const lead = leadOf(row);
  return lead ? calledIn(lead, settings) : callsOf(row, settings);
}

/// One who takes words now, and one whose session is over. Whoever has an approval open is neither.
export const hears = ({ acts }: ChatSeat) => acts.includes("send");
const left = (seat: ChatSeat) => seat.section === "earlier" && !hears(seat);

const companionIn = (id: string) => id.startsWith("companion/") ? id.slice(10) : undefined;

/// Whoever is in a chat, the one it began with first. A conversation nobody was asked into has its own agent alone.
export const seatsOf = (row: Row): ChatSeat[] => row.seats ?? [{ row: row.id, role: row.groups?.role ?? "", companion: row.evidence.request?.companion, who: row.who, section: row.section, signal: row.signal,
  detail: row.detail, until: row.until, at: row.at, acts: row.acts }];
// One who left and was asked in again has two sessions, and is there once, with the later one.
export const present = (row: Row) => seatsOf(row).filter((seat, i, all) => !seat.companion || !all.slice(i + 1).some(({ companion }) => companion === seat.companion));

/// Whether others can be asked into this conversation: one the person opened themselves, that works on no task and helps nobody.
export const open = (row: Row) => row.kind === "session" && !row.within && !row.circle && !!row.evidence.request && !row.evidence.request.parent && !row.evidence.request.lease;

/// Asks a companion into a conversation with the next words. Those who were chosen before are not asked for them.
export const invite = (actions: Actions, row: Row, companion: string) => actions.edit(row.id, { to: [joins(companion)] });

/// The role a companion last worked in, or else the one given.
export const roleOf = (rows: Rows, companion: string, otherwise = "") => [...rows.values()].filter(({ kind, evidence, groups }) => kind === "session" && evidence.request?.companion === companion && groups?.role)
  .sort((a, b) => Date.parse(b.at) - Date.parse(a.at))[0]?.groups?.role ?? otherwise;

/// One the words can go to. `id` is their session, or the companion themselves where they join with these words. `why` says that they cannot take any now.
export type Hearer = { id: string; name: string; role: string; companion?: string; seat?: ChatSeat; why?: string; /** They usually work where this is. */ usual?: boolean };
/// Whom the words in a box are for. `chosen` is empty where they are for everyone there. `blocked` says that somebody the person named cannot hear them.
export type Audience = { people: Hearer[]; chosen: string[]; heard: Hearer[]; blocked?: Hearer };

/// Everyone the words of a conversation can go to: those who are in it, then the companions who are not, whoever is usual there first and in the role they
/// usually have. The words are for whoever the person named, and until
/// they do for the ones they spoke to last. A choice stands until they change it, so nothing that happens meanwhile sends the words elsewhere. Whoever was `asked`
/// in already and is not there comes as what they were asked.
export function audienceOf({ rows, settings }: Pick<Screen, "rows" | "settings">, row: Row, named?: readonly string[], asked: readonly Called[] = []): Audience {
  const here = present(row), role = row.groups?.role ?? "", at = row.evidence.request?.place ?? {};
  const inside = here.map((seat): Hearer => {
    const gone = left(seat), { companion } = seat, back = gone && companion !== undefined && companionName(settings, companion) !== undefined;
    return { id: back ? joins(companion) : seat.row, name: calledIn(seat, settings), role: seat.role, companion, seat: back ? undefined : seat, why: hears(seat) || back ? undefined : label(seat.detail) ?? "" };
  });
  const outside = matesAt(settings, at).filter(({ id }) => !here.some(({ companion }) => companion === id))
    .map(({ id, name, regular }): Hearer => ({ id: joins(id), name, role: asked.find(({ companion }) => companion === id)?.role || (regular?.role ?? roleOf(rows, id, role)), companion: id, usual: !!regular }));
  const people = [...inside, ...outside];
  // Someone taken out of the settings before they joined stays in the line, so the words do not go to the others instead.
  for (const id of named ?? []) if (companionIn(id) && !people.some(one => one.id === id || one.companion === companionIn(id)))
    people.push({ id, name: ui(settings ? "companion.gone" : "companion"), role: "", companion: companionIn(id), why: ui(settings ? "companion.goneHelp" : "views.pending") });
  // Whoever is named by a session that is over, or by the companion they were before they joined, is found by who they are.
  const find = (id: string) => people.find(one => one.id === id) ?? people.find(({ companion }) => companion !== undefined && companion === (companionIn(id) ?? row.seats?.find(seat => seat.row === id)?.companion));
  const last = named ?? linesOf(rows, row).findLast(({ to }) => to)?.to, chosen = [...new Set(last?.flatMap(id => find(id) ?? []))];
  const all = inside.filter(({ seat }) => seat), everyone = !chosen.length || chosen.length === all.length && all.every(one => chosen.includes(one));
  const heard = everyone ? all.filter(({ why }) => why === undefined) : chosen;
  return { people, heard, chosen: everyone && heard.length === all.length ? [] : heard.map(({ id }) => id), blocked: heard.find(({ why }) => why !== undefined) };
}

/// Whether the box of this conversation says whom the words are for: there are several, or the person has named somebody.
export const several = (row: Row, named?: readonly string[]) => !!row.seats || open(row) && !!named?.some(id => id !== row.id);

/// The words of a box as they go out to some of a chat. Where nobody else is there and nobody was named, they go the way they always have.
export function tell(actions: Actions, screen: Pick<Screen, "rows" | "settings">, row: Row) {
  const { to, others } = actions.draft(row.id);
  if (!several(row, to)) return actions.run(row.id, row.version, "send");
  const { heard, blocked } = audienceOf(screen, row, to, others);
  if (blocked || !heard.length) return;
  return actions.address(row, { to: heard.flatMap(({ seat }) => seat?.row ?? []), bring: heard.flatMap(({ seat, companion, role }): Called[] => seat || !companion ? [] : [{ companion, role }]) });
}

/// Ends what those at work in a chat are doing. The others have nothing to end.
export function interrupt({ actions, read }: Pick<Store, "actions" | "read">, row: Row) {
  for (const seat of seatsOf(row)) if (seat.acts.includes("interrupt")) void actions.run(seat.row, read().rows.get(seat.row)?.version ?? row.version, "interrupt");
}

// A shared line has the same round in every session but may have different entry numbers there.
export function pendingFor(row: Row, said: Row) {
  const entry = said.evidence.entry;
  return entry && row.queue?.find(item => item.acts.includes("unsay") &&
    (entry.round === undefined ? item.number === entry.n : item.round === entry.round));
}

/// Whom a line was for, where it was not for everyone who was there when it was said. Whoever joined later was not left out of it.
export function forSome(rows: Rows, chat: Row, line: Row): ChatSeat[] {
  const there = chat.seats?.filter(({ row }) => (rows.get(row)?.since ?? "") <= line.since || line.to?.includes(row)) ?? [], some = there.filter(({ row }) => line.to?.includes(row));
  return line.to && some.length < there.length ? some : [];
}

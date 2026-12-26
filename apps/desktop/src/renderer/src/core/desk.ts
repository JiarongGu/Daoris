// Where the person is in the window, where they have been, and what can be done from every place.
import { createContext, use } from "react";
import type { ConversationListItem, ReadingPlace } from "@daoris/ui/conversation";
import { draftText, isBlank, type PromptDraft } from "@daoris/ui/prompt";
import { wantOf } from "./calls.ts";
import { keep, kept } from "./kept.ts";
import type { People } from "./people.ts";
import { call, now, readCast, type Choice, type Room, type Seat, type State, type Waiting } from "./store.ts";
import type { Say } from "./words.ts";

export type Stop =
  | { to: "start" | "home" | "inbox" | "members" }
  | { to: "room"; room: number; /** The line to stand at. */ entry?: string }
  | { to: "settings"; section?: string; /** The one of its kind that is open there. */ id?: number };

/** Whom a new conversation is with. A companion comes in a role, unless there is none yet; a role can come by itself. */
export interface Chosen { companion?: number | undefined; role?: number | undefined }
/** What new work begins with, beside its words. */
export interface Start { people: readonly Chosen[]; project?: number; folder?: string; name?: string; /** What the first of them is to run on, where that is not as its role says. */ choice?: Choice }

export interface Desk {
  at: Stop;
  go: (stop: Stop) => void;
  back?: () => void;
  forward?: () => void;
  start: Start;
  setStart: (start: Start) => void;
  /** Lets the person choose a folder, and begins there. */
  openFolder: () => void;
  search: () => void;
}
export const DeskContext = createContext<Desk | null>(null);
export const useDesk = () => use(DeskContext)!;

export const baseName = (path: string) => path.replace(/[\\/]+$/, "").split(/[\\/]/).at(-1) || path;
export const roomDraft = (room: number) => `room/${room}`;
export const setDraft = (id: string, draft: PromptDraft) => {
  const { [id]: _, ...rest } = kept("drafts");
  keep("drafts", isBlank(draft) ? rest : { ...rest, [id]: draft });
};
export const setPlace = (id: string, place: ReadingPlace) => keep("places", { ...kept("places"), [id]: place });

/** What a room is called: as the person named it, or what it is about, or how it began. */
export function titleOf(room: Room | undefined): string {
  const [line] = (room?.name ?? room?.title ?? (room?.first?.text || baseName(room?.first?.files?.[0] ?? ""))).trim().split("\n");
  return line!.length > 80 ? `${line!.slice(0, 80)}…` : line!;
}

export const waitsIn = (room: Room, waiting: readonly Waiting[]) => waiting.filter(({ from }) => room.seats.some(({ id }) => id === from));
export const isUnread = ({ last, read }: Room, person: number | undefined) => !!last && last.from !== person && last.seq > (read ?? 0);

/** When somebody whose accounts are used up goes on. */
export function heldUntil({ until }: NonNullable<Seat["waits"]>, say: Say) {
  if (until === null) return say.talk.waitsAny;
  const far = until - Date.now() > 86_400_000;
  return say.talk.waits(new Intl.DateTimeFormat(document.documentElement.lang, { hour: "2-digit", minute: "2-digit", ...far && { month: "short", day: "numeric" } }).format(until));
}

/** How a room stands. Where everybody at work in it waits for an account, `held` says until when. */
function standsAt({ seats, last }: Room, asked: boolean) {
  const working = seats.filter(({ since }) => since !== undefined), held = working.every(({ waits }) => waits) ? working[0]?.waits : undefined;
  return { state: asked ? "needs-you" as const : held ? "waiting" as const : working.length ? "running" as const : last?.failed ? "failed" as const : "idle" as const, held };
}

/** A room as a line of the list. */
export function itemOf(room: Room, { waiting, cast }: Pick<State, "waiting" | "cast">, people: People, drafts: Readonly<Record<string, PromptDraft>>, say: Say): ConversationListItem {
  const [asks] = waitsIn(room, waiting), draft = drafts[roomDraft(room.id)], { state, held } = standsAt(room, !!asks);
  return {
    id: String(room.id), title: titleOf(room), at: room.last?.at, project: room.project === undefined ? undefined : String(room.project), pinned: room.pinned, archived: room.archived,
    state, now: asks ? wantOf(asks, room.folder, say) : held ? heldUntil(held, say) : undefined, preview: room.last?.text, unread: isUnread(room, cast?.person) ? 1 : 0, draft: !!draft, draftText: draft && draftText(draft), participants: room.seats.map(people.seat),
  };
}

/** The first role and whoever it asks first. Where there are none yet they are made: one who does it, and one with another maker who checks it. */
async function teamOf(say: Say): Promise<Partial<Chosen>[]> {
  const { cast, accounts } = now(), [lead, second] = cast!.roles;
  if (lead) {
    const { askFirst } = lead;
    if (askFirst === undefined) return [{ role: lead.id }];
    return [{ role: lead.id }, cast!.roles.some(({ id }) => id === askFirst) ? { role: askFirst } : { companion: askFirst, role: second?.id ?? lead.id }];
  }
  const signedIn = accounts.filter(({ accounts }) => accounts.some(({ needsSignIn }) => !needsSignIn)).map(({ agent }) => agent), does = signedIn[0] ?? "claude";
  // In this order: the first role is the one who leads the next time too.
  const { id: write } = await call("role.add", { name: say.team.lead, work: say.team.leadWork, maker: does });
  // Whoever checks looks at files all the time. Where the maker's program can judge for itself what is only looking, nobody is asked.
  const checks = signedIn[1] ?? does, judges = now().makers.find(({ agent }) => agent === checks)?.permissions.includes("auto");
  const { id: check } = await call("role.add", { name: say.team.check, work: say.team.checkWork, maker: checks, ...judges && { permissions: "auto" } });
  await call("role.change", { id: write, askFirst: check });
  return [{ role: write }, { role: check }];
}

/** Opens a room and says the first words there. Where nobody was chosen the first of those present does it, and has the others to ask. */
export async function begin(text: string, files: readonly string[], { people, project, folder, name, choice }: Start, say: Say): Promise<number> {
  const { cast } = now();
  if (folder) project = cast!.projects.find(one => one.folder === folder)?.id ?? (await call("project.add", { name: baseName(folder), folder })).id;
  else if (name) project = (await call("project.add", { name })).id;
  const usual = cast!.projects.find(({ id }) => id === project)?.companions?.length, whole = people.every(({ role }) => role !== undefined);
  // A companion for whom there is no role yet comes in the first one.
  const team = people.length ? whole ? [] : await teamOf(say) : usual ? [] : await teamOf(say), asked = people.map(one => ({ ...one, role: one.role ?? team[0]!.role })), wanted = [...asked, ...asked.length ? team.slice(1) : team].map((one, at) => at ? one : { ...one, choice });
  const { id: room, seats } = await call("room.open", { project, ...wanted.length ? { seats: wanted } : {} });
  if (choice && !wanted.length) await call("room.choose", { seat: seats[0]!.id, ...choice });
  await call("room.say", { room, text, ...files.length && { files: [...files] }, ...asked.length && whole ? {} : { to: seats.slice(0, asked.length || 1).map(({ id }) => id) } });
  await readCast();
  return room;
}

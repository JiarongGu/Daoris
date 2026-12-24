import type { Permission, Row } from "../gen/views.ts";
import { agentName } from "./branches.ts";
import { groundOf, type Ground } from "./handing.ts";
import { named } from "./input.ts";
import { gistOf } from "./asked.ts";
import { standing, untilOf } from "./navigation.ts";
import { askRow } from "./press.ts";
import type { Rows, Screen } from "./store.ts";
import { family } from "./tasks.ts";
import { speakerOf } from "./circle.ts";
import type { Named } from "./regulars.ts";
import type { PlacedRole } from "./roles.ts";
import { companionName } from "./settings.ts";
import { waiting } from "./team.ts";
import { label, say, ui } from "./translate.ts";

/// What waits, in the same words on every line that names it: who wants what, for which work, and how it begins.
export type Wait = { title: string; about?: string; preview?: string };
const firstLine = (text?: string) => text?.split("\n").find(line => line.trim())?.trim();
const taskOf = (rows: Rows, row?: Row) => row?.within ? rows.get(row.within) : undefined;
/// What an agent works on, by the task it is part of, or by its own name when it was asked directly.
export const aboutOf = (rows: Rows, row?: Row) => {
  const task = taskOf(rows, row);
  return task ? ui("ask.task", { task: task.text ?? task.id }) : label(row?.title, row?.text);
};
function handover(card: Permission | undefined, rows: Rows) {
  if (card?.kind !== "act.reassign@1") return;
  const input = Object.fromEntries(named(card.input ?? "") || []);
  const session = rows.get("session/" + card.session);
  const work = input.task ? rows.get("task/" + input.task) : taskOf(rows, session);
  return { input, session, work };
}
/// The work an agent asks to take on, by the name the person knows it by: who would do it and as what, what that runs on where `roles` are known, and what goes
/// along. It says so where that is not what the person is talking with. Nothing for any other act.
export function takingOn(card: Permission, rows: Rows, settings?: Named, roles?: readonly PlacedRole[]): string | undefined {
  const change = handover(card, rows);
  if (!change || !change.input.task && !change.work) return;
  const { work, session, input: { task, companion, role: asked, text } } = change;
  const { request, resolved: now } = session?.evidence ?? {}, itself = !companion || companion === request?.companion;
  const role = asked ?? (itself ? request?.role : work?.task?.role), cast = roles?.find(({ name }) => name === role)?.cast;
  const other = cast && now && (cast.provider !== now.provider || cast.model && now.model && cast.model !== now.model);
  return [work?.text ?? task, !itself && (companionName(settings, companion) ?? companion), role && ui("unfinished.as", { role }),
    cast && (other ? ui("unfinished.otherModel", { agent: agentName(cast), now: agentName(now) }) : agentName(cast)), firstLine(text)].filter(Boolean).join(" · ");
}
/// Where the work is that a card asks to take on, for what its roles run on there.
export const askedAt = (card: Permission | undefined, rows: Rows): Ground | undefined => {
  const work = handover(card, rows)?.work;
  return work ? groundOf(work) : undefined;
};
export function cardWords(card: Permission, rows: Rows, settings?: Named): Wait {
  const session = rows.get("session/" + card.session), who = session?.named ?? session?.who ?? card.role ?? ui("ask.someone");
  return { title: ui("ask.wants", { who: who.split(" · ")[0]!, action: say(card.action) }), about: aboutOf(rows, session), preview: takingOn(card, rows, settings) ?? firstLine(card.input) };
}
export const rowWords = (row: Row, rows: Rows, settings?: Named): Wait => row.kind === "task"
  ? { title: label(row.detail) ?? standing(row), about: ui("ask.task", { task: row.text ?? row.id }), preview: untilOf(row) ?? firstLine(row.task?.result?.findings) }
  : { title: row.question ? ui("attention.asks", { who: speakerOf(row, settings) }) : standing(row), about: aboutOf(rows, row), preview: row.question && gistOf(row.question) };

/// What the desktop brings the person back for, and the place where it is settled.
export type Call = { place: string; title: string; text: string };

/// Calls the person once for each thing that comes to wait for them, and takes the call back when that is settled. It reads the list the window shows, so there is
/// nothing to call for that is not there too. Whether the person is looking already is the desktop's to say.
export function calling(call: (call?: Call) => void) {
  const told = new Set<string>();
  let opened = false, current: string | undefined;
  return (screen: Screen) => {
    const { rows, status, settings } = screen;
    if (!status) return;
    const { asks, waits } = waiting(screen), live = new Map<string, Permission | Row>([...asks.map(card => [askRow(card), card] as const), ...waits.map(row => [row.id, row] as const)]);
    // A card keeps its number for good, also when the host starts again. A row is one wait for as long as it says that it waits, also while a card stands over it.
    for (const id of told) if (!id.startsWith("ask/") && !live.has(id) && rows.get(id)?.signal !== "you") told.delete(id);
    const fresh = [...live].filter(([id]) => !told.has(id));
    for (const [id] of fresh) told.add(id);
    const seat = (item: Permission | Row) => "id" in item ? item.id : "session/" + item.session;
    const muted = (id: string) => [id, rows.get("sessions")?.children.find(entry => family(rows, entry).has(id))].some(entry => entry && rows.get(entry)?.navigation?.muted);
    // What waited when the window opened is on Home, before whoever opened it.
    const wanted = settings?.general.notifications !== false, next = !wanted ? undefined
      : fresh.find(([id, item]) => (opened || id.startsWith("ask/")) && !muted(seat(item)));
    opened ||= rows.has("attention");
    if (next) {
      const [id, item] = next, { title, about, preview } = "id" in item ? rowWords(item, rows, settings) : cardWords(item, rows, settings), others = live.size - 1;
      current = id;
      call({ place: rows.has(seat(item)) ? seat(item) : "home", title, text: [about, preview, others > 0 && ui("calling.more", { number: String(others) })].filter(Boolean).join("\n") });
    } else if (current && (!wanted || status.ready && !live.has(current))) {
      current = undefined;
      call();
    }
  };
}

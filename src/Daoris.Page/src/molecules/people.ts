import type { Participant, RunState } from "@daoris/ui/conversation";
import type { ChatSeat, Row, SettingsView, Words } from "../gen/views.ts";
import { calledIn, seatsOf } from "../core/circle.ts";
import type { Rows } from "../core/store.ts";
import { bearerOf, nameOf, type Stand } from "../core/team.ts";
import { lang, say, ui } from "../core/translate.ts";

const known = new Map<string, Participant>();
function one(id: string, make: () => Omit<Participant, "id">, as = id): Participant {
  const key = lang + "/" + as;
  if (!known.has(key)) known.set(key, { id, ...make() });
  return known.get(key)!;
}

/// The person in front of the window.
export const person = () => one("person", () => ({ kind: "person", name: ui("views.entry.message") }));

/// An agent by the one name its lines carry: the maker and model that ran, before that the ones cast, before that its role. The same name is the same
/// participant wherever it speaks, so a hand-over or a turn that ran as another model begins a new one.
export const agent = (name = ui("ask.someone")) => one("agent/" + name, () => {
  const [maker, ...model] = name.split(" · ");
  return model.length ? { kind: "agent", name: maker!, maker, model: model.join(" · ") } : { kind: "agent", name };
});

/// Someone in a chat, by the name the person knows them by, with what they are there as and the maker and model a line of theirs ran on. They stay the same
/// participant when their model changes, and when they are asked in again. A companion has a face of their own, which the window draws (`speaking.tsx`).
export function seated(seat: Pick<ChatSeat, "row" | "role" | "companion" | "named" | "who">, settings?: Pick<SettingsView, "companions">, who = seat.who) {
  const name = calledIn(seat, settings), id = "seat/" + (seat.companion ?? seat.row);
  return one(id, () => { const { maker, model } = who ? agent(who) : {}; return { kind: "agent", name, face: seat.companion, role: seat.role === name ? undefined : seat.role || undefined, maker: maker ?? who, model }; }, JSON.stringify([id, name, seat.role, who]));
}

/// The companion a conversation was opened with, whose every line it is. `who` is what one of them ran on.
export const companionIn = (row?: Row, settings?: Pick<SettingsView, "companions">, who = row?.who) =>
  row?.evidence.request?.companion ? seated({ ...seatsOf({ ...row, seats: undefined })[0]!, named: row.named }, settings, who) : undefined;

/// Who a conversation is with, wherever it is told of: that companion, or else the agent on it by its maker and model.
export const partner = (row: Row, settings?: Pick<SettingsView, "companions">) => companionIn(row, settings) ?? agent(nameOf(row));

/// Whoever has something that was given away, or would: that companion, or the agent on it, who goes by the role where that is what was asked.
export function taker(rows: Rows, part: Row, settings?: Pick<SettingsView, "companions">): Participant {
  const { exchange, task, groups } = part, who = bearerOf(rows, part), role = exchange?.role ?? groups?.role ?? task?.role, companion = exchange?.companion ?? task?.companion;
  if (!who) return companion ? seated({ row: part.id, role: role ?? "", companion }, settings) : agent(role ?? ui("ask.someone"));
  const own = partner(who, settings);
  return !exchange?.role || own.face ? own : one(own.id, () => ({ ...own, name: exchange.role! }), JSON.stringify(["role", own.id, exchange.role]));
}

/// The mark of work that was handed out, one for each way it can stand, wherever it is told.
const marks: Record<Stand, RunState> = { you: "needs-you", busy: "running", held: "waiting", open: "waiting", back: "done", lost: "failed" };
export const markOf = (stand: Stand) => marks[stand];

/// Someone named in words: the person, an agent, the console or a service.
export const speaker = (words: Words) => words.key === "views.entry.message" ? person()
  : words.key === "views.who" ? agent(words.args?.name) : one("other/" + JSON.stringify(words), () => ({ kind: "agent", name: say(words) }));

/// Who said a line. Another conversation is known by its agent while it is listed.
export function voiceOf(row: Row, rows: Rows) {
  if (row.voice === "person") return person();
  if (row.voice === "agent") return agent(row.who);
  const sender = row.words.key === "views.entry.session" ? rows.get("session/" + row.words.args?.name) : undefined;
  return sender?.who ? agent(sender.who) : speaker(row.words);
}

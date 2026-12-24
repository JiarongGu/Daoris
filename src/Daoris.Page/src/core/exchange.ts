import type { Exchange, Row } from "../gen/views.ts";
import { remembered, titled, type Visit } from "./navigation.ts";
import { over } from "./branches.ts";
import { matching } from "./settings.ts";
import { ui } from "./translate.ts";
import type { Rows } from "./store.ts";
import { family } from "./tasks.ts";

/// Choosing an existing conversation writes an editable request. It sends nothing on selection and does not copy the other conversation's words.
export function conversationsToAsk(rows: Rows, here: Row, query: string) {
  const matches = matching(query), own = new Set([here.id, ...here.seats?.map(seat => seat.row) ?? []]);
  return (rows.get("sessions")?.children ?? []).flatMap(id => {
    const row = rows.get(id);
    if (!row || row.kind !== "session" || own.has(id) || over(row) || !id.startsWith("session/")) return [];
    const label = titled(row, rows), number = id.slice("session/".length);
    if (query && !matches(label, row.named, ...remembered(row, rows))) return [];
    const detail = [...new Set([row.groups?.repository || row.groups?.workspace, row.named || row.who, row.groups?.role].filter(Boolean))].join(" · ");
    return [{ id, label, detail, icon: "chat" as const, hint: "#" + number, insert: ui("chat.askText", { number }) }];
  });
}

/// What one agent turned to another with: a question, or a part of its work for a helper (note 169). The host tells each as a row of its own, the same beside
/// the conversation it was asked in, beside the one that answers and beside a task.
type Turned = Row & { exchange: Exchange };
const exchangesIn = (rows: Rows): Turned[] => rows.get("exchanges")?.children.flatMap(id => { const row = rows.get(id); return row?.exchange ? [row as Turned] : []; }) ?? [];

/// Each of them by a line of a conversation it passed through: where it was asked, where it came in and where the answer came back.
export function turnsIn(rows: Rows) {
  const all = exchangesIn(rows), by = (key: "line" | "entry" | "reply") => new Map(all.flatMap(row => row.exchange[key] ? [[row.exchange[key], row] as const] : []));
  return { line: by("line"), entry: by("entry"), reply: by("reply") };
}

/// Those that came in from elsewhere, for whoever answers them here.
export const askedOf = (rows: Rows, own: ReadonlySet<string>) => exchangesIn(rows).filter(({ exchange: { to, by } }) => to !== undefined && own.has(to) && !own.has(by));

/// Direct replies for this conversation, including later questions in the same exchange.
export function repliesTo(rows: Rows, lead: Row) {
  const asking = new Set(lead.seats?.map(({ row }) => row) ?? [lead.id]);
  return exchangesIn(rows).filter(({ exchange }) => asking.has(exchange.by) && exchange.reply && exchange.returned?.length);
}

/// Everything a task, a conversation or somebody who was asked gave to others, in the order it went out: the parts of the work and what they were asked. What
/// was asked on the way to an answer, or after it, stands under that one.
export function givenBy(rows: Rows, lead: Row): Row[] {
  const below = lead.children.flatMap(id => rows.get(id) ?? []).filter(({ task, exchange }) => task || exchange);
  if (lead.exchange) return below;
  const own = new Set(lead.task ? lead.sessions?.filter(id => rows.get(id)?.within === lead.id) : lead.seats?.map(({ row }) => row) ?? [lead.id]);
  const inside = ({ exchange }: Row): boolean => {
    const above = rows.get(exchange?.after ?? exchange?.in ?? "");
    return !!above?.exchange && (own.has(above.exchange.by) || inside(above));
  };
  const asked = exchangesIn(rows).filter(row => own.has(row.exchange.by) && !inside(row));
  return asked.length ? [...below, ...asked].sort((a, b) => Date.parse(a.since) - Date.parse(b.since)) : below;
}

/// Whether this conversation was started to answer another one, or to help it. It stands where that was asked, and is nobody else on the work.
export const startedFor = (rows: Rows, row: Row) => rows.has("exchange/" + row.id.slice("session/".length));

/// Everyone who can hold this up with a question for the person: whoever works on any of it, and whoever has something it asked and has not answered yet, however
/// far down the line. It can be answered from here, wherever they work.
export function heldBy(rows: Rows, id: string): ReadonlySet<string> {
  const found = family(rows, id), open = exchangesIn(rows).filter(({ section }) => section !== "earlier");
  for (let size = 0; size < found.size;) {
    size = found.size;
    for (const { exchange: { by, to } } of open) if (to !== undefined && found.has(by)) found.add(to);
  }
  return found;
}

/// Goes to where something that was given away is: the part's own page, or the line it came in on where somebody has it.
export function leadTo(rows: Rows, visit: Visit, id: string) {
  const { to, entry } = rows.get(id)?.exchange ?? {};
  if (to) visit(to, undefined, entry ? { row: entry } : undefined);
  else if (rows.has(id) && !rows.get(id)!.exchange) visit(id);
}

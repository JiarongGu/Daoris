import type { Participant } from "@daoris/ui/conversation";
import { RelayDialog, type RelayDialogProps, type RelayItem, type RelayPanelProps, type RelayWay } from "@daoris/ui/operations";
import type { PressReply, Row } from "../gen/views.ts";
import { agentName, begin } from "../core/branches.ts";
import { lessonsOf, scopeOf } from "../core/context.ts";
import type { Visit } from "../core/navigation.ts";
import { ask, handOut, press, toldOf } from "../core/pressing.ts";
import { useQuery } from "../core/query.ts";
import { openChoosing, subjectAt } from "../core/choosing.ts";
import { apart, closeRelay, followersOf, heldFrom, relayingAt, relaysOf, wayOf } from "../core/relaying.ts";
import { stands, tuned, tuning } from "../core/running.ts";
import type { Rows, Store } from "../core/store.ts";
import { pressLabel, say, ui } from "../core/translate.ts";
import { locationOf } from "../core/overview.ts";
import { part } from "../core/view.ts";
import { standingOf } from "../molecules/account.tsx";
import { companionIn } from "../molecules/people.ts";

type Part = { store: Store; row: Row; /** The page it stands on: this conversation's own, or that of the chat it is in. */ page: string };
export type Ways = { /** Goes to a line of the conversation. */ go: (line: string) => void; visit: Visit; /** The last line another conversation can go on from. */ end?: number };

/// Whoever it is before and after: the companion, or the role an agent works in. The model is told beside them, as it is what changes.
export function stayingAs(row: Row, settings: ReturnType<Store["read"]>["settings"]): Participant {
  const who = companionIn(row, settings), role = row.groups?.role || row.evidence.request?.role || ui("agent");
  return who ? { ...who, maker: undefined, model: undefined } : { id: "role/" + role, kind: "agent", name: role };
}

/// The model at work, by the name its own lines carry. While the next one is still being asked nobody is, and one that never ran has only its role.
function workingIn(rows: Rows, row: Row) {
  const { who, detail, groups, evidence: { resolved } } = row;
  return detail?.key.startsWith("views.relay.") && !tuning(rows, row) ? undefined : who && who !== groups?.role ? who : agentName(resolved ?? {}) || undefined;
}

/// What the window tells of one conversation, each part from where it is on record: who stays, who comes next as its role names them, what goes along and what
/// does not, and every relay there was. `reply` is the settings as they are read at its place.
export function relayOf({ store, row, page }: Part, reply: PressReply | undefined, { go, visit, end }: Ways): RelayPanelProps {
  const { rows, settings } = store.read(), { request, resolved } = row.evidence, who = stayingAs(row, settings), role = request?.role ?? "", view = reply?.settings;
  const away = (then: () => void) => () => { closeRelay(store); then(); };
  const task = row.within ? rows.get(row.within) : undefined, { carried, unplaced } = lessonsOf(row, task), lessons = carried.length + unplaced.length;
  const folder = locationOf(row, task).at?.name, hand = page === row.id ? handOut(store, row) : undefined, parts = row.children.length, context = away(() => store.choosePane({ tab: "context" }));
  const keeps: RelayItem[] = [
    who.face ? { id: "who", icon: "person", label: ui("relay.keep.who", { who: who.name }), detail: ui("relay.keep.who.how", { role }) } : { id: "who", icon: "person", label: ui("relay.keep.role", { role: who.name }), detail: ui("relay.keep.role.how") },
    { id: "talk", icon: "chat", label: ui("relay.keep.talk"), detail: ui("relay.keep.talk.how"), onOpen: context },
    ...folder ? [{ id: "files", icon: "folder" as const, label: folder === ui("rail.sessionFolder") ? folder : ui("relay.keep.files", { folder }), detail: ui("relay.keep.files.how"), onOpen: away(() => store.choosePane({ tab: "file" })) }] : [],
    ...lessons ? [{ id: "lessons", icon: "bookmark" as const, label: ui("relay.keep.lessons", { number: String(lessons) }), onOpen: context }] : [],
    ...parts ? [{ id: "parts", icon: "share" as const, label: ui("relay.keep.parts", { number: String(parts) }), detail: ui("relay.keep.parts.how") }] : [],
  ];
  const leaves: RelayItem[] = [
    { id: "thoughts", icon: "circleDashed", label: ui("relay.leave.thoughts"), detail: ui("relay.leave.thoughts.how") },
    { id: "setup", icon: "puzzle", label: ui("relay.leave.setup"), detail: ui("relay.leave.setup.how"), onOpen: context },
    { id: "quota", icon: "clock", label: ui("relay.leave.quota"), detail: ui("relay.leave.quota.how") },
  ];
  const next = view && followersOf(view, rows, row).map(({ cast, state, account }, i) => ({ id: String(i), name: [agentName(cast), cast.effort].filter(Boolean).join(" · "), state,
    detail: state !== "off" ? undefined : !account ? ui("accounts.noneReady") : account.problem ? say(account.problem) : account.phase === "signedIn" ? undefined : standingOf(account).words }));
  // An effort is no model that took over. The conversation tells of it.
  const steps = relaysOf(rows, page, row.id).filter(({ line }) => { const move = rows.get(line)?.evidence.move; return !tuned(move?.from, move?.to); }).map(({ line, at, words, detail, failed }) => {
    const { state, from = ui("agent"), to = ui("agent") } = wayOf(detail), { move } = rows.get(line)?.evidence ?? {}, [left, asked] = state === "failed" ? apart(move?.to, move?.from) : apart(move?.from, move?.to);
    return { id: line, state, from: [from, ...left].join(" · "), to: [to, ...asked].join(" · "), at, detail: state === "failed" ? say(detail) : [say(words), failed].filter(Boolean).join(" · "), onOpen: away(() => go(line)) };
  });
  const ways: RelayWay[] = [
    { id: "pick", icon: "swap" as const, label: ui("relay.way.pick"), detail: ui("relay.way.pick.how"), onSelect: away(() => openChoosing(store, row.id)) },
    ...end !== undefined && page === row.id ? [{ id: "branch", icon: "branch" as const, label: ui("relay.way.branch"), detail: ui("relay.way.branch.how"), onSelect: away(() => begin(store, row.id, { entry: end })) }] : [],
    ...hand ? [{ id: "split", icon: "share" as const, label: ui("relay.way.split"), detail: ui("relay.way.split.how", { who: who.name }), onSelect: away(hand.run) }] : [],
    ...role ? [{ id: "order", icon: "settings" as const, label: ui(next?.length === 0 ? "relay.way.first" : "relay.way.order"), detail: ui("relay.way.order.how", { role }),
      onSelect: away(() => { void store.editor.visit("roles", { key: role, ...scopeOf(row) }); visit("settings"); }) }] : [],
  ];
  const now = workingIn(rows, row);
  return { who, now, said: stands(rows, row), next, unread: reply && !view ? reply.refusal ? toldOf(reply.refusal) : ui("relay.unread") : undefined, keeps, leaves, steps, ways };
}

function Window({ store, row, page, ways }: Part & { ways: Ways }) {
  const { rows } = store.read(), version = rows.get("settings")?.version ?? 0, held = heldFrom(store, row);
  const reply = useQuery(() => store.actions.query("settings", version, "read", scopeOf(row)), [store, row.id], { revalidate: version });
  const stop = (): RelayDialogProps["first"] => ({ label: pressLabel("interrupt"), run: async () => { await press(store.actions, { row: row.id, version: row.version, verb: "interrupt" }); } });
  return <RelayDialog open onOpenChange={open => { if (!open) closeRelay(store); }} panel={relayOf({ store, row, page }, reply, ways)}
    blocked={held?.why} first={held?.running ? stop() : undefined} onRelay={() => ask(store, row, "move")} />;
}

/// The order a role names and what comes of it: who stays, who comes next, what goes along and what really happened, with the press that asks the next in line.
/// It is a step on from the list a model is picked from. In a chat of several it is about one of them.
export const Relaying = part(function Relaying({ store, place, ...ways }: { store: Store; place: string } & Ways) {
  const row = subjectAt(store.read().rows, place, relayingAt(store));
  return row?.evidence.request && <Window key={row.id} store={store} row={row} page={place} ways={ways} />;
});

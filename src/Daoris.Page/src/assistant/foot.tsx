import { useState, type RefObject } from "react";
import { ContextGauge, type ContextAside, type ContextCompaction } from "@daoris/ui/context";
import { TextButton } from "@daoris/ui/foundation";
import { useLimitLines, type LimitLine } from "@daoris/ui/operations";
import { FootLine, PromptChip, RunRoster, RunSwitch, type PromptEditorHandle } from "@daoris/ui/prompt";
import type { ContextReply, Row } from "../gen/views.ts";
import { draftOf as branchOf, over } from "../core/branches.ts";
import { choosingAt, inUse, openChoosing, readAccounts, readingAccounts, sameModel } from "../core/choosing.ts";
import { calledIn, present } from "../core/circle.ts";
import { compactingOf, contextOf, fillingOf, lessonsOf, lookAt, type Filling } from "../core/context.ts";
import { locationOf, modelOf, seatOf } from "../core/overview.ts";
import { controls } from "../core/press.ts";
import { compact } from "../core/pressing.ts";
import { useQuery } from "../core/query.ts";
import { changing, coming, effortOf, facing, picks, seatRow, stands, tuned, tuning } from "../core/running.ts";
import type { Store } from "../core/store.ts";
import { say, ui } from "../core/translate.ts";
import { accountOf, readingOf } from "../core/usage.ts";
import { part } from "../core/view.ts";
import { limitsOf } from "../molecules/account.tsx";
import { cutsOf, detailOf, windowLines } from "../molecules/filling.ts";
import { optionOf, pickName, useProviders } from "../molecules/models.ts";
import { seated } from "../molecules/people.ts";
import { ranNote, strayNote, tuneNote } from "../molecules/switching.ts";

/// What the agent was given before it began, in a few words, and the way to read, correct and add to it.
function Carrying({ store, session }: { store: Store; session: Row }) {
  const task = session.within ? store.read().rows.get(session.within) : undefined, open = store.pane()?.tab === "context";
  const { carried, unplaced, later } = lessonsOf(session, task), files = task?.task?.materials.length ?? 0, lessons = carried.length + unplaced.length;
  const parts = [
    files && ui(files === 1 ? "context.has.file" : "context.has.files", { number: String(files) }),
    lessons && ui(lessons === 1 ? "context.has.lesson" : "context.has.lessons", { number: String(lessons) }),
    later.length && ui("context.has.later", { number: String(later.length) }),
  ].filter(Boolean);
  return <TextButton tone="neutral" data-command="context" aria-expanded={open} onClick={() => store.choosePane(open ? undefined : { tab: "context" })}>{[ui("inspect.context"), ...parts].join(" · ")}</TextButton>;
}

/// Where compacting stands, as the panel beside the model tells it.
export function compactionOf(row: Row): ContextCompaction | undefined {
  const made = compactingOf(row);
  return made && { state: made.stage === "turn" || made.stage === "limit" ? "waiting" : made.stage, text: say(made.state), detail: made.failed, before: made.before, after: made.after };
}

function asidesOf(limits: LimitLine[], { evidence: { resolved } }: Row, reading?: Filling, reply?: ContextReply): ContextAside[] {
  const cuts = cutsOf(reply);
  return [
    { id: "model", title: ui("model"), lines: windowLines(reading) },
    // The pane has them all. The number says when some are left out here.
    { id: "cuts", title: ui("context.fill.cuts") + (cuts.length > 3 ? " · " + cuts.length : ""), lines: cuts.slice(0, 3) },
    { id: "quota", title: ui("context.quota") + " · " + (resolved?.account ?? ui("usage.default")), lines: limits },
  ];
}

/// Everyone in a chat of several with the model each is on and what comes for them. Picking one opens the list for them. `on` are those the words in the box are for.
function Roster({ store, chat, on }: { store: Store; chat: Row; on?: Row }) {
  const { rows, settings } = store.read(), people = present(chat).flatMap(seat => { const row = seatRow(rows, chat, seat.row); return row ? [{ seat, row, who: seated(seat, settings) }] : []; });
  const names = people.map(({ seat, row, who }) => {
    const now = inUse(rows, row), next = coming(store, row), ran = modelOf(rows, row);
    return { who, now: [optionOf(rows, { ...now, model: ran.provider ? ran.name : now.model }).name || calledIn(seat, settings), now.effort].filter(Boolean).join(" · "), next: next && (tuned(now, next.cast) ? effortOf(next.cast) : pickName(rows, next.cast, now)),
      caution: next ? undefined : strayNote(store, row), unavailable: picks(row) ? undefined : stands(rows, row) ?? "" };
  });
  const at = on && people.find(({ row }) => row.id === on.id)?.who.id;
  return <RunRoster label={ui("choose.several", { number: String(people.length) })} seats={names} on={at ? [at] : undefined}
    onPick={id => { const one = people.find(({ who }) => who.id === id); if (one) openChoosing(store, one.row.id); }}>{at ? undefined : ui("choose.several", { number: String(people.length) })}</RunRoster>;
}

/// Who is at work here and how deep it thinks, each to be changed where it stands (note 195). The list of models is a window of its own; an effort is one of a few,
/// so it is picked in place. While a change waits or is under way, what it changes is named by what comes. Where the last reply ran at another effort than the one
/// chosen, the effort says so (note 202).
function Switch({ store, row, chat, editor }: { store: Store; row: Row; chat?: Row; editor: RefObject<PromptEditorHandle | null> }) {
  const { rows, settings } = store.read(), now = inUse(rows, row), next = coming(store, row), to = next?.cast ?? now, relays = !!changing(rows, row) && !tuning(rows, row);
  const [picking, pick] = useState(false), providers = useProviders(store, row, picking);
  // The one that ran is named, also where a wider name was asked for. Until the next one has run, only the name it was asked by is known.
  const ran = relays ? undefined : modelOf(rows, row), name = optionOf(rows, { ...now, model: ran?.provider ? ran.name : now.model }).name, who = chat && calledIn(chat.seats!.find(seat => seat.row === row.id)!, settings);
  return <RunSwitch label={who ? ui("choose.title", { who }) : ui("choose.group")} name={name} next={next && { name: sameModel(next.cast, now) ? name : optionOf(rows, next.cast).name, arriving: !next.waits }} hint={changing(rows, row) ? stands(rows, row) : ui("choose.hint")}
    open={choosingAt(store) === row.id} onOpen={() => openChoosing(store, row.id)} lead={chat && <Roster store={store} chat={chat} on={row} />}
    effort={{ efforts: [], model: optionOf(rows, to, providers), value: to.effort, now: now.effort, busy: readingAccounts(store), onOpenChange: open => { pick(open); if (open) void readAccounts(store); },
      strayed: strayNote(store, row), note: picking && (next && !sameModel(next.cast, now) ? undefined : <>{tuneNote(store, row)} {ranNote(store, row)}</>),
      onChange: effort => { store.choosing.take(row.id, { ...to, effort }); editor.current?.focus("end"); } }} />;
}

/// The line under a conversation: where it works, what its agent was given, how full its window is, and apart from that who is at work. It stands there with or
/// without a box to write in, so one that has ended still tells. What fills the window is asked for once the panel is opened. In a chat of several each has a window
/// and a model of their own, so it tells those of the one the words are for, and with more than one it only names them all.
export const Foot = part(function Foot({ store, place, editor }: { store: Store; place: string; editor: RefObject<PromptEditorHandle | null> }) {
  const screen = store.read(), { rows, status } = screen, page = rows.get(place)!, row = facing(store, page), of = row ?? page, { request, resolved } = of.evidence;
  const [open, show] = useState(false), [again, retry] = useState(0);
  const reading = store.glean("fill/" + of.id, ({ rows }) => readingOf(rows, of.id, of.circle));
  const reply = useQuery(() => open && request ? contextOf(store, request.session) : undefined, [store, of.id, status?.stream, again, open], { revalidate: of.version });
  // Both what is left and how long until it is whole again go on changing while the panel is open.
  const account = open && resolved ? accountOf(rows.get("accounts")?.providers, resolved) : undefined, limits = useLimitLines(account ? limitsOf(account) : []);
  // The words for a new direction have a line of their own.
  if (store.actions.draft(branchOf(place)).from) return null;
  const model = modelOf(rows, of).name, seat = seatOf(rows, of), failed = reply?.refusal, made = of.compaction, relays = !!of.detail?.key.startsWith("views.relay.") && !tuning(rows, of);
  const detail = reply && !failed ? fillingOf(reading, reply, made) : undefined;
  // One that has ended keeps the model it ended with beside its window.
  const switches = row && model && picks(row), several = !!page.seats && page.seats.some(({ row }) => rows.get(row)?.evidence.resolved);
  const { at, name, branch } = locationOf(page, page.within ? rows.get(page.within) : undefined);
  if (!name && !branch && !request && !model) return null;
  const look = () => { if (page.seats && row) lookAt(store, page, row.id); store.choosePane({ tab: "context" }); };
  return <FootLine end={<>
    {request && <Carrying store={store} session={page} />}
    {/* Another model has no window here before it takes over, and the one before has left its own. A change of effort keeps both. */}
    {row && model && !relays && <ContextGauge name={switches ? undefined : [model, resolved?.effort].filter(Boolean).join(" · ")} usage={detailOf(fillingOf(reading, undefined, made))} detail={detailOf(detail, reply)}
      open={open} onOpenChange={show} status={failed ? "error" : open && request && !reply ? "loading" : "ready"} error={failed && [say(failed.words), failed.text].filter(Boolean).join(" ")}
      onRetry={() => retry(again + 1)} asides={open ? asidesOf(limits, of, detail, reply) : []}
      onCompact={controls(of, status?.asks).header.includes("compact") ? () => compact(store, of) : undefined} compaction={compactionOf(of)} onDetails={request && look} />}
    {switches ? <Switch store={store} row={row} chat={page.seats && page} editor={editor} /> : several && <Roster store={store} chat={page} />}
  </>}>
    {at ? <PromptChip icon="folder" data-command="work-folder" folds title={ui("branch.folder", { folder: at.path })}
      onClick={() => store.choosePane({ tab: "file" })}>{name}</PromptChip> : name}
    {branch && <PromptChip icon="branch" folds title={ui("tasks.branch") + " · " + branch}
      onClick={() => store.choosePane({ tab: "changes" })}>{branch}</PromptChip>}
    {seat?.site && <PromptChip icon="monitor" folds title={ui("accounts.site") + " · " + seat.system}
      onClick={() => store.choosePane({ tab: "work" })}>{seat.system}</PromptChip>}
  </FootLine>;
});

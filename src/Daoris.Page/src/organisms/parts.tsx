import { Fragment, useState } from "react";
import { RailRow, RailRows, RailSection } from "@daoris/ui/context";
import { ConversationStateMark } from "@daoris/ui/conversation";
import { previewText } from "@daoris/ui/documents";
import { Button as Press, IconButton } from "@daoris/ui/foundation";
import type { Row } from "../gen/views.ts";
import type { Store } from "../core/store.ts";
import { family } from "../core/tasks.ts";
import { givenBy, leadTo } from "../core/exchange.ts";
import { accountOf, tally } from "../core/handing.ts";
import type { Visit } from "../core/navigation.ts";
import { gistOf } from "../core/outputs.ts";
import { seatsOf } from "../core/overview.ts";
import { after, bearerOf, canStart, isOut, standOf, team } from "../core/team.ts";
import { label, pressLabel, ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Text } from "../atoms/text.tsx";
import { Age, Time } from "../atoms/time.tsx";
import { markOf } from "../molecules/people.ts";
import { Feedback } from "../molecules/press.tsx";
import { said, useStepIn } from "./team.tsx";

type Tree = { store: Store; visit: Visit; folds: ReadonlyMap<string, boolean>; fold: (id: string, open: boolean) => void; /** Where someone runs, once that tells them from the others. */ system: (session?: Row) => string | undefined };

// A part begins with one press, as the task itself does. What else can be done with it stands on its own page.
const start = (store: Store, part: Row) => void store.tasks.run(part.id, part.version, "claim", {});

// One line for a part or a question: its mark, where it is done, since when it stands so or until when, who has it and what it waits for. Below, what else there is to know now: what came back, why nothing
// did, or what it waits for besides. What came out of it begins behind the line that counts it, and is out while any of it is, as the parts of a part always are.
function Part({ part, trail, tree }: { part: Row; trail: readonly string[]; tree: Tree }) {
  const { store, visit, folds, fold, system } = tree, { rows, settings, place: here } = store.read(), { exchange } = part, account = accountOf(rows, part, rows.get(trail.at(-1)!), settings);
  const { stand, who, name, role, words, until, last, place } = account, own = who?.id === here, step = useStepIn(isOut(stand) && !own ? who : undefined, { store, visit }), enter = step.button("xs");
  const below = givenBy(rows, part), open = below.length > 0 && (folds.get(part.id) ?? (!exchange || below.some(one => isOut(standOf(rows, one))))), subject = label(part.title, part.text) ?? part.id;
  const title = exchange && name ? said(name, role !== name && role)! : subject;
  const thread = exchange && below.length > 0 && below.every(child => child.exchange?.after === part.id);
  const toggle = exchange ? open ? "asked.collapse" : "asked.expand" : open ? "tasks.collapse" : "tasks.expand";
  const waits = after(rows, part).filter(({ text }) => text !== part.detail?.args?.task), named = who && part.detail?.args?.who === who.who;
  // The words name whoever has it where that is what they are about.
  const told = said(!exchange && !named && name, exchange?.after && ui("asked.follow"), system(who), words), ready = canStart(part);
  const more = said(waits.length > 0 && ui("parts.after", { tasks: waits.map(task => task.text).join(" · ") }), isOut(stand) && !own && who?.queue?.length && ui("team.queued", { number: String(who.queue.length) }))
    ?? (isOut(stand) && !exchange ? undefined : previewText(last ?? (exchange ? part.latest || subject : part.task?.result && gistOf(part.task.result)) ?? ""));
  return <RailRow command={part.id} onOpen={exchange && !exchange.to ? undefined : () => leadTo(rows, visit, part.id)} label={title} detail={place} hint={[subject, said(role !== name && role, name), place, said(words, until)].filter(Boolean).join("\n")}
    figure={until || (stand === "busy" && who ? <Age iso={exchange ? part.since : who.since} /> : <Time brief iso={part.quiet ?? part.ended ?? part.at} />)} mark={<ConversationStateMark state={markOf(stand)} size={16} label />}
    disclosure={below.length ? { expanded: open, said: thread ? said(ui("asked.follow"), tally(rows, part))! : tally(rows, part), label: ui(toggle, { name: title }), change: expanded => fold(part.id, expanded) } : undefined}
    description={<Box as="span" data-page-slot="">
      <Box as="span" data-item-line=""><Text tone={stand === "you" ? "attention" : "state"}>{told}</Text></Box>
      {more && <Text tone="preview">{more}</Text>}
    </Box>}
    acting={ready || !!step.panel} actions={[ready && <IconButton key="claim" size="xs" icon="play" disabled={store.actions.busy(part.id, "claim")}
      label={pressLabel("claim") + " · " + title} onClick={() => start(store, part)} />, enter && <Fragment key="step">{enter}</Fragment>]}>
    <Feedback actions={store.actions} row={part.id} names={["claim"]} />
    {step.panel}
    {open && <Box role="group" label={title}><Branch row={part} trail={trail} tree={tree} /></Box>}
  </RailRow>;
}

// The latest answers stay in sight. In a long conversation the ones before them wait behind one line, so what is still out is never below them.
const answers = 3;
function Branch({ row, trail, tree }: { row: Row; trail: readonly string[]; tree: Tree }) {
  const { rows } = tree.store.read(), path = [...trail, row.id], all = givenBy(rows, row).filter(({ id }) => !path.includes(id));
  const over = all.filter(part => part.exchange && !isOut(standOf(rows, part))), before = over.length > answers + 1 ? over.slice(0, -answers) : [], shown = all.filter(part => !before.includes(part));
  return <RailRows most={shown.length} more={ui("asked.earlier", { number: String(before.length) })}>{[...shown, ...before].map(part => <Part key={part.id} part={part} trail={path} tree={tree} />)}</RailRows>;
}

/// What a request or a conversation gave to others: the parts it was split into and what its agents asked, each under the one it came from and in the order they
/// went out. The person can step in with whoever has one, or start it, without leaving. The arrow keys walk the lines, right opens one that has something under it and left closes it.
export function Parts({ row, store, visit }: { row: Row; store: Store; visit: Visit }) {
  const { rows } = store.read(), all = givenBy(rows, row);
  const [folds, turn] = useState<ReadonlyMap<string, boolean>>(new Map());
  if (!all.length) return null;
  const ready = all.filter(canStart), fold = (id: string, open: boolean) => turn(before => new Map(before).set(id, open));
  const system = seatsOf(rows, [...team(rows, row.id).map(member => member.row), ...all.flatMap(part => part.exchange && bearerOf(rows, part) || [])]);
  const asks = all.some(({ exchange, signal }) => exchange && signal === "you") || [...family(rows, row.id)].some(id => id !== row.id && id.startsWith("task/") && rows.get(id)?.signal === "you");
  return <RailSection id="rail/parts" title={ui(all.some(({ exchange }) => exchange) ? "asked.title" : "request.parts")} count={tally(rows, row)} needed={asks}
    actions={ready.length > 1 && <Press size="xs" variant="ghost" onClick={() => ready.forEach(part => start(store, part))}>{ui("parts.startAll", { number: String(ready.length) })}</Press>}>
    <Branch row={row} trail={[]} tree={{ store, visit, folds, fold, system }} />
  </RailSection>;
}

import { useLayoutEffect, useRef, useState } from "react";
import { RailRow, RailRows, RailSection } from "@daoris/ui/context";
import { ParticipantMark } from "@daoris/ui/conversation";
import { previewText } from "@daoris/ui/documents";
import { Button as Press, IconButton } from "@daoris/ui/foundation";
import { Segmented } from "@daoris/ui/forms";
import { CrewLine, type Participant } from "@daoris/ui/operations";
import { PromptComposer } from "@daoris/ui/prompt";
import type { Row } from "../gen/views.ts";
import { agentName } from "../core/branches.ts";
import { callsOf, companionAt } from "../core/circle.ts";
import { elsewhere } from "../core/handing.ts";
import type { Rows, Store } from "../core/store.ts";
import { composing } from "../core/keys.ts";
import { untilOf, type Visit } from "../core/navigation.ts";
import { address } from "../core/opening.ts";
import { seatsOf } from "../core/overview.ts";
import { controls } from "../core/press.ts";
import { held, offersOf, talkOf } from "../core/pressing.ts";
import { count, crews, dutyOf, handedBy, holds, nameOf, relay, roster, turnOf, turns, type Member, type Standing } from "../core/team.ts";
import { label, pressLabel, say, took, ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Paragraph, Text } from "../atoms/text.tsx";
import { Age, Time } from "../atoms/time.tsx";
import { Notices, useDraft } from "../molecules/answering.tsx";
import { Entry } from "../molecules/entry.tsx";
import { Fold } from "../molecules/facts.tsx";
import { agent, partner } from "../molecules/people.ts";
import "./team.css";

type Props = { store: Store; visit: Visit };

// A member by its role, with the maker that would take its next work.
function memberOf({ role, runs, cast }: Standing): Participant {
  return { ...agent(agentName(runs ?? cast ?? {}) || role), name: role };
}
type Named = Parameters<typeof callsOf>[1];
const known = (row: Row, settings: Named) => companionAt(row, settings) ?? [row.groups?.role, nameOf(row)].filter(Boolean).join(" · ");

// What the person can do with one agent without leaving the page they read. The words are the conversation's own draft and every act is one the
// conversation offers, so both places always agree on what is typed and what may be done.
function StepIn({ row, store, visit, close }: Props & { row: Row; close: () => void }) {
  const { actions } = store, { status, refusal, settings } = store.read(), talk = talkOf(store, row), offers = offersOf(store, row);
  const panel = useRef<HTMLElement>(null), shared = useDraft(store, row.id, undefined, row), who = callsOf(row, settings);
  const running = controls(row, status?.asks).composer.includes("interrupt");
  // The box takes the focus by itself. Without one the first act has it.
  useLayoutEffect(() => { if (!talk) panel.current?.querySelector("button")?.focus(); }, []);
  return <Box region="step-in" data-page-slot="" layout="stack" reference={panel} role="group" label={ui("team.stepInto", { who })}
    onKeyDown={event => {
      if (event.key !== "Escape" || event.defaultPrevented || composing(event)) return;
      event.stopPropagation();
      close();
    }}>
    {row.latest && <Paragraph tone="soft" lines clamp>{row.latest}</Paragraph>}
    {talk ? <PromptComposer variant="compact" autoFocus draft={shared.draft} onDraftChange={shared.onDraftChange} attachments={shared.attachments} quotes={shared.quotes}
      attach={shared.attach} quote={shared.quote} onFiles={shared.onFiles} onLongText={shared.onLongText} label={ui("team.tell", { who })} placeholder={ui("team.tell", { who })} foot={ui("team.tellHint")}
      notice={<Notices actions={actions} settings={settings} rows={[row.id]} visit={visit} />} blocked={held(actions, row.id, "send")}
      activity={!status?.ready || refusal ? "offline" : running ? actions.busy(row.id, "interrupt") ? "stopping" : "running" : "idle"}
      whileRunning="queue" alternate="queue" send={{ ways: ["queue"] }} escapeStops={false}
      onSubmit={() => talk.send()} onStop={running ? () => void actions.run(row.id, row.version, "interrupt") : undefined} />
      : <><Notices actions={actions} settings={settings} rows={[row.id]} visit={visit} /><Text tone="soft">{ui("team.notNow")}</Text></>}
    {offers.length > 0 && <Box layout="toolbar">
      {offers.map(({ verb, danger, busy, opens, run }) => <Press key={verb} size="sm" variant="outline" tone={danger ? "danger" : "neutral"} busy={busy} data-command={verb} onClick={opens ? () => visit(row.id, verb) : run}>{pressLabel(verb)}</Press>)}
    </Box>}
  </Box>;
}

// Where the agent got its work from, when another one had it or asked for it.
function origin(rows: Rows, row: Row, settings: Named) {
  const from = handedBy(rows, row), other = from && rows.get(from.id);
  return other && ui(from.how === "called" ? "team.called" : "team.took", { who: known(other, settings) });
}

/// The way into one agent's work from a line about it: the button on the line and, once pressed, what can be done below. An agent that waits for an answer
/// has its question on the page already, so nothing here takes the same words a second time. A chat of several is spoken to on its own page, where it says whom
/// the words are for.
export function useStepIn(row: Row | undefined, { store, visit }: Props) {
  const [open, show] = useState(false), toggle = useRef<HTMLButtonElement>(null);
  const { header, composer } = row && turnOf(row) !== "you" && !row.seats ? controls(row, store.read().status?.asks) : { header: [], composer: [] }, offered = header.length + composer.length > 0 && row;
  const close = () => {
    show(false);
    toggle.current?.focus();
  };
  return {
    button: (size: "xs" | "sm") => offered && <IconButton ref={toggle} size={size} icon="chat" label={ui("team.stepInto", { who: callsOf(offered, store.read().settings) })} aria-expanded={open} onClick={() => show(!open)} />,
    panel: offered && open && <StepIn row={offered} store={store} visit={visit} close={close} />,
  };
}

/// One agent at one piece of work, among all that a member of the team is on. The line leads to its conversation, and beside it the person can step in.
function Seat({ member, own, store, visit }: Props & { member: Member; own?: boolean }) {
  const { row, turn, task } = member, { rows, settings } = store.read(), step = useStepIn(row, { store, visit });
  const who = partner(row, settings), duty = dutyOf(rows, row), work = own ? row.within && rows.get(row.within)?.text || row.text : task?.text;
  return <Box region="seat">
    <CrewLine who={own ? who : { ...who, name: row.groups?.role || who.name }} turn={turn === "back" ? "done" : turn} tag={duty && say({ key: "team.duty." + duty })}
      said={said(label(row.detail), untilOf(row))}
      at={turn === "busy" ? row.since : row.quiet ?? row.at} hint={ui("attention.conversation")} onPress={() => visit(row.id)}
      lines={[work, origin(rows, row, settings), !!row.queue?.length && ui("team.queued", { number: String(row.queue.length) })]}
      acts={step.button("sm")} />
    {step.panel}
  </Box>;
}

export const said = (...words: (string | false | 0 | undefined)[]) => words.filter(Boolean).join(" · ") || undefined;
const face = (row: Row, settings: Named, state?: "running" | "waiting") => <ParticipantMark who={partner(row, settings)} size={20} state={state} />;

/// In the overview only unfinished work needs a note. The full list pairs each assignment with its latest words.
function Mate({ member, current, store, visit, expanded, system }: Props & { member: Member; current?: boolean; expanded?: boolean; /** Where it runs, once that tells it from the others. */ system?: string }) {
  const { row, turn, task } = member, { rows, place, settings } = store.read(), step = useStepIn(row, { store, visit });
  const here = rows.get(place), where = task && here && elsewhere(task, here);
  const role = row.groups?.role, who = nameOf(row), called = companionAt(row, settings), duty = dutyOf(rows, row), state = label(row.detail), stands = turn === "you" || turn === "held" || row.signal === "fail";
  return <RailRow mark={face(row, settings, turn === "busy" ? "running" : turn === "you" ? "waiting" : undefined)} label={called || role || who} current={current}
    detail={said(stands && state, where, duty && say({ key: "team.duty." + duty }), system, called ? role : role && who)} tone={turn === "you" ? "warning" : row.signal === "fail" ? "danger" : undefined}
    figure={<Age iso={turn === "busy" ? row.since : row.quiet ?? row.at} />} hint={[said(called, role, who), system, where, state, origin(rows, row, settings)].filter(Boolean).join("\n")}
    description={expanded && task?.text}
    note={said(expanded ? row.latest && row.latest !== task?.text && previewText(row.latest) : turn !== "back" && task?.text,
      turn !== "back" && untilOf(row), turn !== "back" && row.queue?.length && ui("team.queued", { number: String(row.queue.length) }))}
    onOpen={() => visit(row.id)} actions={!current && step.button("xs")} acting={!!step.panel}>{!current && step.panel}</RailRow>;
}

/// Those on one piece of work: who waits for the person, who is at work and who is held, each with what the person can do about it now. Whoever is
/// through waits behind one line, except the one whose page this is.
export function People({ members, current, store, visit, expanded = false }: Props & { members: readonly Member[]; current?: string; expanded?: boolean }) {
  const present = members.filter(({ row, turn }) => turn !== "back" || row.id === current), back = members.filter(member => !present.includes(member));
  const system = seatsOf(store.read().rows, members.map(({ row }) => row));
  return members.length > 0 && <RailSection id="rail/team" title={ui("team.title")} count={members.length} needed={members.some(({ row, turn }) => turn === "you" && row.id !== current)}
    summary={said(...turns.map(turn => count(present, turn) > 0 && say({ key: "team.count." + turn, args: { number: String(count(present, turn)) } })))}>
    <RailRows most={expanded ? members.length : present.length} more={ui("team.back", { number: String(back.length) })}>
      {[...present, ...back].map(member => <Mate key={member.row.id} member={member} current={member.row.id === current} store={store} visit={visit} expanded={expanded} system={system(member.row)} />)}
    </RailRows>
  </RailSection>;
}

const legTones = { done: undefined, now: "accent", next: undefined, returned: "warning", failed: "danger" } as const;

/// Once a task has been in more than one agent's hands: whose, in their order, and what each handed on.
export function Relay({ row, store, visit }: Props & { row: Row }) {
  const { rows, settings } = store.read(), legs = relay(rows, row.id), system = seatsOf(rows, legs.flatMap(({ row }) => row ?? []));
  return (legs.length > 1 || legs[0]?.moved || !!legs[0]?.helpers?.length) && <RailSection id="rail/relay" title={ui("team.relay")} count={legs.length}>
    <RailRows ordered>{legs.map(({ row: held, role, state, words, moved, helpers }) => {
      const companion = held && companionAt(held, settings);
      return <RailRow key={held?.id ?? "next"} state={state} tone={legTones[state]}
        icon="person" mark={held && face(held, settings)} label={companion || role || held && nameOf(held) || ui("ask.someone")} detail={said(companion && role, label(words), system(held), role && held && nameOf(held))}
        figure={held && (state === "now" ? <Age iso={held.since} /> : <Time brief iso={held.at} />)}
        hint={said(companion, role, held && nameOf(held), system(held), label(words), held && state !== "now" && took(held.since, held.at))}
        note={said(label(moved), helpers?.length && ui("team.assisted", { who: helpers.join(", ") }))}
        onOpen={() => held ? visit(held.id) : visit(row.id, "claim")} />;
    })}</RailRows>
  </RailSection>;
}

/// Why a task stands still while nobody asks the person anything: what is waited for, until when, and the way to it. The lines of its parts say it of them.
export function Holds({ row, store, visit }: Props & { row: Row }) {
  const held = holds(store.read().rows, row.id);
  return held.length > 0 && <RailSection id="rail/holds" title={ui("team.holds")} count={held.length} needed><RailRows>
    {held.map(({ words, who, text, until, next, target }, i) => <RailRow key={i} icon="clock" label={said(say(words), who)} tone="warning" command={target}
      hint={target && ui(target.startsWith("task/") ? "attention.task" : "attention.conversation")} figure={next ? <>{ui("tasks.retryAt")} <Time brief iso={next} /></> : until && <Time brief iso={until} />}
      note={text} onOpen={target ? () => visit(target) : undefined} />)}
  </RailRows></RailSection>;
}

/// How a team stands, in figures: only the ones that say something.
export function Tally({ members }: { members: readonly Member[] }) {
  return turns.map(turn => {
    const number = count(members, turn);
    return number > 0 && <Text key={turn} tone={turn === "you" ? "attention" : turn === "busy" ? "live" : "state"}>
      {say({ key: "team.count." + turn, args: { number: String(number) } })}
    </Text>;
  });
}

const shown = 6;

/// One member of the team, whatever it is on: the makers behind its role, how it stands and how much it has in hand. Opened, it leads to each piece of
/// work, to what waits for it and what it finished, and to where it is set up.
function Post({ standing, open, turn, store, visit }: Props & { standing: Standing; open: boolean; turn: () => void }) {
  const { role, known, duty, reaches, cast, next, runs, members, back, waiting } = standing;
  const [all, show] = useState(false);
  const load = { ...Object.fromEntries(turns.map(turn => [turn === "back" ? "done" : turn, turn === "back" ? back.length : count(members, turn)])), waiting: waiting.length };
  const away = cast && runs !== cast && agentName(cast);
  return <Box as="section" region="member" label={role}>
    <CrewLine who={memberOf(standing)} turn={standing.turn} load={load} open={open} onPress={turn}
      lines={[duty ?? (known ? undefined : ui("team.unset")), away && (runs ? ui("team.standsIn", { who: agentName(runs), whom: away }) : ui("branch.unready", { agent: away }))]}
      acts={standing.turn !== "off" && <IconButton size="sm" icon="compose" label={ui("team.give", { role })} onClick={() => {
        address(store, role);
        visit("home", "compose");
      }} />} />
    {open && <Box region="member-work" layout="stack">
      {members.length > 0 && <Box>{members.map(member => <Seat key={member.row.id} own member={member} store={store} visit={visit} />)}</Box>}
      {waiting.length > 0 && <Box as="section" label={ui("team.waiting")}>
        <Text tone="caption">{ui("team.waiting")}</Text>
        {waiting.map(row => <Button key={row.id} variant="ghost" full title={ui("attention.task")} onClick={() => visit(row.id)}><Entry row={row} /></Button>)}
      </Box>}
      {back.length > 0 && <Fold summary={ui("team.back", { number: String(back.length) })}>
        {(all ? back : back.slice(0, shown)).map(member => <Seat key={member.row.id} own member={member} store={store} visit={visit} />)}
        {back.length > shown && <Press size="sm" variant="ghost" aria-expanded={all} onClick={() => show(!all)}>{all ? ui("show.less") : ui("home.all", { number: String(back.length) })}</Press>}
      </Fold>}
      {next.length > 0 && <Text tone="caption">{ui("team.next", { who: next.map(agentName).join(" → ") })}</Text>}
      {reaches.length > 0 && <Text tone="caption">{ui("team.hands", { who: reaches.join(" · ") })}</Text>}
      <Box layout="toolbar">
        <Press size="sm" variant="outline" icon="settings" onClick={() => visit("settings", known ? "role/" + role : "roles")}>{ui("team.setUp")}</Press>
        {!!away && <Press size="sm" variant="outline" onClick={() => visit("settings", "accounts")}>{ui("accounts.manage")}</Press>}
      </Box>
    </Box>}
  </Box>;
}

// Everyone at work under the request it works for. A conversation of its own is its agent, so it has no line above it.
function ByWork({ store, visit }: Props) {
  const all = crews(store.read().rows);
  if (!all.length) return <Text tone="soft">{ui("team.idle")}</Text>;
  return <Box layout="stack">{all.map(({ entry, members }) => <Box key={entry.id} as="section" region="crew" edge="top" label={label(entry.title, entry.text)}>
    {entry.kind === "task" && <Button variant="ghost" full title={ui("attention.task")} onClick={() => visit(entry.id)}>
      <Box as="span" region="crew-title"><Text tone="title">{entry.text}</Text><Text tone="state">{label(entry.detail)}</Text></Box>
    </Button>}
    {members.map(member => <Seat key={member.row.id} member={member} store={store} visit={visit} />)}
  </Box>)}</Box>;
}

/// The whole team, by its members or by the work it is on. How it is listed and who is open stay for as long as the window, so a look at a conversation
/// comes back to the same line.
export function Everyone({ store, visit }: Props) {
  const { actions } = store, { rows, settings } = store.read(), { key: by = "member", role: open } = actions.draft("monitor");
  const all = roster(rows, settings);
  return <Box layout="stack">
    <Box layout="split">
      <Segmented size="sm" aria-label={ui("team.by")} value={by} onValueChange={key => actions.edit("monitor", { key })}
        options={(["member", "work"] as const).map(value => ({ value, label: ui(`team.by.${value}`) }))} />
      <Press size="sm" variant="ghost" icon="settings" onClick={() => visit("settings", "roles")}>{ui("team.manage")}</Press>
    </Box>
    {by === "work" ? <ByWork store={store} visit={visit} />
      : all.length ? <Box>{all.map(standing => <Post key={standing.role} standing={standing} open={open === standing.role} store={store} visit={visit}
        turn={() => actions.edit("monitor", { role: open === standing.role ? undefined : standing.role })} />)}</Box>
      : <Text tone="soft">{ui("team.nobody")}</Text>}
  </Box>;
}

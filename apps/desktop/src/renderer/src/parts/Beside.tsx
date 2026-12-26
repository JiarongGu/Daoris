// What stands beside a conversation while the person wants it there: how far it has got, what came of it and who is on it, or one thing
// that was made, to be read.
import { useEffect, useMemo, useState } from "react";
import { previewText } from "@daoris/documents";
import { ContextRail, RailRow, RailRows, RailSection } from "@daoris/ui/context";
import { ConversationStateMark, ParticipantMark, PlanList, TeamPanel } from "@daoris/ui/conversation";
import { Duration, IconButton, Segments } from "@daoris/ui/foundation";
import { useWorkspace } from "@daoris/ui/navigation";
import { OutputDesk, useOutputs } from "@daoris/ui/outputs";
import { RecipientPicker } from "@daoris/ui/prompt";
import { answerOf, gistOf } from "../core/calls.ts";
import { useDesk, waitsIn } from "../core/desk.ts";
import { useKept } from "../core/kept.ts";
import { usePeople } from "../core/people.ts";
import { stepsIn } from "../core/steps.ts";
import { bridge, call, useStore, type Room } from "../core/store.ts";
import { useSay } from "../core/words.ts";
import { useRecipients } from "./Directory.tsx";

function Overview({ room }: { room: Room }) {
  const all = useSay(), say = all.overview, people = usePeople(), { go } = useDesk(), [closed, fold] = useKept("rail"), { items, made, open } = useOutputs(), { companions, roles } = useRecipients(), sessions = useStore(state => state.sessions);
  const talk = useStore(state => state.talks[room.id]), project = useStore(state => state.cast?.projects.find(({ id }) => id === room.project)), waiting = useStore(state => state.waiting), asks = new Set(waitsIn(room, waiting).map(({ from }) => from)), cast = useStore(state => state.cast)!;
  const [bringing, bring] = useState(false), others = [...companions, ...roles].filter(({ who }) => !room.seats.some(seat => people.seat(seat).id === who.id)), who = new Map(room.seats.map(seat => [seat.id, people.seat(seat)]));
  const plans = useMemo(() => room.seats.flatMap(({ id, session, since }) => { const plan = stepsIn(sessions[session ?? ""]).map(step => since === undefined && step.state === "running" ? { ...step, state: "idle" as const } : step); return plan.length ? { id, plan } : []; }), [room.seats, sessions]);
  const tasks = items.filter(({ background }) => background).toReversed();
  return <ContextRail label={say.title} closed={closed} onClosedChange={fold}>
    {plans.map(({ id, plan }) => <RailSection key={id} id={`plan/${id}`} title={plans.length > 1 ? `${say.steps} · ${who.get(id)!.name}` : say.steps} count={`${plan.filter(({ state }) => state === "done").length}/${plan.length}`}><PlanList className="beside-plan" plan={plan} size="sm" /></RailSection>)}
    {tasks.length > 0 && <RailSection id="tasks" title={say.tasks} count={tasks.length}><RailRows most={4}>
      {tasks.map(({ id, title, now, state, startedAt, endedAt }) => <RailRow key={id} mark={<ConversationStateMark state={state === "gone" ? "failed" : state} />} label={title} detail={state === "running" ? now : undefined} figure={startedAt !== undefined && <Duration since={startedAt} until={endedAt} />} onOpen={() => open(id)} />)}
    </RailRows></RailSection>}
    {made.length > 0 && <RailSection id="made" title={say.made} count={made.length}><RailRows most={4}>
      {made.toReversed().map(({ item }) => <RailRow key={item.id} icon="file" label={item.title} detail={item.place === item.title ? undefined : item.place} hint={item.place} onOpen={() => open(item.id)} />)}
    </RailRows></RailSection>}
    <RailSection id="people" title={say.people} count={room.seats.length} needed={asks.size > 0} actions={others.length > 0 && <RecipientPicker people={others} value={[]} everyone={say.bring} everyoneIcon="plus" label={say.bring} open={bringing} onOpenChange={bring}
      onChange={([id]) => { const mate = companions.find(({ who }) => who.id === id), role = roles.find(({ who }) => who.id === id)?.role ?? cast.roles[0]?.id; if (role !== undefined && id) void call("room.bring", { room: room.id, companion: mate?.companion, role }); }} />}>
      <TeamPanel className="beside-team" heading={false} members={room.seats.map(seat => ({ id: String(seat.id), who: who.get(seat.id)!, state: asks.has(seat.id) ? "needs-you" : seat.waits ? "waiting" : seat.since === undefined ? "idle" : "running", since: seat.since,
        latest: previewText(talk?.said.findLast(({ from }) => from === seat.id)?.text ?? "", 200) }))} onSay={(seat, text) => call("room.say", { room: room.id, text, to: [Number(seat)] })} onStop={seat => call("room.stop", { seat: Number(seat) })} />
    </RailSection>
    {!!talk?.asked.length && <RailSection id="asked" title={say.asked} count={talk.asked.length}><RailRows most={4}>
      {talk.asked.toReversed().map(({ seq, from, to, text, leave, at, until, answer }) => <RailRow key={seq} mark={who.get(to) && <ParticipantMark who={who.get(to)!} size="xs" state={until === undefined ? "running" : undefined} />} label={who.get(to)?.name} detail={gistOf({ text, leave }, room.folder, all)} note={answer && previewText(answerOf({ answer, leave }, all)!, 160)} hint={[who.get(from)?.name, text].join("\n")} figure={<Duration since={at} until={until} />} onOpen={() => go({ to: "room", room: room.id, entry: `asked-${seq}` })} />)}
    </RailRows></RailSection>}
    <RailSection id="place" title={say.place}><RailRows>
      <RailRow icon="folder" label={project?.name ?? say.ownFolder} detail={project && (project.folder ?? say.noFolder)} hint={room.folder} onOpen={() => void bridge.open(room.folder)} />
    </RailRows></RailSection>
  </ContextRail>;
}

export function Beside({ room }: { room: Room }) {
  const say = useSay().talk, { inspector } = useWorkspace()!, [, stay] = useKept("beside"), { view: { placement }, place } = useOutputs(), files = placement === "side", close = () => inspector.setOpen(false);
  // Once the side is closed nothing is open in it: the same thing can be opened again, and the side opens on the overview.
  useEffect(() => { if (files && !inspector.open) place("closed"); }, [files, inspector.open, place]);
  return <div className="beside">
    <header><Segments size="sm" label={say.beside} value={files ? "files" : "overview"} onChange={tab => { if (tab === "files") return place("side"); if (!inspector.over) stay(true); place("closed"); }} options={[{ value: "overview", label: say.overview }, { value: "files", label: say.files }]} /><IconButton size="sm" icon="close" label={say.closeBeside} onClick={close} /></header>
    <div className="beside-room">{files ? <OutputDesk onLeave={close} /> : <Overview room={room} />}</div>
  </div>;
}

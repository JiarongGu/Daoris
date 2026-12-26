// What stands beside a conversation: where it works, who is on it and what they asked one another, or what they made.
import { useState } from "react";
import { ContextRail, RailRow, RailRows, RailSection } from "@daoris/ui/context";
import { ParticipantMark, TeamPanel } from "@daoris/ui/conversation";
import { Duration, IconButton, Segments } from "@daoris/ui/foundation";
import { useWorkspace } from "@daoris/ui/navigation";
import { OutputDesk, useOutputs } from "@daoris/ui/outputs";
import { RecipientPicker } from "@daoris/ui/prompt";
import { answerOf, gistOf } from "../core/calls.ts";
import { useDesk, waitsIn } from "../core/desk.ts";
import { useKept } from "../core/kept.ts";
import { usePeople } from "../core/people.ts";
import { bridge, call, useStore, type Room } from "../core/store.ts";
import { useSay } from "../core/words.ts";
import { useRecipients } from "./Directory.tsx";

function Overview({ room }: { room: Room }) {
  const all = useSay(), say = all.overview, people = usePeople(), { go } = useDesk(), [closed, fold] = useKept("rail"), { made, open } = useOutputs(), { companions, roles } = useRecipients();
  const talk = useStore(state => state.talks[room.id]), project = useStore(state => state.cast?.projects.find(({ id }) => id === room.project)), waiting = useStore(state => state.waiting), asks = new Set(waitsIn(room, waiting).map(({ from }) => from)), cast = useStore(state => state.cast)!;
  const [bringing, bring] = useState(false), others = [...companions, ...roles].filter(({ who }) => !room.seats.some(seat => people.seat(seat).id === who.id)), who = new Map(room.seats.map(seat => [seat.id, people.seat(seat)]));
  return <ContextRail label={say.place} closed={closed} onClosedChange={fold}>
    <RailSection id="place" title={say.place}><RailRows>
      <RailRow icon="folder" label={project?.name ?? say.ownFolder} detail={project && (project.folder ?? say.noFolder)} hint={room.folder} onOpen={() => void bridge.open(room.folder)} />
      {room.seats.map(seat => { const { id, maker, model, name } = people.seat(seat); return <RailRow key={seat.id} icon="sparkle" label={model ?? maker ?? name} detail={[model && maker, name].filter(Boolean).join(" · ")} onOpen={() => go({ to: "settings", section: "roles", id: seat.role })} state={id} />; })}
    </RailRows></RailSection>
    {made.length > 0 && <RailSection id="made" title={say.made} count={made.length}><RailRows most={4}>
      {made.toReversed().map(({ item }) => <RailRow key={item.id} icon="file" label={item.title} detail={item.place} onOpen={() => open(item.id)} />)}
    </RailRows></RailSection>}
    <RailSection id="people" title={say.people} count={room.seats.length} needed={asks.size > 0} actions={others.length > 0 && <RecipientPicker people={others} value={[]} everyone={say.bring} everyoneIcon="plus" label={say.bring} open={bringing} onOpenChange={bring}
      onChange={([id]) => { const mate = companions.find(({ who }) => who.id === id), role = roles.find(({ who }) => who.id === id)?.role ?? cast.roles[0]?.id; if (role !== undefined && id) void call("room.bring", { room: room.id, companion: mate?.companion, role }); }} />}>
      <TeamPanel className="beside-team" heading={false} members={room.seats.map(seat => ({ id: String(seat.id), who: who.get(seat.id)!, state: asks.has(seat.id) ? "needs-you" : seat.waits ? "waiting" : seat.since === undefined ? "idle" : "running", since: seat.since,
        latest: talk?.said.findLast(({ from }) => from === seat.id)?.text.slice(0, 200) }))} onSay={(seat, text) => call("room.say", { room: room.id, text, to: [Number(seat)] })} onStop={seat => call("room.stop", { seat: Number(seat) })} />
    </RailSection>
    {!!talk?.asked.length && <RailSection id="asked" title={say.asked} count={talk.asked.length}><RailRows most={4}>
      {talk.asked.toReversed().map(({ seq, from, to, text, leave, at, until, answer }) => <RailRow key={seq} mark={who.get(to) && <ParticipantMark who={who.get(to)!} size="xs" state={until === undefined ? "running" : undefined} />} label={who.get(to)?.name} detail={gistOf({ text, leave }, room.folder, all)} note={answerOf({ answer, leave }, all)?.slice(0, 160)} hint={[who.get(from)?.name, text].join("\n")} figure={<Duration since={at} until={until} />} onOpen={() => go({ to: "room", room: room.id, entry: `asked-${seq}` })} />)}
    </RailRows></RailSection>}
  </ContextRail>;
}

export function Beside({ room }: { room: Room }) {
  const say = useSay().talk, { inspector } = useWorkspace()!, { view: { placement }, place } = useOutputs(), files = placement === "side", close = <IconButton size="sm" icon="close" label={say.beside} onClick={() => inspector.setOpen(false)} />;
  return <div className="beside">
    <header><Segments size="sm" label={say.beside} value={files ? "files" : "overview"} onChange={tab => place(tab === "files" ? "side" : "closed")} options={[{ value: "overview", label: say.overview }, { value: "files", label: say.files }]} />{close}</header>
    <div className="beside-room">{files ? <OutputDesk onLeave={() => place("closed")} /> : <Overview room={room} />}</div>
  </div>;
}

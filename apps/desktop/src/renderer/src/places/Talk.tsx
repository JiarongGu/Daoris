// A conversation: what was said and done, what waits for the person, and the box to speak in.
import { useEffect, useMemo, useRef, useState, type RefObject } from "react";
import { ActivityBar, Conversation, ConversationEmpty, ConversationFind, ConversationFlow, ConversationHeader, ConversationOutline, useConversationFind, useConversationSettings, useReadingPlace, type ConversationEntry, type ConversationFlowHandle, type ReadingPlace } from "@daoris/ui/conversation";
import { Button, IconButton, useToast } from "@daoris/ui/foundation";
import { useWorkspace } from "@daoris/ui/navigation";
import { outputOfCall, OutputTasks, useOutputs } from "@daoris/ui/outputs";
import { PromptChip, RecipientPicker, type PromptEditorHandle, type QueuedPrompt } from "@daoris/ui/prompt";
import { heldUntil, isUnread, roomDraft, setDraft, setPlace, titleOf, useDesk, waitsIn } from "../core/desk.ts";
import { giveFiles } from "../core/files.ts";
import { kept, useKept } from "../core/kept.ts";
import { usePeople } from "../core/people.ts";
import { fillingOf, runsOf, type Runs } from "../core/running.ts";
import { stepsIn } from "../core/steps.ts";
import { bridge, call, useStore, type Room, type Seat } from "../core/store.ts";
import { doing, lineId } from "../core/talk.ts";
import { useSay } from "../core/words.ts";
import { Box } from "../parts/Box.tsx";
import { WaitingCard } from "../parts/Waiting.tsx";

/** The one line that says what goes on now, over the box. */
function AtWork({ seat, folder }: { seat: Seat; folder: string }) {
  const say = useSay(), { words } = useConversationSettings(), people = usePeople(), rows = useStore(state => state.sessions[seat.session ?? ""]), { waits } = seat;
  const now = useMemo(() => waits ? heldUntil(waits, say) : doing(rows, folder, say, words), [waits, rows, folder, say, words]), plan = useMemo(() => stepsIn(rows), [rows]);
  return <ActivityBar activity={{ id: String(seat.id), who: people.seat(seat), state: waits ? "waiting" : "running", now, startedAt: seat.since, plan }} />;
}

export function Talk({ room, entries, flow, entry }: { room: Room; entries: ConversationEntry[]; flow: RefObject<ConversationFlowHandle | null>; entry?: string }) {
  const say = useSay(), people = usePeople(), { go } = useDesk(), { sidebar, inspector } = useWorkspace()!, { items, open, place, made } = useOutputs();
  const waiting = useStore(state => state.waiting), person = useStore(state => state.cast?.person), projects = useStore(state => state.cast?.projects), roles = useStore(state => state.cast?.roles), talk = useStore(state => state.talks[room.id]);
  const [drafts] = useKept("drafts"), id = String(room.id), draftId = roomDraft(room.id), draft = drafts[draftId], editor = useRef<PromptEditorHandle>(null), finding = useConversationFind(flow);
  const [places] = useState(() => new Map<string, ReadingPlace>(Object.entries(kept("places")))), folds = useReadingPlace(flow, id, { ready: !!talk, skip: !!entry, places, onRest: (at, id) => setPlace(id, at) });
  const working = room.seats.filter(({ since }) => since !== undefined), [first, ...later] = waitsIn(room, waiting), project = projects?.find(one => one.id === room.project);
  // One that waits for a colleague's answer does nothing itself. What the colleague does is what goes on.
  const busy = working.filter(seat => !talk?.asked.some(({ from, to, until }) => from === seat.id && until === undefined && working.some(({ id }) => id === to)));

  const toast = useToast();

  // What was new when the person came is marked, and with that they have seen it.
  const [unread] = useState(() => isUnread(room, person) ? talkFrom(room) : undefined);
  function talkFrom({ read = 0 }: Room) { return read; }
  const unreadFrom = unread === undefined ? undefined : talk?.said.find(line => line.seq > unread && line.from !== person)?.seq;
  useEffect(() => {
    const see = () => { if (document.hasFocus() && isUnread(room, person)) void call("room.change", { id: room.id, read: room.last!.seq }); };
    see();
    window.addEventListener("focus", see);
    return () => window.removeEventListener("focus", see);
  }, [room, person]);
  useEffect(() => {
    if (!talk) return;
    const frame = requestAnimationFrame(() => { if (entry) flow.current?.toEntry(entry, { mark: true, focus: true }); else editor.current?.focus("end"); });
    return () => cancelAnimationFrame(frame);
  }, [entry, !talk, flow]);

  // Spoken to one of several, one goes on speaking to that one.
  const spoken = talk?.said.findLast(line => line.from === person)?.to, [chosen, choose] = useState<number[]>(), to = chosen ?? spoken?.filter(id => room.seats.some(seat => seat.id === id)) ?? [];
  const recipients = useMemo(() => room.seats.map(seat => ({ who: people.seat(seat), seat: seat.id })), [room.seats, people]);
  const aims = to.length ? room.seats.filter(({ id }) => to.includes(id)) : room.seats, aim = aims.length === 1 ? aims[0] : undefined;
  const run = useStore(state => state.runs[aim?.session ?? ""]), rows = useStore(state => state.sessions[aim?.session ?? ""]), runs = aim && runsOf(roles?.find(({ id }) => id === aim.role), aim.choice, run), filling = useMemo(() => fillingOf(rows, run, say), [rows, run, say]);
  /** What one runs on until its turn is over, where something else was chosen in the middle of it. */
  const [was, note] = useState<{ seat: number; since: number; runs: Runs }>(), still = aim && was?.seat === aim.id && was.since === aim.since ? was.runs : undefined;
  const send = async (text: string, files: readonly string[], how: string) => { await call("room.say", { room: room.id, text, later: how === "queue", ...files.length && { files: [...files] }, ...to.length && { to } }); flow.current?.toLatest(); };
  const queue = room.queue?.map(({ id, text, at, to, files }): QueuedPrompt => ({ id, text, at, attachments: files?.length, state: working.length ? "waiting" : "held", to: to?.length === 1 && room.seats.length > 1 ? recipients.find(({ seat }) => seat === to[0])?.who : undefined }));
  const takeBack = async (id: string) => {
    const { was } = await call("room.takeBack", { room: room.id, id });
    if (!was) return;
    setDraft(draftId, [[was.text, ...draft?.length ? ["\n"] : []].join(""), ...draft ?? []]);
    giveFiles(draftId, was.files ?? []);
    // It goes to whom it was for.
    choose([...was.to ?? []]);
    editor.current?.focus("end");
  };
  const show = (call: string | undefined, target: string) => { const item = call && outputOfCall(items, call); if (item) open(item.id, target); };

  return <div className="talk" onKeyDown={finding.onKeyDown}>
    <Conversation header={
      <ConversationHeader title={titleOf(room)} people={room.seats.map(people.seat)} onRename={name => call("room.change", { id: room.id, name })}
        description={project?.name}
        menu={[
          { id: "folder", label: say.talk.folder, icon: "folderOpen", onSelect: () => void bridge.open(room.folder) },
          { id: "unread", label: say.talk.unread, icon: "circleDot", disabled: !room.last, onSelect: () => { void call("room.change", { id: room.id, read: 0 }); go({ to: "home" }); } }, { type: "separator" },
          { id: "archive", label: room.archived ? say.talk.unarchive : say.talk.archive, icon: "archive", onSelect: () => { void call("room.change", { id: room.id, archived: !room.archived }); if (!room.archived) go({ to: "home" }); } },
        ]}>
        <IconButton size="sm" icon="search" label={say.talk.search} shortcut="Mod+F" pressed={finding.open} onClick={() => finding.show()} />
        {made.length > 0 && <Button size="sm" variant="ghost" icon="layers" onClick={() => place("side")}>{say.talk.results} {made.length}</Button>}
        <IconButton size="sm" icon="panelRight" label={say.talk.beside} shortcut="Mod+Shift+B" pressed={inspector.open} onClick={inspector.toggle} />
      </ConversationHeader>}
      dock={<>
        <OutputTasks />
        {!first && busy.map(seat => <AtWork key={seat.id} seat={seat} folder={room.folder} />)}
        <Box key={room.id} draftId={draftId} editorRef={editor} placeholder={say.talk.placeholder} run={runs} still={still} choice={aim?.choice} who={aim?.name} filling={filling}
          onRun={choice => { if (aim?.since !== undefined && !still) note({ seat: aim.id, since: aim.since, runs: runs! }); void call("room.choose", { ...choice, seat: aim!.id }).catch((error: Error) => toast.show({ title: error.message, tone: "danger" })); }}
          activity={working.length ? "running" : "idle"} send={{ ways: ["queue", "steer"] }} onStop={() => Promise.all(working.map(({ id }) => call("room.stop", { seat: id })))}
          queue={queue && { items: queue, onEdit: takeBack, onRemove: id => call("room.takeBack", { room: room.id, id }), onSendNow: id => call("room.sayNow", { room: room.id, id }) }}
          request={first && <WaitingCard key={first.seq} wait={first} more={later.length} drafted={!!draft} overComposer />} requestKey={first && String(first.seq)}
          end={room.seats.length > 1 && <RecipientPicker people={recipients} everyone={say.talk.everyone} value={to.flatMap(id => recipients.find(one => one.seat === id)?.who.id ?? [])} onChange={ids => { choose(ids.flatMap(id => recipients.find(({ who }) => who.id === id)?.seat ?? [])); editor.current?.focus("end"); }} />}
          footer={project && <PromptChip icon="folder" folds onClick={() => go({ to: "settings", section: "projects", id: project.id })}>{project.name}</PromptChip>}
          onSend={send} />
      </>}>
      <ConversationFlow key={room.id} ref={flow} entries={entries} loading={!talk} folds={folds} together={room.seats.length > 1} unreadFrom={unreadFrom === undefined ? undefined : lineId(unreadFrom)}
        onOpenTarget={(target, call) => show(call, target)} onOpenChange={(path, call) => show(call, path)} onOpenAttachment={({ id }) => void bridge.open(id)}
        empty={<ConversationEmpty title={say.talk.empty} />}>
        {finding.open && <ConversationFind {...finding.bar} entries={entries} />}
        {!sidebar.over && <ConversationOutline flow={flow} entries={entries} />}
      </ConversationFlow>
    </Conversation>
  </div>;
}

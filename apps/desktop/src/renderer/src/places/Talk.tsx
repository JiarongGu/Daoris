// A conversation: what was said and done, what waits for the person, and the box to speak in.
import { useEffect, useMemo, useRef, useState, type RefObject } from "react";
import { ActivityBar, Conversation, ConversationEmpty, ConversationFind, ConversationFlow, ConversationHeader, ConversationOutline, useConversationFind, useReadingPlace, type ConversationEntry, type ConversationFlowHandle, type ReadingPlace } from "@daoris/ui/conversation";
import { Button, IconButton } from "@daoris/ui/foundation";
import { useWorkspace } from "@daoris/ui/navigation";
import { outputOfCall, useOutputs } from "@daoris/ui/outputs";
import { PromptChip, PromptComposer, RecipientPicker, type PromptEditorHandle } from "@daoris/ui/prompt";
import { isUnread, roomDraft, setDraft, setPlace, titleOf, useDesk, waitsIn } from "../core/desk.ts";
import { kept, useKept } from "../core/kept.ts";
import { usePeople } from "../core/people.ts";
import { bridge, call, useStore, type Room, type Seat } from "../core/store.ts";
import { doing, lineId } from "../core/talk.ts";
import { useSay } from "../core/words.ts";
import { WaitingCard } from "../parts/Waiting.tsx";

const timeOf = (at: number, locale: string) => new Intl.DateTimeFormat(locale, { hour: "2-digit", minute: "2-digit", ...at - Date.now() > 86_400_000 && { month: "short", day: "numeric" } }).format(at);

/** One line over the box for each at work: what it is doing now, and the way to stop it. */
function AtWork({ seat, folder }: { seat: Seat; folder: string }) {
  const say = useSay(), people = usePeople(), rows = useStore(state => state.sessions[seat.session ?? ""]), { waits } = seat, step = useMemo(() => doing(rows, folder), [rows, folder]);
  const now = waits ? waits.until === null ? say.talk.waitsAny : say.talk.waits(timeOf(waits.until, document.documentElement.lang)) : step?.target ?? step?.name ?? say.talk.working;
  return <ActivityBar activity={{ id: String(seat.id), who: people.seat(seat), state: waits ? "waiting" : "running", now, startedAt: seat.since }} onStop={() => call("room.stop", { seat: seat.id })} />;
}

export function Talk({ room, entries, flow, entry }: { room: Room; entries: ConversationEntry[]; flow: RefObject<ConversationFlowHandle | null>; entry?: string }) {
  const say = useSay(), people = usePeople(), { go } = useDesk(), { sidebar, inspector } = useWorkspace()!, { items, open, place, made } = useOutputs();
  const waiting = useStore(state => state.waiting), person = useStore(state => state.cast?.person), projects = useStore(state => state.cast?.projects), talk = useStore(state => state.talks[room.id]);
  const [drafts] = useKept("drafts"), id = String(room.id), editor = useRef<PromptEditorHandle>(null), finding = useConversationFind(flow);
  const [places] = useState(() => new Map<string, ReadingPlace>(Object.entries(kept("places")))), folds = useReadingPlace(flow, id, { ready: !!talk, skip: !!entry, places, onRest: (at, id) => setPlace(id, at) });
  const working = room.seats.filter(({ since }) => since !== undefined), [first, ...later] = waitsIn(room, waiting), project = projects?.find(one => one.id === room.project);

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
  const send = async (text: string) => { await call("room.say", { room: room.id, text, ...to.length && { to } }); flow.current?.toLatest(); };
  const files = () => { place("side"); inspector.setOpen(true); };

  return <div className="talk" onKeyDown={finding.onKeyDown}>
    <Conversation header={
      <ConversationHeader title={titleOf(room)} people={room.seats.map(people.seat)} state={first ? "needs-you" : working.length ? "running" : "idle"} onRename={name => call("room.change", { id: room.id, name })}
        description={[project?.name, room.seats.map(({ name }) => name).join(" · "), first ? say.waiting.title : working.length ? say.talk.working : room.last && room.last.from !== person ? say.talk.replied : say.talk.idle].filter(Boolean).join(" · ")}
        menu={[
          { id: "folder", label: say.talk.folder, icon: "folderOpen", onSelect: () => void bridge.open(room.folder) },
          { id: "unread", label: say.talk.unread, icon: "circleDot", disabled: !room.last, onSelect: () => { void call("room.change", { id: room.id, read: 0 }); go({ to: "home" }); } }, { type: "separator" },
          { id: "archive", label: room.archived ? say.talk.unarchive : say.talk.archive, icon: "archive", onSelect: () => { void call("room.change", { id: room.id, archived: !room.archived }); if (!room.archived) go({ to: "home" }); } },
        ]}>
        <IconButton size="sm" icon="search" label={say.talk.search} shortcut="Mod+F" pressed={finding.open} onClick={() => finding.show()} />
        {made.length > 0 && <Button size="sm" variant="ghost" icon="layers" onClick={files}>{say.talk.results} {made.length}</Button>}
        <IconButton size="sm" icon="panelRight" label={say.talk.beside} shortcut="Mod+Shift+B" pressed={inspector.open} onClick={inspector.toggle} />
      </ConversationHeader>}
      dock={<>
        {!first && working.map(seat => <AtWork key={seat.id} seat={seat} folder={room.folder} />)}
        <PromptComposer key={room.id} editorRef={editor} draft={drafts[roomDraft(room.id)] ?? []} onDraftChange={draft => setDraft(roomDraft(room.id), draft)} placeholder={say.talk.placeholder}
          activity={working.length ? "running" : "idle"} whileRunning="steer" send={{ ways: [] }} onStop={() => Promise.all(working.map(({ id }) => call("room.stop", { seat: id })))}
          request={first && <WaitingCard key={first.seq} wait={first} more={later.length} overComposer />} requestKey={first && String(first.seq)}
          end={room.seats.length > 1 && <RecipientPicker people={recipients} everyone={say.talk.everyone} value={to.flatMap(id => recipients.find(one => one.seat === id)?.who.id ?? [])} onChange={ids => { choose(ids.flatMap(id => recipients.find(({ who }) => who.id === id)?.seat ?? [])); editor.current?.focus("end"); }} />}
          footer={project && <PromptChip icon="folder" folds onClick={() => go({ to: "settings", section: "projects", id: project.id })}>{project.name}</PromptChip>}
          onSubmit={({ text }) => send(text)} />
      </>}>
      <ConversationFlow key={room.id} ref={flow} entries={entries} loading={!talk} folds={folds} together={room.seats.length > 1} unreadFrom={unreadFrom === undefined ? undefined : lineId(unreadFrom)}
        onOpenTarget={(target, call) => { const item = outputOfCall(items, call); if (item) { open(item.id, target); inspector.setOpen(true); } }} onOpenChange={(path, call) => { const item = call && outputOfCall(items, call); if (item) { open(item.id, path); inspector.setOpen(true); } }}
        empty={<ConversationEmpty title={say.talk.empty} />}>
        {finding.open && <ConversationFind {...finding.bar} entries={entries} />}
        {!sidebar.over && <ConversationOutline flow={flow} entries={entries} />}
      </ConversationFlow>
    </Conversation>
  </div>;
}

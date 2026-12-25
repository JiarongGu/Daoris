import { Fragment, use, useLayoutEffect, useRef, useState, type RefObject } from "react";
import { ParticipantMark } from "@daoris/ui/conversation";
import { Button, Callout, TextButton } from "@daoris/ui/foundation";
import {
  ComposerNotice, draftOf, draftText, EditComposer, OptionPicker, PermissionRequest, PromptChip, PromptComposer, type PromptComposerProps, type PromptEditorHandle, type PromptQueueProps,
} from "@daoris/ui/prompt";
import type { Cast, PendingInput, Row } from "../gen/views.ts";
import { agentOf, begin, draftOf as branchOf, folderOf, goOnWith, lastLine, open, over, pickFolder, setAside } from "../core/branches.ts";
import { Column } from "../core/desk.ts";
import { askedAt, takingOn } from "../core/calling.ts";
import { destinations } from "../core/context.ts";
import { conversationsToAsk } from "../core/exchange.ts";
import { canHurry, inUse, openChoosing, waitsFor } from "../core/choosing.ts";
import { again, attach, inline, lengthy, paste, pasteFiles } from "../core/materials.ts";
import { linesOf, titled, type Visit } from "../core/navigation.ts";
import { usePageBox } from "../core/page-box.ts";
import { askRow, canRetry, controls, definite, gist, placeOf, written, type Actions } from "../core/press.ts";
import { formOf, may, useRevising } from "../core/queue.ts";
import { audienceOf, callsOf, interrupt, open as openTo, several } from "../core/circle.ts";
import { matesAt } from "../core/regulars.ts";
import { answer, handOut, held, talkOf } from "../core/pressing.ts";
import { useRolesAt } from "../core/roles.ts";
import { effortOf, seatRow, tuned } from "../core/running.ts";
import type { Store } from "../core/store.ts";
import { family, taskLabel } from "../core/tasks.ts";
import { successor, waiting } from "../core/team.ts";
import { cast, instant, label, pressLabel, say, toldOf, ui } from "../core/translate.ts";
import { useTyping } from "../core/typing.ts";
import { unsentIn } from "../core/unsent.ts";
import { part } from "../core/view.ts";
import { CardDetail, Notices, useDraft } from "../molecules/answering.tsx";
import { permissionOf } from "../molecules/card.ts";
import { queueOf } from "../molecules/draft.ts";
import { pickName, useCatalogue } from "../molecules/models.ts";
import { partner, seated } from "../molecules/people.ts";
import { aboutMate } from "../molecules/who.tsx";
import { toNote } from "../organisms/context.tsx";

function useQueue(store: Store, session?: Row) {
  const items = session?.queue ?? [], revising = useRevising(store, session?.id ?? "", items);
  const any = (verb: string) => items.some(item => may(item, verb));
  const act = (run: (item: PendingInput) => unknown, verb?: string) => (id: string) => {
    const item = items.find(item => String(item.number) === id);
    return item && (!verb || may(item, verb)) ? run(item) : undefined;
  };
  // What is taken back returns to the box with its files, so it is never lost.
  const back = async (item: PendingInput) => {
    if (session && await store.queue.unsay(session, item)) store.actions.restore(session.id, { text: item.text, materials: again(item.files) });
  };
  const queue: PromptQueueProps | undefined = session && items.length ? { items: queueOf(session),
    onEdit: any("revise") ? act(revising.begin, "revise") : undefined, onRemove: any("unsay") ? act(back, "unsay") : undefined,
    onSteer: any("advance") ? act(item => store.queue.advance(session, item), "advance") : undefined,
    onSendNow: controls(session).composer.includes("interrupt") ? act(item => store.queue.now(session, item)) : undefined } : undefined;
  return { queue, revising };
}

/// What stands over the box of a conversation although nobody pressed anything: the limit its account met and when it goes on, and that nobody is signed in.
function Standing({ store, session, visit }: { store: Store; session?: Row; visit: Visit }) {
  const signIn = store.read().rows.get("notice/signIn"), wait = session?.limit;
  return <>
    {signIn && <ComposerNotice tone="warning" acts={<Button size="sm" variant="ghost" onClick={() => visit("settings", "accounts")}>{ui("accounts.manage")}</Button>}>{say(signIn.words)}</ComposerNotice>}
    {session && wait && <ComposerNotice tone="warning" icon="clock" detail={[wait.onReset && ui("to") + " · " + cast(wait.onReset.to),
      ui("reset") + " · " + (wait.until ? instant(wait.until) : label(session.missingReset) ?? ""), [label(session.attemptAt), instant(wait.next)].filter(Boolean).join(" · ")].filter(Boolean).join("\n")}>
      {[ui("views.limit.hit"), wait.account].filter(Boolean).join(" · ")}</ComposerNotice>}
  </>;
}

/// What a pick is called beside what is at work: another effort by the two levels, another model or account by its name. `mine` says whose it is in a chat of several.
function endsOf(store: Store, session: Row, to: Cast) {
  const { rows, settings } = store.read(), now = inUse(rows, session), only = tuned(now, to), who = session.named ?? session.who;
  const ends = only ? { to: effortOf(to), from: effortOf(now) } : { to: pickName(rows, to, now), from: pickName(rows, now, to) || who || ui("agent") };
  return { only, ends, mine: (said: string) => session.circle ? callsOf(session, settings) + " · " + said : said };
}

/// What the person picked for a conversation while it could not change: what comes, when, and who answers until then. It can be taken back, and where only the turn
/// is in the way it can be had at once. An effort is told as an effort, for the model stays (note 202).
function Awaited({ store, session }: { store: Store; session: Row }) {
  const next = store.choosing.at(session.id);
  if (!next) return null;
  const { only, ends, mine } = endsOf(store, session, next), kind = only ? "tune" : "choose";
  return <ComposerNotice tone="accent" icon="clock" detail={ui(`${kind}.until`, ends)} acts={<>
    {canHurry(session, store.read().status?.asks) && <Button size="sm" variant="ghost" busy={store.actions.busy(session.id, "interrupt")} onClick={() => interrupt(store, session)}>{ui(`${kind}.now`)}</Button>}
    <Button size="sm" variant="ghost" onClick={() => store.choosing.drop(session.id)}>{pressLabel("cancel")}</Button>
  </>}>{mine(ui(`${kind}.after.${waitsFor(session)}`, ends))}</ComposerNotice>;
}

/// What became of a change that did not come off: what was not changed, what goes on, why, and the ways to go from here. Where the answer was lost nobody knows what
/// is at work, so nothing is said of it, and only the same press can be asked about.
function Unchanged({ store, session }: { store: Store; session: Row }) {
  const { actions } = store, press = actions.operation(session.id, "move"), refusal = press?.reply?.refusal;
  if (!press || !refusal) return null;
  const { request: { operationId, payload } } = press, to = payload as Cast | undefined, known = definite(press.reply);
  const { only, ends, mine } = endsOf(store, session, to ?? {}), kind = only ? "tune" : "choose", { words: { key }, text } = refusal;
  // The host's own words for it say no more than the line itself does, unless a reason came along.
  const plain = to?.provider && known && ["views.moveRefused", "views.moveUnavailable"].includes(key);
  return <ComposerNotice tone="warning" detail={plain ? text : toldOf(refusal)} onDismiss={() => known ? actions.dismiss(operationId) : actions.discard(operationId)} acts={<>
    <Button size="sm" variant="ghost" onClick={() => { if (known && to?.provider) store.choosing.take(session.id, to); else void actions.retry(operationId); }}>{ui("retry")}</Button>
    {known && !only && <Button size="sm" variant="ghost" onClick={() => { actions.dismiss(operationId); openChoosing(store, session.id); }}>{ui("choose.another")}</Button>}
  </>}>{mine(to?.provider ? ui(`${kind}.${known ? "failed" : "unsure"}`, ends) : pressLabel("move"))}</ComposerNotice>;
}

/// Whom the words of a conversation are for. Where several are in it, or the person has asked one in, that stands over the words and is changed there. Until then
/// a companion is asked in from the menu beside the box. Nobody who is not named hears of it until they are spoken to themselves.
function useAudience(store: Store, row: Row, editor: Props["editor"]): Pick<PromptComposerProps, "to" | "tools"> {
  const { rows, settings } = store.read(), { to, others } = store.actions.draft(row.id), choose = (to: string[]) => store.actions.edit(row.id, { to });
  if (row.task || !row.seats && (!openTo(row) || !settings?.companions?.length)) return {};
  const { people, chosen } = audienceOf({ rows, settings }, row, to, others), mates = matesAt(settings, row.evidence.request?.place ?? {});
  const listed = people.map(one => { const mate = mates.find(({ id }) => id === one.companion); return { one, who: seated({ ...one, row: one.seat?.row ?? one.id, named: one.name, who: one.seat?.who }), about: mate ? aboutMate(settings, mate) : {} }; });
  const outside = listed.filter(({ one }) => !one.seat);
  if (!several(row, to)) return { tools: outside.length ? [{ type: "menu", id: "invite", label: ui("chat.invite"), icon: "personAdd", entries: outside.map(({ one: { id, name, role }, who, about }) =>
    ({ id, label: name, detail: [role, about.duty].filter(Boolean).join(" · "), icon: <ParticipantMark who={who} size={20} />, onSelect() { choose([id]); editor.current?.focus("end"); } })) }] : [] };
  return { to: { everyone: ui("chat.everyone"), value: listed.flatMap(({ one, who }) => chosen.includes(one.id) ? who.id : []), onChange: ids => choose(listed.flatMap(({ one, who }) => ids.includes(who.id) ? one.id : [])),
    people: listed.map(({ one: { seat, why }, who, about }) => ({ who, ...about, note: label(seat?.detail), group: ui(seat ? "chat.here" : "chat.joins"), unavailable: why })) } };
}

/// Where the words can go besides whoever reads this box: a change of the task for everyone on it, and what later work should know. Each takes along what is
/// already typed, and says in its form whom it reaches and from when.
function elsewhereOf(store: Store, row: Row): NonNullable<PromptComposerProps["tools"]> {
  const all = destinations(store, row).map(({ begin, ...one }) => ({ ...one, onSelect() { begin(); toNote(); } })), later = all.filter(({ id }) => id !== "task");
  return [...all.filter(({ id }) => id === "task").map(one => ({ ...one, icon: "edit" as const })),
    ...later.length ? [{ type: "menu" as const, id: "keep", label: pressLabel("learn"), icon: "bookmark" as const, entries: later }] : []];
}

type Props = { store: Store; place: string; editor: RefObject<PromptEditorHandle | null>; visit: Visit; go: (row: string) => void };

/// The box under a conversation or a task. It takes the words where the host says they go. A live card has its place until it is answered, and what was
/// written waits. A card that arrives while words are being typed waits instead, named over them, until the person goes on to it. While a new direction is
/// being opened, the box is for that. Who hears it can change while the person is typing: the box is then the one they are in until they go on to something
/// else, and it never goes away with words in it.
export const Box = part(function Box({ store, place, editor, visit, go }: Props) {
  const { actions } = store, { rows, status, refusal, settings } = store.read(), row = rows.get(place)!, to = talkOf(store, row);
  const { asks } = waiting(store.read(), family(rows, place), place), card = asks[0], asker = card && rows.get("session/" + card.session), { roles } = useRolesAt(store, askedAt(card, rows));
  const typing = useTyping(place, () => editor.current?.element?.closest("section")), stood = useRef<string>(undefined);
  const key = typing && stood.current || to?.key || place, talk = to?.key === key ? to : undefined;
  useLayoutEffect(() => { stood.current = key; });
  const [turned, turnTo] = useState<string>();
  const writing = !!card && typing && turned !== askRow(card) && written(actions.draft(key)) && !!editor.current?.element?.contains(document.activeElement), request = writing ? undefined : card;
  const leaves = !!actions.draft(branchOf(place)).from, shared = useDraft(store, key, leaves ? undefined : editor, row), session = row.task ? to?.joins : row, { queue, revising } = useQueue(store, session?.seats ? undefined : session);
  const audience = useAudience(store, row, editor), column = use(Column);
  const canAsk = !!talk && !request && !row.task && !leaves;
  if (leaves) return <Direction store={store} place={place} editor={editor} visit={visit} go={go} />;
  const running = to?.running, end = row.task ? undefined : lastLine(linesOf(rows, row));
  const why = talk ? talk.blocked ?? held(actions, key, talk.verb) : to?.hint ?? ui("editor.waits"), elsewhere = key === place ? undefined : actions.draft(place);
  const steer = talk?.scope, hand = handOut(store, row), beside = column?.shown, next = over(row) ? successor(rows, row) : undefined;
  // Words that wait for this work on a page or in a form that is out of sight. Those of this very page that its box does not hold are told above.
  const [inside, ...others] = unsentIn(store, place).filter(one => one.key !== key && one.key !== place && !(one.form && !one.away && one.place === place && beside === "work" && store.pane()?.tab !== "team"));
  const handoff = hand && <PromptChip icon="share" data-command="handout" aria-label={ui("handout.do")} bare={!steer} folds
    hint={ui("handout.hint")} disabled={hand.busy} onClick={hand.run}>{ui("handout.do")}</PromptChip>;
  const notices = <>
    <Notices actions={actions} settings={settings} rows={[key, place]} told={["requirements", "record", "move"]} visit={visit} />
    {!over(row) && <Standing store={store} session={row.task ? undefined : row} visit={visit} />}
    {(row.seats ? row.seats.flatMap(seat => seatRow(rows, row, seat.row) ?? []) : session ? [session] : []).map(one => <Fragment key={one.id}><Awaited store={store} session={one} /><Unchanged store={store} session={one} /></Fragment>)}
    {revising.moved && <ComposerNotice tone="warning" onDismiss={revising.read}>{ui("queue.moved")}</ComposerNotice>}
    {session && revising.items.map(item => {
      const form = formOf(session.id, item.number);
      return <EditComposer key={form} draft={item.text} defaultDraft={actions.draft(form).text} saveLabel={ui("queue.save")} hint={ui("composer.queue")} onCancel={() => revising.end(item)} onPutAway={() => revising.putAway(item)}
        onDraftChange={(next, { reason }) => { if (reason !== "clear") actions.edit(form, { text: draftText(next) }); }}
        onSave={async ({ text }) => {
          actions.edit(form, { text });
          if (!await store.queue.revise(session, item)) throw new Error(toldOf(store.queue.last(session.id, item.number)?.reply?.refusal ?? { words: { key: "queue.moved" } }));
        }} />;
    })}
    {elsewhere && written(elsewhere) && <ComposerNotice detail={gist(elsewhere)} acts={!actions.busy(place, "redirect") &&
      <Button size="sm" variant="ghost" onClick={() => actions.carry(place, key)}>{ui("press.takeBack")}</Button>}>{ui("editor.elsewhere")}</ComposerNotice>}
    {inside && <ComposerNotice icon="edit" detail={inside.text} acts={<Button size="sm" variant="ghost" data-command="unsent"
      onClick={() => {
        if (inside.place !== place) return visit(inside.place);
        if (inside.away) store.tasks.reopen(row);
        store.choosePane({ tab: "work" });
      }}>{ui("editor.goOn")}</Button>}>
      {[inside.place !== place ? ui("editor.unsentAt", { place: titled(rows.get(inside.place)!, rows) }) : inside.form === "split" ? ui("editor.unsentForm") : ui("editor.unsentAt", { place: taskLabel(inside.form ?? "") }), others.length > 0 && ui("editor.unsentMore", { number: String(others.length) })].filter(Boolean).join(" · ")}</ComposerNotice>}
    {!to && !card && over(row) && end !== undefined && <Callout icon={next ? "share" : "branch"} actions={<>
      <Button size="sm" variant={next ? "ghost" : "solid"} onClick={() => begin(store, place, { entry: end })}>{ui("branch.continue")}</Button>
      {next && <Button size="sm" variant="solid" data-command="successor" onClick={() => visit(next.row.id)}>{ui("branch.goSuccessor")}</Button>}
    </>}>{next ? ui(next.done ? "branch.finished" : "branch.taken", { who: partner(next.row, settings).name }) : ui("branch.over")}</Callout>}
  </>;
  if (!to && !card && !typing && !actions.unsent(key)) return notices;
  return <PromptComposer key={key} draft={shared.draft} onDraftChange={shared.onDraftChange} attachments={shared.attachments} quotes={shared.quotes}
    attach={shared.attach} quote={shared.quote} onFiles={shared.onFiles} onLongText={shared.onLongText}
    editorRef={editor} to={audience.to}
    sources={canAsk ? [{ id: "conversation", title: ui("chat.askAnother"), trigger: "@", aliases: ["＠"],
      items: ({ text }) => conversationsToAsk(store.read().rows, row, text), empty: ui("chat.askEmpty") }] : []}
    tools={[...audience.tools ?? [], ...canAsk ? [{ id: "ask", icon: "chat" as const, label: ui("chat.askAnother"), shortcut: "@", onSelect: () => editor.current?.openSource("@") }] : [], ...talk && !request ? elsewhereOf(store, row) : []]} notice={<>{notices}{!talk && !card && <ComposerNotice>{why}</ComposerNotice>}
      {writing && <ComposerNotice tone="warning" acts={<Button size="sm" variant="solid" data-command="answer" onClick={() => turnTo(askRow(card))}>{ui("ask.answer")}</Button>}>
        {ui("ask.wants", { who: asker?.named ?? asker?.who ?? ui("ask.someone"), action: say(card.action) })}</ComposerNotice>}</>} queue={queue}
    activity={!status?.ready || refusal ? "offline" : running ? (row.seats ?? [{ row: to.row.id }]).some(({ row }) => actions.busy(row, "interrupt")) ? "stopping" : "running" : "idle"}
    whileRunning="queue" alternate="queue" send={{ ways: ["queue"] }} placeholder={talk?.hint} label={talk?.hint} blocked={why} escapeStops={!store.pane()}
    start={steer ? <><OptionPicker label={ui("tasks.scope")} icon="tree" value={actions.draft(key).subtree ? "tree" : "single"} onChange={scope => actions.edit(key, { subtree: scope === "tree" })}
      options={[...steer.single ? [{ id: "single", name: ui("tasks.single") }] : [], { id: "tree", name: ui("tasks.tree", { number: String(steer.count) }) }]} />
      {handoff}</> : handoff}
    onSubmit={() => talk?.send()} onStop={to?.stop}
    requestKey={request && askRow(request)} request={request && <PermissionRequest key={askRow(request)} permission={permissionOf(request, asker, takingOn(request, rows, settings, roles))} waiting={asks.length - 1}
      note={actions.draft(askRow(request)).text} onNoteChange={text => actions.edit(askRow(request), { text })}
      details={<CardDetail card={request} />} onAnswer={({ choice, note }) => answer(store, request, Number(choice), note)} />} />;
});

// Who goes on in the new direction, how hard it thinks and on which account. All three are taken at once, or none of them.
function useSuccessor(store: Store, row: Row, visit: Visit): PromptComposerProps["run"] {
  const { models, makers, recent, efforts, accounts, value, cast } = useCatalogue(store, row, agentOf(row, store.actions.draft(branchOf(row.id))));
  if (!models.length && !makers.some(({ named }) => named)) return;
  return { models, makers, recent, efforts, accounts, value, onManageAccounts: () => visit("settings", "accounts"),
    onChange: choice => goOnWith(store, row, cast(choice)), onName: (model, provider, choice) => goOnWith(store, row, cast(choice, { provider, model })) };
}

// The new conversation takes along everything up to the line it leaves from. The words for it have a draft of their own.
const Direction = part(function Direction({ store, place, editor, visit, go }: Props) {
  const { actions } = store, { rows, settings } = store.read(), row = rows.get(place)!, key = branchOf(place), draft = actions.draft(key);
  const shared = useDraft(store, key, editor), folder = folderOf(row, draft), run = useSuccessor(store, row, visit);
  if (!draft.from) return null;
  const { entry, instead } = draft.from, line = linesOf(rows, row).find(item => item.evidence.entry?.n === entry);
  return <PromptComposer key={key} draft={shared.draft} onDraftChange={shared.onDraftChange} attachments={shared.attachments} quotes={shared.quotes}
    attach={shared.attach} quote={shared.quote} onFiles={shared.onFiles} onLongText={shared.onLongText}
    editorRef={editor} autoFocus label={ui(instead ? "branch.reworded" : "branch.words")} placeholder={ui(instead ? "branch.reworded" : "branch.words")}
    notice={<>
      <Notices actions={actions} settings={settings} rows={[key, place]} visit={visit} />
      <ComposerNotice tone="accent" icon="branch" detail={line?.text?.split("\n")[0]} onDismiss={() => setAside(store, place)}
        acts={line && <Button size="sm" variant="ghost" onClick={() => go(line.id)}>{ui("branch.goLine")}</Button>}>{ui(instead ? "branch.titleInstead" : "branch.title")}</ComposerNotice>
    </>}
    run={run}
    foot={folder ? ui("branch.folder", { folder }) : ui("branch.noFolder")} footEnd={<TextButton onClick={() => void pickFolder(store, place)}>{ui("branch.pickFolder")}</TextButton>}
    blocked={folder ? held(actions, key, "branch", place) : ui("branch.noFolder")} onSubmit={() => void open(store, row)} />;
});

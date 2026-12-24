import { useLayoutEffect, useRef, useState, type ReactNode } from "react";
import { ContextBreakdown } from "@daoris/ui/context";
import type { Brought, ContextEntry, ContextReply, Row, SettingsView } from "../gen/views.ts";
import type { Store } from "../core/store.ts";
import { addTo, boxOf, carriers, carry, cite, compactingOf, contextOf, effectOf, endedAt, filesOf, fillingOf, firstLine, inForce, keptAs, lasting, lessonsOf, lookAt, lookedAt, noteOf, partOf, reachesOf, reachName, rewritten, scopeOf, settingOf, setupOf, verbOf, weight, wentOf, workOf,
  type Reach } from "../core/context.ts";
import { over } from "../core/branches.ts";
import { calledIn, present } from "../core/circle.ts";
import { linesOf, type Visit } from "../core/navigation.ts";
import { controls } from "../core/press.ts";
import { useQuery } from "../core/query.ts";
import { partLabel } from "../core/settings.ts";
import { formOf } from "../core/tasks.ts";
import { handedBy } from "../core/team.ts";
import { amount, cast, label, pressLabel, say, ui } from "../core/translate.ts";
import { readingOf } from "../core/usage.ts";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Field } from "../atoms/field.tsx";
import { Heading, Paragraph, Text } from "../atoms/text.tsx";
import { TurnTokens } from "../molecules/consumption.tsx";
import { Evidence } from "../molecules/evidence.tsx";
import { Excerpt } from "../molecules/excerpt.tsx";
import { Fold } from "../molecules/facts.tsx";
import { countedBy, covers, detailOf, windowLines } from "../molecules/filling.ts";
import { LessonEntry } from "../molecules/lesson.tsx";
import { Files, Picked } from "../molecules/materials.tsx";
import { Receipt } from "../molecules/permissions.tsx";
import { Feedback } from "../molecules/press.tsx";
import { Left, Reason } from "../molecules/task.tsx";
import { openChoosing } from "../core/choosing.ts";
import { Segments } from "../molecules/tabs.tsx";
import "./context.css";

type Props = { session: Row; store: Store };

/// One source of what the agent works from: what it is, where it came from, and beside its name the way to put it right.
function Part({ title, count, from, action, children }: {
  title: string; count?: number; from?: ReactNode; action?: ReactNode; children?: ReactNode;
}) {
  return <Box as="section" edge="section" label={title} layout="stack">
    <Box region="context-line">
      <Heading level={3}>{title}{!!count && <Text tone="faint">{count}</Text>}</Heading>
      {action}
    </Box>
    {from && <Text tone="muted">{from}</Text>}
    {children}
  </Box>;
}

const tokens = (size: number) => ui("context.tokens", { number: amount(size) });
const sizeOf = (entry: ContextEntry) => `${countedBy(entry)} · ${tokens(entry.size)}`;

/// Someone's words as the agent reads them, under who said them.
function Said({ entry }: { entry: ContextEntry }) {
  return <Box as="article" layout="stack" edge="top" padding="small">
    <Text tone="caption">{say(entry.words)}{entry.state && <> · {say(entry.state)}</>} · {sizeOf(entry)}</Text>
    <Excerpt text={entry.text} />
  </Box>;
}

// A long conversation holds hundreds of results. One kind is listed once it is opened, and one entry is read once it is.
function Entries({ entries }: { entries: ContextEntry[] }) {
  const [open, show] = useState(false);
  return <Fold onToggle={show} summary={<>
    <Text>{say(entries[0]!.words)}</Text><Text tone="caption">{entries.length} · {tokens(weight(entries))}</Text>
  </>}>
    {open && entries.map(entry => <Entry key={entry.n} entry={entry} />)}
  </Fold>;
}

function Entry({ entry }: { entry: ContextEntry }) {
  const [open, show] = useState(false);
  return <Fold onToggle={show} summary={<><Text tone="preview">{firstLine(entry.text) || ui("materials.empty")}</Text><Text tone="caption">{sizeOf(entry)}</Text></>}>
    {open && <>{entry.standsFor && <Text tone="caption">{covers(entry)}</Text>}<Paragraph lines tone="soft">{entry.text}</Paragraph></>}
  </Fold>;
}

/// How full the agent's window is and with what, as the panel beside the model draws it, and the way to make room in it.
function Fullness({ session, store, reply }: Props & { reply: ContextReply }) {
  const { rows, status } = store.read(), filling = fillingOf(readingOf(rows, session.id), reply, session.compaction), made = compactingOf(session);
  // What the conversation holds is read entry by entry further down, so the estimate of it does not stand here a second time.
  const usage = detailOf(filling);
  return usage && <Box layout="stack">
    <ContextBreakdown usage={{ ...usage, contents: undefined }} />
    {windowLines(filling).map(line => <Text key={line.id} tone="caption">{line.label} · {line.value}</Text>)}
    <Box as="span" role="status">{made && <Text tone={made.stage === "failed" ? "warning" : "soft"}>{[say(made.state), wentOf(made), made.failed].filter(Boolean).join(" · ")}</Text>}</Box>
    {controls(session, status?.asks).header.includes("compact") && <Box layout="toolbar">
      <Button command="compact" busy={store.actions.busy(session.id, "compact")} onClick={() => void store.actions.run(session.id, session.version, "compact")}>{pressLabel("compact")}</Button><Text tone="caption">{ui("context.compact.keeps")}</Text>
    </Box>}
    <Feedback actions={store.actions} row={session.id} names={["compact"]} />
  </Box>;
}

/// Takes the keyboard to the form that was just begun beside the page.
export const toNote = () => requestAnimationFrame(() => {
  const field = document.querySelector<HTMLTextAreaElement>("[data-pane=end] [data-region=note] textarea");
  field?.focus();
  field?.setSelectionRange(field.value.length, field.value.length);
});

/// One place to add or correct something, by where it belongs. Each is an act the window already has, and says whom it reaches and from when.
function Add({ session, task, store, reaches }: Props & { task?: Row; reaches: Reach[] }) {
  const { actions } = store, key = noteOf(session), draft = actions.draft(key), { cites } = draft;
  // Only what is kept for later says where it came from.
  const offered = cites ? reaches.filter(lasting) : reaches, reach = offered.find(name => name === draft.kind) ?? offered[0]!;
  const target = reach === "now" || !task ? session : task, busy = actions.busy(target.id, verbOf(reach));
  const { along, reading, left } = filesOf(store, session, reach), ready = !busy && !reading && !!draft.text.trim();
  const send = () => { if (ready) void carry(store, session, task, reach); };
  return <Box layout="panel" region="note">
    <Field multiline lines={3} label={ui("context.add.text")} value={draft.text} edit={text => actions.edit(key, { text })}
      submit={lasting(reach) ? undefined : send} />
    <Segments label={ui("context.reach")} options={offered} value={reach} display={name => reachName(store, session, task, name as Reach)}
      choose={kind => draft.text.trim() ? actions.edit(key, { kind }) : addTo(store, session, kind as Reach)} />
    {effectOf(store, session, task, reach).map(line => <Text key={line} tone="muted">{line}</Text>)}
    {(along || reading) && <Picked store={store} row={boxOf(session)} current={task?.task?.materials} />}
    <Left files={left} words={lasting(reach)} />
    {lasting(reach) && <Reason value={draft.why} edit={why => actions.edit(key, { why })} submit={send} />}
    {cites && <Box as="section" layout="stack" label={ui("lesson.cites")}>
      <Text tone="strong">{ui("lesson.cites")}</Text><Text tone="muted">{ui("lesson.cites.help")}</Text>
      {cites.map(line => <Box key={line.line} layout="stack" tone="accent" padding="start">
        <Field multiline lines={2} label={say(line.who)} value={line.text} edit={text => actions.edit(key, { cites: cites.map(other => other === line ? { ...line, text } : other) })} />
        <Box layout="toolbar"><Button variant="ghost" aria-description={line.said} onClick={() => cite(store, session, line, task)}>{ui("lesson.uncite")}</Button></Box>
      </Box>)}
    </Box>}
    <Box layout="actions">
      <Button onClick={() => actions.edit(key)}>{ui("press.cancel")}</Button>
      <Button variant="primary" disabled={!ready} onClick={send}>{ui("context.add.send")}</Button>
    </Box>
  </Box>;
}

/// The role's instructions as this agent has them, and whether the setting they came from reads otherwise by now.
function Setting({ session, store, entry, known, open }: Props & { entry?: ContextEntry; known: boolean; open: Visit }) {
  const { request } = session.evidence, role = request?.role ?? "", at = scopeOf(session), version = store.read().rows.get("settings")?.version ?? 0;
  const parent = request?.parent?.session;
  const view = useQuery<SettingsView | undefined>(async () => parent ? undefined
    : (await store.actions.query("settings", version, "read", at)).settings, [store, session.id, parent], { revalidate: version });
  const now = view && settingOf(view, role, "instructions"), changed = rewritten(entry?.own, now?.row.effective.value);
  const edit = () => {
    void store.editor.visit("roles", { key: role, ...at });
    open("settings");
  };
  return <Part title={ui("context.setting")}
    from={parent ? ui("context.setting.parent") : [role, now?.current.from].filter(Boolean).join(" · ")}
    action={parent ? <Button variant="ghost" onClick={() => open("session/" + parent)}>{ui("parent")}</Button>
      : <Button variant="ghost" onClick={edit}>{ui("context.setting.edit")}</Button>}>
    {entry?.own ? <Excerpt text={entry.own} />
      : known && <Text tone="soft">{ui(entry ? "context.setting.none" : "context.setting.waits")}</Text>}
    {changed && <Box layout="stack" tone="accent" padding="start" role="status">
      <Text>{ui("context.setting.changed")}</Text>
      <Fold summary={ui("context.setting.now")}><Paragraph lines>{now!.row.effective.value}</Paragraph></Fold>
    </Box>}
  </Part>;
}

const nameOf = ({ name }: Brought) => name;
const placeOf = ({ from }: Brought) => say({ key: "context.setup." + from });

/// Some of a setup, each thing by its name, where it is from and what became of it.
function Things({ items }: { items: Brought[] }) {
  return items.map((item, i) => <Box key={i} layout="label">
    <Text>{item.name}</Text>
    <Text tone="caption">{[partLabel(item.part), placeOf(item), item.state && item.state !== "here" && say({ key: "context.setup." + item.state }), item.detail, item.path].filter(Boolean).join(" · ")}</Text>
  </Box>);
}

/// What the agent's program already had on this computer and in the project, as this agent was started with it. What it had to go without stands
/// open, and what the role left out can be looked up.
export function Setup({ session, store, reply, open }: Props & { reply?: ContextReply; open: Visit }) {
  if (!reply?.runs.length) return null;
  const { here, wrong, left, before, gained, lost } = setupOf(reply.runs), { request } = session.evidence;
  const edit = () => {
    void store.editor.visit("roles", { key: request?.role ?? "", ...scopeOf(session) });
    open("settings");
  };
  return <Part title={ui("context.setup")} from={ui(here.length ? "context.setup.from" : "context.setup.none")}
    action={!request?.parent && <Button variant="ghost" onClick={edit}>{ui("context.setting.edit")}</Button>}>
    {wrong.length > 0 && <Box layout="stack" tone="accent" padding="start" role="status"><Things items={wrong} /></Box>}
    {here.map(({ part, items }) => <Fold key={part} summary={<>
      <Text>{partLabel(part)}</Text><Text tone="caption">{items.length} · {items.map(nameOf).join(", ")}</Text>
    </>}><Things items={items} /></Fold>)}
    {left.length > 0 && <Fold summary={ui("context.setup.left", { number: String(left.length) })}><Things items={left} /></Fold>}
    {before && gained.length + lost.length > 0 && <Fold summary={ui("context.setup.differs", { agent: cast(before) })}>
      {gained.length > 0 && <Text tone="soft">{ui("context.setup.gained", { names: gained.map(nameOf).join(", ") })}</Text>}
      {lost.length > 0 && <Text tone="soft">{ui("context.setup.lost", { names: lost.map(nameOf).join(", ") })}</Text>}
    </Fold>}
  </Part>;
}

/// What the agent was asked, with the files and the changes that came after. The exact text it was sent stands behind them.
function Asked({ session, task, entry, open }: { session: Row; task?: Row; entry?: ContextEntry; open: Visit }) {
  const work = task?.task, changes = work?.notes.filter(note => note.action && note.text) ?? [];
  return <Part title={ui("context.request")} action={task && <Button variant="ghost" onClick={() => open(task.id)}>{ui("context.request.open")}</Button>}>
    <Excerpt text={work?.brief || session.evidence.request?.brief || entry?.text || ""} />
    {!!work?.materials.length && <Files materials={work.materials} />}
    {changes.map((note, i) => <Box key={i} layout="stack" edge="top" padding="small">
      <Text tone="caption">{say(note.author)} · {label(note.action)}</Text>
      <Excerpt text={note.text} />
    </Box>)}
    {work && work.noteCount > work.notes.length && <Text tone="caption">{ui("context.request.earlier")}</Text>}
    {work && entry && <Fold summary={<>{ui("context.request.sent")} <Text tone="caption">{sizeOf(entry)}</Text></>}>
      <Paragraph lines tone="soft">{entry.text}</Paragraph>
    </Fold>}
  </Part>;
}

/// Experience from earlier work: what this agent was given, and what only the next one will get.
function Learned({ session, task, store, reply, open }: Props & { task?: Row; reply?: ContextReply; open: Visit }) {
  const { carried, later, past, unplaced } = lessonsOf(session, task, reply?.lessons, reply?.learned), row = task ?? session;
  const ended = carried.filter(lesson => !inForce(lesson)).length;
  if (!task && !carried.length && !later.length && !past.length && !unplaced.length) return null;
  // What came of this very work stands open: the person has just written it, and can put it right where they see it.
  const here = later.filter(({ source }) => source === row.id), since = later.filter(lesson => !here.includes(lesson));
  const list = (some: typeof carried) => some.map(lesson => <LessonEntry key={lesson.id} lesson={lesson} row={row} store={store} link={open} />);
  return <Part title={ui("context.lessons")} count={carried.length + unplaced.length}
    from={carried.length + unplaced.length ? ended ? endedAt(row, String(ended)) : undefined : !here.length && ui("context.lessons.none")}>
    {list(carried)}
    {unplaced.map(({ id, text, why }) => <Box key={id} layout="stack" edge="top" padding="small">
      <Excerpt text={text} />{why && <Text tone="caption">{ui("tasks.lesson.why")} · {why}</Text>}
    </Box>)}
    {here.length > 0 && <Text tone="muted">{ui(task ? "context.lessons.fromTask" : "context.lessons.here")}</Text>}
    {list(here)}
    {since.length > 0 && <Fold summary={ui("context.lessons.later", { number: String(since.length) })}>{list(since)}</Fold>}
    {past.length > 0 && <Fold summary={ui("tasks.lesson.ended", { number: String(past.length) })}>{list(past)}</Fold>}
  </Part>;
}

/// Which models have worked here and how much each was given, then what the next one will be: another maker in this conversation takes over exactly
/// this context, and a new start on the task is given the request, today's settings and the lessons in force. Which one goes on is picked from the list this leads to.
function Carriers({ session, task, store, reply, open }: Props & { task?: Row; reply?: ContextReply; open: Visit }) {
  const agents = carriers(reply?.runs, session.evidence.resolved), notes = partOf(reply, "handover");
  const { rows } = store.read(), from = task && handedBy(rows, session);
  const previous = from?.how === "took" && rows.get(from.id);
  return <Part title={ui("context.agents")}>
    {previous && <Box layout="toolbar">
      <Text tone="soft">{ui("context.agents.previous")}</Text>
      <Button variant="ghost" onClick={() => open(previous.id)}>{previous.who ?? ui("views.entry.session", { name: previous.id.slice("session/".length) })}</Button>
    </Box>}
    {agents.length > 0 && <Box region="context-agents">{agents.map(({ cast: who, first, again, efforts }, i) => <Box key={first.run}>
      <Text tone="strong">{cast({ ...who, effort: efforts.join(" → ") })}</Text>{" "}
      <Text tone="muted">{ui(first.whole ? i ? "context.agents.took" : "context.agents.began" : "context.agents.resumed", { number: String(first.entries) })}
        {again > 0 && <> · {ui("context.agents.again", { number: String(again) })}</>}</Text>
    </Box>)}</Box>}
    {notes.map(entry => <Box key={entry.n} layout="stack" tone="accent" padding="start">
      <Text tone="caption">{ui("context.agents.note")}</Text>
      <Excerpt text={entry.text.replace(/^continue\s+/, "")} />
    </Box>)}
    <Paragraph tone="soft">{ui("context.agents.here")}</Paragraph>
    {task && <Paragraph tone="soft">{ui("context.agents.anew", { number: String(task.task!.lessons.filter(inForce).length) })}</Paragraph>}
    {!over(session) && <Box layout="toolbar"><Button command="move" onClick={() => openChoosing(store, session.id)}>{pressLabel("move")}</Button></Box>}
  </Part>;
}

/// What each of a chat works from, one at a time. A conversation with one agent has only that one's.
export function Context({ session, store, open }: Props & { open: Visit }) {
  const { settings } = store.read(), seat = lookedAt(store, session);
  if (!session.seats) return <Works session={session} store={store} open={open} />;
  const people = present(session), name = (row: string) => calledIn(people.find(one => one.row === row)!, settings);
  return <Box layout="stack">
    <Segments label={ui("context.whose")} options={people.map(({ row }) => row)} value={seat.id} display={name} choose={row => lookAt(store, session, row)} />
    <Works key={seat.id} session={seat} store={store} open={open} />
  </Box>;
}

/// Everything one agent works from, by where it came from: read here, put right where it belongs, and added to for whoever comes next.
/// The rows say what it was given. What stands in its window now is asked for while this is open, again whenever the conversation moves.
function Works({ session, store, open }: Props & { open: Visit }) {
  const [again, retry] = useState(0);
  const { rows, status } = store.read(), { actions } = store;
  const within = session.within && rows.get(session.within), task = within && within.task ? within : undefined;
  // Learning something here changes no line of the conversation, so what was learned is read again once that has been answered.
  const kept = actions.operation(session.id, "learn"), told = kept?.reply?.outcome && kept.request.operationId;
  const reply = useQuery(() => contextOf(store, session.evidence.request!.session), [store, session.id, status?.stream, again], { revalidate: [session.version, told].join("/") });
  const failed = reply?.refusal, reaches = reachesOf(session, task, status?.asks), adding = !!actions.draft(noteOf(session)).kind;
  const [setting] = partOf(reply, "setting"), [request] = partOf(reply, "request");
  const said = partOf(reply, "person", "team"), work = workOf(reply);
  const correcting = actions.draft(formOf((task ?? session).id)).replaces;
  const spot = useRef<HTMLElement>(null), was = useRef(adding);
  useLayoutEffect(() => {
    if (was.current === adding) return;
    was.current = adding;
    // The control that was pressed is gone. Its place is taken by the words, and by the control again once they are sent.
    const { activeElement: at } = document;
    if (!at || at === document.body || spot.current?.contains(at))
      spot.current?.querySelector<HTMLElement>(adding ? "textarea" : "button")?.focus();
  }, [adding]);
  return <Box layout="stack">
    <Paragraph tone="soft">{ui("context.intro", { agent: session.named ?? session.who ?? session.groups?.role ?? ui("agent") })}</Paragraph>
    {/* Before anything long, so that what the person came to say is never below the fold. */}
    <Box layout="stack" reference={spot}>
      {reaches.length > 0 && (adding ? <Add session={session} task={task} store={store} reaches={reaches} />
        : <Box layout="toolbar"><Button command="context-add" onClick={() => addTo(store, session, reaches[0]!)}>{ui("context.add")}</Button></Box>)}
      <Feedback actions={actions} row={session.id} names={task || correcting ? ["send"] : ["send", "learn"]} said={operation => keptAs(session, operation)} />
      {task && <Feedback actions={actions} row={task.id} names={correcting ? ["redirect"] : ["redirect", "learn"]} said={operation => keptAs(task, operation)} />}
    </Box>
    {!reply ? <Text tone="soft"><Box as="span" role="status">{ui("loading")}</Box></Text>
      : failed ? <Box role="alert" fill="warning" padding="compact" layout="split">
        <Box layout="label"><Text tone="notice">{say(failed.words)} {failed.text}</Text></Box>
        <Button onClick={() => retry(again + 1)}>{ui("retry")}</Button>
      </Box> : reply.entries.length ? <Fullness session={session} store={store} reply={reply} /> : <Text tone="soft">{ui("context.waits")}</Text>}
    <TurnTokens rows={linesOf(rows, session)} />
    <Asked session={session} task={task} entry={request} open={open} />
    <Setting session={session} store={store} entry={setting} known={!!reply && !failed} open={open} />
    <Setup session={session} store={store} reply={reply} open={open} />
    <Learned session={session} task={task} store={store} reply={reply} open={open} />
    {said.length > 0 && <Part title={ui("context.said")} count={said.length}>{said.map(entry => <Said key={entry.n} entry={entry} />)}</Part>}
    {reply && !failed && <Part title={ui("context.work")} from={!work.length && ui("context.work.none")}>
      {work.map(entries => <Entries key={entries[0]!.source} entries={entries} />)}
      {reply.cuts.length > 0 && <Fold summary={ui("context.cuts", { number: String(reply.cuts.length) })}>
        {reply.cuts.map((cut, i) => <Box key={i}><Text tone="muted">{ui("views.turn", { number: String(cut.turn) })} · {say(cut.step)} · {cut.failed
          ?? ui("context.cut.entries", { number: String(cut.entries) })}</Text></Box>)}
      </Fold>}
    </Part>}
    <Carriers session={session} task={task} store={store} reply={reply} open={open} />
    <Box edge="section"><Fold summary={ui("evidence")}>
      {store.receipts().map(receipt => <Receipt key={receipt.card.seq} receipt={receipt} />)}
      <Evidence row={session} />
    </Fold></Box>
  </Box>;
}

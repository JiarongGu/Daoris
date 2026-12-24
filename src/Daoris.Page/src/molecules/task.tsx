import { useLayoutEffect, useRef, useState } from "react";
import { OptionPicker, type PlaceOption } from "@daoris/ui/prompt";
import { RoleField, Who } from "./directory.tsx";
import type { Row, Steer } from "../gen/views.ts";
import type { Rows, Store } from "../core/store.ts";
import type { Draft, Part } from "../core/press.ts";
import { changedFrom, keptAs, waitingIn, whomOf } from "../core/context.ts";
import { baseName } from "../core/files.ts";
import { blank, canName, forCompanion, groundFor, groundOf, homeOf, movedTo, openings, roomName, spotKey, spotOf, spots, type Spot } from "../core/handing.ts";
import { composing } from "../core/keys.ts";
import { companionName } from "../core/settings.ts";
import { changes, formOf, handable, slotOf, taskControls, taskLabel, titleOf, type Destination, type Slot } from "../core/tasks.ts";
import { nameOf, reach } from "../core/team.ts";
import { overview, useHanded, useOutputs } from "../core/outputs.ts";
import { agentName } from "../core/branches.ts";
import { useRolesAt } from "../core/roles.ts";
import { successorFor } from "../core/unfinished.ts";
import { Editor } from "./editor.tsx";
import { listed, pressLabel, say, ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Check, Choice, Field } from "../atoms/field.tsx";
import { Paragraph, Text } from "../atoms/text.tsx";
import { Feedback, OperationFeedback } from "./press.tsx";
import { Fold } from "./facts.tsx";

export function Requirements({ store, row, destination, feedbackOnly }: {
  store: Store; row: string; destination: Destination; feedbackOnly?: boolean;
}) {
  const { actions } = store;
  const { repository, folder, branch } = destination;
  const { current, outstanding, busy, preview } = store.tasks.requirements(row, destination);
  const reading = current?.reply?.inherited;
  if (feedbackOnly && !current && !outstanding.length) return null;
  return <Box layout="stack">
    {!feedbackOnly && <Box layout="toolbar">
      <Button disabled={!folder || !repository || !branch || busy} onClick={() => void preview()}>
        {pressLabel("requirements")}
      </Button>
      <Text tone="caption">{ui("tasks.inherits")}</Text>
    </Box>}
    <OperationFeedback actions={actions} operation={current} />
    {outstanding.map(operation => {
      const prior = operation.request.payload as Destination;
      return <OperationFeedback key={operation.request.operationId} actions={actions} operation={operation}>
        <Text>{prior.repository} · {prior.folder} · {prior.branch}</Text>
      </OperationFeedback>;
    })}
    {reading && <Box layout="stack" tone="accent" padding="start">
      <Text tone="muted">{branch} · {reading.head}</Text>
      {!reading.checks.length && <Text>{ui("tasks.noChecks")}</Text>}
      {reading.checks.map((check, i) => <Paragraph key={i} lines>
        <Text tone="strong">{check.name}</Text> · {check.run ?? [check.role, check.scope].join(" · ")}
      </Paragraph>)}
    </Box>}
  </Box>;
}

type Edit = (change: Partial<Draft>) => void;

function optionOf(spot: Spot, row: Row): PlaceOption {
  const id = spotKey(spot), own = !!groundOf(row).repository;
  switch (spot.kind) {
    case "here": return { id, name: ui(own ? "handout.line" : "handout.beside"), detail: ui(!own ? "handout.beside.detail" : row.task ? "handout.line.detail" : "handout.line.copy"), icon: "enter" };
    case "project": return { id, name: spot.name, detail: [spot.workspace, spot.folder].filter(Boolean).join(" · ") || undefined, icon: "branch", group: ui("projects") };
    case "room": return { id, name: spot.workspace === homeOf(row) ? spot.name : roomName(spot), icon: "hash", group: ui("handout.rooms") };
    case "workspace": return { id, name: spot.name, icon: "layers", group: ui("handout.workspaces") };
    case "new": return { id, name: spot.workspace ? roomName(spot) : spot.name, detail: ui("handout.fresh"), icon: "plus" };
  }
}

/// What will happen there, in a line under the place.
function noteOf(spot: Spot, row: Row) {
  const { repository } = groundOf(row), home = homeOf(row);
  switch (spot.kind) {
    case "here": return ui(!repository ? "handout.note.room" : row.task ? "handout.note.line" : "handout.note.copy");
    case "project": return ui("handout.note.project", { name: spot.name });
    case "room": return ui("handout.note.again", { name: spot.workspace === home ? spot.name : roomName(spot) });
    case "workspace": return ui("handout.note.workspace", { name: spot.name });
    case "new": return spot.as === "room" ? ui("handout.note.opened", { name: spot.name, workspace: spot.workspace ?? home ?? "" })
      : ui(spot.as === "repository" ? "handout.note.repository" : "handout.note.new");
  }
}

/// Where a part goes: beside what hands it on, to a project, a room or a workspace on record, or to one that is opened under the name the person types. A name
/// that is there already can be opened as something else, so what it is to be stands beside it.
function Destined({ store, row, part, move }: { store: Store; row: Row; part: Part; move: (spot: Spot) => void }) {
  const all = spots(store, row), now = spotOf(store, row, part), id = spotKey(now), ways = now.kind === "new" ? openings(store, row, now.name) : [];
  if (!all.some(spot => spotKey(spot) === id)) all.push(now);
  return <>
    <OptionPicker label={ui("handout.to")} options={all.map(spot => optionOf(spot, row))} value={id} onChange={id => move(all.find(spot => spotKey(spot) === id)!)}
      search={ui("handout.search")} repeats creates={name => canName(name) && openings(store, row, name).length > 0} createLabel={name => ui("handout.open", { name })}
      onCreate={name => move(openings(store, row, name)[0]!)} />
    {ways.length > 1 && <Choice compact label={ui("handout.as")} options={ways.map(spotKey)} value={id} edit={id => move(ways.find(way => spotKey(way) === id)!)}
      display={id => { const way = ways.find(way => spotKey(way) === id)!; return way.as === "room" ? ui("handout.as.room", { workspace: way.workspace ?? homeOf(row) ?? "" }) : ui(`handout.as.${way.as}`); }} />}
  </>;
}

type Splitting = { store: Store; draft: Draft; edit: Edit; row: Row };
/// A file a part can take along, by the name Work finds it under.
type Taken = { id: string; name: string };

/// The files a conversation has to give: what the person handed over, what came back from its parts and what it wrote itself, by its path in the folder.
function FromTalk({ store, row, draft, edit }: Splitting) {
  const { rows } = store.read(), given = useHanded(store, row)?.materials ?? [], { files: made, patches } = overview(useOutputs(store, row).index?.artifacts ?? []);
  const back = row.children.flatMap(id => {
    const result = rows.get(id)?.task?.result;
    return result?.answered ? result.files ?? [] : [];
  });
  const files = [...given, ...back].map(({ name }) => ({ id: name, name }));
  for (const { path } of [...made, ...patches]) if (path) files.push({ id: path, name: baseName(path) });
  return <Splits store={store} row={row} draft={draft} edit={edit} files={files} />;
}

/// What is handed on, one part or several: where it goes, who takes it, what is wanted there and which files go along. Each part gets only what is said here,
/// and its result comes back to the task or the conversation it was handed on from.
function Splits({ store, draft, edit, row, files }: Splitting & { files: readonly Taken[] }) {
  const parts = draft.parts!, several = parts.length > 1;
  const taken = [...new Map([...draft.materials?.map(({ name }) => ({ id: name, name })) ?? [], ...files].map(file => [file.id, file])).values()];
  return <>
    {several && <Choice label={ui("tasks.order")} options={["independent", "ordered"]} display={key => say({ key: "tasks." + key })}
      value={draft.ordered ? "ordered" : "independent"} edit={choice => edit({ ordered: choice === "ordered" })} />}
    {parts.map((part, i) => {
      const put = (next: Part) => edit({ parts: parts.with(i, next) }), update = (next: Partial<Part>) => put({ ...part, ...next });
      return <Box key={i} layout="stack" edge={several ? "top" : undefined}>
        {several && <Box layout="toolbar">
          <Text tone="strong">{ui("tasks.child", { number: String(i + 1) })}</Text>
          <Button onClick={() => edit({ parts: parts.toSpliced(i, 1) })}>{ui("roles.remove")}</Button>
        </Box>}
        <Box layout="toolbar">
          <Text tone="soft">{ui("handout.to")}</Text>
          <Destined store={store} row={row} part={part} move={to => put(movedTo(store, row, part, to))} />
          <Who store={store} at={groundFor(store, row, part)} companion={part.companion} choose={companion => put(forCompanion(store, row, part, companion))} />
        </Box>
        <Text tone="caption">{noteOf(spotOf(store, row, part), row)}</Text>
        <Field multiline lines={3} label={ui("handout.words")} value={part.brief} edit={brief => update({ brief })} />
        <Box layout="toolbar">
          <Box layout="stack"><Text tone="soft">{ui("role")}</Text><RoleField source={{ store, at: groundFor(store, row, part) }} value={part.role} edit={role => update({ role })} /></Box>
          <Field label={ui("tasks.title")} hint={titleOf({ title: "", brief: part.brief }) || ui("handout.untitled")} value={part.title} edit={title => update({ title })} />
        </Box>
        <Along files={taken} names={part.materials} choose={materials => update({ materials })} />
        {waits(store, row).length > 0 && <Fold summary={pressLabel("wait")}>
          <WaitFor store={store} row={row} names={part.tasks} choose={tasks => update({ tasks })} />
        </Fold>}
      </Box>;
    })}
    <Box layout="toolbar"><Button onClick={() => edit({ parts: [...parts, blank(store, row)] })}>
      {ui("tasks.addChild")}
    </Button></Box>
  </>;
}

// A long conversation has more files than anyone picks from at a glance. Those chosen are always in sight.
const most = 8;
function Along({ files, names, choose }: { files: readonly Taken[]; names?: string[]; choose: (names?: string[]) => void }) {
  const near = files.filter(({ id }, i) => i < most || names?.includes(id)), rest = files.filter(file => !near.includes(file));
  // A part can be called back while the person is choosing. Leave its old selection visible so they can remove it.
  const missing = names?.filter(id => !files.some(file => file.id === id)) ?? [];
  for (const id of missing) near.push({ id, name: id + " · " + ui("handout.unavailable") });
  return near.length > 0 && <>
    <Chosen label={ui("handout.files")} names={names} options={near} choose={choose} />
    {rest.length > 0 && <Fold summary={ui("handout.files.more", { number: String(rest.length) })}><Chosen names={names} options={rest} choose={choose} /></Fold>}
  </>;
}

/// Any of a few named things, each on or off.
function Chosen({ label, options, names = [], choose }: { label?: string; options: readonly { id: string; name?: string }[]; names?: string[]; choose: (names?: string[]) => void }) {
  return <Box layout="toolbar" role={label && "group"} label={label}>{label && <Text tone="soft">{label}</Text>}{options.map(({ id, name }) => {
    const selected = names.includes(id);
    return <Button key={id} aria-pressed={selected}
      onClick={() => choose(selected ? names.length === 1 ? undefined : names.filter(n => n !== id) : [...names, id])}>{name}</Button>;
  })}</Box>;
}

// What a part can start after: the other tasks on the project's board, and what was handed out from here already.
const waits = (store: Store, row: Row) => [...new Set([...row.task?.targets ?? [], ...row.children.map(id => id.slice("task/".length))])]
  .flatMap(id => store.read().rows.get("task/" + id) ?? []).filter(({ section, signal }) => section !== "earlier" || signal === "ok");

function WaitFor({ store, row, names = [], choose, existing }: {
  store: Store; row: Row; names?: string[]; choose: (tasks?: string[]) => void; existing?: boolean;
}) {
  const { rows } = store.read(), all = existing ? row.task!.targets.flatMap(id => rows.get("task/" + id) ?? []) : waits(store, row);
  return <>
    {existing && <Text tone="soft">{ui("tasks.children")}</Text>}
    <Chosen names={names} choose={choose} options={all.map(({ id, text }) => ({ id: id.slice("task/".length), name: text }))} />
  </>;
}

/// Why something is kept, for whoever reads it later. The person owes nobody a reason, so there is only a place for one until they want to give it.
export function Reason({ value, edit, submit }: { value?: string; edit: (why: string) => void; submit?: () => void }) {
  const [open, show] = useState(!!value?.trim());
  return <Fold summary={ui("tasks.lesson.why.add")} open={open} onToggle={show}><Field label={ui("tasks.lesson.why")} value={value} edit={edit} submit={submit} /></Fold>;
}

/// The files that wait in the box and do not go with a form, by name. `words` says that its act takes no file at all.
export const Left = ({ files, words }: { files: string[]; words?: boolean }) => files.length > 0 && <Text tone="warning">{ui(words ? "context.files.words" : "context.files.left", { files: listed(files) })}</Text>;

// One form records, replaces and withdraws. A correction stands under the lesson it changes and keeps its audience.
function Learn({ row, store, draft, edit }: { row: Row; store: Store; draft: Draft; edit: Edit }) {
  const { role, companion } = row.task ?? row.evidence.request!, whose: Record<string, string | undefined> = { role, companion: companionName(store.read().settings, companion) };
  return <>
    {!draft.replaces && <Choice label={ui("tasks.lesson.audience")} options={["project", "role", ...companion ? ["companion"] : []]} value={draft.audience ?? "project"}
      display={key => [say({ key: "views.lesson." + key }), whose[key]].filter(Boolean).join(" · ")}
      edit={audience => edit({ audience: audience as Draft["audience"] })} />}
    {!draft.withdraw && <Field multiline label={ui("tasks.lesson.text")} value={draft.text} edit={text => edit({ text })} />}
    <Reason value={draft.why} edit={why => edit({ why })} />
    {!draft.replaces && <Left words files={waitingIn(store.actions.draft(row.id))} />}
  </>;
}

/// Who goes on with the task: somebody in particular, as what they are there unless the person picks another role, or a role alone. What it will run on is told beside
/// what it ran on, and the role the task has is one press away. What they should know besides goes along as a change of the task.
function Successor({ row, store, draft, edit }: { row: Row; store: Store; draft: Draft; edit: Edit }) {
  const at = groundOf(row), { roles } = useRolesAt(store, at), has = row.task!.role, on = (role: string) => { const cast = roles?.find(({ name }) => name === role)?.cast; return cast ? agentName(cast) : ui("unfinished.usual"); };
  return <>
    <Box layout="toolbar">
      <Who store={store} at={at} companion={draft.companion} choose={companion => edit(successorFor(store, row, draft, companion))} />
      <Text tone="soft">{ui("role")}</Text><RoleField source={{ store, at }} value={draft.role} edit={role => edit({ role: role || undefined })} />
    </Box>
    {draft.role && roles && <Box layout="toolbar">
      <Text tone="muted">{ui("unfinished.runs", { role: draft.role, agent: on(draft.role) })} {draft.role !== has && ui("unfinished.was", { role: has, agent: on(has) })}</Text>
      {draft.role !== has && <Button variant="ghost" onClick={() => edit({ role: has })}>{ui("unfinished.keep", { role: has })}</Button>}
    </Box>}
    <Field multiline lines={2} label={ui("unfinished.words")} value={draft.text} edit={text => edit({ text })} />
  </>;
}

/// Whether an answer about the task as it was on screen has to be given again: Work moved it on meanwhile.
const moved = (row: Row, draft: Draft) => draft.tree !== undefined && draft.tree !== row.task?.revision;

/// The acts of one slot. Only starting an agent is one press: every other act opens its form, which says what it does before it is confirmed.
export function TaskButtons({ row, store, slot }: { row: Row; store: Store; slot: Slot }) {
  const { actions } = store;
  const { id } = row;
  const names = taskControls(row)[slot];
  const begin = (action: string) => { if (!store.tasks.begin(row, action)) void store.tasks.run(id, row.version, action, {}); };
  return names.length > 0 && <Box layout="toolbar">{names.map((action, i) => <Button key={action} command={action}
    busy={actions.busy(id, action)} variant={slot === "next" && !i ? "primary" : action === "abandon" ? "danger" : "default"}
    onClick={() => begin(action)}>{taskLabel(action)}</Button>)}</Box>;
}

/// The form of the act the person opened on a task, or on a conversation that hands work on, in one of these slots, and what became of the acts there. It stands apart from the buttons, so one behind
/// a fold or beside a title gets the page's whole width. The change of one lesson opens under that lesson alone.
export function TaskForm({ row, store, slots, lesson }: { row: Row; store: Store; slots: Slot[]; lesson?: string }) {
  const { actions } = store;
  const { id, task } = row, form = formOf(id);
  const here = (action: string) => slots.includes(slotOf(action)) && !(action === "redirect" && changes(row));
  const draft = actions.draft(form), name = draft.kind && here(draft.kind) && draft.replaces === lesson ? draft.kind : undefined;
  // What a conversation has learned is told beside its lessons.
  const told = (action: string) => lesson ? action === "learn" : here(action) && !(action === "learn" && (draft.replaces || !task));
  const panel = useRef<HTMLElement>(null);
  const edit: Edit = change => actions.edit(form, change);
  const steer = task?.steering.find(s => s.action === name);
  const stale = moved(row, draft);
  const leave = (then?: (row: string) => void) => {
    const here = panel.current?.closest("article") ?? panel.current?.closest("main, aside");
    // Work is handed on from the box of the page, so closing its form goes back there.
    const button = here?.querySelector<HTMLElement>(lesson ? "summary" : `[data-command="${name}"]`) ?? (name === "split" ? document.querySelector<HTMLElement>("[data-command=handout]") : undefined);
    then?.(id);
    button?.focus();
  };
  useLayoutEffect(() => {
    if (name) (name === "split" && panel.current?.querySelector<HTMLElement>("textarea") || [...panel.current?.querySelectorAll<HTMLElement>("select, input, textarea, [data-confirm] button") ?? []].find(field => field.checkVisibility()))?.focus();
  }, [name]);
  function confirm(action: string) {
    void store.tasks.submit(row, action, reply => {
      // The person may have put the form away meanwhile and be somewhere else by now.
      if (!reply.refusal && !actions.draft(form).kind && panel.current?.contains(document.activeElement)) leave();
    });
  }
  return <Box layout="stack" reference={panel} onKeyDown={event => {
    if (!name || event.key !== "Escape" || event.defaultPrevented || composing(event)) return;
    event.preventDefault();
    leave(store.tasks.putAway);
  }}>
    {name && <Box layout="panel" data={form}>
      <Text tone="strong">{lesson ? ui(draft.withdraw ? "tasks.lesson.withdraw" : "tasks.lesson.replace")
        : name === "split" ? taskLabel(name) : <>{taskLabel(name)} · {row.text}</>}</Text>
      {stale ? <Text tone="warning">{ui("tasks.changed")}</Text> : <>
        {steer && row.children.length > 0 && <Scope row={row} steer={steer} draft={draft} edit={edit} />}
        {(name === "learn" ? [...draft.withdraw ? [ui("tasks.effect.forget")] : whomOf(store, row, task && row, draft.audience ?? "project"), ...changedFrom(row)]
          : [task ? say({ key: "tasks.effect." + name }) : ui("handout.effect")]).map(line => <Text key={line} tone="soft">{line}</Text>)}
        {(steer && name !== "resume" || name === "reassign") && <Reached rows={store.read().rows} row={row} action={name} tree={draft.subtree} />}
        {name === "retrospective" && <>
          <Field label={ui("tasks.title")} value={draft.title} edit={title => edit({ title })} />
          <RoleField source={{ store, at: groundOf(row) }} value={draft.role} edit={role => edit({ role })} />
        </>}
        {name === "land" && <Text>{task!.repository} · {task!.branch} · {task!.pin?.commit}</Text>}
        {name === "split" && (row.task
          ? <Splits store={store} draft={draft} row={row} edit={edit} files={row.task.materials.map(({ name }) => ({ id: name, name }))} />
          : <FromTalk store={store} draft={draft} row={row} edit={edit} />)}
        {name === "reassign" && <Successor row={row} store={store} draft={draft} edit={edit} />}
        {name === "wait" && <WaitFor store={store} row={row} existing names={draft.tasks} choose={tasks => edit({ tasks })} />}
        {name === "learn" && <Learn row={row} store={store} draft={draft} edit={edit} />}
      </>}
      {(name === "redirect" || name === "note") && <Editor store={store} row={form} label={taskLabel(name)} lines={2}
        files={name === "redirect" && !stale} current={task?.materials} />}
      <Box layout="actions" data-confirm="">
        <Button variant={name === "stop" || name === "abandon" || draft.withdraw ? "danger" : "primary"}
          disabled={stale || actions.busy(id, name) || !!draft.reading || name === "wait" && !draft.tasks?.length || name === "reassign" && !draft.role?.trim() || name === "split" && !handable(draft.parts) || name === "retrospective" && (!draft.title?.trim() || !draft.role?.trim())
            || name === "learn" && !draft.withdraw && (!draft.text.trim() || draft.text === draft.initial && !draft.why?.trim())}
          onClick={() => confirm(name)}>{ui("tasks.confirm")}</Button>
        <Button onClick={() => leave(store.tasks.drop)}>{pressLabel("cancel")}</Button>
      </Box>
    </Box>}
    <Feedback actions={actions} row={id} names={store.tasks.feedback(id).filter(told)} said={operation => keptAs(row, operation)} />
  </Box>;
}

/// The agents an act reaches the moment it is confirmed, by name, so nobody is stopped or redirected unseen.
function Reached({ rows, row, action, tree }: { rows: Rows; row: Row; action: string; tree?: boolean }) {
  const agents = reach(rows, row, action, tree);
  return <Text tone="muted">{agents.length ? ui("team.reaches", { who: agents.map(nameOf).join(" · ") }) : ui("team.reachesNobody")}</Text>;
}

/// How far an act reaches when the task has parts: Work says whether it may stop at the task and how many the whole tree counts.
export function Scope({ row, steer, draft, edit }: { row: Row; steer: Steer; draft: Draft; edit: Edit }) {
  return <Choice compact label={ui("tasks.scope")} value={draft.subtree ? "tree" : "single"}
    options={[...steer.single ? ["single"] : [], ...row.children.length ? ["tree"] : []]}
    display={value => value === "single" ? ui("tasks.single") : ui("tasks.tree", { number: String(steer.count) })}
    edit={value => edit({ subtree: value === "tree" })} />;
}

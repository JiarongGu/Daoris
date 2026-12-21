import { useLayoutEffect, useRef } from "react";
import type { BoardLesson, Row } from "../gen/views.ts";
import type { Store } from "../core/store.ts";
import type { Draft } from "../core/press.ts";
import type { Destination } from "../core/tasks.ts";
import { pressLabel, say, ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Choice, Field } from "../atoms/field.tsx";
import { Paragraph, Text } from "../atoms/text.tsx";
import { Feedback, OperationFeedback } from "./press.tsx";
import { Time } from "../atoms/time.tsx";
import { Facts, Fold } from "./facts.tsx";

export function RoleField({ store, value, edit, submit }: {
  store: Store; value?: string; edit: (role: string) => void; submit?: () => void;
}) {
  const names = store.read().settings?.casts.flatMap(c => c.role ? [c.role] : []);
  return <Field label={ui("role")} value={value} suggestions={names} edit={edit} submit={submit} />;
}

export function Requirements({ store, row, destination }: {
  store: Store; row: string; destination: Destination;
}) {
  const { actions } = store;
  const { repository, folder, branch } = destination;
  const { current, outstanding, busy, preview } = store.tasks.requirements(row, destination);
  const reading = current?.reply?.inherited;
  return <Box layout="stack">
    <Box layout="toolbar">
      <Button disabled={!folder || !repository || !branch || busy} onClick={() => void preview()}>
        {pressLabel("requirements")}
      </Button>
      <Text tone="caption">{ui("tasks.inherits")}</Text>
    </Box>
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

function Split({ store, draft, edit, row }: { store: Store; draft: Draft; edit: Edit; row: Row }) {
  const parts = draft.parts!;
  const role = row.task!.role;
  return <>
    <Choice label={ui("tasks.order")} options={["independent", "ordered"]} display={key => say({ key: "tasks." + key })}
      value={draft.ordered ? "ordered" : "independent"} edit={choice => edit({ ordered: choice === "ordered" })} />
    {parts.map((part, i) => {
      const update = (next: Partial<typeof part>) => edit({ parts: parts.with(i, { ...part, ...next }) });
      return <Box key={i} layout="stack" edge="top">
        <Box layout="toolbar">
          <Text tone="strong">{ui("tasks.child", { number: String(i + 1) })}</Text>
          <Button disabled={parts.length < 2} onClick={() => edit({ parts: parts.toSpliced(i, 1) })}>{ui("roles.remove")}</Button>
        </Box>
        <Box layout="toolbar">
          <Field label={ui("tasks.title")} value={part.title} edit={title => update({ title })} />
          <RoleField store={store} value={part.role} edit={role => update({ role })} />
        </Box>
        <Field multiline label={ui("brief")} value={part.brief} edit={brief => update({ brief })} />
        <Fold summary={pressLabel("wait")}>
          <WaitFor store={store} row={row} names={part.tasks} choose={tasks => update({ tasks })} />
        </Fold>
      </Box>;
    })}
    <Box layout="toolbar"><Button onClick={() => edit({ parts: [...parts, { role, title: "", brief: "" }] })}>
      {ui("tasks.addChild")}
    </Button></Box>
  </>;
}

function WaitFor({ store, row, names = [], choose, existing }: {
  store: Store; row: Row; names?: string[]; choose: (tasks?: string[]) => void; existing?: boolean;
}) {
  const { rows } = store.read();
  return <>
    {existing && <Text tone="soft">{ui("tasks.children")}</Text>}
    <Box layout="toolbar">{row.task!.targets.map(id => {
      const selected = names.includes(id);
      return <Button key={id} variant={selected ? "primary" : "default"} aria-current={selected}
        onClick={() => choose(selected ? names.length === 1 ? undefined : names.filter(n => n !== id) : [...names, id])}>{rows.get("task/" + id)?.text}</Button>;
    })}</Box>
  </>;
}

// One form records, replaces and withdraws: a replacement keeps the old entry's audience, a withdrawal only says why.
function Learn({ row, draft, edit }: { row: Row; draft: Draft; edit: Edit }) {
  const old = draft.replaces ? row.task!.lessons.find(l => l.id === draft.replaces) : undefined;
  return <>
    {old && <Text tone="muted">{ui(draft.withdraw ? "tasks.lesson.withdraw" : "tasks.lesson.replace")} · {old.text}</Text>}
    {!old && <Choice label={ui("tasks.lesson.audience")} options={["project", "role"]} value={draft.audience ?? "project"}
      display={key => say({ key: "views.lesson." + key }) + (key === "role" ? " · " + row.task!.role : "")}
      edit={audience => edit({ audience: audience as Draft["audience"] })} />}
    {!draft.withdraw && <Field multiline label={ui("tasks.lesson.text")} value={draft.text} edit={text => edit({ text })} />}
    <Field label={ui("tasks.lesson.why")} value={draft.why} edit={why => edit({ why })} />
  </>;
}

// What this task's scope has learned, newest first. In force means future sessions receive it;
// the sessions named already opened with it, and nothing recorded here changes what they were given.
export function Lessons({ row, link, store }: { row: Row; link: (target: string) => void; store: Store }) {
  const { lessons, role } = row.task!;
  const { rows } = store.read();
  const start = (lesson: BoardLesson, withdraw: boolean) =>
    store.actions.edit(row.id, { kind: "learn", text: withdraw ? "" : lesson.text, why: "", replaces: lesson.id, withdraw,
      audience: lesson.role ? "role" : "project", tree: undefined });
  return <Fold summary={<><Text tone="strong">{ui("tasks.lessons")}</Text>
    <Text tone="caption">{lessons.filter(l => l.state.key === "views.lesson.inForce").length}/{lessons.length}</Text></>}>
    <Box layout="stack" region="lessons">
      {!lessons.length && <Text tone="muted">{ui("tasks.lesson.empty")}</Text>}
      {lessons.map(lesson => {
        const live = lesson.state.key === "views.lesson.inForce";
        return <Box key={lesson.id} layout="stack" edge="top">
          <Box layout="toolbar">
            <Text tone={live ? "strong" : "muted"}>#{lesson.id} · {say(lesson.state)}</Text>
            <Text>{say(lesson.audience)}{lesson.role && lesson.role !== role ? " · " + lesson.role : ""}</Text>
            <Text tone="muted"><Time iso={lesson.at} /> · {say(lesson.author)}</Text>
          </Box>
          {lesson.text && <Paragraph lines>{lesson.text}</Paragraph>}
          <Facts items={[
            [ui("tasks.lesson.why"), lesson.why],
            [ui("tasks.lesson.source"), <Button variant="ghost" onClick={() => link(lesson.source)}>{rows.get(lesson.source)?.text ?? lesson.source}</Button>],
            [ui("tasks.lesson.replaces"), lesson.replaces && "#" + lesson.replaces],
            [ui("tasks.lesson.replacedBy"), lesson.replacedBy && "#" + lesson.replacedBy],
            [ui("tasks.lesson.past"), lesson.sessions.length > 0 && <Box layout="toolbar">{lesson.sessions.map(s =>
              <Button key={s} variant="ghost" onClick={() => link(s)}>{ui("views.entry.session", { name: s.slice(8) })}</Button>)}</Box>],
          ]} />
          {live && <Box layout="toolbar">
            <Text tone="caption">{ui("tasks.lesson.future")}</Text>
            <Button onClick={() => start(lesson, false)}>{ui("tasks.lesson.replace")}</Button>
            <Button onClick={() => start(lesson, true)}>{ui("tasks.lesson.withdraw")}</Button>
          </Box>}
        </Box>;
      })}
    </Box>
  </Fold>;
}

// A session also has Stop. Name the task so the two read as different acts.
const steerLabel = (action: string) => action === "stop" ? ui("tasks.stop") : pressLabel(action);

export function TaskActions({ row, store }: { row: Row; store: Store }) {
  const { actions } = store;
  const { id, task } = row;
  const draft = actions.draft(id), name = draft.kind;
  const controls = useRef<HTMLElement>(null);
  const edit: Edit = change => actions.edit(id, change);
  const steer = task!.steering?.find(s => s.action === name);
  const stale = draft.tree !== undefined && draft.tree !== task!.revision;
  const close = () => {
    const button = controls.current?.querySelector<HTMLElement>(`[data-command="${name}"]`);
    actions.edit(id);
    (button ?? controls.current?.closest("[role=row]"))?.focus();
  };
  useLayoutEffect(() => {
    if (name) controls.current?.querySelector<HTMLElement>("select, input, textarea, [data-confirm] button")?.focus();
  }, [name]);
  function begin(action: string) {
    if (action === "claim") {
      void store.tasks.run(id, row.version, action, {});
      return;
    }
    const offer = task!.steering?.find(s => s.action === action);
    const preview = offer || action === "land" || action === "abandon";
    if (preview && name === action) {
      actions.edit(id, { tree: task!.revision, subtree: offer && (!offer.single || draft.subtree) }, action);
      return;
    }
    const child = { title: "", brief: "", role: task!.role };
    edit({ kind: action, tree: preview ? task!.revision : undefined, subtree: offer && !offer.single, title: "", role: "",
      parts: action === "split" ? [child, child] : undefined, text: "", tasks: [], ordered: false,
      why: "", audience: "project", replaces: undefined, withdraw: false });
  }
  function confirm(action: string) {
    const payload = action === "split" ? { children: draft.parts, ordered: draft.ordered }
      : action === "retrospective" ? { repository: task!.repository, title: draft.title, role: draft.role }
      : action === "wait" ? { tasks: draft.tasks?.length ? draft.tasks : undefined }
      : action === "learn" ? { audience: draft.audience ?? "project", text: draft.withdraw ? undefined : draft.text,
        why: draft.why, replaces: draft.replaces, withdraw: draft.withdraw || undefined }
      : { subtree: draft.subtree, text: action === "redirect" || action === "note" ? draft.text : undefined };
    const filter = actions.draft("board");
    void store.tasks.run(id, draft.tree ?? row.version, action, payload, reply => {
      if (!reply.refusal && draft === actions.draft(id)) close();
      if (reply.taskId && store.read().place === "home" && actions.draft("board") === filter)
        actions.edit("board", { text: "", key: "task/" + reply.taskId });
    });
  }
  return <Box layout="stack" reference={controls} onKeyDown={event => {
    if (name && event.key === "Escape" && !event.nativeEvent.isComposing && event.keyCode !== 229) close();
  }}>
    <Box layout="toolbar">{row.acts.map(action => <Button key={action} command={action}
      disabled={actions.busy(id, action)} variant={action === "claim" ? "primary" : "default"}
      onClick={() => begin(action)}>{steerLabel(action)}</Button>)}</Box>
    {name && <Box layout="panel">
      <Text tone="strong">{steerLabel(name)} · {row.text}</Text>
      {stale ? <Text tone="warning">{ui("tasks.changed")}</Text> : <>
        {steer && <Choice label={ui("tasks.scope")} value={draft.subtree ? "tree" : "single"}
          options={[...steer.single ? ["single"] : [], ...row.children.length ? ["tree"] : []]}
          display={value => value === "single" ? ui("tasks.single") : ui("tasks.tree", { number: String(steer.count) })}
          edit={value => edit({ subtree: value === "tree" })} />}
        <Text tone="soft">{say({ key: "tasks.effect." + name })}</Text>
        {name === "retrospective" && <>
          <Field label={ui("tasks.title")} value={draft.title} edit={title => edit({ title })} />
          <RoleField store={store} value={draft.role} edit={role => edit({ role })} />
        </>}
        {name === "land" && <Text>{task!.repository} · {task!.branch} · {task!.pin?.commit}</Text>}
        {name === "split" && <Split store={store} draft={draft} row={row} edit={edit} />}
        {name === "wait" && <WaitFor store={store} row={row} existing names={draft.tasks} choose={tasks => edit({ tasks })} />}
        {name === "learn" && <Learn row={row} draft={draft} edit={edit} />}
      </>}
      {(name === "redirect" || name === "note") && <Field multiline label={pressLabel(name)} value={draft.text} edit={text => edit({ text })} />}
      <Box layout="actions" data-confirm="">
        <Button variant={name === "stop" || name === "abandon" || draft.withdraw ? "danger" : "primary"}
          disabled={stale || actions.busy(id, name) || name === "retrospective" && (!draft.title?.trim() || !draft.role?.trim())
            || name === "learn" && (!draft.why?.trim() || !draft.withdraw && !draft.text?.trim())}
          onClick={() => confirm(name)}>{ui("tasks.confirm")}</Button>
        <Button onClick={close}>{pressLabel("cancel")}</Button>
      </Box>
    </Box>}
    <Feedback actions={actions} row={id} names={store.tasks.feedback(id)} />
  </Box>;
}

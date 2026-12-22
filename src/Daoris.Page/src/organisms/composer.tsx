import type { PermissionReceipt, Row } from "../gen/views.ts";
import type { Store } from "../core/store.ts";
import { controls, startControls } from "../core/press.ts";
import { useQuery } from "../core/query.ts";
import { cast, label, say, ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Choice, Field } from "../atoms/field.tsx";
import { Button } from "../atoms/button.tsx";
import { Requirements, RoleField } from "../molecules/task.tsx";
import { fileInput, Picked } from "../molecules/materials.tsx";
import { typedRepository } from "../core/tasks.ts";
import { Text } from "../atoms/text.tsx";
import { Time } from "../atoms/time.tsx";
import { Fold } from "../molecules/facts.tsx";
import { Preview } from "../molecules/preview.tsx";
import { Ask, Receipt } from "../molecules/permissions.tsx";
import { command, Feedback } from "../molecules/press.tsx";
import "./composer.css";

function Affected({ store }: { store: Store }) {
  const { actions } = store;
  const { rows, status } = store.read();
  const draft = actions.draft("home");
  const repository = draft.task ? draft.repository : draft.repository?.trim();
  const workspace = (draft.task ? draft.workspace : draft.workspace?.trim()) || undefined;
  const version = rows.get("map/" + repository)?.version;
  const reply = useQuery(() => repository && version !== undefined
    ? actions.query("home", version, "impact", { repository, workspace, text: draft.text }) : undefined,
    [actions, repository, workspace, draft.text, version, status?.stream]);
  if (!repository) return null;
  const impact = reply?.impact;
  return <Box region="draft-impact" layout="toolbar">
    <Text tone="strong">{ui("tasks.affected")}</Text>
    {impact ? <>
      <Text>{impact.affected.join(" · ")}</Text>
      <Text tone={impact.failure ? "warning" : "muted"}>{say(impact.coverage)} {impact.failure}</Text>
    </> : <Text tone="muted">{reply?.refusal ? say(reply.refusal.words) :
      ui(!reply && version !== undefined ? "loading" : "tasks.noMap")}</Text>}
  </Box>;
}

export function NewSession({ page, store }: { page: Row; store: Store }) {
  const { actions } = store;
  const draft = actions.draft("home");
  const repos = [...store.read().rows.values()].flatMap(row => row.repository ? [row.repository] : []);
  // The registration's folder and line, or none where the name is not one: the draft never keeps another destination for a task.
  const destination = (name: string) => { const repo = repos.find(r => r.name === name); return { folder: repo?.folder, branch: repo?.line }; };
  const selected = repos.find(r => r.name === draft.repository && r.folder === draft.folder && r.line === draft.branch);
  // A file still being read would be left out of the opening.
  const opening = actions.busy("home", "open") || !!draft.reading;
  const { folder, preview: check, start } = startControls(name => command(actions, "home", page.version, name));
  const preview = actions.operation("home", "preview")?.reply?.preview;
  const project = draft.repository?.trim();
  const input = fileInput(store, "home");
  const brief = <Field multiline label={ui("brief")} value={draft.text} edit={text => actions.edit("home", { text })} submit={draft.task ? undefined : start.submit} />;
  const rolePicker = <Box region="role-picker">
    <RoleField store={store} value={draft.role} edit={role => actions.edit("home", { role })} submit={check.submit} />
    {check.button}
  </Box>;
  return <Box as="section" edge="section" layout="stack" onDragOver={input.onDragOver} onDrop={input.onDrop} onPaste={input.onPaste}>
    <Box layout="toolbar">
      <Button variant={!draft.task ? "primary" : "default"} onClick={() => actions.edit("home", { task: false })}>{ui("newSession")}</Button>
      <Button command="newTask" variant={draft.task ? "primary" : "default"}
        onClick={() => actions.edit("home", { task: true, room: undefined, ...destination(draft.repository?.trim() ?? "") })}>{ui("tasks.new")}</Button>
    </Box>
    {draft.task && <>
      {brief}
      <Picked store={store} row="home" />
      <Fold summary={[ui("tasks.options"), draft.title, draft.workspace, project, draft.role].filter(Boolean).join(" · ")}>
        <Field label={ui("tasks.title")} value={draft.title} edit={title => actions.edit("home", { title })} />
        {!!repos.length && <Choice label={ui("tasks.registered")} value={selected?.name ?? ""}
          options={["", ...repos.map(r => r.name)]} display={name => name || ui("tasks.custom")}
          edit={repository => actions.edit("home", typedRepository(repos, repository))} />}
        <Box layout="toolbar">
          <Field label={ui("repository")} value={draft.repository} edit={repository => actions.edit("home", typedRepository(repos, repository, draft.workspace))} />
          <Field label={ui("workspace")} value={draft.workspace} edit={workspace => actions.edit("home", { workspace })} />
        </Box>
        {rolePicker}
      </Fold>
      {project && <Requirements row="home" store={store} destination={draft} />}
    </>}
    {/* A task keeps folder and branch in the draft for the requirements preview only; open takes them from the registration. */}
    {!draft.task && <Box layout="split">
      <Box layout="grow"><Text tone="soft">{ui("folder")}</Text> <Text tone="strong">{draft.folder}</Text></Box>
      {folder.button}
    </Box>}
    {!draft.task && rolePicker}
    {!draft.task && <Fold summary={ui("scopes")}>
      <Box layout="toolbar">
        {(["workspace", "repository", "room"] as const).map(key =>
          <Field key={key} label={ui(key)} value={draft[key]} edit={text => actions.edit("home", { [key]: text })} />)}
      </Box>
    </Fold>}
    {preview && <Preview preview={preview} />}
    <Feedback actions={actions} row="home" names={["folder", "preview"]} />
    {!draft.task && <>{brief}<Picked store={store} row="home" /></>}
    <Affected store={store} />
    {draft.task ? <Box layout="actions">
      {project && <Button disabled={opening} onClick={() => void store.tasks.open(page.version, false)}>{ui("press.open")}</Button>}
      <Button disabled={opening} variant="primary" onClick={() => void store.tasks.open(page.version, true)}>{ui("tasks.openStaff")}</Button>
    </Box> : <Box layout="split">
      <Text tone="caption">{ui("newLine")}</Text>{start.button}
    </Box>}
    <Feedback actions={actions} row="home" names={["start", "open"]} />
  </Box>;
}

function LimitCard({ session }: { session: Row }) {
  const wait = session.limit;
  if (!wait) return null;
  return <Box layout="panel" tone="accent">
    <Box layout="toolbar">
      <Text tone="strong">{ui("views.limit.hit")}</Text>
      <Text tone="soft">{wait.account}</Text>
      {wait.onReset && <Text>{ui("to")} · {cast(wait.onReset.to)}</Text>}
    </Box>
    <Box layout="split">
      <Text>{ui("reset")} · {wait.until ? <Time iso={wait.until} /> : label(session.missingReset)}</Text>
      <Text>{label(session.attemptAt)} · <Time iso={wait.next} /></Text>
    </Box>
  </Box>;
}

export function Composer({ session, store, receipt }: { session: Row; store: Store; receipt?: PermissionReceipt }) {
  const { actions } = store;
  const row = session.id, id = session.evidence.request?.session;
  const { status } = store.read();
  const asks = status?.asks ?? [];
  const { composer } = controls(session, asks);
  const commands = composer.map(name => command(actions, row, session.version, name));
  const send = commands.find(item => item.name === "send");
  if (!send && !asks.length && !receipt && !session.limit &&
      !actions.operation(row, "send") && !actions.operation(row, "interrupt")) return null;
  const input = fileInput(store, row);
  return <Box region="dock" edge="top">
    <Box column="compact" layout="stack">
      {asks.map(card => <Box key={card.version}>
        {card.session !== id && <Text tone="strong">{ui("sessionId")} · {card.session ?? card.subject}</Text>}
        <Ask card={card} actions={actions} />
      </Box>)}
      <LimitCard session={session} />
      {receipt && <Receipt receipt={receipt} />}
      {send && <>
          {!!session.queue?.length && <Box region="queue">{session.queue.map(item =>
            <Box key={item.number} layout="toolbar">
              <Text tone="caption">{say(item.state)} · {say(item.author)}</Text>
              <Box layout="grow"><Text tone="preview">{item.text}</Text></Box>
            </Box>)}</Box>}
          <Box layout="compose" region="message-editor" onDragOver={input.onDragOver} onDrop={input.onDrop} onPaste={input.onPaste}>
            <Field multiline label={ui("message")} value={actions.draft(row).text} edit={text => actions.edit(row, { text })} submit={send.submit} />
            <Box region="message-tools">
              <Picked store={store} row={row} />
              <Box region="message-hint"><Text tone="caption">{ui("newLine")}</Text></Box>
              <Box layout="actions">{commands.toReversed().map(item => item.button)}</Box>
            </Box>
          </Box>
        </>}
      <Feedback actions={actions} row={row} names={["send", "interrupt"]} />
    </Box>
  </Box>;
}

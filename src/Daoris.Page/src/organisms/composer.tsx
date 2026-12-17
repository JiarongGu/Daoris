import { useEffect, useMemo, useState } from "react";
import type { PermissionReceipt, PressReply, Row } from "../gen/views.ts";
import type { Store } from "../core/store.ts";
import { controls, startControls, unavailable } from "../core/press.ts";
import { cast, label, say, ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Choice, Field } from "../atoms/field.tsx";
import { Button } from "../atoms/button.tsx";
import { Requirements, RoleField } from "../molecules/task.tsx";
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
  const query = useMemo(() => ({ repository, workspace, text: draft.text }), [repository, workspace, draft.text, version, status?.stream]);
  const [result, receive] = useState<{ query: typeof query; reply: PressReply }>();
  useEffect(() => {
    if (!query.repository || version === undefined) return;
    let current = true;
    void store.tasks.impact(version, query).then(
      reply => { if (current) receive({ query, reply }); },
      () => { if (current) receive({ query, reply: { retryable: false, refusal: unavailable } }); });
    return () => { current = false; };
  }, [store, query, version]);
  if (!repository) return null;
  const reply = result?.query === query ? result.reply : undefined;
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
  const selected = repos.find(r => r.name === draft.repository && r.folder === draft.folder && r.line === draft.branch);
  const opening = actions.busy("home", "open");
  const { folder, preview: check, start } = startControls(name => command(actions, "home", page.version, name));
  const preview = actions.operation("home", "preview")?.reply?.preview;
  return <Box as="section" edge="section" layout="stack">
    <Box layout="toolbar">
      <Button variant={!draft.task ? "primary" : "default"} onClick={() => actions.edit("home", { task: false })}>{ui("newSession")}</Button>
      <Button command="newTask" variant={draft.task ? "primary" : "default"}
        onClick={() => actions.edit("home", { task: true, room: undefined })}>{ui("tasks.new")}</Button>
    </Box>
    {draft.task && <>
      <Field label={ui("tasks.title")} value={draft.title} edit={title => actions.edit("home", { title })} />
      {!!repos.length && <Choice label={ui("tasks.registered")} value={selected?.name ?? ""}
        options={["", ...repos.map(r => r.name)]} display={name => name || ui("tasks.custom")}
        edit={repository => {
          const repo = repos.find(r => r.name === repository);
          actions.edit("home", { repository, workspace: repo?.workspace, folder: repo?.folder, branch: repo?.line });
        }} />}
      <Box layout="toolbar">
        <Field label={ui("repository")} value={draft.repository} edit={repository => actions.edit("home", { repository })} />
        <Field label={ui("tasks.branch")} value={draft.branch} edit={branch => actions.edit("home", { branch })} />
        <Field label={ui("workspace")} value={draft.workspace} edit={workspace => actions.edit("home", { workspace })} />
      </Box>
    </>}
    <Box layout="split">
      <Box layout="grow"><Text tone="soft">{ui("folder")}</Text> <Text tone="strong">{draft.folder}</Text></Box>
      {folder.button}
    </Box>
    <Box region="role-picker">
      <RoleField store={store} value={draft.role} edit={role => actions.edit("home", { role })} submit={check.submit} />
      {check.button}
    </Box>
    {draft.task ? <Requirements row="home" store={store} destination={draft} /> : <Fold summary={ui("scopes")}>
      <Box layout="toolbar">
        {(["workspace", "repository", "room"] as const).map(key =>
          <Field key={key} label={ui(key)} value={draft[key]} edit={text => actions.edit("home", { [key]: text })} />)}
      </Box>
    </Fold>}
    {preview && <Preview preview={preview} />}
    <Feedback actions={actions} row="home" names={["folder", "preview"]} />
    <Field multiline label={ui("brief")} value={draft.text} edit={text => actions.edit("home", { text })} submit={draft.task ? undefined : start.submit} />
    <Affected store={store} />
    {draft.task ? <Box layout="actions">
      <Button disabled={opening} onClick={() => void store.tasks.open(page.version, false)}>{ui("press.open")}</Button>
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
          <Field multiline label={ui("message")} value={actions.draft(row).text} edit={text => actions.edit(row, { text })} submit={send.submit} />
          <Box layout="split">
            <Text tone="caption">{ui("newLine")}</Text>
            <Box layout="actions">{commands.toReversed().map(item => item.button)}</Box>
          </Box>
        </>}
      <Feedback actions={actions} row={row} names={["send", "interrupt"]} />
    </Box>
  </Box>;
}

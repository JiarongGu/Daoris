import type { RolePreview, Row } from "../gen/views.ts";
import type { Store } from "../core/store.ts";
import { controls } from "../core/press.ts";
import { label, say, ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { DraftField, Field } from "../atoms/field.tsx";
import { Paragraph, Text } from "../atoms/text.tsx";
import { Time } from "../atoms/time.tsx";
import { cast, Facts, Fold } from "../molecules/facts.tsx";
import { Ask, Receipt } from "../molecules/permissions.tsx";
import { Control, Feedback, Panel } from "../molecules/press.tsx";
import "./composer.css";

function Preview({ preview }: { preview: RolePreview }) {
  const { cast: resolved, asking, missing, origins } = preview;
  return <Panel>
    <Box className="toolbar">
      <Text tone="soft">{ui("resolved")}</Text>
      <Text tone="strong">{cast(resolved)}</Text>
      {missing && <Text tone="warning">{say(missing)}</Text>}
    </Box>
    {!!asking.length && <Box className="toolbar">
      <Text tone="soft">{ui("askBeforeUse")}</Text>
      <Text>{asking.join(" · ")}</Text>
    </Box>}
    <Fold summary={ui("origins")}>
      <Facts items={Object.entries(origins).map(([key, setting]) => [key, <>
        {setting.value !== undefined && <><Text tone="strong">{setting.value}</Text>{" · "}</>}
        <Text tone="soft">{setting.file} · {setting.path}</Text>
      </>])} />
      <Paragraph lines>{preview.givens}</Paragraph>
    </Fold>
  </Panel>;
}

export function NewSession({ page, store }: { page: Row; store: Store }) {
  const { actions } = store;
  const draft = actions.draft("home");
  const control = (name: string) => <Control row="home" version={page.version} actions={actions} name={name} />;
  const preview = actions.operation("home", "preview")?.reply?.preview;
  const submit = (name: string) => () => void actions.run("home", page.version, name);
  return <Box as="section" edge="section" className="stack">
    <Box className="split">
      <Box className="grow"><Text tone="soft">{ui("folder")}</Text> <Text tone="strong">{draft.folder}</Text></Box>
      {control("folder")}
    </Box>
    <Box region="role-picker">
      <Field label={ui("role")} value={draft.role} edit={role => actions.edit("home", { role })} submit={submit("preview")} />
      {control("preview")}
    </Box>
    <Fold summary={ui("scopes")}>
      <Box className="toolbar">
        {(["workspace", "repository", "room"] as const).map(key =>
          <Field key={key} label={ui(key)} value={draft[key]} edit={text => actions.edit("home", { [key]: text })} />)}
      </Box>
    </Fold>
    {preview && <Preview preview={preview} />}
    <Feedback actions={actions} row="home" names={["folder", "preview"]} />
    <DraftField label={ui("brief")} value={draft.text} edit={text => actions.edit("home", { text })} submit={submit("start")} />
    <Box className="split">
      <Text tone="caption">{ui("newLine")}</Text>{control("start")}
    </Box>
    <Feedback actions={actions} row="home" names={["start"]} />
  </Box>;
}

function LimitCard({ session }: { session: Row }) {
  const wait = session.limit;
  if (!wait) return null;
  return <Panel tone="accent">
    <Box className="toolbar">
      <Text tone="strong">{ui("views.limit.hit")}</Text>
      <Text tone="soft">{wait.account}</Text>
      {wait.onReset && <Text>{ui("to")} · {cast(wait.onReset.to)}</Text>}
    </Box>
    <Box className="split">
      <Text>{ui("reset")} · {wait.until ? <Time iso={wait.until} /> : label(session.missingReset)}</Text>
      <Text>{label(session.attemptAt)} · <Time iso={wait.next} /></Text>
    </Box>
  </Panel>;
}

export function Composer({ session, store }: { session: Row; store: Store }) {
  const { actions } = store;
  const row = session.id, id = session.evidence.request?.session;
  const { status } = store.read();
  const asks = status?.asks.filter(card => card.session === id) ?? [];
  const receipt = status?.receipts?.find(r => r.card.session === id);
  const { composer } = controls(session);
  const send = composer.includes("send") ? () => void actions.run(row, session.version, "send") : undefined;
  if (!send && !asks.length && !receipt && !session.limit &&
      !actions.operation(row, "send") && !actions.operation(row, "interrupt")) return null;
  return <Box region="dock" edge="top">
    <Box column="compact" className="stack">
      <LimitCard session={session} />
      {receipt && <Receipt receipt={receipt} />}
      {asks.length ? asks.map(card => <Ask key={card.version} card={card} actions={actions} />) :
        send && <>
          {!!session.queue?.length && <Box region="queue">{session.queue.map(item =>
            <Box key={item.number} className="toolbar">
              <Text tone="caption">{say(item.state)} · {say(item.author)}</Text>
              <Box className="grow"><Text tone="preview">{item.text}</Text></Box>
            </Box>)}</Box>}
          <DraftField label={ui("message")} value={actions.draft(row).text} edit={text => actions.edit(row, { text })} submit={send} />
          <Box className="split">
            <Text tone="caption">{ui("newLine")}</Text>
            <Box className="actions">{composer.toReversed().map(name =>
              <Control key={name} name={name} actions={actions} row={row} version={session.version} />)}</Box>
          </Box>
        </>}
      <Feedback actions={actions} row={row} names={["send", "interrupt"]} />
    </Box>
  </Box>;
}

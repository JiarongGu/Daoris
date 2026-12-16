import type { PermissionReceipt, Row } from "../gen/views.ts";
import type { Store } from "../core/store.ts";
import { controls } from "../core/press.ts";
import { label, say, ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Field } from "../atoms/field.tsx";
import { Text } from "../atoms/text.tsx";
import { Time } from "../atoms/time.tsx";
import { cast, Fold } from "../molecules/facts.tsx";
import { Preview } from "../molecules/preview.tsx";
import { Ask, Receipt } from "../molecules/permissions.tsx";
import { command, Feedback } from "../molecules/press.tsx";
import "./composer.css";

export function NewSession({ page, store }: { page: Row; store: Store }) {
  const { actions } = store;
  const draft = actions.draft("home");
  const control = (name: string) => command(actions, "home", page.version, name);
  const check = control("preview"), start = control("start");
  const preview = actions.operation("home", "preview")?.reply?.preview;
  return <Box as="section" edge="section" layout="stack">
    <Box layout="split">
      <Box layout="grow"><Text tone="soft">{ui("folder")}</Text> <Text tone="strong">{draft.folder}</Text></Box>
      {control("folder").button}
    </Box>
    <Box region="role-picker">
      <Field label={ui("role")} value={draft.role} edit={role => actions.edit("home", { role })} submit={check.submit} />
      {check.button}
    </Box>
    <Fold summary={ui("scopes")}>
      <Box layout="toolbar">
        {(["workspace", "repository", "room"] as const).map(key =>
          <Field key={key} label={ui(key)} value={draft[key]} edit={text => actions.edit("home", { [key]: text })} />)}
      </Box>
    </Fold>
    {preview && <Preview preview={preview} />}
    <Feedback actions={actions} row="home" names={["folder", "preview"]} />
    <Field multiline label={ui("brief")} value={draft.text} edit={text => actions.edit("home", { text })} submit={start.submit} />
    <Box layout="split">
      <Text tone="caption">{ui("newLine")}</Text>{start.button}
    </Box>
    <Feedback actions={actions} row="home" names={["start"]} />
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
  const { composer } = controls(session);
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
      {!asks.some(card => card.session === id) && send && <>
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

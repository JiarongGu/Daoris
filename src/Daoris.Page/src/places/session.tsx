import { useState } from "react";
import { useQuery } from "../core/query.ts";
import type { ContextReply, Row } from "../gen/views.ts";
import type { Store } from "../core/store.ts";
import { cast, label, say, ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Heading, Paragraph, Text } from "../atoms/text.tsx";
import { Age, Time } from "../atoms/time.tsx";
import { Evidence } from "../molecules/evidence.tsx";
import { fill, Fold } from "../molecules/facts.tsx";
import { Transcript } from "../organisms/transcript.tsx";
import { controls, unavailable } from "../core/press.ts";
import { command, Feedback } from "../molecules/press.tsx";
import { Receipt } from "../molecules/permissions.tsx";
import { Composer } from "../organisms/composer.tsx";
import { Button } from "../atoms/button.tsx";
import "./session.css";

function Context({ session, store }: { session: string; store: Store }) {
  const [expanded, setExpanded] = useState(false);
  const result = useQuery<ContextReply>(() => expanded ? store.context(session)
    .catch(() => ({ entries: [], waiting: [], fill: 0, refusal: unavailable })) : undefined, [expanded, session, store]);
  return <Fold summary={ui("context")} onToggle={setExpanded}>
    {expanded && (!result ? <Paragraph>{ui("loading")}</Paragraph> :
      result.refusal ? <Paragraph>{say(result.refusal.words)} {result.refusal.text}</Paragraph> :
      <Box region="context" layout="stack" fill="page" padding="regular">
        <Text tone="strong">{ui("fill")} · {fill(result.fill, result.limit)}</Text>
        {[...result.entries, ...result.waiting].map(item =>
          <Paragraph key={item.n} lines>
            <Text tone="soft">{label(item.state)} #{item.n} · {say(item.words)} · {item.size}</Text>
            {"\n"}{item.text}
          </Paragraph>)}
      </Box>)}
  </Fold>;
}

export function Session({ session, rows, store }: { session: Row; rows: ReadonlyMap<string, Row>; store: Store }) {
  const page = rows.get("place/" + session.id);
  const entries = page?.children.flatMap(id => rows.get(id) ?? []) ?? [];
  const e = session.evidence;
  const assigned = [...rows.values()].find(r => r.task);
  const { header } = controls(session);
  const [latest, ...older] = store.receipts();
  return <>
    <Box as="header" region="session-head" edge="bottom">
      <Box column="compact">
        <Box layout="split">
          <Box layout="grow"><Heading level={1} title={session.text}>{label(session.title, session.text)}</Heading></Box>
          <Button command="inspect" title={ui("inspect.shortcut")} aria-expanded={!!store.pane()}
            onClick={() => store.choosePane(store.pane() ? undefined : { tab: "file" })}>{ui("inspect.open")}</Button>
          {header.map(name => command(store.actions, session.id, session.version, name).button)}
        </Box>
        <Box region="byline">
          <Text tone="muted">{session.folder}</Text><Text tone="muted">{cast(e.resolved, e.missingProvider)}</Text>
          {session.detail && <Text tone={session.quiet ? "attention" : "muted"}>{say(session.detail)}</Text>}
          {session.until && <Time iso={session.until} />}{session.quiet && <Time iso={session.quiet} />}
          <Age iso={session.quiet ?? session.at} />
        </Box>
        {assigned && <Box layout="toolbar">
          <Button onClick={async () => {
            if (await store.open({ place: "home" })) store.actions.edit("board", { text: "", key: assigned.id });
          }}>{ui("views.board")} · {assigned.text}</Button>
          <Text tone="state">{label(assigned.state)}</Text>
        </Box>}
        <Fold summary={ui("evidence")}>
          {older.map(receipt => <Receipt key={receipt.card.seq} receipt={receipt} />)}
          <Evidence row={session} />
          {e.request && <Context key={store.read().status?.stream} session={e.request.session} store={store} />}
        </Fold>
        <Feedback actions={store.actions} row={session.id} names={["stop", "resume", "move"]} />
      </Box>
    </Box>
    <Transcript entries={entries} detail={page?.detail} store={store} session={session} />
    <Composer session={session} store={store} receipt={latest} />
  </>;
}

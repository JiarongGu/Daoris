import { useEffect, useState } from "react";
import type { ContextReply, Row } from "../gen/views.ts";
import { unavailable, type Store } from "../core/store.ts";
import { label, say, ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Heading, Paragraph, Text } from "../atoms/text.tsx";
import { Age, Time } from "../atoms/time.tsx";
import { Evidence } from "../molecules/evidence.tsx";
import { cast, fill, Fold } from "../molecules/facts.tsx";
import { Transcript } from "../organisms/transcript.tsx";
import { controls } from "../core/press.ts";
import { Control, Feedback } from "../molecules/press.tsx";
import { Receipt } from "../molecules/permissions.tsx";
import { Composer } from "../organisms/composer.tsx";
import "./session.css";

function Context({ session, store }: { session: string; store: Store }) {
  const [result, setResult] = useState<ContextReply>();
  const [expanded, setExpanded] = useState(false);
  useEffect(() => {
    if (!expanded) return;
    let current = true;
    setResult(undefined);
    store.context(session).then(reply => { if (current) setResult(reply); }, () => {
      if (current) setResult({ entries: [], waiting: [], fill: 0, refusal: unavailable });
    });
    return () => { current = false; };
  }, [expanded, session, store]);
  return <Fold summary={ui("context")} onToggle={setExpanded}>
    {expanded && (!result ? <Paragraph>{ui("loading")}</Paragraph> :
      result.refusal ? <Paragraph>{say(result.refusal.words)} {result.refusal.text}</Paragraph> :
      <Box region="context" className="stack" fill="page" padding="regular">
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
  const { header } = controls(session);
  const [latest, ...older] = store.read().status?.receipts?.filter(r => r.card.session === e.request?.session) ?? [];
  return <>
    <Box as="header" region="session-head" edge="bottom">
      <Box column="compact">
        <Box className="split">
          <Box className="grow"><Heading level={1} title={session.text}>{label(session.title, session.text)}</Heading></Box>
          {header.map(name => <Control key={name} name={name} row={session.id} version={session.version} actions={store.actions} />)}
        </Box>
        <Box region="byline">
          <Text tone="muted">{session.folder}</Text><Text tone="muted">{cast(e.resolved, e.missingProvider)}</Text>
          {session.detail && <Text tone="muted">{say(session.detail)}</Text>}{session.until && <Time iso={session.until} />}<Age iso={session.at} />
        </Box>
        <Fold summary={ui("evidence")}>
          {older.map(receipt => <Receipt key={receipt.card.seq} receipt={receipt} />)}
          <Evidence row={session} />
          {e.request && <Context key={store.read().status?.stream} session={e.request.session} store={store} />}
        </Fold>
        <Feedback actions={store.actions} row={session.id} names={["stop", "resume"]} />
      </Box>
    </Box>
    <Transcript entries={entries} detail={page?.detail} more={store.more} />
    <Composer session={session} store={store} receipt={latest} />
  </>;
}

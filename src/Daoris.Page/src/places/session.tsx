import { useEffect, useState } from "react";
import type { ContextReply, Row } from "../gen/views.ts";
import { unavailable, type Store } from "../core/store.ts";
import { say, ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Heading, Paragraph, Text } from "../atoms/text.tsx";
import { Age, Time } from "../atoms/time.tsx";
import { Evidence } from "../molecules/evidence.tsx";
import { cast, Fold } from "../molecules/facts.tsx";
import { Transcript } from "../organisms/transcript.tsx";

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
  return <>
    <Button onClick={() => setExpanded(!expanded)} aria-expanded={expanded}>{ui("context")}</Button>
    {expanded && (!result ? <Paragraph>{ui("loading")}</Paragraph> :
      result.refusal ? <Paragraph>{say(result.refusal.words)} {result.refusal.text}</Paragraph> :
      <Box className="context">
        <Text tone="strong">{ui("fill")} · {result.fill}{result.limit && ` / ${result.limit}`}</Text>
        {[result.entries, result.waiting].map((items, group) => items.map(item =>
          <Paragraph key={item.n} lines>
            <Text tone="soft">{group === 1 && ui("status.queued")} #{item.n} · {say(item.words)} · {item.size}</Text>
            {"\n"}{item.text}
          </Paragraph>))}
      </Box>)}
  </>;
}

export function Session({ session, rows, store }: { session: Row; rows: ReadonlyMap<string, Row>; store: Store }) {
  const page = rows.get("place/" + session.id);
  const entries = page?.children.flatMap(id => rows.get(id) ?? []) ?? [];
  const e = session.evidence;
  return <>
    <Box as="header" className="session-head">
      <Box className="column">
        <Heading level={1} title={session.text}>{session.text || ui("views.session")}</Heading>
        <Box className="byline">
          <Text>{session.folder}</Text><Text>{cast(e.resolved)}</Text>
          {session.detail && <Text>{say(session.detail)}</Text>}{session.until && <Time iso={session.until} />}<Age iso={session.at} />
        </Box>
        <Fold summary={ui("evidence")}>
          <Evidence row={session} />
          {e.request && <Context key={store.read().status?.stream} session={e.request.session} store={store} />}
        </Fold>
      </Box>
    </Box>
    <Transcript entries={entries} detail={page?.detail} more={store.more} />
  </>;
}

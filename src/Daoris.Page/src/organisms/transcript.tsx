import { memo } from "react";
import type { Row } from "../gen/views.ts";
import { ui, say, status } from "../core/translate.ts";
import { useFollow } from "../core/follow.ts";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Paragraph, Text } from "../atoms/text.tsx";
import { Time } from "../atoms/time.tsx";
import { Evidence } from "../molecules/evidence.tsx";
import { Fold, Wait } from "../molecules/facts.tsx";
import "./transcript.css";

const Entry = memo(function Entry({ row }: { row: Row }) {
  const { entry, intent, ran } = row.evidence;
  const headline = <>
    <Text tone="strong">{say(row.words)}</Text>
    {intent && <Text>{intent.door ?? status(intent.class)}</Text>}
    {row.state && <Text tone="soft">{status(row.state)}</Text>}
    {ran && <Text>{ran.model} {ran.effort}</Text>}
    {row.detail && <Text tone="soft">{say(row.detail)}</Text>}
    <Wait row={row} />
    <Time brief iso={row.since} />
  </>;
  const body = row.text && <Paragraph lines>{row.text}</Paragraph>;
  const thought = entry?.kind === "thought" || row.kind === "diagnostic";
  return (
    <Box as="article" data={row.id} className="entry" data-kind={entry?.kind ?? row.kind}>
      {row.kind === "stream" ? <Box className="writing">{headline}</Box> :
        <Fold summary={headline}>
          {thought && body}
          <Evidence row={row} />
        </Fold>}
      {!thought && body}
    </Box>
  );
});

export function Transcript({ entries, more }: { entries: Row[]; more: () => void }) {
  const { ref, content, onScroll, behind, toFoot, earlier } = useFollow();
  return (
    <Box className="transcript">
      <Box className="scroll" reference={ref} onScroll={onScroll} tabIndex={0} label={ui("views.session")}>
        <Box className="column" reference={content}>
          {!entries.length && <Paragraph tone="soft">{ui("emptyTranscript")}</Paragraph>}
          {entries.map(row => row.kind === "earlier" ?
            <Button key={row.id} onClick={() => earlier(more)}>{say(row.words)}</Button> :
            <Entry key={row.id} row={row} />)}
        </Box>
      </Box>
      {behind && <Button className="jump" onClick={toFoot}>{ui("latestMessage")} ↓</Button>}
    </Box>
  );
}

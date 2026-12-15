import { memo } from "react";
import type { Row, Words } from "../gen/views.ts";
import { ui, label, say } from "../core/translate.ts";
import { useFollow } from "../core/follow.ts";
import type { Store } from "../core/store.ts";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Paragraph, Text } from "../atoms/text.tsx";
import { Time } from "../atoms/time.tsx";
import { Evidence } from "../molecules/evidence.tsx";
import { DetailRow, Fold, Wait } from "../molecules/facts.tsx";
import "./transcript.css";

const Entry = memo(function Entry({ row }: { row: Row }) {
  const { entry, intent, ran, end, action } = row.evidence;
  const state = label(row.state, end?.reason);
  const headline = <>
    <Text tone={row.kind === "stream" ? "live" : entry?.kind === "partial" ? "warning" : "strong"}>{say(row.words)}</Text>
    {intent && <Text>{intent.door ?? label(action)}</Text>}
    {state && <Text tone="soft">{state}</Text>}
    {ran && <Text>{ran.model} {ran.effort}</Text>}
    {row.detail && <Text tone="soft">{say(row.detail)}</Text>}
    <Wait row={row} />
    <Time brief iso={row.since} />
  </>;
  const thought = entry?.kind === "thought" || row.kind === "diagnostic";
  const kind = entry?.kind ?? row.kind;
  const shape = ["attempt", "run", "turn"].includes(kind) ? "compact" :
    ["brief", "message"].includes(kind) ? "bubble" : undefined;
  const body = row.text && <Paragraph tone={thought ? "soft" : "read"} lines>{row.text}</Paragraph>;
  return (
    <DetailRow id={row.id} kind={kind} shape={shape}>
      {row.kind === "stream" ? <Box className="writing" tone="muted">{headline}</Box> :
        <Fold summary={headline}>
          {thought && body}
          <Evidence row={row} />
        </Fold>}
      {!thought && body}
    </DetailRow>
  );
});

export function Transcript({ entries, detail, more }: { entries: Row[]; detail?: Words; more: Store["more"] }) {
  const { ref, content, onScroll, behind, toFoot, earlier } = useFollow();
  return (
    <Box className="transcript">
      <Box className="scroll" reference={ref} onScroll={onScroll} tabIndex={0} label={ui("views.session")}>
        <Box column="reading" reference={content}>
          {detail && <Paragraph tone="soft">{say(detail)}</Paragraph>}
          {entries.map(row => row.kind === "earlier" ?
            <Box className="earlier" key={row.id}><Button onClick={() => more(earlier)}>{say(row.words)}</Button></Box> :
            <Entry key={row.id} row={row} />)}
        </Box>
      </Box>
      {behind && <Box className="jump" tone="popover"><Button onClick={toFoot}>{ui("latestMessage")} ↓</Button></Box>}
    </Box>
  );
}

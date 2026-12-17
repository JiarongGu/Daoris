import { memo } from "react";
import type { Row, Words } from "../gen/views.ts";
import { ui, label, lang, say } from "../core/translate.ts";
import { useFollow } from "../core/follow.ts";
import type { Store } from "../core/store.ts";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Paragraph, Text } from "../atoms/text.tsx";
import { Time } from "../atoms/time.tsx";
import { Evidence } from "../molecules/evidence.tsx";
import { DetailRow, Fold, Wait } from "../molecules/facts.tsx";
import "./transcript.css";

const Entry = memo(function Entry({ row, store }: { row: Row; language: typeof lang; store: Store }) {
  const { entry, intent, end, action } = row.evidence;
  const state = label(row.state, end?.reason);
  const headline = <>
    <Text tone={row.kind === "stream" ? "live" : entry?.kind === "partial" ? "warning" : "strong"}>{say(row.words)}</Text>
    {intent && <Text>{intent.door ?? label(action)}</Text>}
    {state && <Text tone="soft">{state}</Text>}
    {row.detail && <Text tone={row.evidence.ran ? "state" : "soft"}>{say(row.detail)}</Text>}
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
      {row.kind === "stream" ? <Box region="writing">{headline}</Box> :
        <Fold summary={headline}>
          {thought && body}
          <Evidence row={row} />
          {intent?.files?.map(({ path, line }) =>
            <Button key={path} onClick={() => store.choosePane({ tab: "file", path, line, observation: row.evidence.seq })}>
              {path}{line && "#" + line}
            </Button>)}
          {entry?.kept && <Button onClick={() => store.choosePane({ tab: "artifacts", path: String(row.evidence.seq) })}>
            {ui("inspect.result")}
          </Button>}
        </Fold>}
      {!thought && body}
    </DetailRow>
  );
});

export function Transcript({ entries, detail, store, session }: { entries: Row[]; detail?: Words; store: Store; session: Row }) {
  const { ref, content, onScroll, behind, toFoot, earlier } = useFollow(store, session);
  return (
    <Box region="transcript">
      <Box scroll reference={ref} onScroll={onScroll} tabIndex={0} label={ui("views.session")}>
        <Box column="reading" reference={content}>
          {detail && <Paragraph tone="soft">{say(detail)}</Paragraph>}
          {entries.map(row => row.kind === "earlier" ?
            <Box region="earlier" key={row.id}><Button onClick={() => store.more(earlier)}>{say(row.words)}</Button></Box> :
            <Entry key={row.id} row={row} language={lang} store={store} />)}
        </Box>
      </Box>
      {behind && <Box region="jump" shadow="floating"><Button onClick={toFoot}>{ui("latestMessage")} ↓</Button></Box>}
    </Box>
  );
}

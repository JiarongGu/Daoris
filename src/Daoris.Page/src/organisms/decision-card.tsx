import { useState } from "react";
import type { Row } from "../gen/contract.ts";
import { say, show, ui } from "../core/translate.ts";
import type { Press } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { Heading, Paragraph, Text } from "../atoms/text.tsx";
import { Time } from "../atoms/time.tsx";
import { ActButton } from "../molecules/act-button.tsx";
import { EvidenceLine } from "../molecules/evidence-line.tsx";
import { StateMark } from "../molecules/state-mark.tsx";

/// The one anatomy of everything that needs the owner: what is asked, what each answer does and where to look (the row's detail, as its unit wrote it), who
/// waits and since when, how it is known, and the acts the row offers, each a button named for its verb. A refusal is said beside the buttons.
export function DecisionCard({ row, press }: { row: Row; press: Press }) {
  const [refusal, setRefusal] = useState("");
  return (
    <Box as="section" className="decision-card" label={show(row.title)}>
      <Box as="header" className="card-head"><StateMark state={row.state} />{row.since ? <Time iso={row.since} /> : null}</Box>
      <Heading level={3}>{show(row.title)}</Heading>
      {row.detail ? <Paragraph>{show(row.detail)}</Paragraph> : null}
      {row.waitsOn ? <Text tone="muted">{show(row.waitsOn)}</Text> : null}
      <EvidenceLine evidence={row.evidence} />
      <Box className="card-acts">
        {row.acts.map((act, i) => (
          <ActButton key={act.verb} act={act} primary={i === 0} press={async () => {
            try {
              const reply = await press(row.id, act.verb, row.version);
              setRefusal(reply.refusal ? ui("page.refused", { words: say(reply.refusal) }) : "");
            } catch { setRefusal(ui("page.refused", { words: ui("page.unreachable") })); }
          }} />
        ))}
      </Box>
      <Paragraph role="status">{refusal}</Paragraph>
    </Box>
  );
}

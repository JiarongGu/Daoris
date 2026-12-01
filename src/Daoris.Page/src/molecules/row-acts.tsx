import { useState } from "react";
import type { PressReply, Row } from "../gen/contract.ts";
import { say, ui } from "../core/translate.ts";
import type { Press } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { Paragraph } from "../atoms/text.tsx";
import { ActButton } from "./act-button.tsx";

/// The acts a row offers, each a button named for its verb, and the refusal said beside them. `payload`, where an act takes the owner's words, is read when
/// the press is made; `done` hears the reply of a press that was accepted.
export function RowActs({ row, press, primary = true, payload, done }: { row: Row; press: Press; primary?: boolean; payload?: () => Record<string, string>; done?: (reply: PressReply) => void }) {
  const [refusal, setRefusal] = useState("");
  return (
    <>
      <Box className="card-acts">
        {row.acts.map((act, i) => (
          <ActButton key={act.verb} act={act} primary={primary && i === 0} press={async () => {
            try {
              const reply = await press(row.id, act.verb, row.version, payload?.());
              setRefusal(reply.refusal ? ui("page.refused", { words: say(reply.refusal) }) : "");
              if (!reply.refusal) done?.(reply);
            } catch { setRefusal(ui("page.refused", { words: ui("page.unreachable") })); }
          }} />
        ))}
      </Box>
      <Paragraph role="status">{refusal}</Paragraph>
    </>
  );
}

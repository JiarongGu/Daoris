import { useState } from "react";
import type { Act, PressReply, Row } from "../gen/contract.ts";
import { say, ui } from "../core/translate.ts";
import type { Press } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { ActButton } from "./act-button.tsx";
import { Note } from "./note.tsx";
import "./row-acts.css";

/// The acts a row offers, each a button named for its verb (the first primary), and the refusal said whole beside them. `payload`, where an act takes the owner's
/// words, is read when the press is made; `done` hears the reply of a press that was accepted, with the act pressed. A press that cannot reach Daoris is said as such.
/// `skip` leaves out the first acts, which another part of the place draws (the composer's send).
export function RowActs({ row, press, primary = true, skip = 0, payload, done }: { row: Row; press: Press; primary?: boolean; skip?: number; payload?: () => Record<string, string>; done?: (reply: PressReply, act: Act) => void }) {
  const [refusal, setRefusal] = useState("");
  return (
    <>
      <Box className="row-acts">
        {row.acts.slice(skip).map((act, i) => (
          <ActButton key={act.verb} act={act} primary={primary && i === 0} press={async () => {
            try {
              const reply = await press(row.id, act.verb, row.version, payload?.());
              setRefusal(reply.refusal ? ui("page.refused", { words: say(reply.refusal) }) : "");
              if (!reply.refusal) done?.(reply, act);
            } catch { setRefusal(ui("page.refused", { words: ui("page.unreachable") })); }
          }} />
        ))}
      </Box>
      <Note tone="fail">{refusal}</Note>
    </>
  );
}

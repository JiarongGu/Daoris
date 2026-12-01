import { useState } from "react";
import type { Act, PressReply, Row } from "../gen/contract.ts";
import { say, ui } from "../core/translate.ts";
import type { Press } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { ActButton } from "./act-button.tsx";
import { Note } from "./note.tsx";
import "./row-acts.css";

/// One press of a row's verb: the refusal is told to `said` (an accepted press clears it), and the reply comes back where the press was accepted. A press that
/// cannot reach Daoris is said as such.
export async function sendAct(row: Row, press: Press, verb: string, payload: Record<string, string> | undefined, said: (words: string) => void): Promise<PressReply | null> {
  try {
    const reply = await press(row.id, verb, row.version, payload);
    said(reply.refusal ? ui("page.refused", { words: say(reply.refusal) }) : "");
    return reply.refusal ? null : reply;
  } catch {
    said(ui("page.refused", { words: ui("page.unreachable") }));
    return null;
  }
}

/// The acts a row offers (or the `acts` given, the row's own among them), each a button named for its verb (the first primary), and the refusal said whole beside
/// them, or through `refusal` where the caller says it once for presses of its own too. `payload`, where an act takes the owner's words, is read when the press is
/// made; `done` hears the reply of a press that was accepted, with the act pressed.
export function RowActs({ row, press, primary = true, payload, done, acts = row.acts, refusal }: {
  row: Row; press: Press; primary?: boolean; payload?: () => Record<string, string>; done?: (reply: PressReply, act: Act) => void; acts?: Act[];
  refusal?: [string, (words: string) => void];
}) {
  const own = useState("");
  const [said, tell] = refusal ?? own;
  return (
    <>
      <Box className="row-acts">
        {acts.map((act, i) => (
          <ActButton key={act.verb} act={act} primary={primary && i === 0} press={async () => {
            const reply = await sendAct(row, press, act.verb, payload?.(), tell);
            if (reply) done?.(reply, act);
          }} />
        ))}
      </Box>
      {refusal ? null : <Note tone="fail">{said}</Note>}
    </>
  );
}

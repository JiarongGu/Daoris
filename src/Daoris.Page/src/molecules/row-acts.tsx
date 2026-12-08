import { useState, type ReactNode } from "react";
import type { RowAction, PressReply, Row } from "../gen/contract.ts";
import { say, ui } from "../core/translate.ts";
import { go } from "../core/router.ts";
import { revealMade } from "../core/shown.ts";
import { toastNotice } from "../core/toasts.ts";
import type { Press } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { ActButton } from "./act-button.tsx";
import { Menu } from "./menu.tsx";
import { Note } from "./note.tsx";
import "./row-acts.css";

/// One press of a row's verb: the refusal is told to `said` (an accepted press clears it), and the reply comes back where the press was accepted. A press that
/// cannot reach Daoris is said as such.
export async function sendAct(row: Row, press: Press, verb: string, payload: Record<string, string> | undefined, said: (words: string) => void): Promise<PressReply | null> {
  try {
    const reply = await press(row.id, verb, row.version, payload);
    said(reply.refusal ? ui("page.refused", { words: say(reply.refusal) }) : "");
    if (reply.refusal) return null;
    if (reply.notice) toastNotice(reply.notice);
    revealMade(reply);   // what the act just made is opened, brought into view and marked: the one rule for every act that makes a row
    return reply;
  } catch {
    said(ui("page.refused", { words: ui("page.unreachable") }));
    return null;
  }
}

/// The acts a row offers (or the `acts` given, the row's own among them), each a button named for its verb (the first primary), and the refusal said whole beside
/// them, or through `refusal` where the caller says it once for presses of its own too. Acts that name one menu are one menu button where the first of them stands,
/// their items under their group's heading (`09-rows.md`). `payload`, where an act takes the owner's words, is read when the press is made; `done` hears the reply of
/// a press that was accepted, with the act pressed.
export function RowActs({ row, press, primary = true, payload, done, acts = row.acts, refusal, menuHead, answer }: {
  row: Row; press: Press; primary?: boolean; payload?: () => Record<string, string>; done?: (reply: PressReply, act: RowAction) => void; acts?: RowAction[];
  refusal?: [string, (words: string) => void]; menuHead?: ReactNode; answer?: (act: RowAction) => Promise<void>;
}) {
  const own = useState("");
  const [said, tell] = refusal ?? own;
  const pressed = answer ?? (async (act: RowAction) => {
    const reply = await sendAct(row, press, act.verb, payload?.(), tell);
    if (reply) done?.(reply, act);
  });
  return (
    <>
      <Box className="row-acts">
        {acts.map((act, i) => {
          if (!act.menu) return <ActButton key={act.verb} act={act} primary={primary && i === 0} press={() => pressed(act)} />;
          const menu = act.menu.key;
          if (acts.findIndex((a) => a.menu?.key === menu) !== i) return null;
          return <Menu key={menu} label={say(act.menu)} items={acts.flatMap((a) => a.menu?.key === menu
            ? [{ label: say(a.label), tip: a.tip ? say(a.tip) : undefined, choose: () => (a.opens ? go(a.opens) : void pressed(a)) }] : [])} head={menuHead} />;
        })}
      </Box>
      {refusal ? null : <Note tone="fail">{said}</Note>}
    </>
  );
}

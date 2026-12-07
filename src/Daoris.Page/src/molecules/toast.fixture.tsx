import { ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { ToastItem } from "./toast.tsx";

/// An outcome that leaves, a failure, and a wait on the owner with its door.
export function Fixture() {
  return (
    <Box className="gallery-stack">
      <ToastItem tone="ok" text={ui("composer.sent", { act: ui("lines.act.say") })} dismiss={() => {}} />
      <ToastItem tone="error" text={ui("page.refused", { words: ui("page.unreachable") })} dismiss={() => {}} />
      <ToastItem tone="you" text={ui("agents.account.waits.sign-in")} door={{ label: ui("announce.open"), href: "#settings/accounts" }} />
    </Box>
  );
}
